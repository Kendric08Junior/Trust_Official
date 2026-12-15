namespace TRUST.Models
{
    public class AdDetailsViewModel
    {
        public Ads Ad { get; set; } = new();

        public string SellerPhoto { get; set; } = "/image/user.png";
        public bool SellerVerified { get; set; }
        public DateTime? MemberSince { get; set; }

        public bool IsOwner { get; set; }
        public bool IsLoggedIn { get; set; }
        public bool IsSaved { get; set; }
    }
}