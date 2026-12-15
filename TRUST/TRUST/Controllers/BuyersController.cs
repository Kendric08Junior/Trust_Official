using System.Globalization;
using System.Security.Claims;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using TRUST.Models;

namespace TRUST.Controllers
{
    public class BuyersController : Controller
    {
        private const int PageSize = 12;
        private const int ReportsBeforeHide = 3;

        private static readonly string[] ReportReasons =
        {
            "Scam or fake item",
            "Nude or inappropriate content",
            "Prohibited item",
            "Wrong category or misleading",
            "Other"
        };

        private readonly FirestoreDb _db;
        private readonly IMemoryCache _cache;

        public BuyersController(FirestoreDb db, IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        // =========================
        // EXPLORE (open to everyone)
        // =========================
        public async Task<IActionResult> Explore(
            string? q, string? deviceType, string? location, string? brand,
            string? condition, string? minPrice, string? maxPrice,
            string? sort, bool verifiedOnly = false, int page = 1)
        {
            var snap = await _db.Collection("ads")
                .WhereEqualTo("Status", "Active")
                .GetSnapshotAsync();

            var allAds = snap.Documents.Select(d => d.ConvertTo<Ads>()).ToList();

            // which sellers carry the Verified badge (looked up in one batch)
            var verified = await GetVerifiedSellerIdsAsync(allAds.Select(a => a.SellerId));

            IEnumerable<Ads> ads = allAds;

            if (verifiedOnly) ads = ads.Where(a => verified.Contains(a.SellerId));

            // ---- search words: every word must appear somewhere in the ad ----
            string[] words = Array.Empty<string>();
            bool hasQuery = !string.IsNullOrWhiteSpace(q);

            if (hasQuery)
            {
                words = q!.Trim().ToLowerInvariant()
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries);

                ads = ads.Where(a =>
                {
                    var hay = $"{a.Title} {a.Brand} {a.DeviceType} {a.Category} {a.Description} {a.SellerName} {a.Location}"
                        .ToLowerInvariant();
                    return words.All(w => hay.Contains(w));
                });
            }

            if (!string.IsNullOrWhiteSpace(deviceType)) ads = ads.Where(a => Same(a.DeviceType, deviceType));
            if (!string.IsNullOrWhiteSpace(brand)) ads = ads.Where(a => Same(a.Brand, brand));
            if (!string.IsNullOrWhiteSpace(condition)) ads = ads.Where(a => Same(a.Condition, condition));

            if (!string.IsNullOrWhiteSpace(location))
            {
                var loc = location.Trim();
                ads = ads.Where(a =>
                    a.Location.Contains(loc, StringComparison.OrdinalIgnoreCase) ||
                    a.Province.Contains(loc, StringComparison.OrdinalIgnoreCase));
            }

            if (TryPrice(minPrice, out var min)) ads = ads.Where(a => a.Price >= min);
            if (TryPrice(maxPrice, out var max)) ads = ads.Where(a => a.Price <= max);

            // ---- sorting: a search is sorted by best match unless the person chose otherwise ----
            if (string.IsNullOrEmpty(sort)) sort = hasQuery ? "relevance" : "newest";
            sort = sort is "priceAsc" or "priceDesc" or "relevance" ? sort : "newest";
            if (sort == "relevance" && !hasQuery) sort = "newest";

            ads = sort switch
            {
                "priceAsc" => ads.OrderBy(a => a.Price),
                "priceDesc" => ads.OrderByDescending(a => a.Price),
                "relevance" => ads.OrderByDescending(a => Score(a, words)).ThenByDescending(a => a.CreatedAt),
                _ => ads.OrderByDescending(a => a.CreatedAt)
            };

            var all = ads.ToList();
            int totalPages = Math.Max(1, (int)Math.Ceiling(all.Count / (double)PageSize));
            page = Math.Clamp(page, 1, totalPages);

            return View(new ExploreViewModel
            {
                Ads = all.Skip((page - 1) * PageSize).Take(PageSize).ToList(),
                Q = q,
                DeviceType = deviceType,
                Location = location,
                Brand = brand,
                Condition = condition,
                MinPrice = minPrice,
                MaxPrice = maxPrice,
                VerifiedOnly = verifiedOnly,
                Sort = sort,
                VerifiedSellerIds = verified,
                Page = page,
                TotalPages = totalPages,
                TotalCount = all.Count
            });
        }

