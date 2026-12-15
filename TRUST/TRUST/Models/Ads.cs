using Google.Cloud.Firestore;

namespace TRUST.Models
{
    [FirestoreData]
    public class Ads
    {
        [FirestoreDocumentId]
        public string Id { get; set; } = "";

        [FirestoreProperty] public string SellerId { get; set; } = "";
        [FirestoreProperty] public string SellerName { get; set; } = "";
        [FirestoreProperty] public int Likes { get; set; }
        [FirestoreProperty] public string Title { get; set; } = "";
        [FirestoreProperty] public string Description { get; set; } = "";
        [FirestoreProperty] public int Comments { get; set; }

        [FirestoreProperty] public string Category { get; set; } = "";
        [FirestoreProperty] public string DeviceType { get; set; } = "";
        [FirestoreProperty] public string Brand { get; set; } = "";
        [FirestoreProperty] public string Condition { get; set; } = "";

        // Firestore has no decimal type, so price is stored as double (Rands)
        [FirestoreProperty] public double Price { get; set; }

        [FirestoreProperty] public string Province { get; set; } = "";
        [FirestoreProperty] public string Location { get; set; } = "";

        [FirestoreProperty] public List<string> ImageUrls { get; set; } = new();
        [FirestoreProperty] public List<string> VideoUrls { get; set; } = new();

        // Active, Pending, Sold, Removed
        [FirestoreProperty] public string Status { get; set; } = "Active";
        [FirestoreProperty] public int Views { get; set; }

        [FirestoreProperty] public DateTime CreatedAt { get; set; } = DateTime.UtcNow;


        // filled in when the seller marks the ad as sold
        [FirestoreProperty] public string BuyerId { get; set; } = "";
        [FirestoreProperty] public string BuyerName { get; set; } = "";
        [FirestoreProperty] public double? SoldPrice { get; set; }   // what it actually sold for (Rands)
        [FirestoreProperty] public DateTime? SoldAt { get; set; }
    }
}
