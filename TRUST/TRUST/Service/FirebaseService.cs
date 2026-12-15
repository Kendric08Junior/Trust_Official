using Newtonsoft.Json;
using System.Text;
using System.Text.Json.Serialization;

namespace TRUST.Services
{
    public class FirebaseService
    {
        private readonly string _databaseUrl =
            "https://YOUR-PROJECT-ID-default-rtdb.firebaseio.com/";

        private readonly HttpClient _http;

        public FirebaseService(HttpClient http)
        {
            _http = http;
        }

        // ✅ CREATE TICKET
        public async Task CreateSupportTicketAsync(object data)
        {
            var json = JsonConvert.SerializeObject(data);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            await _http.PostAsync($"{_databaseUrl}/SupportTickets.json", content);
        }

        // ✅ GET USER TICKETS
        public async Task<string> GetTicketsAsync()
        {
            return await _http.GetStringAsync($"{_databaseUrl}/SupportTickets.json");
        }
    }
}