using System.Security.Claims;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TRUST.Models;
using TRUST.Filters;

namespace TRUST.Controllers
{
    [Authorize]
    public class ChatController : Controller
    {
        private readonly FirestoreDb _db;

        // Shown when someone has not chosen a profile picture. Change the path if yours is different.
        private const string DefaultPhoto = "/images/user.png";

        public ChatController(FirestoreDb db)
        {
            _db = db;
        }

        // Which counter belongs to me in this conversation?
        private static string UnreadFieldFor(DocumentSnapshot d, string uid) =>
            d.GetValue<string>("BuyerId") == uid ? "UnreadBuyer" : "UnreadSeller";

        private static int UnreadFor(DocumentSnapshot d, string uid)
        {
            var field = UnreadFieldFor(d, uid);
            return d.ContainsField(field) ? (int)d.GetValue<long>(field) : 0;
        }

        // ---------- blocking ----------
        // A block is stored as blocks/{blockerId}_{blockedId}
        private static string BlockId(string blocker, string blocked) => $"{blocker}_{blocked}";

        private async Task<bool> HasBlocked(string blocker, string blocked)
        {
            var d = await _db.Collection("blocks").Document(BlockId(blocker, blocked)).GetSnapshotAsync();
            return d.Exists;
        }

        // userId -> profile picture URL (their chosen photo, or the default one)
        private async Task<Dictionary<string, string>> PhotosFor(IEnumerable<string> userIds)
        {
            var ids = userIds.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
            var map = new Dictionary<string, string>();
            if (ids.Count == 0) return map;

            var refs = ids.Select(i => _db.Collection("users").Document(i)).ToArray();
            var snaps = await _db.GetAllSnapshotsAsync(refs);

            foreach (var s in snaps)
            {
                // NOTE: "ProfileImageUrl" must match the field name in your users documents
                var url = s.Exists && s.ContainsField("ProfileImageUrl")
                    ? s.GetValue<string>("ProfileImageUrl")
                    : "";
                map[s.Id] = string.IsNullOrWhiteSpace(url) ? DefaultPhoto : url;
            }
            return map;
        }

        // =========================
        // CHAT PAGE (list + open conversation)
        // =========================

        public async Task<IActionResult> Index(string? c)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            var snap = await _db.Collection("conversations")
                .WhereArrayContains("Participants", uid)
                .GetSnapshotAsync();

            var vm = new ChatIndexViewModel { CurrentUserId = uid };

            // profile pictures of everyone in these conversations (one batch read)
            var photos = await PhotosFor(snap.Documents.SelectMany(d => new[]
            {
                d.GetValue<string>("BuyerId"),
                d.GetValue<string>("SellerId")
            }));
            vm.Photos = photos;

            string PhotoOf(string id) => photos.TryGetValue(id ?? "", out var p) ? p : DefaultPhoto;

            foreach (var d in snap.Documents)
            {
                bool imBuyer = d.GetValue<string>("BuyerId") == uid;
                var otherId = imBuyer ? d.GetValue<string>("SellerId") : d.GetValue<string>("BuyerId");

                vm.Conversations.Add(new ConversationItem
                {
                    Id = d.Id,
                    OtherName = imBuyer ? d.GetValue<string>("SellerName") : d.GetValue<string>("BuyerName"),
                    OtherPhoto = PhotoOf(otherId),
                    AdTitle = d.GetValue<string>("AdTitle"),
                    LastMessage = d.ContainsField("LastMessage") ? d.GetValue<string>("LastMessage") : "",
                    LastUpdated = d.GetValue<Timestamp>("LastUpdated").ToDateTime(),
                    Unread = UnreadFor(d, uid)
                });
            }

            vm.Conversations = vm.Conversations.OrderByDescending(x => x.LastUpdated).ToList();

            if (!string.IsNullOrEmpty(c))
            {
                var convDoc = snap.Documents.FirstOrDefault(x => x.Id == c);
                if (convDoc != null) // only conversations the user belongs to
                {
                    bool imBuyer = convDoc.GetValue<string>("BuyerId") == uid;
                    var otherId = imBuyer ? convDoc.GetValue<string>("SellerId") : convDoc.GetValue<string>("BuyerId");

                    vm.SelectedId = convDoc.Id;
                    vm.SelectedName = imBuyer ? convDoc.GetValue<string>("SellerName") : convDoc.GetValue<string>("BuyerName");
                    vm.SelectedPhoto = PhotoOf(otherId);
                    vm.IBlockedThem = await HasBlocked(uid, otherId);
                    vm.TheyBlockedMe = await HasBlocked(otherId, uid);

                    // rating of the other person + whether I already rated them for this chat
                    vm.SelectedOtherId = otherId;
                    var (ratingAvg, ratingCount) = await ReviewStats.ForUserAsync(_db, otherId);
                    vm.SelectedRatingAvg = ratingAvg;
                    vm.SelectedRatingCount = ratingCount;
                    vm.IReviewed = (await _db.Collection("reviews").Document($"{convDoc.Id}_{uid}").GetSnapshotAsync()).Exists;
                    vm.SelectedAdTitle = convDoc.GetValue<string>("AdTitle");
                    vm.SelectedAdId = convDoc.GetValue<string>("AdId");

                    // opening a chat = reading it
                    var item = vm.Conversations.First(x => x.Id == convDoc.Id);
                    if (item.Unread > 0)
                    {
                        await convDoc.Reference.UpdateAsync(UnreadFieldFor(convDoc, uid), 0);
                        item.Unread = 0;
                    }

                    var msgs = await convDoc.Reference.Collection("messages")
                        .OrderBy("SentAt").LimitToLast(100).GetSnapshotAsync();

                    vm.Messages = msgs.Documents.Select(m => new ChatMessageDto
                    {
                        SenderId = m.GetValue<string>("SenderId"),
                        Text = m.GetValue<string>("Text"),
                        Flagged = m.ContainsField("Flagged") && m.GetValue<bool>("Flagged"),
                        SentAt = m.GetValue<Timestamp>("SentAt").ToDateTime()
                    }).ToList();
                }
            }

