using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FirebaseAdmin.Auth;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TRUST.Helpers;
using TRUST.Models;
using TRUST.Services;

namespace TRUST.Controllers
{
    public class AccountController : Controller
    {
        private const string DefaultPhoto = "/image/user.png";

        private readonly IWebHostEnvironment _env;
        private readonly FirestoreDb _firestore;
        private readonly IHttpClientFactory _http;
        private readonly string _apiKey;   // Firebase Web API key, from config (NOT hardcoded)
        private readonly string _idSalt;   // secret salt for hashing ID numbers

        public AccountController(IWebHostEnvironment env, FirestoreDb firestore,
                                 IHttpClientFactory http, IConfiguration config)
        {
            _env = env;
            _firestore = firestore;
            _http = http;
            _apiKey = config["Firebase:ApiKey"] ?? throw new InvalidOperationException("Firebase:ApiKey missing");
            _idSalt = config["Security:IdSalt"] ?? throw new InvalidOperationException("Security:IdSalt missing");
        }

        private string? Uid => User.FindFirstValue(ClaimTypes.NameIdentifier);

        // =========================
        // SIMPLE PAGES
        // =========================

        // returnUrl is where to go after logging in (for example, the chat link in an email)
        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        [HttpGet] public IActionResult Register() => View(new Register());
        [HttpGet] public IActionResult Support() => View();
        [HttpGet] public IActionResult Application() => View();
        [HttpGet] public IActionResult Choose() => View();
        [Authorize, HttpGet]
        public async Task<IActionResult> Purchases()
        {
            var uid = Uid!;

            var snap = await _firestore.Collection("ads")
                .WhereEqualTo("BuyerId", uid)
                .GetSnapshotAsync();

            // a seller who deletes a sold ad doesn't erase the buyer's purchase record
            var items = snap.Documents
                .Select(d => d.ConvertTo<Ads>())
                .Where(a => a.Status == "Sold" || a.Status == "Removed")
                .Select(a => new PurchaseItem
                {
                    AdId = a.Id,
                    Title = a.Title,
                    ImageUrl = a.ImageUrls.FirstOrDefault() ?? "",
                    SellerName = a.SellerName,
                    Price = a.SoldPrice ?? a.Price,
                    SoldAt = a.SoldAt?.AddHours(2),      // South Africa is UTC+2 all year
                    CanViewAd = a.Status == "Sold",
                    ChatId = $"{a.Id}_{uid}"
                })
                .OrderByDescending(i => i.SoldAt)
                .ToList();

            return View(new PurchasesViewModel { Items = items });
        }

        // =========================
        // FORGOT PASSWORD
        // =========================
        [HttpGet] public IActionResult ForgotPassword() => View();

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(string email)
        {
            email = (email ?? "").Trim();

            if (!Regex.IsMatch(email, @"^[^\s@]+@[^\s@]+\.[^\s@]+$"))
            {
                ModelState.AddModelError("", "Enter a valid email address.");
                return View();
            }

            try
            {
                var client = _http.CreateClient();
                var res = await client.PostAsJsonAsync(
                    $"https://identitytoolkit.googleapis.com/v1/accounts:sendOobCode?key={_apiKey}",
                    new { requestType = "PASSWORD_RESET", email });

                if (!res.IsSuccessStatusCode)
                {
                    var body = await res.Content.ReadAsStringAsync();

                    // shows in Visual Studio's Output window, so you can see why an email didn't go out
                    System.Diagnostics.Debug.WriteLine("Password reset failed: " + body);

                    if (body.Contains("TOO_MANY_ATTEMPTS"))
                    {
                        ModelState.AddModelError("", "Too many requests. Please wait a few minutes and try again.");
                        return View();
                    }

                    // Any other problem, including "no account with this email", gets the same reply
                    // below, so nobody can use this page to find out who has an account.
                }
            }
            catch
            {
                ModelState.AddModelError("", "Something went wrong. Please try again.");
                return View();
            }

            ViewBag.Sent = true;
            ViewBag.Email = email;
            return View();
        }

