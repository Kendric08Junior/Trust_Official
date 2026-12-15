namespace TRUST.Models
{
    public class FlashViewModel
    {
        public List<Ads> Ads { get; set; } = new();

        // ids of ads the logged-in user has liked / saved
        public HashSet<string> LikedIds { get; set; } = new();
        public HashSet<string> SavedIds { get; set; } = new();

        // ids of sellers who have the Verified badge
        public HashSet<string> VerifiedSellerIds { get; set; } = new();

        public bool IsLoggedIn { get; set; }
    }
}
