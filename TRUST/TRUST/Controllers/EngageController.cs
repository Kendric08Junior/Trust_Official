using System.Security.Claims;
using FirebaseAdmin.Auth;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Mvc;
using TRUST.Services;
using TRUST.Filters;

namespace TRUST.Controllers
{
    // Likes, saves and comments. Called from the pages with fetch(), so it answers
    // with JSON (and 401 for guests, which the page turns into "go to the login page").
    public class EngageController : Controller
    {
        private readonly FirestoreDb _db;
        private readonly ScamDetectionService _scam;
        private readonly IConfiguration _config;

        public EngageController(FirestoreDb db, ScamDetectionService scam, IConfiguration config)
        {
            _db = db;
            _scam = scam;
            _config = config;
        }

        private string? Uid => User.FindFirstValue(ClaimTypes.NameIdentifier);

        // The login cookie remembers "email verified" from the moment of login, so it can be
        // out of date if the person confirmed their email afterwards. If the cookie says no,
        // ask Firebase directly before turning the person away.
        private async Task<bool> EmailIsVerifiedAsync(string uid)
        {
            if (User.FindFirst("emailVerified")?.Value == "true") return true;

            try { return (await FirebaseAuth.DefaultInstance.GetUserAsync(uid)).EmailVerified; }
            catch { return false; }
        }

        // A comment with no ParentId (or an empty one) is a normal comment.
        // A comment with a ParentId is a reply under that comment.
        private static string ParentOf(DocumentSnapshot d) =>
            d.ContainsField("ParentId") ? (d.GetValue<string>("ParentId") ?? "") : "";

        // =========================
        // LIKE / UNLIKE
        // =========================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Like(string adId)
        {
            var uid = Uid;
            if (uid == null) return Unauthorized();
            if (string.IsNullOrWhiteSpace(adId)) return BadRequest();

            var adRef = _db.Collection("ads").Document(adId);
            var likeRef = _db.Collection("users").Document(uid).Collection("likes").Document(adId);

            var adSnap = await adRef.GetSnapshotAsync();
            if (!adSnap.Exists || adSnap.GetValue<string>("Status") != "Active") return NotFound();

            var likeSnap = await likeRef.GetSnapshotAsync();
            bool liked = !likeSnap.Exists;

            var batch = _db.StartBatch();
            if (liked)
            {
                batch.Set(likeRef, new Dictionary<string, object> { ["At"] = Timestamp.GetCurrentTimestamp() });
                batch.Update(adRef, "Likes", FieldValue.Increment(1));
            }
            else
            {
                batch.Delete(likeRef);
                batch.Update(adRef, "Likes", FieldValue.Increment(-1));
            }
            await batch.CommitAsync();

            var after = await adRef.GetSnapshotAsync();
            int count = after.ContainsField("Likes") ? after.GetValue<int>("Likes") : 0;

            return Json(new { liked, count = Math.Max(0, count) });
        }

        // =========================
        // SAVE / UNSAVE
        // =========================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(string adId)
        {
            var uid = Uid;
            if (uid == null) return Unauthorized();
            if (string.IsNullOrWhiteSpace(adId)) return BadRequest();

            var savedRef = _db.Collection("users").Document(uid).Collection("saved").Document(adId);
            var existing = await savedRef.GetSnapshotAsync();

            if (existing.Exists)
            {
                await savedRef.DeleteAsync();
                return Json(new { saved = false });
            }

            var ad = await _db.Collection("ads").Document(adId).GetSnapshotAsync();
            if (!ad.Exists || ad.GetValue<string>("Status") != "Active") return NotFound();

            await savedRef.SetAsync(new Dictionary<string, object>
            {
                ["SavedAt"] = Timestamp.GetCurrentTimestamp()
            });

            return Json(new { saved = true });
        }

