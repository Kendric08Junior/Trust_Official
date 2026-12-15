namespace TRUST.Models
{
    public class AccountViewModel
    {
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";

        // profile details shown on the Account page
        public string ProfileImageUrl { get; set; } = "/image/user.png";
        public string Bio { get; set; } = "";
        public string Location { get; set; } = "";
        public string Role { get; set; } = "Buyer";
       // public string IdType { get; set; } = "";          // SA_ID, Passport or None
        public DateTime? MemberSince { get; set; }

        // identity verification: Pending, Approved or Rejected
        public string VerificationStatus { get; set; } = "Pending";
        public string RejectionReason { get; set; } = "";

        public bool IsVerified { get; set; }

        // inputs for the trust score
        public double FaceMatchScore { get; set; }   // 0 to 100
        public int TotalTransactions { get; set; }
        public bool TwoFactorEnabled { get; set; }
        public double SellerRating { get; set; }     // 0 to 5

        // final score, worked out by AiTrustEngine
        public int TrustScore { get; set; }

        public decimal WalletBalance { get; set; }
    }
}
