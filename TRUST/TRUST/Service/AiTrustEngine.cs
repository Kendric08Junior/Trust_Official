namespace TRUST.Services
{
    public static class AiTrustEngine
    {
        public static int CalculateTrustScore(
            bool isVerified,
            double faceMatch,
            int transactions,
            bool twoFactor,
            double sellerRating)
        {
            double score = 0;

            // 🛡 Verification weight (30)
            if (isVerified)
                score += 30;

            // 🤖 Face match weight (25)
            score += Math.Min(faceMatch, 100) * 0.25;

            // 📊 Activity weight (15)
            score += Math.Min(transactions, 50) * 0.3;

            // 🔐 Security weight (15)
            if (twoFactor)
                score += 15;

            // ⭐ Seller rating weight (15)
            score += (sellerRating / 5.0) * 15;

            return (int)Math.Round(Math.Min(score, 100));
        }
    }
}