namespace TRUST.Helpers
{
    public static class IdValidator
    {
        public static bool IsValidSouthAfricanId(string id)
        {
            if (id.Length != 13 || !id.All(char.IsDigit))
                return false;

            int sum = 0;
            for (int i = 0; i < 12; i++)
            {
                int digit = int.Parse(id[i].ToString());

                if (i % 2 == 0)
                    sum += digit;
                else
                {
                    int temp = digit * 2;
                    sum += temp > 9 ? temp - 9 : temp;
                }
            }

            int checkDigit = (10 - (sum % 10)) % 10;

            return checkDigit == int.Parse(id[12].ToString());
        }
    }
}