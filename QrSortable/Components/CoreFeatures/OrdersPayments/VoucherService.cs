namespace QrSortable.Components.CoreFeatures.OrdersPayments
{
    using System.Net.Http;
    using System.Text;
    using System.Text.Json;

    public sealed record VoucherResult(bool Valid, string Code, decimal DiscountEur, string Reason);

    /// <summary>
    /// Ready voucher client. Client NEVER decides a discount: only a server
    /// response can make Valid=true. No production voucher endpoint exists
    /// yet (website voucher is also disabled in production), so EndpointUrl
    /// stays empty and every check returns reason "unavailable" with zero
    /// discount. When the hardened server endpoint is enabled, set the URL
    /// here; the server re-prices from its own catalog and decides %.
    /// </summary>
    public static class VoucherService
    {
        public const string EndpointUrl = "";
        public static bool Enabled => !string.IsNullOrWhiteSpace(EndpointUrl);

        public static string Normalize(string raw) =>
            new string((raw ?? string.Empty).Trim().ToUpperInvariant()
                .Where(c => char.IsLetterOrDigit(c) || c == '-').Take(32).ToArray());

        public static VoucherResult ParseResponse(string json, string code, decimal subtotalEur)
        {
            VoucherResult Fail(string r) => new(false, code, 0m, r);
            try
            {
                using var doc = JsonDocument.Parse(json ?? "");
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return Fail("invalid");
                bool valid = root.TryGetProperty("valid", out var v) && v.ValueKind == JsonValueKind.True;
                string reason = root.TryGetProperty("reason", out var rs) && rs.ValueKind == JsonValueKind.String
                    ? rs.GetString() ?? "invalid" : "invalid";
                if (!valid) return Fail(reason);
                decimal discount = root.TryGetProperty("discountEur", out var d) && d.TryGetDecimal(out var dv) ? dv : 0m;
                if (discount <= 0m || subtotalEur <= 0m) return Fail("invalid");
                discount = Math.Min(discount, subtotalEur);
                return new VoucherResult(true, code, Math.Round(discount, 2), string.Empty);
            }
            catch { return Fail("invalid"); }
        }

        public static async Task<VoucherResult> ValidateAsync(
            string rawCode, string productId, int quantity, decimal subtotalEur,
            HttpMessageHandler handler = null)
        {
            string code = Normalize(rawCode);
            if (string.IsNullOrWhiteSpace(code)) return new(false, code, 0m, "invalid");
            if (!Enabled && handler == null) return new(false, code, 0m, "unavailable");
            try
            {
                using var http = handler == null ? new HttpClient() : new HttpClient(handler);
                http.Timeout = TimeSpan.FromSeconds(15);
                string body = JsonSerializer.Serialize(new
                {
                    action = "validateVoucher",
                    voucherCode = code,
                    items = new[] { new { id = productId ?? string.Empty, quantity = Math.Max(1, quantity) } }
                });
                using var content = new StringContent(body, Encoding.UTF8, "text/plain");
                using var res = await http.PostAsync(EndpointUrl, content);
                if (!res.IsSuccessStatusCode) return new(false, code, 0m, "unavailable");
                return ParseResponse(await res.Content.ReadAsStringAsync(), code, subtotalEur);
            }
            catch { return new(false, code, 0m, "unavailable"); }
        }
    }
}
