using System.Security.Claims;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TRUST.Models;

namespace TRUST.Controllers
{
    // Admin: see every review (with who wrote it), and hide abusive or fake ones.
    [Authorize(Roles = "Admin")]
    public class AdminReviewsController : Controller
    {
        private readonly FirestoreDb _db;

        public AdminReviewsController(FirestoreDb db) => _db = db;

        private static string Str(DocumentSnapshot d, string f) =>
            d.ContainsField(f) ? (d.GetValue<string>(f) ?? "") : "";

        public async Task<IActionResult> Index()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var stateRef = uid == null ? null : _db.Collection("adminState").Document(uid);

            // when this admin last looked at reviews (anything newer is "New")
            var lastSeen = DateTime.MinValue;
            if (stateRef != null)
            {
                var state = await stateRef.GetSnapshotAsync();
                if (state.Exists && state.TryGetValue("ReviewsSeenAt", out Timestamp seen))
                    lastSeen = seen.ToDateTime();
            }

            var snap = await _db.Collection("reviews")
                .OrderByDescending("CreatedAt").Limit(200).GetSnapshotAsync();

            var rows = snap.Documents.Select(d =>
            {
                var created = d.GetValue<Timestamp>("CreatedAt").ToDateTime();
                return new AdminReviewRow
                {
                    Id = d.Id,
                    ReviewerName = Str(d, "ReviewerName"),
                    ReviewerRole = Str(d, "ReviewerRole"),
                    RevieweeId = Str(d, "RevieweeId"),
                    RevieweeName = Str(d, "RevieweeName"),
                    AdTitle = Str(d, "AdTitle"),
                    Rating = d.ContainsField("Rating") ? (int)d.GetValue<long>("Rating") : 0,
                    Comment = Str(d, "Comment"),
                    Status = d.ContainsField("Status") ? Str(d, "Status") : "Visible",
                    Reported = d.ContainsField("Reported") && d.GetValue<bool>("Reported"),
                    IsNew = created > lastSeen,
                    CreatedAt = created.AddHours(2)
                };
            })
            .OrderByDescending(r => r.Reported)
            .ThenByDescending(r => r.CreatedAt)
            .ToList();

            // opening the page counts as having seen everything so far, which clears the red number
            if (stateRef != null)
            {
                await stateRef.SetAsync(
                    new Dictionary<string, object> { ["ReviewsSeenAt"] = Timestamp.GetCurrentTimestamp() },
                    SetOptions.MergeAll);
            }

            return View(rows);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SetStatus(string id, string status)
        {
            if (status != "Visible" && status != "Hidden") return BadRequest();

            await _db.Collection("reviews").Document(id).UpdateAsync(new Dictionary<string, object>
            {
                ["Status"] = status,
                ["Reported"] = false,   // handled
                ["ReviewedBy"] = User.Identity?.Name ?? "admin",
                ["ReviewedAt"] = Timestamp.GetCurrentTimestamp()
            });

            TempData["Success"] = status == "Hidden" ? "Review hidden." : "Review is visible again.";
            return RedirectToAction(nameof(Index));
        }
    }
}

namespace TRUST.Models
{
    public class AdminReviewRow
    {
        public string Id { get; set; } = "";
        public string ReviewerName { get; set; } = "";
        public string ReviewerRole { get; set; } = "";
        public string RevieweeId { get; set; } = "";
        public string RevieweeName { get; set; } = "";
        public string AdTitle { get; set; } = "";
        public int Rating { get; set; }
        public string Comment { get; set; } = "";
        public string Status { get; set; } = "Visible";
        public bool Reported { get; set; }
        public bool IsNew { get; set; }          // arrived since this admin last opened the page
        public DateTime CreatedAt { get; set; }
    }
}
