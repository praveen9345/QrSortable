namespace QrSortable.Components.CoreFeatures.CodeGenerator
{
    using System.Net.Http;
    using System.Text.Json;

    public sealed record AppReview(string Name, string Product, double Rating, string Comment, string Date)
    {
        public string Stars => new string('★', (int)Math.Round(Math.Clamp(Rating, 0, 5)));
    }

    /// <summary>
    /// In-app reviews from the public website proxy
    /// https://www.qrsortable.com/api/reviews which strips reviewer email
    /// server-side. This parser also drops any email field defensively and
    /// never displays it. Fail-closed: any error returns an empty list.
    /// </summary>
    public static class ReviewsService
    {
        public const string ReviewsUrl = "https://www.qrsortable.com/api/reviews";
        public const string GuideUrl = "https://www.qrsortable.com/features/qr-code-generator-storage";

        private static string Cap(JsonElement e, string name, int max)
        {
            if (!e.TryGetProperty(name, out var v)) return string.Empty;
            string s = v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" :
                       v.ValueKind == JsonValueKind.Number ? v.GetRawText() : "";
            s = s.Trim();
            return s.Length <= max ? s : s.Substring(0, max);
        }

        public static List<AppReview> ParseReviews(string json)
        {
            var list = new List<AppReview>();
            try
            {
                using var doc = JsonDocument.Parse(json ?? "");
                if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
                foreach (var e in doc.RootElement.EnumerateArray().Take(1000))
                {
                    if (e.ValueKind != JsonValueKind.Object) continue;
                    string name = Cap(e, "name", 80);
                    string product = Cap(e, "product", 160);
                    string comment = Cap(e, "comment", 1000);
                    string date = Cap(e, "date", 40);
                    if (string.IsNullOrWhiteSpace(date)) date = Cap(e, "timestamp", 40);
                    double rating = e.TryGetProperty("rating", out var r) && r.TryGetDouble(out var rv)
                        ? Math.Clamp(rv, 0, 5) : 0;
                    if (string.IsNullOrWhiteSpace(product)) continue;
                    if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(comment)) continue;
                    // email field intentionally never read or stored.
                    list.Add(new AppReview(name, product, rating, comment, date));
                }
            }
            catch { return new List<AppReview>(); }
            return list;
        }

        public static async Task<List<AppReview>> FetchAsync(HttpMessageHandler handler = null)
        {
            try
            {
                using var http = handler == null ? new HttpClient() : new HttpClient(handler);
                http.Timeout = TimeSpan.FromSeconds(15);
                string json = await http.GetStringAsync(ReviewsUrl);
                return ParseReviews(json);
            }
            catch { return new List<AppReview>(); }
        }
    }
}
