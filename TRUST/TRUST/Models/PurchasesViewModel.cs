namespace TRUST.Models
{
    public class PurchaseItem
    {
        public string AdId { get; set; } = "";
        public string Title { get; set; } = "";
        public string ImageUrl { get; set; } = "";
        public string SellerName { get; set; } = "";
        public double Price { get; set; }            // what it actually sold for (Rands)
        public DateTime? SoldAt { get; set; }        // South African time
        public bool CanViewAd { get; set; }          // false if the seller deleted the ad later
        public string ChatId { get; set; } = "";     // the chat with the seller about this ad
    }

    public class PurchasesViewModel
    {
        public List<PurchaseItem> Items { get; set; } = new();
        public double Total => Items.Sum(i => i.Price);
    }
}
