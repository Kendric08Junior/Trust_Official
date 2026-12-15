using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TRUST.Controllers
{
    [Authorize]
    public class CallController : Controller
    {
        private readonly IConfiguration _config;

        public CallController(IConfiguration config)
        {
            _config = config;
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult IceServers()
        {
            var servers = _config.GetSection("Calls:IceServers").Get<List<IceServerDto>>();

            if (servers == null || servers.Count == 0)
            {
                servers = new List<IceServerDto>
                {
                    new IceServerDto
                    {
                        Urls = new List<string>
                        {
                            "stun:stun.l.google.com:19302",
                            "stun:stun1.l.google.com:19302"
                        }
                    }
                };
            }

            return Json(servers);
        }
    }

    public class IceServerDto
    {
        public List<string> Urls { get; set; } = new();
        public string? Username { get; set; }
        public string? Credential { get; set; }
    }
}