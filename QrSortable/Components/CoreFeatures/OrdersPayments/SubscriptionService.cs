namespace QrSortable.Components.CoreFeatures.OrdersPayments
{
    using Mollie.Api.Models.Payment.Response;
    using QrSortable.Components.CoreFeatures.Cloud;
    using QrSortable.Components.CoreFeatures.Cloud.BackendCommunication;
    using QrSortable.Components.CoreFeatures.DataManagement.Backend.Helper;
    using QrSortable.Components.CoreFeatures.DataManagement.General;
    using QrSortable.Components.CoreFeatures.DataManagement.General.Models;
    using QrSortable.Components.CoreFeatures.DataManagement.Models;
    using QrSortable.Components.CoreFeatures.OrdersPayments.Constants;
    using QrSortable.Components.PlatformUtils;
    using QrSortable.Components.UiFunctionality.Notification;

    public class SubscriptionService : ISubscriptionService
    {
        private readonly IMollieService _mollieService;
        private readonly IDatabaseManager _databaseManager;
        private readonly IToastService _toastService;
        private readonly IBackendCommunicationService _backendCommunicationService;
        private readonly ISharedMethodService _sharedMethodService;
        private readonly IConnectivityService _connectivityService;
        private readonly IBackendDatabaseHelper _backendDatabaseHelper;
        private readonly IGeneralInformationManager _generalInformationManager;

        private SubscriptionEntity? _subscription;

        public bool IsSubscribed => _subscription?.IsSubscribed ?? false;

        public SubscriptionService(IMollieService mollieService, IDatabaseManager databaseManager,
            IToastService toastService, IBackendCommunicationService backendCommunicationService,
            IConnectivityService connectivityService, IBackendDatabaseHelper backendDatabaseHelper,
           ISharedMethodService sharedMethodService, IGeneralInformationManager generalInformationManager)
        {
            _mollieService = mollieService;
            _databaseManager = databaseManager;
            _toastService = toastService;
            _backendCommunicationService = backendCommunicationService;
            _connectivityService = connectivityService;
            _backendDatabaseHelper = backendDatabaseHelper;
            _sharedMethodService = sharedMethodService;
            _generalInformationManager = generalInformationManager;
        }

        public async Task LoadAsync()
        {
            var list = await _databaseManager.GetListAsync<SubscriptionEntity>();

            _subscription = list?.FirstOrDefault();

            if (_subscription == null)
            {
                _subscription = new SubscriptionEntity
                {
                    IsSubscribed = false,
                    CreatedAt = DateTime.UtcNow,
                    CustomerId = string.Empty,
                    SubscriptionId = string.Empty,
                    Email = string.Empty
                };

            }
        }

        public async Task<PaymentResponse> CreateInitialSubscriptionPaymentAsync(
            string email, string currency, decimal amount)
        {
            return await _mollieService.CreatePaymentAsync(
                amount, currency, "Card", PaymentConstants.SubscriptionVmDeeplinkId, email);
        }

        public async Task FinalizeSubscriptionAsync(string email, string currency, decimal amount)
        {
            // Blank id must self-heal before any backend write; throws
            // visibly instead of writing an orphan subscription doc.
            await _generalInformationManager.EnsureMultiuserIdAsync();
            // Premium includes cloud/multiuser: backend toggle auto ON.
            await _generalInformationManager.UpdateIsBackendUsedAsync(true);

            if (_subscription?.IsSubscribed == true)
            {
                // Repair backend doc under the real id (upsert keyed by
                // CustomerId/MultiuserId) instead of skipping forever.
                Console.WriteLine(
                    "[SubscriptionService] Already subscribed locally, repairing backend subscription doc.");
                await UpdateDatabaseAndSubscriptionInBackendAsync(_subscription);
                return;
            }

            var subscription = await _mollieService.CreateSubscriptionAsync(
                amount, currency, email, "QrSortable Premium");

            _subscription ??= new SubscriptionEntity();

            _subscription.IsSubscribed = true;
            _subscription.CreatedAt = DateTime.UtcNow;
            _subscription.CustomerId = subscription.CustomerId ?? string.Empty;
            _subscription.SubscriptionId = subscription.Id ?? string.Empty;
            _subscription.Email = email ?? string.Empty;

            bool backendOk = _subscription.ID == 0
                ? await SaveToTheDatabaseAndSendToBackendAsync(_subscription)
                : await UpdateDatabaseAndSubscriptionInBackendAsync(_subscription);
            if (!backendOk)
                await _toastService.DisplayToast(
                    "Premium active. Cloud sync pending, will retry automatically.");

        }

        public async Task<PaymentResponse> GetPaymentStatusAsync(string paymentId)
        {
            return await _mollieService.GetPaymentStatusAsync(paymentId);
        }

        /// <summary>
        /// Upserts the local subscription (active or cancelled) to
        /// Firestore under the real MultiuserId. Called on startup,
        /// sync button and premium-active so a missing/orphan backend
        /// doc self-heals. Never silent: false = queued for retry.
        /// </summary>
        public async Task<bool> SyncSubscriptionToBackendAsync()
        {
            if (_subscription == null) await LoadAsync();
            if (_subscription == null ||
                (string.IsNullOrWhiteSpace(_subscription.CustomerId) &&
                 string.IsNullOrWhiteSpace(_subscription.Email)))
                return true; // nothing ever subscribed
            await _generalInformationManager.EnsureMultiuserIdAsync();
            if (_subscription.IsSubscribed)
                await _generalInformationManager.UpdateIsBackendUsedAsync(true);
            if (!await _connectivityService.CheckInternetConnectionAvailableAsync())
            {
                var dto = _backendDatabaseHelper.CreatDtoSubscriptionBackendData(_subscription, "true");
                _backendDatabaseHelper.SaveToTheBackendAsync(dto);
                return false;
            }
            return await _backendCommunicationService.UpdateAsync(_subscription);
        }

        public async Task CancelSubscriptionAsync()
        {
            if (_subscription == null)
                await LoadAsync();

            if (_subscription == null) { return; }

            if (!string.IsNullOrWhiteSpace(_subscription.CustomerId) &&
                !string.IsNullOrWhiteSpace(_subscription.SubscriptionId))
            {
                await _mollieService.CancelSubscriptionAsync(_subscription.CustomerId, _subscription.SubscriptionId);
            }

            _subscription.IsSubscribed = false;

            if (!await UpdateDatabaseAndSubscriptionInBackendAsync(_subscription))
                await _toastService.DisplayToast(
                    "Subscription cancelled. Cloud update pending, will retry automatically.");
        }

        private async Task<bool> SaveToTheDatabaseAndSendToBackendAsync(DatabaseEntry backendData)
        {
            _databaseManager.BeginTransaction();
            var addedItem = await _databaseManager.AddAsync(backendData);
            if (addedItem != null)
            {
                _databaseManager.CommitTransaction();

                if (!await _connectivityService.CheckInternetConnectionAvailableAsync())
                {
                    var dto = _backendDatabaseHelper.CreatDtoSubscriptionBackendData(backendData, "false");
                    _backendDatabaseHelper.SaveToTheBackendAsync(dto);
                    return false; // queued for retry
                }
                return await _backendCommunicationService.InsertAsync(backendData);
            }
            _databaseManager.Rollback();
            return false;
        }

        private async Task<bool> UpdateDatabaseAndSubscriptionInBackendAsync(DatabaseEntry backendData)
        {
            var updatedItem = await _databaseManager.UpdateAsync(backendData);

            if (updatedItem != null) 
            {
                if (!await _connectivityService.CheckInternetConnectionAvailableAsync())
                {
                    var dto = _backendDatabaseHelper.CreatDtoSubscriptionBackendData(backendData, "true");
                    _backendDatabaseHelper.SaveToTheBackendAsync(dto);
                    return false; // queued for retry
                }
                return await _backendCommunicationService.UpdateAsync(backendData);
            }
            // Local row missing (e.g. never saved): still upsert backend.
            return await _backendCommunicationService.UpdateAsync(backendData);
        }
    }
}