        // =========================
        // SEARCH SUGGESTIONS (the drop-down under the search box)
        // =========================
        [HttpGet]
        public async Task<IActionResult> Suggest(string? term)
        {
            term = (term ?? "").Trim();
            if (term.Length < 2 || term.Length > 50) return Json(Array.Empty<string>());

            // a one-minute copy of the live ads, so typing doesn't read the database on every key
            var ads = await _cache.GetOrCreateAsync("suggest-ads", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60);
                var snap = await _db.Collection("ads").WhereEqualTo("Status", "Active").GetSnapshotAsync();
                return snap.Documents.Select(d => d.ConvertTo<Ads>()).ToList();
            }) ?? new List<Ads>();

            var results = ads
                .SelectMany(a => new[] { a.Title, a.Brand, a.DeviceType })
                .Where(s => !string.IsNullOrWhiteSpace(s) && s.Contains(term, StringComparison.OrdinalIgnoreCase))
                .Select(s => s.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(s => s.StartsWith(term, StringComparison.OrdinalIgnoreCase))
                .ThenBy(s => s.Length)
                .Take(6)
                .ToList();

            return Json(results);
        }

        // =========================
        // AD DETAILS (open to everyone)
        // =========================
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var adRef = _db.Collection("ads").Document(id);
            var adDoc = await adRef.GetSnapshotAsync();
            if (!adDoc.Exists) return NotFound();

            var ad = adDoc.ConvertTo<Ads>();
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            bool isOwner = uid != null && uid == ad.SellerId;

            // hidden / removed ads can only be seen by their owner (and admins),
            // plus the person the seller marked as the buyer of a sold ad
            bool isBuyer = uid != null && ad.Status == "Sold" && uid == ad.BuyerId;
            if (ad.Status != "Active" && !isOwner && !isBuyer && !User.IsInRole("Admin")) return NotFound();

            // count the view (not the owner's own views)
            if (!isOwner)
            {
                await adRef.UpdateAsync("Views", FieldValue.Increment(1));
                ad.Views++;
            }

            var vm = new AdDetailsViewModel
            {
                Ad = ad,
                IsOwner = isOwner,
                IsLoggedIn = uid != null
            };

            if (uid != null)
            {
                var savedDoc = await _db.Collection("users").Document(uid)
                    .Collection("saved").Document(id).GetSnapshotAsync();
                vm.IsSaved = savedDoc.Exists;
            }

            // seller info
            if (!string.IsNullOrEmpty(ad.SellerId))
            {
                var seller = await _db.Collection("users").Document(ad.SellerId).GetSnapshotAsync();
                if (seller.Exists)
                {
                    if (seller.TryGetValue("IsVerified", out bool verified)) vm.SellerVerified = verified;
                    if (seller.TryGetValue("ProfileImageUrl", out string photo) && !string.IsNullOrEmpty(photo))
                        vm.SellerPhoto = photo;
                    if (seller.TryGetValue("CreatedAt", out Timestamp ts))
                        vm.MemberSince = ts.ToDateTime();
                }
            }

