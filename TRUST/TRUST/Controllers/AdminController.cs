using System.Security.Claims;
using System.Text.RegularExpressions;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TRUST.Models;

namespace TRUST.Controllers
{
    // Only users whose Firestore profile has IsAdmin = true get the "Admin" role.
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private static readonly string[] RejectReasons =
        {
            "Photo is unclear",
            "ID or passport is not visible",
            "Face doesn't match the profile photo",
            "Documents look edited or fake",
            "Other"
        };

        private readonly FirestoreDb _db;
        private readonly IWebHostEnvironment _env;

        public AdminController(FirestoreDb db, IWebHostEnvironment env)
        {
            _db = db;
            _env = env;
        }

        private string Uid => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        // =========================
        // REPORTS DASHBOARD
        // =========================
        public async Task<IActionResult> Index()
        {
            var reportSnap = await _db.Collection("reports")
                .WhereEqualTo("Status", "Open")
                .GetSnapshotAsync();

            var adSnap = await _db.Collection("ads").GetSnapshotAsync();
            var ads = adSnap.Documents.Select(d => d.ConvertTo<Ads>()).ToList();
            var byId = ads.ToDictionary(a => a.Id);

            var pending = await _db.Collection("users")
                .WhereEqualTo("VerificationStatus", "Pending")
                .GetSnapshotAsync();

            var items = reportSnap.Documents
                .GroupBy(r => r.GetValue<string>("AdId"))
                .Where(g => byId.ContainsKey(g.Key))
                .Select(g => new ReportedAdItem
                {
                    Ad = byId[g.Key],
                    Reports = g.Select(r => new ReportDto
                    {
                        Reason = r.GetValue<string>("Reason"),
                        Details = r.ContainsField("Details") ? r.GetValue<string>("Details") : "",
                        CreatedAt = r.GetValue<Timestamp>("CreatedAt").ToDateTime()
                    })
                    .OrderByDescending(x => x.CreatedAt)
                    .ToList()
                })
                .OrderByDescending(i => i.Reports.Count)
                .ThenByDescending(i => i.Reports.Max(r => r.CreatedAt))
                .ToList();

            return View(new AdminViewModel
            {
                Items = items,
                OpenReports = reportSnap.Count,
                UnderReview = ads.Count(a => a.Status == "UnderReview"),
                ActiveAds = ads.Count(a => a.Status == "Active"),
                TotalAds = ads.Count(a => a.Status != "Removed"),
                PendingVerifications = pending.Count
            });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Dismiss(string adId)
        {
            if (string.IsNullOrWhiteSpace(adId)) return BadRequest();

            var adRef = _db.Collection("ads").Document(adId);
            var ad = await adRef.GetSnapshotAsync();
            if (!ad.Exists) return NotFound();

            await CloseReports(adId, "Dismissed");

            if (ad.GetValue<string>("Status") == "UnderReview")
                await adRef.UpdateAsync("Status", "Active");

            TempData["Success"] = "Reports dismissed. The ad stays live.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveAd(string adId)
        {
            if (string.IsNullOrWhiteSpace(adId)) return BadRequest();

            var adRef = _db.Collection("ads").Document(adId);
            if (!(await adRef.GetSnapshotAsync()).Exists) return NotFound();

            await adRef.UpdateAsync("Status", "Removed");
            await CloseReports(adId, "Actioned");

            TempData["Success"] = "Ad removed.";
            return RedirectToAction(nameof(Index));
        }

        // =========================
        // IDENTITY VERIFICATIONS
        // =========================
        public async Task<IActionResult> Verifications()
        {
            var snap = await _db.Collection("users")
                .WhereEqualTo("VerificationStatus", "Pending")
                .GetSnapshotAsync();

            var items = snap.Documents.Select(d =>
            {
                DateTime? created = d.TryGetValue("CreatedAt", out Timestamp ts) ? ts.ToDateTime() : null;
                var photo = Str(d, "ProfileImageUrl");

                return new VerificationItem
                {
                    Uid = d.Id,
                    Name = $"{Str(d, "FirstName")} {Str(d, "LastName")}".Trim(),
                    Email = Str(d, "Email"),
                    Location = Str(d, "Location"),
                    IdType = Str(d, "IdType"),
                    ProfilePhotoUrl = string.IsNullOrWhiteSpace(photo) ? "/image/user.png" : photo,
                    CreatedAt = created,
                    HasSelfie = FindPrivate(d.Id, "selfie") != null,
                    HasIdDocument = FindPrivate(d.Id, "iddoc") != null
                };
            })
            .OrderBy(i => i.CreatedAt)
            .ToList();

            return View(new VerificationsViewModel { Items = items });
        }

        // Private selfies and ID photos are NOT in wwwroot, so only this admin-only
        // action can show them.
        [HttpGet]
        public IActionResult Document(string uid, string kind)
        {
            var path = FindPrivate(uid, kind);
            if (path == null) return NotFound();

            Response.Headers["Cache-Control"] = "no-store";
            var type = Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase)
                ? "image/png" : "image/jpeg";
            return PhysicalFile(path, type);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveVerification(string uid)
        {
            var userRef = _db.Collection("users").Document(uid ?? "none");
            if (!(await userRef.GetSnapshotAsync()).Exists) return NotFound();

            await userRef.UpdateAsync(new Dictionary<string, object>
            {
                ["IsVerified"] = true,
                ["VerificationStatus"] = "Approved",
                ["VerificationLevel"] = 3,
                ["RejectionReason"] = "",
                ["VerifiedAt"] = Timestamp.GetCurrentTimestamp(),
                ["VerifiedBy"] = Uid
            });

            // keep as little personal information as possible: the selfie and ID photo
            // are deleted once the person has been approved
            DeletePrivate(uid!);

            TempData["Success"] = "Approved. The user now has the Verified badge.";
            return RedirectToAction(nameof(Verifications));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectVerification(string uid, string reason, string? note)
        {
            if (!RejectReasons.Contains(reason))
            {
                TempData["Error"] = "Choose a reason for rejecting.";
                return RedirectToAction(nameof(Verifications));
            }

            var userRef = _db.Collection("users").Document(uid ?? "none");
            if (!(await userRef.GetSnapshotAsync()).Exists) return NotFound();

            note = (note ?? "").Trim();
            if (note.Length > 200) note = note[..200];
            var full = note.Length > 0 ? $"{reason}. {note}" : reason;

            await userRef.UpdateAsync(new Dictionary<string, object>
            {
                ["IsVerified"] = false,
                ["VerificationStatus"] = "Rejected",
                ["RejectionReason"] = full,
                ["RejectedAt"] = Timestamp.GetCurrentTimestamp(),
                ["RejectedBy"] = Uid
            });

            TempData["Success"] = "Rejected. The user can submit again.";
            return RedirectToAction(nameof(Verifications));
        }

        // =========================
        // HELPERS
        // =========================
        private async Task CloseReports(string adId, string status)
        {
            var snap = await _db.Collection("reports")
                .WhereEqualTo("AdId", adId)
                .WhereEqualTo("Status", "Open")
                .GetSnapshotAsync();

            if (snap.Count == 0) return;

            var batch = _db.StartBatch();
            foreach (var d in snap.Documents)
            {
                batch.Update(d.Reference, new Dictionary<string, object>
                {
                    ["Status"] = status,
                    ["ResolvedAt"] = Timestamp.GetCurrentTimestamp(),
                    ["ResolvedBy"] = Uid
                });
            }
            await batch.CommitAsync();
        }

        private static string Str(DocumentSnapshot doc, string field) =>
            doc.ContainsField(field) && doc.TryGetValue(field, out string value) ? value ?? "" : "";

        private string PrivateFolder => Path.Combine(_env.ContentRootPath, "App_Data", "private");

        // finds the newest private file for a user; the uid is checked so nobody can
        // sneak a path into it
        private string? FindPrivate(string? uid, string? kind)
        {
            if (!Regex.IsMatch(uid ?? "", "^[A-Za-z0-9]{6,64}$")) return null;

            var suffix = kind == "selfie" ? "_selfie" : kind == "iddoc" ? "_iddoc" : null;
            if (suffix == null || !Directory.Exists(PrivateFolder)) return null;

            return Directory.GetFiles(PrivateFolder, $"{uid}{suffix}.*")
                .OrderByDescending(f => System.IO.File.GetLastWriteTimeUtc(f))
                .FirstOrDefault();
        }
        // =========================
        // USERS (edit / delete)
        // =========================
        public async Task<IActionResult> Users(string? search)
        {
            var snap = await _db.Collection("users").GetSnapshotAsync();

            var items = snap.Documents.Select(d => new UserListItem
            {
                Uid = d.Id,
                Name = $"{Str(d, "FirstName")} {Str(d, "LastName")}".Trim(),
                Email = Str(d, "Email"),
                Location = Str(d, "Location"),
                IsVerified = d.ContainsField("IsVerified") && d.GetValue<bool>("IsVerified"),
                IsAdmin = d.ContainsField("IsAdmin") && d.GetValue<bool>("IsAdmin"),
                ProfilePhotoUrl = string.IsNullOrWhiteSpace(Str(d, "ProfileImageUrl"))
                    ? "/image/user.png" : Str(d, "ProfileImageUrl")
            });

            // Firestore can't do "contains" searches, so filter here
            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim();
                items = items.Where(u =>
                    u.Name.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                    u.Email.Contains(s, StringComparison.OrdinalIgnoreCase));
            }

            var pending = await _db.Collection("users")
                .WhereEqualTo("VerificationStatus", "Pending").GetSnapshotAsync();

            return View(new UsersViewModel
            {
                Items = items.OrderBy(u => u.Name).ToList(),
                Search = search,
                PendingVerifications = pending.Count
            });
        }

        [HttpGet]
        public async Task<IActionResult> EditUser(string uid)
        {
            if (string.IsNullOrWhiteSpace(uid)) return BadRequest();

            var doc = await _db.Collection("users").Document(uid).GetSnapshotAsync();
            if (!doc.Exists) return NotFound();

            return View(new EditUserViewModel
            {
                Uid = doc.Id,
                Email = Str(doc, "Email"),
                FirstName = Str(doc, "FirstName"),
                LastName = Str(doc, "LastName"),
                Location = Str(doc, "Location"),
                IsVerified = doc.ContainsField("IsVerified") && doc.GetValue<bool>("IsVerified")
            });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EditUser(EditUserViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var userRef = _db.Collection("users").Document(model.Uid);
            if (!(await userRef.GetSnapshotAsync()).Exists) return NotFound();

            var updates = new Dictionary<string, object>
            {
                ["FirstName"] = model.FirstName.Trim(),
                ["LastName"] = model.LastName.Trim(),
                ["Location"] = (model.Location ?? "").Trim(),
                ["IsVerified"] = model.IsVerified,
                ["EditedByAdmin"] = Uid,
                ["EditedAt"] = Timestamp.GetCurrentTimestamp()
            };

            // keep the verification fields consistent with the checkbox
            if (model.IsVerified)
            {
                updates["VerificationStatus"] = "Approved";
                updates["VerificationLevel"] = 3;
            }
            else
            {
                updates["VerificationStatus"] = "None";
                updates["VerificationLevel"] = 0;
            }

            await userRef.UpdateAsync(updates);

            TempData["Success"] = "User updated.";
            return RedirectToAction(nameof(Users));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteUser(string uid)
        {
            if (string.IsNullOrWhiteSpace(uid)) return BadRequest();

            if (uid == Uid)
            {
                TempData["Error"] = "You can't delete your own account.";
                return RedirectToAction(nameof(Users));
            }

            var userRef = _db.Collection("users").Document(uid);
            var user = await userRef.GetSnapshotAsync();
            if (!user.Exists) return NotFound();

            if (user.ContainsField("IsAdmin") && user.GetValue<bool>("IsAdmin"))
            {
                TempData["Error"] = "You can't delete another admin. Remove their admin access first.";
                return RedirectToAction(nameof(Users));
            }

            // 1. take down their ads (assumes your ads have a "SellerId" field, change if it's named differently)
            var adsSnap = await _db.Collection("ads").WhereEqualTo("SellerId", uid).GetSnapshotAsync();
            if (adsSnap.Count > 0)
            {
                var batch = _db.StartBatch();
                foreach (var a in adsSnap.Documents)
                    batch.Update(a.Reference, "Status", "Removed");
                await batch.CommitAsync();
            }

            // 2. delete any private selfie / ID photos
            DeletePrivate(uid);

            // 3. delete the profile
            await userRef.DeleteAsync();

            // 4. if you log in with Firebase Authentication, also delete the login, otherwise
            //    they can still sign in. Uncomment if that's your setup:
            // await FirebaseAdmin.Auth.FirebaseAuth.DefaultInstance.DeleteUserAsync(uid);

            TempData["Success"] = "User deleted and their ads were removed.";
            return RedirectToAction(nameof(Users));
        }
        private void DeletePrivate(string uid)
        {
            if (!Regex.IsMatch(uid ?? "", "^[A-Za-z0-9]{6,64}$") || !Directory.Exists(PrivateFolder)) return;

            foreach (var suffix in new[] { "_selfie", "_iddoc" })
            {
                foreach (var file in Directory.GetFiles(PrivateFolder, $"{uid}{suffix}.*"))
                {
                    try { System.IO.File.Delete(file); } catch { }
                }
            }
        }
       
        }
    }
