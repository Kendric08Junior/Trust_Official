using System.Security.Claims;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewComponents;

namespace TRUST.ViewComponents
{
    // Shows a small red number for admins: how many things are waiting for them.
    //
    //   @await Component.InvokeAsync("AdminCount", new { kind = "blocks" })
    //
    // kind:  "reports" = reported ads still open
    //        "blocks"  = new block reports (someone blocked and reported another person)
    //        "reviews" = reviews that arrived since this admin last opened the Reviews page,
    //                    plus reported reviews that still need a decision
    //        "comments"= reported comments that still need a decision
    //        "all"     = everything above added together (for the main navbar)
    //
    // Nothing is shown when the number is 0, or when the person is not an admin.
    public class AdminCountViewComponent : ViewComponent
    {
        private readonly FirestoreDb _db;

        public AdminCountViewComponent(FirestoreDb db) => _db = db;

        public async Task<IViewComponentResult> InvokeAsync(string kind)
        {
            if (!UserClaimsPrincipal.IsInRole("Admin"))
                return new HtmlContentViewComponentResult(HtmlString.Empty);

            int count = 0;
            try
            {
                if (kind == "reports" || kind == "all") count += await CountAsync("reports", "Status", "Open");
                if (kind == "blocks" || kind == "all") count += await CountAsync("blockReports", "Status", "New");
                if (kind == "reviews" || kind == "all") count += await ReviewCountAsync();
                if (kind == "comments" || kind == "all") count += await CommentCountAsync();
            }
            catch
            {
                // a counting problem must never break the page
                count = 0;
            }

            if (count <= 0)
                return new HtmlContentViewComponentResult(HtmlString.Empty);

            var label = count > 99 ? "99+" : count.ToString();
            return new HtmlContentViewComponentResult(
                new HtmlString($"<span class=\"badge bg-danger ms-1\">{label}</span>"));
        }

        private async Task<int> CountAsync(string collection, string field, string value)
        {
            var snap = await _db.Collection(collection).WhereEqualTo(field, value).GetSnapshotAsync();
            return snap.Count;
        }

        // Reported comments still waiting (a comment reported by 3 people counts once)
        private async Task<int> CommentCountAsync()
        {
            var snap = await _db.Collection("commentReports").WhereEqualTo("Status", "Open").GetSnapshotAsync();
            return snap.Documents
                .Select(d => d.ContainsField("CommentId") ? d.GetValue<string>("CommentId") : d.Id)
                .Distinct()
                .Count();
        }

        // New reviews since this admin last opened the Reviews page + reported reviews still waiting
        private async Task<int> ReviewCountAsync()
        {
            var uid = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);

            var since = Timestamp.FromDateTime(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            if (uid != null)
            {
                var state = await _db.Collection("adminState").Document(uid).GetSnapshotAsync();
                if (state.Exists && state.TryGetValue("ReviewsSeenAt", out Timestamp seen))
                    since = seen;
            }

            var ids = new HashSet<string>();

            var fresh = await _db.Collection("reviews").WhereGreaterThan("CreatedAt", since).GetSnapshotAsync();
            foreach (var d in fresh.Documents) ids.Add(d.Id);

            var reported = await _db.Collection("reviews").WhereEqualTo("Reported", true).GetSnapshotAsync();
            foreach (var d in reported.Documents) ids.Add(d.Id);

            return ids.Count;
        }
    }
}
