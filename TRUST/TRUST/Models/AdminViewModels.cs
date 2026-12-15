namespace TRUST.Models
{
    public class ReportDto
    {
        public string Reason { get; set; } = "";
        public string Details { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }
    public class UserListItem
    {
        public string Uid { get; set; } = "";
        public string Name { get; set; } = "";
        public string Email { get; set; } = "";
        public string Location { get; set; } = "";
        public bool IsVerified { get; set; }
        public bool IsAdmin { get; set; }
        public string ProfilePhotoUrl { get; set; } = "/image/user.png";
    }

    public class UsersViewModel
    {
        public List<UserListItem> Items { get; set; } = new();
        public string? Search { get; set; }
        public int PendingVerifications { get; set; }
    }

    public class EditUserViewModel
    {
        public string Uid { get; set; } = "";
        public string Email { get; set; } = "";   // shown, not editable

        [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(60)]
        public string FirstName { get; set; } = "";

        [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(60)]
        public string LastName { get; set; } = "";

        [System.ComponentModel.DataAnnotations.StringLength(100)]
        public string Location { get; set; } = "";

        public bool IsVerified { get; set; }
    }
    public class ReportedAdItem
    {
        public Ads Ad { get; set; } = new();
        public List<ReportDto> Reports { get; set; } = new();
    }

    public class AdminViewModel
    {
        public List<ReportedAdItem> Items { get; set; } = new();

        public int OpenReports { get; set; }
        public int UnderReview { get; set; }
        public int ActiveAds { get; set; }
        public int TotalAds { get; set; }
        public int PendingVerifications { get; set; }
    }

    public class VerificationItem
    {
        public string Uid { get; set; } = "";
        public string Name { get; set; } = "";
        public string Email { get; set; } = "";
        public string Location { get; set; } = "";
        public string IdType { get; set; } = "";
        public string ProfilePhotoUrl { get; set; } = "/image/user.png";
        public DateTime? CreatedAt { get; set; }
        public bool HasSelfie { get; set; }
        public bool HasIdDocument { get; set; }
    }

    public class VerificationsViewModel
    {
        public List<VerificationItem> Items { get; set; } = new();
    }
}
