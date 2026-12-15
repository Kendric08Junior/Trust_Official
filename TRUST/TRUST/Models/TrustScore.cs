namespace TRUST.Models
{
    public class TrustScore
    {
        public string UserId { get; set; }

        public bool EmailVerified { get; set; }

        public bool PhoneVerified { get; set; }

        public bool IdUploaded { get; set; }

        public bool SelfieUploaded { get; set; }

        public double FaceMatchScore { get; set; }

        public bool LocationVerified { get; set; }

        public int AccountAgeDays { get; set; }

        public int ListingsCreated { get; set; }

        public int MessagesSentToday { get; set; }

        public int TrustPoints { get; set; }

        public bool IsFlagged { get; set; }
    }
}
