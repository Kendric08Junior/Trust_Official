using Microsoft.AspNetCore.Mvc;
using Google.Cloud.Firestore;

namespace TRUST.Controllers
{
    [ApiController]
    [Route("Security")]
    public class SecurityController : Controller
    {
        private readonly FirestoreDb _firestore;

        public SecurityController(FirestoreDb firestore)
        {
            _firestore = firestore;
        }

        [HttpPost("SaveFingerprint")]
        public async Task<IActionResult> SaveFingerprint([FromBody] dynamic data)
        {
            string fingerprint = data.fingerprint;

            string userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

            if (userId == null)
                return Unauthorized();

            await _firestore.Collection("device_fingerprints")
                .Document(userId)
                .SetAsync(new
                {
                    Fingerprint = fingerprint,
                    Created = DateTime.UtcNow
                });

            return Ok();
        }
    }
}