        // =========================
        // COMMENTS: READ (anyone can read)
        // =========================
        // Answers with the newest comments, each with its replies (oldest reply first).
        [HttpGet]
        public async Task<IActionResult> Comments(string adId)
        {
            if (string.IsNullOrWhiteSpace(adId)) return BadRequest();

            var adSnap = await _db.Collection("ads").Document(adId).GetSnapshotAsync();
            if (!adSnap.Exists) return NotFound();

            var uid = Uid;
            var sellerId = adSnap.GetValue<string>("SellerId");
            if (adSnap.GetValue<string>("Status") != "Active" && uid != sellerId && !User.IsInRole("Admin")) return NotFound();

            var snap = await adSnap.Reference.Collection("comments")
                .OrderByDescending("CreatedAt").Limit(300).GetSnapshotAsync();

            object Shape(DocumentSnapshot d, List<object> replies) => new
            {
                id = d.Id,
                userName = d.GetValue<string>("UserName"),
                text = d.GetValue<string>("Text"),
                createdAt = d.GetValue<Timestamp>("CreatedAt").ToDateTime().ToString("o"),
                parentId = ParentOf(d),
                // the seller's own comments and replies get a "Seller" tag
                isSeller = d.GetValue<string>("UserId") == sellerId,
                // you can delete your own comments; admins can delete any (sellers can only delete their own)
                canDelete = uid != null && (d.GetValue<string>("UserId") == uid || User.IsInRole("Admin")),
                // logged-in people can report other people's comments (admins just delete them)
                canReport = uid != null && d.GetValue<string>("UserId") != uid && !User.IsInRole("Admin"),
                // any logged-in person can reply
                canReply = uid != null,
                replies
            };

            var docs = snap.Documents.ToList();

            var repliesByParent = docs
                .Where(d => ParentOf(d) != "")
                .GroupBy(ParentOf)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderBy(x => x.GetValue<Timestamp>("CreatedAt").ToDateTime()).ToList());

            var items = docs
                .Where(d => ParentOf(d) == "")
                .Take(50)
                .Select(d => Shape(d,
                    repliesByParent.TryGetValue(d.Id, out var rs)
                        ? rs.Select(r => Shape(r, new List<object>())).ToList()
                        : new List<object>()))
                .ToList();

            return Json(items);
        }

        // =========================
        // COMMENTS: ADD A COMMENT OR A REPLY (login required)
        // =========================
        // parentId is empty for a normal comment, or the id of the comment being replied to.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Comment(string adId, string text, string? parentId)
        {
            var uid = Uid;
            if (uid == null) return Unauthorized();

            if (_config.GetValue("Security:RequireVerifiedEmail", true)
                && !User.IsInRole("Admin")
                && !await EmailIsVerifiedAsync(uid))
            {
                return BadRequest(new { error = "Confirm your email to comment. Open the yellow banner at the top to start." });
            }

            if (string.IsNullOrWhiteSpace(adId)) return BadRequest(new { error = "Ad not found." });

            text = (text ?? "").Trim();
            if (text.Length == 0 || text.Length > 300)
                return BadRequest(new { error = "Write between 1 and 300 characters." });

            // public comments are not the place to ask for money up front
            if (_scam.IsScamMessage(text))
                return BadRequest(new { error = "Comments can't ask for deposits or payment outside TRUST." });

            var adRef = _db.Collection("ads").Document(adId);
            var adSnap = await adRef.GetSnapshotAsync();
            if (!adSnap.Exists || adSnap.GetValue<string>("Status") != "Active")
                return NotFound(new { error = "This ad isn't available." });

            // replying: the comment being answered must still exist
            parentId = (parentId ?? "").Trim();
            if (parentId.Length > 0)
            {
                if (parentId.Contains('/')) return BadRequest(new { error = "Comment not found." });

                var parentSnap = await adRef.Collection("comments").Document(parentId).GetSnapshotAsync();
                if (!parentSnap.Exists)
                    return NotFound(new { error = "The comment you are replying to was deleted." });

                // replies stay one level deep: a reply to a reply is shown under the original comment
                var grandParent = ParentOf(parentSnap);
                if (grandParent != "") parentId = grandParent;
            }

            var commentRef = adRef.Collection("comments").Document();
            var now = Timestamp.GetCurrentTimestamp();
            var name = User.Identity?.Name ?? "User";
            var sellerId = adSnap.GetValue<string>("SellerId");

            var batch = _db.StartBatch();
            batch.Set(commentRef, new Dictionary<string, object>
            {
                ["UserId"] = uid,
                ["UserName"] = name,
                ["Text"] = text,
                ["ParentId"] = parentId,
                ["CreatedAt"] = now
            });
            batch.Update(adRef, "Comments", FieldValue.Increment(1));
            await batch.CommitAsync();

            int count = (adSnap.ContainsField("Comments") ? adSnap.GetValue<int>("Comments") : 0) + 1;

            return Json(new
            {
                id = commentRef.Id,
                userName = name,
                text,
                createdAt = now.ToDateTime().ToString("o"),
                parentId,
                isSeller = uid == sellerId,
                canDelete = true,
                canReport = false,
                canReply = true,
                replies = new List<object>(),
                count
            });
        }

