using TRUST.Models;

namespace TRUST.Services
{
    public class TrustScoreService
    {
        public TrustScore CalculateScore(TrustScore data)
        {
            int score = 0;

            if (data.EmailVerified)
                score += 10;

            if (data.PhoneVerified)
                score += 20;

            if (data.IdUploaded)
                score += 20;

            if (data.SelfieUploaded)
                score += 10;

            if (data.FaceMatchScore >= 90)
                score += 30;

            if (data.LocationVerified)
                score += 10;

            if (data.AccountAgeDays > 30)
                score += 10;

            data.TrustPoints = score;

            // Flag suspicious accounts
            if (data.MessagesSentToday > 20)
                data.IsFlagged = true;

            if (data.ListingsCreated > 10)
                data.IsFlagged = true;

            if (data.FaceMatchScore < 50)
                data.IsFlagged = true;

            return data;
        }
    }
}
