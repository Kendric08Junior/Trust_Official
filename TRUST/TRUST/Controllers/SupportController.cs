using Microsoft.AspNetCore.Mvc;

namespace TRUST.Controllers
{
    public class SupportController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