            return View(vm);
        }

        // =========================
        // REPORT AN AD (login required)
        // =========================
        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ReportAd(string adId, string reason, string? details)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            if (!ReportReasons.Contains(reason))
            {
                TempData["ReportError"] = "Please choose a reason.";
                return RedirectToAction(nameof(Details), new { id = adId });
            }

            var adRef = _db.Collection("ads").Document(adId);
            var adDoc = await adRef.GetSnapshotAsync();
            if (!adDoc.Exists) return NotFound();
            var ad = adDoc.ConvertTo<Ads>();

            if (ad.SellerId == uid)
            {
                TempData["ReportError"] = "You can't report your own ad.";
                return RedirectToAction(nameof(Details), new { id = adId });
            }

            // one report per person per ad
            var already = await _db.Collection("reports")
                .WhereEqualTo("AdId", adId)
                .WhereEqualTo("ReporterId", uid)
                .Limit(1).GetSnapshotAsync();

            if (already.Count > 0)
            {
                TempData["ReportError"] = "You already reported this ad. Our team will review it.";
                return RedirectToAction(nameof(Details), new { id = adId });
            }

            details = (details ?? "").Trim();
            if (details.Length > 500) details = details[..500];

            await _db.Collection("reports").AddAsync(new Dictionary<string, object>
            {
                ["AdId"] = adId,
                ["SellerId"] = ad.SellerId,
                ["ReporterId"] = uid,
                ["Reason"] = reason,
                ["Details"] = details,
                ["Status"] = "Open",
                ["CreatedAt"] = Timestamp.GetCurrentTimestamp()
            });

            // enough open reports from different people = hide the ad until an admin reviews it
            var count = (await _db.Collection("reports")
                .WhereEqualTo("AdId", adId)
                .WhereEqualTo("Status", "Open")
                .GetSnapshotAsync()).Count;

            if (count >= ReportsBeforeHide && ad.Status == "Active")
                await adRef.UpdateAsync("Status", "UnderReview");

            TempData["ReportOk"] = "Thanks. Your report was sent and will be reviewed.";
            return RedirectToAction(nameof(Details), new { id = adId });
        }

        // =========================
        // FLASH (open to everyone)
        // =========================
        public async Task<IActionResult> Flash()
        {
            var snap = await _db.Collection("ads")
                .WhereEqualTo("Status", "Active")
                .GetSnapshotAsync();

            var vm = new FlashViewModel
            {
                Ads = snap.Documents
                    .Select(d => d.ConvertTo<Ads>())
                    .Where(a => a.VideoUrls != null && a.VideoUrls.Count > 0)
                    .OrderByDescending(a => a.CreatedAt)
                    .Take(30)
                    .ToList()
            };

            vm.VerifiedSellerIds = await GetVerifiedSellerIdsAsync(vm.Ads.Select(a => a.SellerId));

            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (uid != null)
            {
                vm.IsLoggedIn = true;
                var me = _db.Collection("users").Document(uid);
                var likes = await me.Collection("likes").GetSnapshotAsync();
                var saves = await me.Collection("saved").GetSnapshotAsync();
                vm.LikedIds = likes.Documents.Select(d => d.Id).ToHashSet();
                vm.SavedIds = saves.Documents.Select(d => d.Id).ToHashSet();
            }

            return View(vm);
        }

        // =========================
        // HELPERS
        // =========================

        // How well an ad matches the search words: title matches count most.
        private static int Score(Ads a, string[] words)
        {
            int score = 0;
            var title = (a.Title ?? "").ToLowerInvariant();
            var brand = (a.Brand ?? "").ToLowerInvariant();
            var device = (a.DeviceType ?? "").ToLowerInvariant();

            foreach (var w in words)
            {
                if (title.StartsWith(w)) score += 4;
                else if (title.Contains(w)) score += 3;

                if (brand.Contains(w)) score += 2;
                if (device.Contains(w)) score += 2;
            }

            return score;
        }

        // Looks up many sellers at once and returns the ids of the verified ones.
        private async Task<HashSet<string>> GetVerifiedSellerIdsAsync(IEnumerable<string> sellerIds)
        {
            var result = new HashSet<string>();

            var ids = sellerIds.Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList();
            if (ids.Count == 0) return result;

            var refs = ids.Select(id => _db.Collection("users").Document(id));
            var snaps = await _db.GetAllSnapshotsAsync(refs);

            foreach (var s in snaps)
            {
                if (s.Exists && s.TryGetValue("IsVerified", out bool isVerified) && isVerified)
                    result.Add(s.Id);
            }

            return result;
        }

        private static bool Same(string? a, string? b) =>
            string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

        private static bool TryPrice(string? text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= 0;
    }
}