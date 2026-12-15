using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace TRUST.Filters
{
    // Put [RequireVerifiedEmail] on an action to make people confirm their email first.
    //  - guests are left alone (use [Authorize] to send them to the login page)
    //  - admins are never blocked
    //  - set "Security:RequireVerifiedEmail" to false in your settings to switch this off
    //    while testing with made-up email addresses
    public class RequireVerifiedEmailAttribute : ActionFilterAttribute
    {
        public override void OnActionExecuting(ActionExecutingContext context)
        {
            var config = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
            if (!config.GetValue("Security:RequireVerifiedEmail", true)) return;

            var user = context.HttpContext.User;
            if (user.Identity?.IsAuthenticated != true) return;
            if (user.IsInRole("Admin")) return;
            if (user.FindFirst("emailVerified")?.Value == "true") return;

            context.Result = new RedirectToActionResult("VerifyEmail", "Account", new { needed = true });
        }
    }
}
