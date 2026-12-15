using System.Globalization;
using System.Security.Claims;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TRUST.Models;
using TRUST.Filters;

namespace TRUST.Controllers
{
    [Authorize(Roles = "Seller")]
    public class SellersController : Controller
    {
        private readonly FirestoreDb _db;
        private readonly IWebHostEnvironment _env;

        public SellersController(FirestoreDb db, IWebHostEnvironment env)
        {
            _db = db;
            _env = env;
        }

        private string Uid => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        // =========================
        // MY ADS
        // =========================
        public async Task<IActionResult> MyAds()
        {
            var snap = await _db.Collection("ads")
                .WhereEqualTo("SellerId", Uid)
                .GetSnapshotAsync();

            var ads = snap.Documents
                .Select(d => d.ConvertTo<Ads>())
                .Where(a => a.Status != "Removed")
                .OrderByDescending(a => a.CreatedAt)
                .ToList();

            // for the "Who bought it?" drop-down: the people who chatted about each ad
            var convSnap = await _db.Collection("conversations")
                .WhereEqualTo("SellerId", Uid)
                .GetSnapshotAsync();

            ViewBag.BuyersByAd = convSnap.Documents
                .Where(c => c.ContainsField("AdId") && c.ContainsField("BuyerId"))
                .GroupBy(c => c.GetValue<string>("AdId"))
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(c => new BuyerOption
                    {
                        Id = c.GetValue<string>("BuyerId"),
                        Name = c.ContainsField("BuyerName") ? c.GetValue<string>("BuyerName") : "Buyer"
                    }).ToList());

            return View(ads);
        }

