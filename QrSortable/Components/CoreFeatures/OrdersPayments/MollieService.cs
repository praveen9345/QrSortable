namespace QrSortable.Components.CoreFeatures.OrdersPayments
{
    using Mollie.Api.Client;
    using Mollie.Api.Models;
    using Mollie.Api.Models.Customer.Request;
    using Mollie.Api.Models.Payment;
    using Mollie.Api.Models.Payment.Request;
    using Mollie.Api.Models.Payment.Response;
    using Mollie.Api.Models.Subscription.Request;
    using Mollie.Api.Models.Subscription.Response;
    using QrSortable.Components.CoreFeatures.OrdersPayments.Constants;
    using System.Globalization;
    using System.Reflection;

    public class MollieService : IMollieService
    {
        // Lazy: constructing this service (via SubscriptionService at
        // startup) must never crash the app for existing users if a
        // build is missing its key; only payment use may fail.
        private PaymentClient _paymentClientBacking;
        private CustomerClient _customerClientBacking;
        private SubscriptionClient _subscriptionClientBacking;
        private MandateClient _mandateClientBacking;
        private PaymentClient _paymentClient => _paymentClientBacking ??= new PaymentClient(RequireKey());
        private CustomerClient _customerClient => _customerClientBacking ??= new CustomerClient(RequireKey());
        private SubscriptionClient _subscriptionClient => _subscriptionClientBacking ??= new SubscriptionClient(RequireKey());
        private MandateClient _mandateClient => _mandateClientBacking ??= new MandateClient(RequireKey());
        private static string RequireKey()
        {
            if (string.IsNullOrWhiteSpace(MOLLIE_API_KEY))
                throw new InvalidOperationException("Mollie API key not configured for this build.");
            if (MOLLIE_TEST_MODE && !MOLLIE_API_KEY.StartsWith("test_", StringComparison.Ordinal))
                throw new InvalidOperationException("TEST MODE build requires a Mollie test_ key; live key rejected.");
            if (!MOLLIE_TEST_MODE && MOLLIE_API_KEY.StartsWith("test_", StringComparison.Ordinal))
                throw new InvalidOperationException("Production build must not use a Mollie test_ key.");
            return MOLLIE_API_KEY;
        }

        // Key injected at build time via -p:MollieApiKey=... (CI secret), never committed.
        // Test builds pass -p:MollieTestMode=true + test_ key; live_ keys rejected there.
        private static string GetAssemblyMetadata(string key) =>
            typeof(MollieService).Assembly.GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == key)?.Value ?? string.Empty;
        private static readonly string MOLLIE_API_KEY = GetAssemblyMetadata("MollieApiKey");
        private static readonly bool MOLLIE_TEST_MODE =
            string.Equals(GetAssemblyMetadata("MollieTestMode"), "true", StringComparison.OrdinalIgnoreCase);

        public MollieService() { }

        // --------------- One-time Payment ----------------
        public async Task<PaymentResponse> CreatePaymentAsync(decimal amount, string currency, string paymentMethod, string description, string customerEmail = null)
        {
            string customerId = null;
            if (!string.IsNullOrWhiteSpace(customerEmail))
                customerId = await GetOrCreateCustomerIdAsync(customerEmail);


            string? deeplinkId = null;

            if (description == PaymentConstants.PaymentShipmentVmDeeplinkId) 
            {
                deeplinkId = PaymentConstants.PaymentShipmentVmDeeplinkId;
            }
            else if (description == PaymentConstants.SubscriptionVmDeeplinkId)
            {
                deeplinkId = PaymentConstants.SubscriptionVmDeeplinkId;
            }
            

            var paymentRequest = new PaymentRequest
            {
                Amount = new Amount(GetMollieCurrencyType(currency), ToMollieAmount(amount)),
                Description = description,
                RedirectUrl = $"https://www.qrsortable.com/mollie-return?id={deeplinkId}",
                Method = GetMolliePaymentMethodType(paymentMethod),
                CustomerId = customerId,
                SequenceType = SequenceType.First
            };

            return await _paymentClient.CreatePaymentAsync(paymentRequest);
        }


        // --------------- Subscription ----------------
        public async Task<SubscriptionResponse> CreateSubscriptionAsync(
         decimal amount,string currency,string customerEmail,string description)
        {
            if (string.IsNullOrWhiteSpace(customerEmail))
                throw new ArgumentException("Customer email required.");

            var customerId = await GetOrCreateCustomerIdAsync(customerEmail);

            // ✅ Check for an existing active subscription first
            var existingSubscription = await GetActiveSubscriptionAsync(customerId);
            if (existingSubscription != null)
            {
                Console.WriteLine(
                    $"[MollieService] Subscription already exists: {existingSubscription.Id}");
                return existingSubscription;
            }

            // OPTIONAL: verify valid mandate exists
            bool hasMandate = await HasValidMandateAsync(customerId);

            if (!hasMandate)
                throw new Exception(
                    "No valid mandate found. Initial payment must be completed first.");

            var request = new SubscriptionRequest
            {
                Amount = new Amount(GetMollieCurrencyType(currency),
                ToMollieAmount(amount)),
                Interval = "1 month",
                Description = description,
                StartDate = DateTime.UtcNow.Date
            };

            return await _subscriptionClient.CreateSubscriptionAsync(customerId, request);
        }


        public async Task<PaymentResponse> GetPaymentStatusAsync(string paymentId)
        {
            return await _paymentClient.GetPaymentAsync(paymentId);
        }

        // ---------------- Subscription Management ----------------
        public async Task CancelSubscriptionAsync(string customerId, string subscriptionId)
        {
            if (string.IsNullOrWhiteSpace(customerId))
                throw new ArgumentException("Customer ID is required.");

            if (string.IsNullOrWhiteSpace(subscriptionId))
                throw new ArgumentException("Subscription ID is required.");

            // Cancel subscription (returns void)
            await _subscriptionClient.CancelSubscriptionAsync(customerId, subscriptionId);
        }

        // ---------------- Helper Methods ----------------

        private async Task<string> GetOrCreateCustomerIdAsync(string email)
        {
            var customerList = await _customerClient.GetCustomerListAsync();

            var existingCustomer = customerList.Items
                .FirstOrDefault(c =>
                    c.Email.Equals(email, StringComparison.OrdinalIgnoreCase));

            if (existingCustomer != null)
                return existingCustomer.Id;

            var newCustomer = await _customerClient.CreateCustomerAsync(
                new CustomerRequest
                {
                    Email = email
                });

            return newCustomer.Id;
        }


        private string GetMolliePaymentMethodType(string paymentMethod)
        {
            return paymentMethod switch
            {
                "Card" => PaymentMethod.CreditCard,
                "ApplePay" => PaymentMethod.ApplePay,
                "PayPal" => PaymentMethod.PayPal,
                _ => ""
            };
        }

        private string GetMollieCurrencyType(string currency)
        {
            return currency switch
            {
                "Euro(€)" => "EUR",
                "USD($)" => "USD",
                "Australian dollar" => "AUD",
                "Canadian dollar" => "CAD",
                "Swiss franc" => "CHF",
                "GBP(£)" => "GBP", //british pound
                _ => "EUR"
            };
        }

        private string ToMollieAmount(decimal amount)
        {
            // Check how many decimal places the value has
            int[] bits = decimal.GetBits(amount);
            int decimalPlaces = (bits[3] >> 16) & 31;

            if (decimalPlaces == 2)
            {
                // Already 2 decimals → just format safely for Mollie
                return amount.ToString("0.00", CultureInfo.InvariantCulture);
            }

            // Not 2 decimals → round and format
            amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);

            return amount.ToString("0.00", CultureInfo.InvariantCulture);
        }

        private async Task<bool> HasValidMandateAsync(string customerId)
        {
            var mandates =
                await _mandateClient.GetMandateListAsync(customerId);

            return mandates.Items.Any(m => m.Status == "valid");
        }

        private async Task<SubscriptionResponse?> GetActiveSubscriptionAsync(string customerId)
        {
            try
            {
                var subscriptions = await _subscriptionClient.GetSubscriptionListAsync(customerId);
                return subscriptions?.Items?
                    .FirstOrDefault(s => s.Status == "active" || s.Status == "pending");
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"[MollieService] GetActiveSubscriptionAsync failed: {ex}");
                return null;
            }
        }
    }
}