        // =========================
        // EMAIL VERIFICATION
        // =========================
        [Authorize, HttpGet]
        public async Task<IActionResult> VerifyEmail(bool needed = false)
        {
            bool verified = false;
            try { verified = (await FirebaseAuth.DefaultInstance.GetUserAsync(Uid!)).EmailVerified; } catch { }

            ViewBag.Verified = verified;
            ViewBag.Needed = needed;
            ViewBag.Email = User.FindFirstValue(ClaimTypes.Email) ?? "";
            return View();
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ResendVerification()
        {
            var uid = Uid!;
            var userRef = _firestore.Collection("users").Document(uid);
            var doc = await userRef.GetSnapshotAsync();

            // one email a minute is plenty, and it stops people using this to spam an inbox
            if (doc.Exists && doc.TryGetValue("VerificationEmailSentAt", out Timestamp last)
                && (DateTime.UtcNow - last.ToDateTime()).TotalSeconds < 60)
            {
                TempData["Error"] = "Please wait a minute before asking for another email.";
                return RedirectToAction(nameof(VerifyEmail));
            }

            if (await SendVerificationEmailAsync(uid))
            {
                await userRef.UpdateAsync("VerificationEmailSentAt", Timestamp.GetCurrentTimestamp());
                TempData["Success"] = "We sent you a new verification email. Check your inbox and spam folder.";
            }
            else
            {
                TempData["Error"] = "We couldn't send the email right now. Please try again in a few minutes.";
            }

            return RedirectToAction(nameof(VerifyEmail));
        }

        // The person clicked the link in their email, came back and pressed "I've verified it".
        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CheckVerification()
        {
            var uid = Uid!;

            bool verified = false;
            try { verified = (await FirebaseAuth.DefaultInstance.GetUserAsync(uid)).EmailVerified; } catch { }

            if (!verified)
            {
                TempData["Error"] = "Your email isn't confirmed yet. Open the link in the email we sent, then try again.";
                return RedirectToAction(nameof(VerifyEmail));
            }

            await _firestore.Collection("users").Document(uid).UpdateAsync("EmailVerified", true);

            // log in again so the new "verified" status is in the login cookie
            var role = User.FindFirstValue(ClaimTypes.Role) ?? "Buyer";
            await SignInUser(uid, User.Identity!.Name!, User.FindFirstValue(ClaimTypes.Email) ?? "", role,
                User.FindFirstValue("photo") ?? "");

            TempData["Success"] = "Email confirmed. Thank you!";
            return RedirectByRole(role);
        }

        // =========================
        // VERIFICATION OF IDENTITY (status + send new photos)
        // =========================
        [Authorize, HttpGet]
        public async Task<IActionResult> Verify()
        {
            var doc = await _firestore.Collection("users").Document(Uid!).GetSnapshotAsync();
            if (!doc.Exists) return RedirectToAction(nameof(Login));

            if (doc.TryGetValue("IsVerified", out bool verified) && verified)
                return RedirectToAction(nameof(Account));

            ViewBag.Status = doc.ContainsField("VerificationStatus") ? Str(doc, "VerificationStatus") : "Pending";
            ViewBag.Reason = Str(doc, "RejectionReason");
            ViewBag.IdType = Str(doc, "IdType");
            return View();
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Verify(IFormFile? selfie, IFormFile? idDocument)
        {
            var uid = Uid!;

            // people who gave an ID or passport number must also send a photo of it
            var userDoc = await _firestore.Collection("users").Document(uid).GetSnapshotAsync();
            var idType = Str(userDoc, "IdType");
            bool needsIdPhoto = idType == "SA_ID" || idType == "Passport";

            if (!IsAllowedImage(selfie))
            {
                ModelState.AddModelError("", "Add a selfie as a JPG or PNG under 5MB.");
                return await Verify();
            }
            if (needsIdPhoto && idDocument == null)
            {
                ModelState.AddModelError("", "Add a photo of your ID or passport.");
                return await Verify();
            }
            if (idDocument != null && !IsAllowedImage(idDocument))
            {
                ModelState.AddModelError("", "The ID photo must be a JPG or PNG under 5MB.");
                return await Verify();
            }

            // these go to the private folder that only admins can open
            await SaveFileAsync(selfie!, uid, "_selfie", isPrivate: true);
            if (idDocument != null)
                await SaveFileAsync(idDocument, uid, "_iddoc", isPrivate: true);

            await _firestore.Collection("users").Document(uid).UpdateAsync(new Dictionary<string, object>
            {
                ["VerificationStatus"] = "Pending",
                ["RejectionReason"] = "",
                ["SubmittedAt"] = Timestamp.GetCurrentTimestamp()
            });

            TempData["Success"] = "Thanks! Your photos were sent for review.";
            return RedirectToAction(nameof(Verify));
        }

        // =========================
        // ACCOUNT PAGE
        // =========================
        [Authorize, HttpGet]
        public async Task<IActionResult> Account()
        {
            var uid = Uid!;
            var doc = await _firestore.Collection("users").Document(uid).GetSnapshotAsync();
            if (!doc.Exists) return RedirectToAction(nameof(Login));

            bool verified = doc.TryGetValue("IsVerified", out bool v) && v;
            double face = doc.TryGetValue("FaceMatchScore", out double f) ? f : 0;

            DateTime? memberSince = null;
            if (doc.TryGetValue("CreatedAt", out Timestamp ts)) memberSince = ts.ToDateTime();

            var vm = new AccountViewModel
            {
                FullName = $"{Str(doc, "FirstName")} {Str(doc, "LastName")}".Trim(),
                Email = Str(doc, "Email"),
                ProfileImageUrl = PhotoOrDefault(Str(doc, "ProfileImageUrl")),
                Bio = Str(doc, "Bio"),
                Location = Str(doc, "Location"),
                Role = User.FindFirstValue(ClaimTypes.Role) ?? "Buyer",
            //    IdType = Str(doc, "IdType"),
                VerificationStatus = doc.ContainsField("VerificationStatus") ? Str(doc, "VerificationStatus") : "Pending",
                RejectionReason = Str(doc, "RejectionReason"),
                MemberSince = memberSince,
                IsVerified = verified,
                FaceMatchScore = face,
                TotalTransactions = 0,
                TwoFactorEnabled = false,
                SellerRating = 0,
                WalletBalance = 0
            };

            vm.TrustScore = AiTrustEngine.CalculateTrustScore(
                vm.IsVerified, vm.FaceMatchScore, vm.TotalTransactions, vm.TwoFactorEnabled, vm.SellerRating);

            return View(vm);
        }

        // =========================
        // EDIT PROFILE
        // =========================
        [Authorize, HttpGet]
        public async Task<IActionResult> EditProfile()
        {
            var doc = await _firestore.Collection("users").Document(Uid!).GetSnapshotAsync();
            if (!doc.Exists) return RedirectToAction(nameof(Login));

            return View(new EditProfileViewModel
            {
                FirstName = Str(doc, "FirstName"),
                LastName = Str(doc, "LastName"),
                Email = Str(doc, "Email"),
                PhoneNumber = Str(doc, "PhoneNumber"),
                Bio = Str(doc, "Bio"),
                Location = Str(doc, "Location"),
                ExistingProfileImageUrl = PhotoOrDefault(Str(doc, "ProfileImageUrl"))
            });
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EditProfile(EditProfileViewModel model)
        {
            var uid = Uid!;
            var userRef = _firestore.Collection("users").Document(uid);
            var current = await userRef.GetSnapshotAsync();
            if (!current.Exists) return RedirectToAction(nameof(Login));

            // email and current photo are display-only, so always take them from the database
            model.Email = Str(current, "Email");
            model.ExistingProfileImageUrl = PhotoOrDefault(Str(current, "ProfileImageUrl"));

            if (!ModelState.IsValid) return View(model);

            model.FirstName = model.FirstName.Trim();
            model.LastName = model.LastName.Trim();
            model.PhoneNumber = model.PhoneNumber.Trim();
            model.Location = model.Location.Trim();

            if (model.ProfilePicture != null && !IsAllowedImage(model.ProfilePicture))
            {
                ModelState.AddModelError("ProfilePicture", "Photo must be a JPG or PNG under 5MB.");
                return View(model);
            }

            // phone number can't belong to somebody else
            var samePhone = await _firestore.Collection("users")
                .WhereEqualTo("PhoneNumber", model.PhoneNumber).GetSnapshotAsync();
            if (samePhone.Documents.Any(d => d.Id != uid))
            {
                ModelState.AddModelError("PhoneNumber", "That phone number is already in use.");
                return View(model);
            }

            var updates = new Dictionary<string, object>
            {
                ["FirstName"] = model.FirstName,
                ["LastName"] = model.LastName,
                ["PhoneNumber"] = model.PhoneNumber,
                ["Bio"] = (model.Bio ?? "").Trim(),
                ["Location"] = model.Location
            };

            var photoUrl = Str(current, "ProfileImageUrl");
            if (model.ProfilePicture != null)
            {
                photoUrl = await SaveFileAsync(model.ProfilePicture, uid, "_profile", isPrivate: false);
                updates["ProfileImageUrl"] = photoUrl;
            }

            await userRef.UpdateAsync(updates);

            var fullName = $"{model.FirstName} {model.LastName}";

            // keep the login display name in sync (not critical, so a failure is ignored)
            try
            {
                await FirebaseAuth.DefaultInstance.UpdateUserAsync(new UserRecordArgs
                {
                    Uid = uid,
                    DisplayName = fullName
                });
            }
            catch { }

            // refresh the login cookie so the navbar shows the new name and photo straight away
            await SignInUser(uid, fullName, User.FindFirstValue(ClaimTypes.Email) ?? model.Email ?? "",
                User.FindFirstValue(ClaimTypes.Role) ?? "Buyer", photoUrl);

            TempData["Success"] = "Profile updated.";
            return RedirectToAction(nameof(EditProfile));
        }

        // =========================
        // SAVED ITEMS
        // =========================
        [Authorize, HttpGet]
        public async Task<IActionResult> Saved()
        {
            var uid = Uid!;

            var savedSnap = await _firestore.Collection("users").Document(uid)
                .Collection("saved").GetSnapshotAsync();

            var ads = new List<Ads>();
            foreach (var d in savedSnap.Documents.OrderByDescending(x => x.GetValue<Timestamp>("SavedAt")))
            {
                var adDoc = await _firestore.Collection("ads").Document(d.Id).GetSnapshotAsync();
                if (adDoc.Exists)
                {
                    var ad = adDoc.ConvertTo<Ads>();
                    if (ad.Status == "Active" || ad.Status == "Sold") ads.Add(ad);
                }
            }

            return View(ads);
        }

        // =========================
        // REGISTER
        // =========================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(Register model)
        {

            // the ID steps were removed from sign-up, so these fields are no longer asked for
            ModelState.Remove("IdType");
            ModelState.Remove("IdNumber");
            ModelState.Remove("IdDocument");
            ModelState.Remove("SelfieWithId");
            if (!ModelState.IsValid) return View(model);

            if (model.UserRole != "Buyer" && model.UserRole != "Seller")
            { ModelState.AddModelError("", "Please choose Buyer or Seller"); return View(model); }

            // --- ID TYPE (SA ID, passport, or none) ---
            string? idHash = null;
         /**   switch (model.IdType)
            {
                case "SA_ID":
                    if (!IdValidator.IsValidSouthAfricanId(model.IdNumber ?? ""))
                    { ModelState.AddModelError("IdNumber", "Invalid SA ID number"); return View(model); }
                    idHash = Hash("SA_ID:" + model.IdNumber);
                    break;

                case "Passport":
                    var passport = (model.IdNumber ?? "").Trim().ToUpperInvariant();
                    if (!Regex.IsMatch(passport, @"^[A-Z0-9]{6,9}$"))
                    { ModelState.AddModelError("IdNumber", "Enter a valid passport number"); return View(model); }
                    idHash = Hash("PASSPORT:" + passport);
                    break;

                case "None":
                    break;   // allowed, but stays at Level 1

                default:
                    ModelState.AddModelError("IdType", "Choose an ID type");
                    return View(model);
            }**/

            // people who give an ID or passport number also send a photo of the document
           // if ((model.IdType == "SA_ID" || model.IdType == "Passport") && model.IdDocument == null)
           // { ModelState.AddModelError("IdDocument", "Upload a photo of your ID or passport"); return View(model); }

            if (model.ProfilePicture == null)
            { ModelState.AddModelError("ProfilePicture", "Profile picture required"); return View(model); }

         //   if (!IsAllowedImage(model.ProfilePicture) || !IsAllowedImage(model.SelfieWithId)
         //       || (model.IdDocument != null && !IsAllowedImage(model.IdDocument)))
          //  { ModelState.AddModelError("", "Images must be JPG or PNG and under 5MB"); return View(model); }

            if (!SaLocations.IsValid(model.Location))
            { ModelState.AddModelError("Location", "Choose your province and town from the list"); return View(model); }

            // --- DUPLICATE CHECKS (ID is stored HASHED, never in plain text) ---
            if (idHash != null)
            {
                var dupId = await _firestore.Collection("users")
                    .WhereEqualTo("IdHash", idHash).Limit(1).GetSnapshotAsync();
                if (dupId.Count > 0)
                { ModelState.AddModelError("", "This ID is already registered"); return View(model); }
            }

            var dupPhone = await _firestore.Collection("users")
                .WhereEqualTo("PhoneNumber", model.PhoneNumber).Limit(1).GetSnapshotAsync();
            if (dupPhone.Count > 0)
            { ModelState.AddModelError("PhoneNumber", "Phone number already in use"); return View(model); }

            string? uid = null;
            try
            {
                var userRecord = await FirebaseAuth.DefaultInstance.CreateUserAsync(new UserRecordArgs
                {
                    Email = model.Email,
                    Password = model.Password,
                    DisplayName = $"{model.FirstName} {model.LastName}"
                });
                uid = userRecord.Uid;

                // Profile photo is public; the selfie and ID photo go to a PRIVATE folder (not wwwroot)
                string profileUrl = await SaveFileAsync(model.ProfilePicture, uid, "_profile", isPrivate: false);
             //   await SaveFileAsync(model.SelfieWithId, uid, "_selfie", isPrivate: true);
               // if (model.IdDocument != null)
             //       await SaveFileAsync(model.IdDocument, uid, "_iddoc", isPrivate: true);

                await _firestore.Collection("users").Document(uid).SetAsync(new Dictionary<string, object>
                {
                    ["FirstName"] = model.FirstName,
                    ["LastName"] = model.LastName,
                    ["Email"] = model.Email,
                    ["PhoneNumber"] = model.PhoneNumber,
                    ["Bio"] = model.Bio ?? "",
                    ["Location"] = model.Location,
                    ["UserRole"] = model.UserRole,
                    ["ProfileImageUrl"] = profileUrl,
                   // ["IdType"] = model.IdType,
                    ["IdHash"] = idHash ?? "",
                    ["VerificationLevel"] = 1,
                    ["VerificationStatus"] = "Pending",
                    ["IsVerified"] = false,
                    ["EmailVerified"] = false,
                    ["VerificationEmailSentAt"] = Timestamp.GetCurrentTimestamp(),
                    ["FaceMatchScore"] = 0.0,
                    ["CreatedAt"] = Timestamp.GetCurrentTimestamp()
                });

                await SignInUser(uid, $"{model.FirstName} {model.LastName}", model.Email, model.UserRole, profileUrl);
            }
            catch (FirebaseAuthException ex)
            {
                ModelState.AddModelError("", ex.AuthErrorCode == AuthErrorCode.EmailAlreadyExists
                    ? "An account with this email already exists"
                    : "Could not create account. Please try again.");
                return View(model);
            }
            catch
            {
                // roll back the half-created auth user so the email isn't stuck
                if (uid != null) { try { await FirebaseAuth.DefaultInstance.DeleteUserAsync(uid); } catch { } }
                ModelState.AddModelError("", "Something went wrong. Please try again.");
                return View(model);
            }

            // the account exists now, so a problem sending the email must not undo it
            await SendVerificationEmailAsync(uid);

            return RedirectToAction(nameof(VerifyEmail));
        }

        // =========================
        // LOGIN / LOGOUT / SWITCH ROLE
        // =========================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string email, string password, string? returnUrl = null)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
            { ModelState.AddModelError("", "Email and password required"); return LoginView(returnUrl); }

            try
            {
                var client = _http.CreateClient();
                var res = await client.PostAsJsonAsync(
                    $"https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key={_apiKey}",
                    new { email, password, returnSecureToken = true });

                if (!res.IsSuccessStatusCode)
                { ModelState.AddModelError("", "Invalid email or password"); return LoginView(returnUrl); }

                using var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
                string uid = json.RootElement.GetProperty("localId").GetString()!;

                var doc = await _firestore.Collection("users").Document(uid).GetSnapshotAsync();
                if (!doc.Exists)
                { ModelState.AddModelError("", "Account profile not found"); return LoginView(returnUrl); }

                string name = $"{Str(doc, "FirstName")} {Str(doc, "LastName")}".Trim();
                string role = doc.ContainsField("UserRole") ? doc.GetValue<string>("UserRole") : "Buyer";

                await SignInUser(uid, name, email, role, Str(doc, "ProfileImageUrl"));

                // only go to addresses on this site, so the login page can't be used to send people elsewhere
                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                    return Redirect(returnUrl);

                return RedirectByRole(role);
            }
            catch
            {
                ModelState.AddModelError("", "Login failed. Please try again.");
                return LoginView(returnUrl);
            }
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SwitchRole()
        {
            var uid = Uid!;
            var newRole = User.FindFirstValue(ClaimTypes.Role) == "Seller" ? "Buyer" : "Seller";

            await _firestore.Collection("users").Document(uid).UpdateAsync("UserRole", newRole);
            await SignInUser(uid, User.Identity!.Name!, User.FindFirstValue(ClaimTypes.Email)!, newRole,
                User.FindFirstValue("photo") ?? "");

            return RedirectByRole(newRole);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Explore", "Buyers");
        }

        // =========================
        // HELPERS
        // =========================

        // shows the login page again (after a mistake) without losing where the person was going
        private IActionResult LoginView(string? returnUrl)
        {
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        private IActionResult RedirectByRole(string role) =>
            role == "Seller" ? RedirectToAction("MyAds", "Sellers") : RedirectToAction("Explore", "Buyers");

        // The profile photo and the "email verified" status are kept in the login cookie
        // so the navbar and the pages can use them without asking the database each time.
        private async Task SignInUser(string uid, string name, string email, string role, string photo)
        {
            bool emailVerified = false;
            try { emailVerified = (await FirebaseAuth.DefaultInstance.GetUserAsync(uid)).EmailVerified; } catch { }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, uid),
                new(ClaimTypes.Name, name),
                new(ClaimTypes.Email, email),
                new(ClaimTypes.Role, role),
                new("photo", PhotoOrDefault(photo)),
                new("emailVerified", emailVerified ? "true" : "false")
            };

            // admins are marked with IsAdmin = true in their Firestore profile
            if (await IsAdminAsync(uid))
                claims.Add(new Claim(ClaimTypes.Role, "Admin"));

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
        }

        private async Task<bool> IsAdminAsync(string uid)
        {
            var doc = await _firestore.Collection("users").Document(uid).GetSnapshotAsync();
            return doc.Exists && doc.TryGetValue("IsAdmin", out bool isAdmin) && isAdmin;
        }

        // Asks Firebase to email a "confirm your address" link. Firebase sends the email itself.
        // (We sign in with a one-off token so this works without knowing the person's password.)
        private async Task<bool> SendVerificationEmailAsync(string uid)
        {
            try
            {
                var customToken = await FirebaseAuth.DefaultInstance.CreateCustomTokenAsync(uid);
                var client = _http.CreateClient();

                var signIn = await client.PostAsJsonAsync(
                    $"https://identitytoolkit.googleapis.com/v1/accounts:signInWithCustomToken?key={_apiKey}",
                    new { token = customToken, returnSecureToken = true });

                if (!signIn.IsSuccessStatusCode)
                {
                    System.Diagnostics.Debug.WriteLine("Verification sign-in failed: " + await signIn.Content.ReadAsStringAsync());
                    return false;
                }

                using var json = JsonDocument.Parse(await signIn.Content.ReadAsStringAsync());
                var idToken = json.RootElement.GetProperty("idToken").GetString();

                var send = await client.PostAsJsonAsync(
                    $"https://identitytoolkit.googleapis.com/v1/accounts:sendOobCode?key={_apiKey}",
                    new { requestType = "VERIFY_EMAIL", idToken });

                if (!send.IsSuccessStatusCode)
                {
                    System.Diagnostics.Debug.WriteLine("Verification email failed: " + await send.Content.ReadAsStringAsync());
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Verification email error: " + ex.Message);
                return false;
            }
        }

        private static string Str(DocumentSnapshot doc, string field) =>
            doc.ContainsField(field) && doc.TryGetValue(field, out string value) ? value ?? "" : "";

        private static string PhotoOrDefault(string? url) =>
            string.IsNullOrWhiteSpace(url) ? DefaultPhoto : url;

        private string Hash(string value) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_idSalt + value)));