        // =========================
        // ADD AD
        // =========================
        [HttpGet]
        [RequireVerifiedEmail]
        public IActionResult AddAds() => View();

        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(100 * 1024 * 1024)]
        [RequireVerifiedEmail]
        public async Task<IActionResult> AddAd(
            string title, string category, string deviceType, string brand, string condition,
            string price, string? description, string? province, string location,
            List<IFormFile>? images, List<IFormFile>? videos)
        {
            title = (title ?? "").Trim();
            location = (location ?? "").Trim();
            images ??= new();
            videos ??= new();

            var error = ValidateFields(title, category, condition, location, price, out var finalPrice);

            if (error == null)
            {
                if (images.Count == 0) error = "Add at least one photo. Listings with real photos get more trust.";
                else if (images.Count > 8) error = "You can upload up to 8 photos.";
                else if (videos.Count > 2) error = "You can upload up to 2 videos.";
            }

            if (error != null)
            {
                TempData["Error"] = error;
                return RedirectToAction(nameof(AddAds));
            }

            var imageUrls = new List<string>();
            var videoUrls = new List<string>();

            try
            {
                foreach (var img in images)
                {
                    if (!IsValidImage(img))
                    {
                        TempData["Error"] = "Photos must be JPG or PNG and under 5MB each.";
                        return RedirectToAction(nameof(AddAds));
                    }
                    imageUrls.Add(await SaveAsync(img));
                }

                foreach (var vid in videos)
                {
                    if (!IsValidVideo(vid))
                    {
                        TempData["Error"] = "Videos must be MP4 or WEBM and under 50MB each.";
                        return RedirectToAction(nameof(AddAds));
                    }
                    videoUrls.Add(await SaveAsync(vid));
                }
            }
            catch
            {
                TempData["Error"] = "Could not save your files. Please try again.";
                return RedirectToAction(nameof(AddAds));
            }

            var ad = new Ads
            {
                SellerId = Uid,
                SellerName = User.Identity?.Name ?? "",
                Title = title,
                Description = (description ?? "").Trim(),
                Category = category,
                DeviceType = deviceType ?? "",
                Brand = brand ?? "",
                Condition = condition,
                Price = finalPrice,
                Province = province ?? "",
                Location = location,
                ImageUrls = imageUrls,
                VideoUrls = videoUrls,
                Status = "Active",
                Views = 0,
                CreatedAt = DateTime.UtcNow
            };

            await _db.Collection("ads").AddAsync(ad);

            TempData["Success"] = "Your ad is live!";
            return RedirectToAction(nameof(MyAds));
        }

        // =========================
        // EDIT AD (details only; photos and videos stay as they are)
        // =========================
        [HttpGet]
        public async Task<IActionResult> Edit(string id)
        {
            var (_, ad) = await GetOwnAd(id);
            if (ad == null) return NotFound();

            return View(ad);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            string id, string title, string category, string deviceType, string brand,
            string condition, string price, string? description, string? province, string location)
        {
            var (adRef, ad) = await GetOwnAd(id);
            if (ad == null) return NotFound();

            title = (title ?? "").Trim();
            location = (location ?? "").Trim();

            var error = ValidateFields(title, category, condition, location, price, out var finalPrice);
            if (error != null)
            {
                TempData["Error"] = error;
                return RedirectToAction(nameof(Edit), new { id });
            }

            // Status is NOT touched here, so editing can't un-hide an ad that is under review
            await adRef.UpdateAsync(new Dictionary<string, object>
            {
                ["Title"] = title,
                ["Description"] = (description ?? "").Trim(),
                ["Category"] = category,
                ["DeviceType"] = deviceType ?? "",
                ["Brand"] = brand ?? "",
                ["Condition"] = condition,
                ["Price"] = finalPrice,
                ["Province"] = province ?? "",
                ["Location"] = location
            });

            TempData["Success"] = "Ad updated.";
            return RedirectToAction(nameof(MyAds));
        }

        // =========================
        // MARK SOLD / RELIST
        // =========================
        // Marking sold needs two extra things: who bought it and what it sold for.
        //   buyerId = a person who chatted about this ad, or "none" for "sold elsewhere"
        //   soldPrice = what it really sold for (empty = the asking price)
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SetStatus(string id, string status, string? buyerId, string? soldPrice)
        {
            var (adRef, ad) = await GetOwnAd(id);
            if (ad == null) return NotFound();

            // only these two moves are allowed; ads under review can't be switched back by the seller
            if (ad.Status == "Active" && status == "Sold")
            {
                buyerId = (buyerId ?? "").Trim();

                if (buyerId.Length == 0 || buyerId.Contains('/'))
                {
                    TempData["Error"] = "Choose who bought it, or pick \"Sold elsewhere\".";
                    return RedirectToAction(nameof(MyAds));
                }

                string finalBuyerId = "";
                string finalBuyerName = "";

                if (buyerId != "none")
                {
                    // the buyer must really be someone who chatted with this seller about this ad
                    // (the chat id is "{adId}_{buyerId}")
                    var conv = await _db.Collection("conversations").Document($"{id}_{buyerId}").GetSnapshotAsync();
                    if (!conv.Exists || conv.GetValue<string>("SellerId") != Uid)
                    {
                        TempData["Error"] = "That person didn't chat about this ad, so they can't be set as the buyer.";
                        return RedirectToAction(nameof(MyAds));
                    }

                    finalBuyerId = buyerId;
                    finalBuyerName = conv.ContainsField("BuyerName") ? conv.GetValue<string>("BuyerName") : "Buyer";
                }

                double finalPrice = ad.Price;
                if (!string.IsNullOrWhiteSpace(soldPrice))
                {
                    if (!double.TryParse(soldPrice, NumberStyles.Float, CultureInfo.InvariantCulture, out finalPrice)
                        || finalPrice <= 0 || finalPrice > 10_000_000)
                    {
                        TempData["Error"] = "Enter a valid price the item sold for.";
                        return RedirectToAction(nameof(MyAds));
                    }
                }

                await adRef.UpdateAsync(new Dictionary<string, object>
                {
                    ["Status"] = "Sold",
                    ["BuyerId"] = finalBuyerId,
                    ["BuyerName"] = finalBuyerName,
                    ["SoldPrice"] = finalPrice,
                    ["SoldAt"] = Timestamp.GetCurrentTimestamp()
                });

                TempData["Success"] = "Marked as sold. It no longer shows on Explore or Flash.";
            }
            else if (ad.Status == "Sold" && status == "Active")
            {
                // relisting clears the sale details
                await adRef.UpdateAsync(new Dictionary<string, object>
                {
                    ["Status"] = "Active",
                    ["BuyerId"] = "",
                    ["BuyerName"] = "",
                    ["SoldPrice"] = FieldValue.Delete,
                    ["SoldAt"] = FieldValue.Delete
                });

                TempData["Success"] = "Your ad is live again.";
            }
            else
            {
                TempData["Error"] = "That change isn't allowed for this ad.";
            }

            return RedirectToAction(nameof(MyAds));
        }

        // =========================
        // DELETE
        // =========================
        // The ad is hidden (Status = Removed) rather than erased, so reports and
        // chats about it can still be investigated if someone complains.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string id)
        {
            var (adRef, ad) = await GetOwnAd(id);
            if (ad == null) return NotFound();

            await adRef.UpdateAsync("Status", "Removed");

            TempData["Success"] = "Ad deleted.";
            return RedirectToAction(nameof(MyAds));
        }

        // =========================
        // HELPERS
        // =========================

        // Returns the ad only if it exists, belongs to the logged-in seller and isn't deleted
        private async Task<(DocumentReference Ref, Ads? Ad)> GetOwnAd(string id)
        {
            var adRef = _db.Collection("ads").Document(id ?? "none");
            var doc = await adRef.GetSnapshotAsync();
            if (!doc.Exists) return (adRef, null);

            var ad = doc.ConvertTo<Ads>();
            if (ad.SellerId != Uid || ad.Status == "Removed") return (adRef, null);

            return (adRef, ad);
        }

        private static string? ValidateFields(
            string title, string category, string condition, string location,
            string price, out double priceValue)
        {
            priceValue = 0;

            if (title.Length < 3 || title.Length > 100) return "Title must be 3 to 100 characters.";
            if (string.IsNullOrWhiteSpace(category)) return "Choose a category.";
            if (string.IsNullOrWhiteSpace(condition)) return "Choose the item's condition.";
            if (location.Length < 2) return "Enter a location.";

            if (!double.TryParse(price, NumberStyles.Float, CultureInfo.InvariantCulture, out priceValue)
                || priceValue <= 0 || priceValue > 10_000_000)
                return "Enter a valid price.";

            return null;
        }

        private static bool IsValidImage(IFormFile f)
        {
            if (f.Length == 0 || f.Length > 5 * 1024 * 1024) return false;
            var ext = Path.GetExtension(f.FileName).ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg" or ".png")) return false;

            using var s = f.OpenReadStream();
            var head = new byte[4];
            if (s.Read(head, 0, 4) < 4) return false;
            bool jpg = head[0] == 0xFF && head[1] == 0xD8;
            bool png = head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47;
            return jpg || png;
        }

        private static bool IsValidVideo(IFormFile f)
        {
            if (f.Length == 0 || f.Length > 50 * 1024 * 1024) return false;
            var ext = Path.GetExtension(f.FileName).ToLowerInvariant();
            return ext is ".mp4" or ".webm";
        }

        private async Task<string> SaveAsync(IFormFile file)
        {
            var folder = Path.Combine(_env.WebRootPath, "uploads", "ads");
            Directory.CreateDirectory(folder);

            var name = Guid.NewGuid().ToString("N") + Path.GetExtension(file.FileName).ToLowerInvariant();
            await using var stream = System.IO.File.Create(Path.Combine(folder, name));
            await file.CopyToAsync(stream);

            return "/uploads/ads/" + name;
        }
    }
}
