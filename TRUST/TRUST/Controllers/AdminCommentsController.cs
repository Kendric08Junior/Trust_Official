using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TRUST.Models;

namespace TRUST.Controllers
{
    // Admin: comments that people reported. Delete the comment, or keep it.
    [Authorize(Roles = "Admin")]
    public class AdminCommentsController : Controller
    {
        private readonly FirestoreDb _db;

        public AdminCommentsController(FirestoreDb db) => _db = db;

        private static string Str(DocumentSnapshot d, string f) =>
            d.ContainsField(f) ? (d.GetValue<string>(f) ?? "") : "";

        public async Task<IActionResult> Index()
        {
            var snap = await _db.Collection("commentReports")
                .WhereEqualTo("Status", "Open")
                .GetSnapshotAsync();

            // one card per comment, even when several people reported it
            var rows = snap.Documents
                .GroupBy(d => Str(d, "CommentId"))
                .Select(g =>
                {
                    var first = g.OrderBy(d => d.GetValue<Timestamp>("CreatedAt").ToDateTime()).First();
                    return new ReportedCommentRow
                    {
                        CommentId = g.Key,
                        AdId = Str(first, "AdId"),
                        AdTitle = Str(first, "AdTitle"),
                        CommentText = Str(first, "CommentText"),
                        CommentUserName = Str(first, "CommentUserName"),
                        ReportCount = g.Count(),
                        Reasons = g.Select(d => Str(d, "Reason")).Distinct().ToList(),
                        ReportedBy = g.Select(d => Str(d, "ReporterName")).Distinct().ToList(),
                        LatestAt = g.Max(d => d.GetValue<Timestamp>("CreatedAt").ToDateTime()).AddHours(2)
                    };
                })
                .OrderByDescending(r => r.LatestAt)
                .ToList();

            return View(rows);
        }

        // Deletes the comment itself and closes every report about it
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string adId, string commentId)
        {
            if (string.IsNullOrWhiteSpace(adId) || string.IsNullOrWhiteSpace(commentId)) return BadRequest();

            var adRef = _db.Collection("ads").Document(adId);
            var adSnap = await adRef.GetSnapshotAsync();
            var commentRef = adRef.Collection("comments").Document(commentId);
            var commentSnap = await commentRef.GetSnapshotAsync();

            var batch = _db.StartBatch();
            var closedIds = new List<string> { commentId };

            if (commentSnap.Exists)
            {
                batch.Delete(commentRef);
                int removed = 1;

                // deleting a comment also deletes the replies under it
                bool isTop = !commentSnap.ContainsField("ParentId")
                             || string.IsNullOrEmpty(commentSnap.GetValue<string>("ParentId"));
                if (isTop)
                {
                    var replies = await adRef.Collection("comments").WhereEqualTo("ParentId", commentId).GetSnapshotAsync();
                    foreach (var r in replies.Documents)
                    {
                        batch.Delete(r.Reference);
                        closedIds.Add(r.Id);
                        removed++;
                    }
                }

                if (adSnap.Exists) batch.Update(adRef, "Comments", FieldValue.Increment(-removed));
            }

            foreach (var id in closedIds) await CloseReportsAsync(batch, id, "Handled");
            await batch.CommitAsync();

            TempData["Success"] = "Comment deleted.";
            return RedirectToAction(nameof(Index));
        }

        // The comment is fine: close the reports and leave it up
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Keep(string commentId)
        {
            if (string.IsNullOrWhiteSpace(commentId)) return BadRequest();

            var batch = _db.StartBatch();
            await CloseReportsAsync(batch, commentId, "Dismissed");
            await batch.CommitAsync();

            TempData["Success"] = "Comment kept. Reports closed.";
            return RedirectToAction(nameof(Index));
        }

        private async Task CloseReportsAsync(WriteBatch batch, string commentId, string status)
        {
            var reports = await _db.Collection("commentReports")
                .WhereEqualTo("CommentId", commentId)
                .GetSnapshotAsync();

            foreach (var r in reports.Documents)
            {
                batch.Update(r.Reference, new Dictionary<string, object>
                {
                    ["Status"] = status,
                    ["HandledBy"] = User.Identity?.Name ?? "admin",
                    ["HandledAt"] = Timestamp.GetCurrentTimestamp()
                });
            }
        }
    }
}

namespace TRUST.Models
{
    public class ReportedCommentRow
    {
        public string CommentId { get; set; } = "";
        public string AdId { get; set; } = "";
        public string AdTitle { get; set; } = "";
        public string CommentText { get; set; } = "";
        public string CommentUserName { get; set; } = "";
        public int ReportCount { get; set; }
        public List<string> Reasons { get; set; } = new();
        public List<string> ReportedBy { get; set; } = new();
        public DateTime LatestAt { get; set; }
    }
}