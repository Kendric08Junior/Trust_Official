using FirebaseAdmin;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.Features;
using TRUST.Services;
using System.Threading.RateLimiting;
using TRUST.Hubs;

var builder = WebApplication.CreateBuilder(args);

// ----------------------
// MVC + anti-forgery (AJAX calls send the token in this header)
// ----------------------
builder.Services.AddControllersWithViews();
builder.Services.AddAntiforgery(o => o.HeaderName = "RequestVerificationToken");
builder.Services.AddHttpClient();
builder.Services.AddSignalR();
builder.Services.AddSingleton<TRUST.Services.EmailService>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ScamAnalyzer>();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("check", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});


// ----------------------
// Cookie authentication (this was missing: SignInAsync needs it)
// ----------------------
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.AccessDeniedPath = "/Account/Login";
        o.ExpireTimeSpan = TimeSpan.FromDays(14);
        o.SlidingExpiration = true;
        o.Cookie.HttpOnly = true;
        o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        o.Cookie.SameSite = SameSiteMode.Lax;
    });
builder.Services.AddAuthorization();

// ----------------------
// Upload limits (ad videos are big)
// ----------------------
const long maxUpload = 100 * 1024 * 1024; // 100 MB
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = maxUpload);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = maxUpload);

// ----------------------
// Firebase Admin + Firestore (registered ONCE, injected everywhere)
// ----------------------
var firebasePath = Path.Combine(builder.Environment.ContentRootPath, "Config", "serviceAccountKey.json");

if (FirebaseApp.DefaultInstance == null)
{
    FirebaseApp.Create(new AppOptions { Credential = GoogleCredential.FromFile(firebasePath) });
}

builder.Services.AddSingleton(_ => new FirestoreDbBuilder
{
    ProjectId = "trust-adfb4",
    Credential = GoogleCredential.FromFile(firebasePath)
}.Build());

// ----------------------
// Your services
// ----------------------
builder.Services.AddSingleton<ScamDetectionService>();
builder.Services.AddSingleton<TrustScoreService>();
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
});
var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();   // must come BEFORE UseAuthorization
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Buyers}/{action=Explore}/{id?}");
app.MapHub<ChatHub>("/chathub");

app.Run();