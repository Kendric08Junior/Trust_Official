namespace TRUST.Helpers
{
    public static class SaLocations
    {
        // Every province ends with "Other area" so someone in a small place isn't blocked.
        // Add more towns to any list whenever you like.
        public static readonly Dictionary<string, string[]> ByProvince = new()
        {
            ["Gauteng"] = new[] {
                "Alberton", "Alexandra", "Atteridgeville", "Bedfordview", "Benoni", "Boksburg", "Brakpan",
                "Carletonville", "Centurion", "Edenvale", "Evaton", "Fourways", "Germiston", "Johannesburg",
                "Katlehong", "Kempton Park", "Krugersdorp", "Mamelodi", "Midrand", "Nigel", "Pretoria",
                "Randburg", "Randfontein", "Roodepoort", "Sandton", "Sebokeng", "Soshanguve", "Soweto",
                "Springs", "Tembisa", "Thokoza", "Vanderbijlpark", "Vereeniging", "Vosloorus", "Westonaria",
                "Other area" },
            ["Western Cape"] = new[] {
                "Bellville", "Beaufort West", "Cape Town", "George", "Hermanus", "Khayelitsha", "Knysna",
                "Malmesbury", "Mitchells Plain", "Mossel Bay", "Oudtshoorn", "Paarl", "Somerset West",
                "Stellenbosch", "Worcester", "Other area" },
            ["KwaZulu-Natal"] = new[] {
                "Ballito", "Chatsworth", "Durban", "Empangeni", "Estcourt", "Ladysmith", "Newcastle",
                "Pietermaritzburg", "Pinetown", "Port Shepstone", "Richards Bay", "Umhlanga", "Umlazi",
                "Vryheid", "Other area" },
            ["Eastern Cape"] = new[] {
                "Butterworth", "East London", "Gqeberha", "Graaff-Reinet", "Jeffreys Bay", "Kariega",
                "Makhanda", "Mthatha", "Qonce", "Queenstown", "Other area" },
            ["Free State"] = new[] {
                "Bethlehem", "Bloemfontein", "Harrismith", "Kroonstad", "Parys", "Phuthaditjhaba",
                "Sasolburg", "Virginia", "Welkom", "Other area" },
            ["Limpopo"] = new[] {
                "Bela-Bela", "Giyani", "Lephalale", "Mokopane", "Musina", "Phalaborwa", "Polokwane",
                "Thohoyandou", "Tzaneen", "Other area" },
            ["Mpumalanga"] = new[] {
                "Barberton", "eMalahleni (Witbank)", "Ermelo", "KwaMhlanga", "Malelane", "Mbombela (Nelspruit)",
                "Middelburg", "Piet Retief", "Secunda", "Standerton", "Other area" },
            ["North West"] = new[] {
                "Brits", "Hartbeespoort", "Klerksdorp", "Lichtenburg", "Mahikeng", "Mogwase",
                "Potchefstroom", "Rustenburg", "Vryburg", "Other area" },
            ["Northern Cape"] = new[] {
                "Calvinia", "De Aar", "Kathu", "Kimberley", "Kuruman", "Springbok", "Upington", "Other area" }
        };

        // Accepts only "Town, Province" where both are on the list.
        public static bool IsValid(string? location)
        {
            if (string.IsNullOrWhiteSpace(location)) return false;

            var i = location.LastIndexOf(", ");
            if (i < 0) return false;

            var town = location[..i];
            var province = location[(i + 2)..];

            return ByProvince.TryGetValue(province, out var towns) && towns.Contains(town);
        }
    }
}