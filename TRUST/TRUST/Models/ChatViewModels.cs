namespace TRUST.Models
{
    public class ConversationItem
    {
        public string Id { get; set; } = "";
        public string OtherName { get; set; } = "";
        public string AdTitle { get; set; } = "";
        public string LastMessage { get; set; } = "";
        public DateTime LastUpdated { get; set; }
        public int Unread { get; set; }
        public string OtherPhoto { get; set; } = "/images/user.png";
    }

    public class ChatMessageDto
    {
        public string SenderId { get; set; } = "";
        public string Text { get; set; } = "";
        public bool Flagged { get; set; }
        public DateTime SentAt { get; set; }
    }

    public class ChatIndexViewModel
    {
        public string CurrentUserId { get; set; } = "";
        public List<ConversationItem> Conversations { get; set; } = new();

        public string? SelectedId { get; set; }
        public string SelectedName { get; set; } = "";
        public string SelectedAdTitle { get; set; } = "";
        public string SelectedAdId { get; set; } = "";
        public List<ChatMessageDto> Messages { get; set; } = new();
        public Dictionary<string, string> Photos { get; set; } = new();
        public string SelectedPhoto { get; set; } = "/images/user.png";
        public bool IBlockedThem { get; set; }
        public bool TheyBlockedMe { get; set; }
        public string SelectedOtherId { get; set; } = "";
        public double SelectedRatingAvg { get; set; }
        public int SelectedRatingCount { get; set; }
        public bool IReviewed { get; set; }
    }
}