        private static bool IsAllowedImage(IFormFile? file)
        {
            if (file == null || file.Length == 0 || file.Length > 5 * 1024 * 1024) return false;
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg" or ".png")) return false;

            // check real file signature, not just the extension
            using var s = file.OpenReadStream();
            var head = new byte[4];
            if (s.Read(head, 0, 4) < 4) return false;
            bool jpg = head[0] == 0xFF && head[1] == 0xD8;
            bool png = head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47;
            return jpg || png;
        }

        private async Task<string> SaveFileAsync(IFormFile file, string uid, string suffix, bool isPrivate)
        {
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();

            // Private files live in App_Data/private (not served by the web server).
            var folder = isPrivate
                ? Path.Combine(_env.ContentRootPath, "App_Data", "private")
                : Path.Combine(_env.WebRootPath, "uploads", "profiles");
            Directory.CreateDirectory(folder);

            // a new file replaces the old one of the same kind, even if the file type is different
            foreach (var old in Directory.GetFiles(folder, $"{uid}{suffix}.*"))
            {
                try { System.IO.File.Delete(old); } catch { }
            }

            var fileName = $"{uid}{suffix}{ext}";
            await using (var stream = System.IO.File.Create(Path.Combine(folder, fileName)))
            {
                await file.CopyToAsync(stream);
            }

            // the ?v= part makes browsers load the new picture instead of a cached old one
            return isPrivate ? fileName : $"/uploads/profiles/{fileName}?v={DateTime.UtcNow.Ticks}";
        }
    }
}