            return View(vm);
        }

        // =========================
        // TOTAL UNREAD (used by the red badge in the navbar)
        // =========================
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> UnreadCount()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            var snap = await _db.Collection("conversations")
                .WhereArrayContains("Participants", uid)
                .GetSnapshotAsync();

            var total = snap.Documents.Sum(d => UnreadFor(d, uid));
            return Json(new { total });
        }

        // =========================
        // BLOCK / UNBLOCK the other person in a conversation
        // =========================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Block(string convId, string? reason, string? note)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            var conv = await _db.Collection("conversations").Document(convId).GetSnapshotAsync();
            if (!conv.Exists || !conv.GetValue<List<string>>("Participants").Contains(uid)) return NotFound();

            var otherId = conv.GetValue<string>("BuyerId") == uid
                ? conv.GetValue<string>("SellerId")
                : conv.GetValue<string>("BuyerId");

            var now = Timestamp.GetCurrentTimestamp();

            await _db.Collection("blocks").Document(BlockId(uid, otherId)).SetAsync(new Dictionary<string, object>
            {
                ["BlockerId"] = uid,
                ["BlockedId"] = otherId,
                ["ConvId"] = convId,
                ["CreatedAt"] = now
            });

            // ---- also file a report for the admin team to investigate ----
            // (kept in its own collection, so it does NOT count toward the three-report rule)
            var allowed = new[] { "Scam or asking for money", "Rude or abusive", "Fake ad", "Other" };
            var cleanReason = allowed.Contains(reason ?? "") ? reason! : "Other";
            var cleanNote = (note ?? "").Trim();
            if (cleanNote.Length > 300) cleanNote = cleanNote[..300];

            bool iAmBuyer = conv.GetValue<string>("BuyerId") == uid;
            string Field(string f) => conv.ContainsField(f) ? (conv.GetValue<string>(f) ?? "") : "";

            // one report per blocker + blocked pair, so re-blocking never makes duplicates
            var reportRef = _db.Collection("blockReports").Document(BlockId(uid, otherId));
            var existingReport = await reportRef.GetSnapshotAsync();
            if (!existingReport.Exists)
            {
                await reportRef.SetAsync(new Dictionary<string, object>
                {
                    ["BlockerId"] = uid,
                    ["BlockerName"] = iAmBuyer ? Field("BuyerName") : Field("SellerName"),
                    ["BlockedId"] = otherId,
                    ["BlockedName"] = iAmBuyer ? Field("SellerName") : Field("BuyerName"),
                    ["ConvId"] = convId,
                    ["AdId"] = Field("AdId"),
                    ["AdTitle"] = Field("AdTitle"),
                    ["Reason"] = cleanReason,
                    ["Note"] = cleanNote,
                    ["Status"] = "New",
                    ["CreatedAt"] = now
                });
            }

            return RedirectToAction(nameof(Index), new { c = convId });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Unblock(string convId)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            var conv = await _db.Collection("conversations").Document(convId).GetSnapshotAsync();
            if (!conv.Exists || !conv.GetValue<List<string>>("Participants").Contains(uid)) return NotFound();

            var otherId = conv.GetValue<string>("BuyerId") == uid
                ? conv.GetValue<string>("SellerId")
                : conv.GetValue<string>("BuyerId");

            // only the person who blocked can unblock (this deletes THEIR block only)
            await _db.Collection("blocks").Document(BlockId(uid, otherId)).DeleteAsync();

            return RedirectToAction(nameof(Index), new { c = convId });
        }

        // =========================
        // START A CHAT FROM AN AD
        // =========================
        [HttpPost, ValidateAntiForgeryToken]
        [RequireVerifiedEmail]
        public async Task<IActionResult> Start(string adId)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            var adDoc = await _db.Collection("ads").Document(adId).GetSnapshotAsync();
            if (!adDoc.Exists) return NotFound();
            var ad = adDoc.ConvertTo<Ads>();

            if (ad.Status != "Active") return NotFound();
            if (ad.SellerId == uid) return RedirectToAction("Details", "Buyers", new { id = adId });

            // the seller blocked this buyer: quietly send them back to the ad
            if (await HasBlocked(ad.SellerId, uid)) return RedirectToAction("Details", "Buyers", new { id = adId });

            // one conversation per buyer per ad
            var convId = $"{adId}_{uid}";
            var convRef = _db.Collection("conversations").Document(convId);
            var existing = await convRef.GetSnapshotAsync();

            if (!existing.Exists)
            {
                await convRef.SetAsync(new Dictionary<string, object>
                {
                    ["Participants"] = new List<string> { uid, ad.SellerId },
                    ["BuyerId"] = uid,
                    ["BuyerName"] = User.Identity?.Name ?? "Buyer",
                    ["SellerId"] = ad.SellerId,
                    ["SellerName"] = ad.SellerName,
                    ["AdId"] = adId,
                    ["AdTitle"] = ad.Title,
                    ["LastMessage"] = "",
                    ["UnreadBuyer"] = 0,
                    ["UnreadSeller"] = 0,
                    ["LastUpdated"] = Timestamp.GetCurrentTimestamp(),
                    ["CreatedAt"] = Timestamp.GetCurrentTimestamp()
                });
            }

            return RedirectToAction(nameof(Index), new { c = convId });
        }
    }
}