using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TRUST.Models;
using TRUST.Services;

namespace TRUST.Controllers
{
  
    public class SafetyController : Controller
    {
        private readonly ScamAnalyzer _analyzer;

        public SafetyController(ScamAnalyzer analyzer) => _analyzer = analyzer;

        [HttpGet]
        public IActionResult Index() => View(new SafetyCheckerViewModel());

        [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("check")]
        public IActionResult Index(SafetyCheckerViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            // Guests can paste, but must log in or sign up to see the result
            if (!(User.Identity?.IsAuthenticated ?? false))
            {
                model.RequiresLogin = true;
                model.Result = null;
                return View(model);
            }

            if (!string.IsNullOrWhiteSpace(model.Text))
                model.Result = _analyzer.Analyze(model.Text);

            return View(model);
        }

        public IActionResult BeenScammed() => View();

        public IActionResult Resources() => View();
    }
}