        // =========================
        // COMMENTS: REPORT (anyone logged in can flag someone else's comment for the admins)
        // =========================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ReportComment(string adId, string commentId, string? reason)
        {
            var uid = Uid;
            if (uid == null) return Unauthorized();
            if (string.IsNullOrWhiteSpace(adId) || string.IsNullOrWhiteSpace(commentId))
                return BadRequest(new { error = "Comment not found." });

            var adRef = _db.Collection("ads").Document(adId);
            var adSnap = await adRef.GetSnapshotAsync();
            if (!adSnap.Exists) return NotFound(new { error = "This ad isn't available." });

            var commentSnap = await adRef.Collection("comments").Document(commentId).GetSnapshotAsync();
            if (!commentSnap.Exists) return NotFound(new { error = "This comment is already gone." });

            if (commentSnap.GetValue<string>("UserId") == uid)
                return BadRequest(new { error = "You can't report your own comment." });

            // one report per person per comment
            var reportRef = _db.Collection("commentReports").Document($"{commentId}_{uid}");
            if ((await reportRef.GetSnapshotAsync()).Exists)
                return Json(new { reported = true, already = true });

            var allowed = new[] { "Scam or asking for money", "Rude or abusive", "Spam", "Other" };
            var cleanReason = allowed.Contains(reason ?? "") ? reason! : "Other";

            // the comment text is copied into the report, so the admins can still see what was
            // said even if the author edits or deletes it later
            await reportRef.SetAsync(new Dictionary<string, object>
            {
                ["AdId"] = adId,
                ["AdTitle"] = adSnap.ContainsField("Title") ? adSnap.GetValue<string>("Title") : "",
                ["CommentId"] = commentId,
                ["CommentText"] = commentSnap.GetValue<string>("Text"),
                ["CommentUserId"] = commentSnap.GetValue<string>("UserId"),
                ["CommentUserName"] = commentSnap.GetValue<string>("UserName"),
                ["ReporterId"] = uid,
                ["ReporterName"] = User.Identity?.Name ?? "",
                ["Reason"] = cleanReason,
                ["Status"] = "Open",
                ["CreatedAt"] = Timestamp.GetCurrentTimestamp()
            });

            return Json(new { reported = true });
        }

        // =========================
        // COMMENTS: DELETE (your own comment, or any comment if you are an admin)
        // =========================
        // Deleting a comment also deletes the replies under it.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteComment(string adId, string commentId)
        {
            var uid = Uid;
            if (uid == null) return Unauthorized();
            if (string.IsNullOrWhiteSpace(adId) || string.IsNullOrWhiteSpace(commentId)) return BadRequest();

            var adRef = _db.Collection("ads").Document(adId);
            var adSnap = await adRef.GetSnapshotAsync();
            if (!adSnap.Exists) return NotFound();

            var commentRef = adRef.Collection("comments").Document(commentId);
            var commentSnap = await commentRef.GetSnapshotAsync();
            if (!commentSnap.Exists) return NotFound();

            bool allowed = commentSnap.GetValue<string>("UserId") == uid
                           || User.IsInRole("Admin");
            if (!allowed) return Forbid();

            var batch = _db.StartBatch();
            batch.Delete(commentRef);
            int removed = 1;

            if (ParentOf(commentSnap) == "")
            {
                var replies = await adRef.Collection("comments").WhereEqualTo("ParentId", commentId).GetSnapshotAsync();
                foreach (var r in replies.Documents)
                {
                    batch.Delete(r.Reference);
                    removed++;
                }
            }

            batch.Update(adRef, "Comments", FieldValue.Increment(-removed));
            await batch.CommitAsync();

            int count = Math.Max(0, (adSnap.ContainsField("Comments") ? adSnap.GetValue<int>("Comments") : 0) - removed);
            return Json(new { deleted = true, count });
        }
    }
}