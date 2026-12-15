using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TRUST.Models;

namespace TRUST.Controllers
{
    // Admin page for "block reports": created when a user blocks someone in chat.
    // These are kept separate from normal reports, so they do NOT count toward the
    // three-report rule. An admin investigates first.
    [Authorize(Roles = "Admin")]
    public class AdminBlocksController : Controller
    {
        private readonly FirestoreDb _db;

        public AdminBlocksController(FirestoreDb db) => _db = db;

        public async Task<IActionResult> Index()
        {
            var snap = await _db.Collection("blockReports")
                .OrderByDescending("CreatedAt").Limit(200).GetSnapshotAsync();

            var rows = snap.Documents.Select(ToRow).ToList();

            // how many different people have blocked the same user
            foreach (var r in rows)
                r.TimesBlocked = rows.Count(x => x.BlockedId == r.BlockedId);

            rows = rows
                .OrderBy(r => r.Status == "New" ? 0 : r.Status == "Investigating" ? 1 : 2)
                .ThenByDescending(r => r.CreatedAt)
                .ToList();

            return View(rows);
        }

        public async Task<IActionResult> Details(string id)
        {
            var d = await _db.Collection("blockReports").Document(id).GetSnapshotAsync();
            if (!d.Exists) return NotFound();

            var row = ToRow(d);

            var same = await _db.Collection("blockReports")
                .WhereEqualTo("BlockedId", row.BlockedId).GetSnapshotAsync();
            row.TimesBlocked = same.Count;

            var vm = new BlockReportDetails { Report = row };

            if (!string.IsNullOrEmpty(row.ConvId))
            {
                var msgs = await _db.Collection("conversations").Document(row.ConvId)
                    .Collection("messages").OrderBy("SentAt").LimitToLast(100).GetSnapshotAsync();

                vm.Messages = msgs.Documents.Select(m => new BlockReportMessage
                {
                    SenderId = Str(m, "SenderId"),
                    Text = Str(m, "Text"),
                    SentAt = m.ContainsField("SentAt") ? m.GetValue<Timestamp>("SentAt").ToDateTime().AddHours(2) : DateTime.MinValue
                }).ToList();
            }

            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SetStatus(string id, string status)
        {
            if (status != "New" && status != "Investigating" && status != "Closed")
                return BadRequest();

            await _db.Collection("blockReports").Document(id).UpdateAsync(new Dictionary<string, object>
            {
                ["Status"] = status,
                ["ReviewedBy"] = User.Identity?.Name ?? "admin",
                ["ReviewedAt"] = Timestamp.GetCurrentTimestamp()
            });

            TempData["Success"] = $"Marked as {status}.";
            return RedirectToAction(nameof(Details), new { id });
        }

        private static string Str(DocumentSnapshot d, string field) =>
            d.ContainsField(field) ? (d.GetValue<string>(field) ?? "") : "";

        // South Africa is UTC+2 all year, so +2 hours gives local time
        private static BlockReportRow ToRow(DocumentSnapshot d) => new()
        {
            Id = d.Id,
            BlockerId = Str(d, "BlockerId"),
            BlockerName = Str(d, "BlockerName"),
            BlockedId = Str(d, "BlockedId"),
            BlockedName = Str(d, "BlockedName"),
            ConvId = Str(d, "ConvId"),
            AdId = Str(d, "AdId"),
            AdTitle = Str(d, "AdTitle"),
            Reason = Str(d, "Reason"),
            Note = Str(d, "Note"),
            Status = d.ContainsField("Status") ? Str(d, "Status") : "New",
            CreatedAt = d.ContainsField("CreatedAt") ? d.GetValue<Timestamp>("CreatedAt").ToDateTime().AddHours(2) : DateTime.MinValue
        };
    }
}

namespace TRUST.Models
{
    public class BlockReportRow
    {
        public string Id { get; set; } = "";
        public string BlockerId { get; set; } = "";
        public string BlockerName { get; set; } = "";
        public string BlockedId { get; set; } = "";
        public string BlockedName { get; set; } = "";
        public string ConvId { get; set; } = "";
        public string AdId { get; set; } = "";
        public string AdTitle { get; set; } = "";
        public string Reason { get; set; } = "";
        public string Note { get; set; } = "";
        public string Status { get; set; } = "New";
        public DateTime CreatedAt { get; set; }
        public int TimesBlocked { get; set; }
    }

    public class BlockReportMessage
    {
        public string SenderId { get; set; } = "";
        public string Text { get; set; } = "";
        public DateTime SentAt { get; set; }
    }

    public class BlockReportDetails
    {
        public BlockReportRow Report { get; set; } = new();
        public List<BlockReportMessage> Messages { get; set; } = new();
    }
}
