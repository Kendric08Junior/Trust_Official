namespace TRUST.Models
{
    public class ExploreViewModel
    {
        public List<Ads> Ads { get; set; } = new();

        // current filter values (so the form remembers them)
        public string? Q { get; set; }
        public string? DeviceType { get; set; }
        public string? Location { get; set; }
        public string? Brand { get; set; }
        public string? Condition { get; set; }
        public string? MinPrice { get; set; }
        public string? MaxPrice { get; set; }
        public bool VerifiedOnly { get; set; }
        public string Sort { get; set; } = "newest";

        // ids of sellers who have the Verified badge
        public HashSet<string> VerifiedSellerIds { get; set; } = new();

        // paging
        public int Page { get; set; } = 1;
        public int TotalPages { get; set; } = 1;
        public int TotalCount { get; set; }

        public bool HasFilters =>
            !string.IsNullOrWhiteSpace(Q) || !string.IsNullOrWhiteSpace(DeviceType) ||
            !string.IsNullOrWhiteSpace(Location) || !string.IsNullOrWhiteSpace(Brand) ||
            !string.IsNullOrWhiteSpace(Condition) || !string.IsNullOrWhiteSpace(MinPrice) ||
            !string.IsNullOrWhiteSpace(MaxPrice) || VerifiedOnly;
    }
}
