namespace TRUST.Services
{
    public class ScamDetectionService
    {
        private static readonly string[] ScamKeywords =
        {
            "send deposit",
            "deposit first",
            "gift card",
            "western union",
            "i am overseas",
            "shipping company",
            "pay before meeting",
            "whatsapp me",
            "bank transfer first"
        };

        public bool IsScamMessage(string message)
        {
            message = message.ToLower();

            foreach (var keyword in ScamKeywords)
            {
                if (message.Contains(keyword))
                    return true;
            }

            return false;
        }
    }
}
