using System.Security.Claims;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TRUST.Models;

namespace TRUST.Controllers
{
    // Anonymous ratings between buyers and sellers.
    // The public never sees who wrote a review. Only admins can (to deal with abuse).
    [Authorize]
    public class ReviewsController : Controller
    {
        private readonly FirestoreDb _db;

        public ReviewsController(FirestoreDb db) => _db = db;

        private static string Str(DocumentSnapshot d, string f) =>
            d.ContainsField(f) ? (d.GetValue<string>(f) ?? "") : "";

        // =========================
        // WRITE A REVIEW (from the chat page)
        // =========================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string convId, int rating, string? comment)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            var conv = await _db.Collection("conversations").Document(convId ?? "none").GetSnapshotAsync();
            if (!conv.Exists || !conv.GetValue<List<string>>("Participants").Contains(uid)) return NotFound();

            IActionResult Back(string msg)
            {
                TempData["ReviewMsg"] = msg;
                return RedirectToAction("Index", "Chat", new { c = convId });
            }

            if (rating < 1 || rating > 5) return Back("Please choose between 1 and 5 stars.");

            comment = (comment ?? "").Trim();
            if (comment.Length > 500) comment = comment[..500];

            bool iAmBuyer = conv.GetValue<string>("BuyerId") == uid;
            var otherId = iAmBuyer ? conv.GetValue<string>("SellerId") : conv.GetValue<string>("BuyerId");

            // Both people must have really written in this chat (call notes don't count).
            // This stops fake reviews from people who never dealt with each other.
            var msgs = await conv.Reference.Collection("messages").OrderBy("SentAt").Limit(200).GetSnapshotAsync();
            var senders = msgs.Documents
                .Where(m =>
                {
                    var t = Str(m, "Text");
                    return !t.StartsWith("📞", StringComparison.Ordinal) && !t.StartsWith("📹", StringComparison.Ordinal);
                })
                .Select(m => Str(m, "SenderId"))
                .ToHashSet();

            if (!senders.Contains(uid) || !senders.Contains(otherId))
                return Back("You can rate someone once you have both sent messages in this chat.");

            // one review per person per conversation
            var reviewRef = _db.Collection("reviews").Document($"{convId}_{uid}");
            if ((await reviewRef.GetSnapshotAsync()).Exists)
                return Back("You already rated this person for this chat.");

            string Field(string f) => conv.ContainsField(f) ? (conv.GetValue<string>(f) ?? "") : "";

            await reviewRef.SetAsync(new Dictionary<string, object>
            {
                ["ConvId"] = convId!,
                ["ReviewerId"] = uid,                                   // private: never shown to the public
                ["ReviewerName"] = iAmBuyer ? Field("BuyerName") : Field("SellerName"),   // private: admin only
                ["ReviewerRole"] = iAmBuyer ? "Buyer" : "Seller",
                ["RevieweeId"] = otherId,
                ["RevieweeName"] = iAmBuyer ? Field("SellerName") : Field("BuyerName"),
                ["AdId"] = Field("AdId"),
                ["AdTitle"] = Field("AdTitle"),
                ["Rating"] = rating,
                ["Comment"] = comment,
                ["Status"] = "Visible",
                ["Reported"] = false,
                ["CreatedAt"] = Timestamp.GetCurrentTimestamp()
            });

            return Back("Thank you! Your anonymous review was posted.");
        }

        // =========================
        // ALL REVIEWS ABOUT ONE PERSON (public page)
        // =========================
        [AllowAnonymous]
        public async Task<IActionResult> ForUser(string id)
        {
            var userDoc = await _db.Collection("users").Document(id ?? "none").GetSnapshotAsync();
            if (!userDoc.Exists) return NotFound();

            // show first name + last initial only
            var first = Str(userDoc, "FirstName");
            var last = Str(userDoc, "LastName");
            var name = (first + (last.Length > 0 ? " " + last[0] + "." : "")).Trim();
            if (name.Length == 0) name = "This user";

            var snap = await _db.Collection("reviews")
                .WhereEqualTo("RevieweeId", id)
                .WhereEqualTo("Status", "Visible")
                .GetSnapshotAsync();

            var docs = snap.Documents
                .OrderByDescending(d => d.GetValue<Timestamp>("CreatedAt").ToDateTime())
                .ToList();

            var vm = new ReviewsPageViewModel
            {
                UserId = id!,
                Name = name,
                Count = docs.Count,
                Avg = docs.Count == 0 ? 0 : Math.Round(docs.Average(d => (double)d.GetValue<long>("Rating")), 1),
                IsMe = User.Identity?.IsAuthenticated == true && User.FindFirstValue(ClaimTypes.NameIdentifier) == id,
                Items = docs.Select(d => new ReviewItem
                {
                    Id = d.Id,
                    Rating = (int)d.GetValue<long>("Rating"),
                    Comment = Str(d, "Comment"),
                    FromRole = Str(d, "ReviewerRole") == "Seller" ? "a seller" : "a buyer",
                    // month and year only, so reviews are harder to trace back to one deal
                    When = d.GetValue<Timestamp>("CreatedAt").ToDateTime().AddHours(2).ToString("MMMM yyyy")
                }).ToList()
            };

            return View(vm);
        }

        // =========================
        // THE REVIEWED PERSON CAN REPORT A REVIEW FOR ADMIN TO CHECK
        // =========================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Report(string id)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            var reviewRef = _db.Collection("reviews").Document(id ?? "none");
            var r = await reviewRef.GetSnapshotAsync();
            if (!r.Exists) return NotFound();
            if (Str(r, "RevieweeId") != uid) return Forbid();

            await reviewRef.UpdateAsync(new Dictionary<string, object>
            {
                ["Reported"] = true,
                ["ReportedAt"] = Timestamp.GetCurrentTimestamp()
            });

            TempData["ReviewMsg"] = "Thanks. Our team will look at this review.";
            return RedirectToAction(nameof(ForUser), new { id = uid });
        }
    }
}

namespace TRUST.Models
{
    // Average rating + number of visible reviews for one person
    public static class ReviewStats
    {
        public static async Task<(double Avg, int Count)> ForUserAsync(FirestoreDb db, string userId)
        {
            var snap = await db.Collection("reviews")
                .WhereEqualTo("RevieweeId", userId)
                .WhereEqualTo("Status", "Visible")
                .GetSnapshotAsync();

            if (snap.Count == 0) return (0, 0);

            var avg = snap.Documents.Average(d => (double)d.GetValue<long>("Rating"));
            return (Math.Round(avg, 1), snap.Count);
        }
    }

    public class ReviewItem
    {
        public string Id { get; set; } = "";
        public int Rating { get; set; }
        public string Comment { get; set; } = "";
        public string FromRole { get; set; } = "a buyer";
        public string When { get; set; } = "";
    }

    public class ReviewsPageViewModel
    {
        public string UserId { get; set; } = "";
        public string Name { get; set; } = "";
        public double Avg { get; set; }
        public int Count { get; set; }
        public bool IsMe { get; set; }
        public List<ReviewItem> Items { get; set; } = new();
    }
}
