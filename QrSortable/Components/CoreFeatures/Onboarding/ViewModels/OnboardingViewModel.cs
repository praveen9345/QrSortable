namespace QrSortable.Components.CoreFeatures.Onboarding.ViewModels
{
    using CommunityToolkit.Mvvm.ComponentModel;
    using CommunityToolkit.Mvvm.Input;
    using QrSortable.Components.CoreFeatures.Cloud.BackendCommunication;
    using QrSortable.Components.CoreFeatures.DataManagement.Backend;
    using QrSortable.Components.CoreFeatures.DataManagement.General;
    using QrSortable.Components.CoreFeatures.DataManagement.General.Models;
    using QrSortable.Components.CoreFeatures.OrdersPayments.Views;
    using QrSortable.Components.UiFunctionality.Localization;
    using QrSortable.Components.UiFunctionality.Navigation.ViewModels;
    using QrSortable.Components.UiFunctionality.Navigation.Views;
    using QrSortable.Components.UiFunctionality.Notification;
    using System.Threading.Tasks;


    /// <summary>
    ///     The view model of the OnboardingViewModel screen.
    /// </summary>
    public partial class OnboardingViewModel : BaseViewModel<bool>
    {
        private readonly IGeneralInformationManager _generalInformationManager;
        private readonly IToastService _toastService;
        private readonly IBackendCommunicationService _backendCommunicationService;
        private readonly IGeneralDatabaseSynchronizationManager _generalDatabaseSynchronizationManager;
        private readonly IDatabaseManager _databaseManager;
        private readonly IBackendDatabaseManager _backendDatabaseManager;

        private bool _displayOnce;

        /// <summary>
        ///     Initializes a new instance of the <see cref="OnboardingViewModel" />.
        /// </summary>
        public OnboardingViewModel(IGeneralInformationManager generalInformationManager,
            IToastService toastService, IBackendCommunicationService backendCommunicationService,
            IGeneralDatabaseSynchronizationManager generalDatabaseSynchronizationManager,
            IDatabaseManager databaseManager, IBackendDatabaseManager backendDatabaseManager)
        {
            _toastService = toastService;
            _generalInformationManager = generalInformationManager;
            _backendCommunicationService = backendCommunicationService;
            _generalDatabaseSynchronizationManager = generalDatabaseSynchronizationManager;
            _databaseManager = databaseManager;
            _backendDatabaseManager = backendDatabaseManager;

        }

        public async override Task InitializeAsync()
        {
            await base.InitializeAsync();
            _displayOnce = true;
        }

        /// <summary>
        /// Represents the currently multiuser identification in the application.
        /// </summary>
        [ObservableProperty]
        private string _multiuserId;

        partial void OnMultiuserIdChanged(string value)
        {
            OnPropertyChanged(nameof(MultiuserIdDisplay));
            OnPropertyChanged(nameof(MultiuserIdFontSize));
        }

        // Short ids (QS-####-#####) display as-is, original look. Legacy
        // long ids (QS-<32 hex>, existing users) display grouped in 4s
        // so they wrap inside the screen instead of overflowing/clipping.
        // Copy/Share always use the raw ungrouped MultiuserId.
        public string MultiuserIdDisplay => FormatMultiuserIdForDisplay(MultiuserId);

        public double MultiuserIdFontSize =>
            string.IsNullOrWhiteSpace(MultiuserId) || MultiuserId.Trim().Length <= 13 ? 32 : 20;

        public static string FormatMultiuserIdForDisplay(string multiuserId)
        {
            if (string.IsNullOrWhiteSpace(multiuserId))
                return string.Empty;
            var id = multiuserId.Trim().ToUpperInvariant();
            // Short original id QS-####-##### is 13 chars: show exactly
            // as-is. Only legacy long ids get grouped in 4s.
            if (id.Length <= 13)
                return id;
            var body = id.StartsWith("QS-") ? id.Substring(3).Replace("-", string.Empty) : id.Replace("-", string.Empty);
            var groups = new System.Collections.Generic.List<string>();
            for (int i = 0; i < body.Length; i += 4)
                groups.Add(body.Substring(i, System.Math.Min(4, body.Length - i)));
            return "QS-" + string.Join("-", groups);
        }

        // Accept QS-####-#####, 9 plain digits, and grouped/raw legacy
        // long ids (QS-XXXX-... or QS-<32 hex>); return canonical form.
        public static string NormalizeMultiuserIdInput(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return string.Empty;
            var cleaned = input.Trim().ToUpperInvariant().Replace(" ", string.Empty);
            bool AllDigits(string s) => s.Length > 0 && s.All(char.IsDigit);
            bool AllHex(string s) => s.Length > 0 && s.All(c => char.IsDigit(c) || (c >= 'A' && c <= 'F'));

            if (cleaned.Length == 9 && AllDigits(cleaned))
                return $"QS-{cleaned.Substring(0, 4)}-{cleaned.Substring(4, 5)}";

            var parts = cleaned.Split('-');
            if (parts.Length == 3 && parts[0] == "QS" && parts[1].Length == 4 && parts[2].Length == 5
                && AllDigits(parts[1]) && AllDigits(parts[2]))
                return cleaned;

            var body = cleaned.StartsWith("QS-") ? cleaned.Substring(3).Replace("-", string.Empty)
                : cleaned.Replace("-", string.Empty);
            if (body.Length == 32 && AllHex(body))
                return "QS-" + body;

            return cleaned;
        }

        /// <summary>
        /// Represents the currently multiuser id input in the application.
        /// </summary>
        [ObservableProperty]
        private string _multiuserIdInput;

        /// <summary>
        /// Represents the to set the visibility of the component in the application.
        /// </summary>
        [ObservableProperty]
        private bool _isMultiuserFunctionalityEnabled;

        /// <summary>
        /// Represents the to set the visibility of the back in the application.
        /// </summary>
        [ObservableProperty]
        private bool _isFromApp;

        public async override void ViewAppearing()
        {
            base.ViewAppearing();
            try
            {
                // Self-heal: never show a blank Multiuser Id.
                MultiuserId = await _generalInformationManager.EnsureMultiuserIdAsync();
                var info = await _generalInformationManager.GetGeneralInformationAsync();
                if (info.IsBackendUsed)
                    IsMultiuserFunctionalityEnabled = true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Onboarding ViewAppearing failed: {ex.Message}");
                await _toastService.DisplayToast("Multiuser Id could not be created. Please restart the app.");
            }
        }

        /// <summary>
        ///     Prepares the viewmodel with a boolean.
        /// </summary>
        /// <param name="isFromApp">
        ///     True when the view model is opened from the application and false when the view model is opened from onboarding.
        /// </param>
        public override void Prepare(bool isFromApp)
        {
            IsFromApp = isFromApp;
            IsBackNavigationEnabled = isFromApp;
        }


        public AsyncRelayCommand CopyMultiuserCodeCommand => new AsyncRelayCommand(async () =>
        {
            try
            {
                await Clipboard.Default.SetTextAsync(MultiuserId);
                await _toastService.DisplayToast(AppResources.OnboardingViewModel_ClipboardText);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Copy MultiuserId failed: {ex.Message}");
            }
        });

        public AsyncRelayCommand ShareMultiuserCodeCommand => new AsyncRelayCommand(async () =>
        {
            try
            {
                await Share.Default.RequestAsync(new ShareTextRequest
                {
                    Title = "Multiuser Id",
                    Text = MultiuserId
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Share MultiuserId failed: {ex.Message}");
            }
        });


        partial void OnIsMultiuserFunctionalityEnabledChanged(bool value)
        {
            // Trigger your existing command
            MultiuserFunctionalityToggledCommand.Execute(null);
        }


        public AsyncRelayCommand MultiuserFunctionalityToggledCommand => new AsyncRelayCommand(async () =>
        {
            if (IsMultiuserFunctionalityEnabled)
            {
                await _generalInformationManager.UpdateIsBackendUsedAsync(true);
            }
            else
            {
                if(_displayOnce)
                {
                    var confirm = await DialogService.ShowRequestDialog(AppResources.OnboardingViewModel_DisablingMultiIduserText,
                    AppResources.Dialog_Cancel_Text, AppResources.Dialog_OK_Text);

                    if (!confirm)
                    {
                        IsMultiuserFunctionalityEnabled = true;
                        return;
                    }

                    await SetBackendDisable();
                }
               
            }

        });

        public AsyncRelayCommand DoneCommand => new AsyncRelayCommand(async () =>
        {
            var multiuserIdInput = NormalizeMultiuserIdInput(MultiuserIdInput);

            if (string.IsNullOrWhiteSpace(multiuserIdInput))
            {
                var confirmMessage = await DialogService.ShowRequestDialog(AppResources.OnboardingViewModel_CheckValidMultiId,
                AppResources.General_YesText, AppResources.General_NoText);

                if(!confirmMessage)
                {
                    // Self-heal own id before subscription/success;
                    // visible error, never success with a blank id.
                    try { MultiuserId = await _generalInformationManager.EnsureMultiuserIdAsync(); }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"EnsureMultiuserId failed: {ex.Message}");
                        await DialogService.ShowAlertDialog(AppResources.Dialog_Error,
                            "Multiuser Id could not be created. Please restart the app and try again.",
                            AppResources.Dialog_OK_Text);
                        return;
                    }
                    if (string.IsNullOrWhiteSpace(MultiuserId))
                    {
                        await DialogService.ShowAlertDialog(AppResources.Dialog_Error,
                            "Multiuser Id is missing. Please restart the app and try again.",
                            AppResources.Dialog_OK_Text);
                        return;
                    }
                    if (!await EnsureSubscriptionAsync())
                        return;

                    await DialogService.ShowAlertDialog(AppResources.Dialog_Conformation, AppResources.General_SucessText,AppResources.Dialog_OK_Text);
                    await NavigationService.Navigate<RootView>();
                }
                return;

            }

            if (!await _backendCommunicationService.ValidateMultiuserIdAsync(multiuserIdInput))
            {
                await DialogService.ShowAlertDialog(AppResources.Dialog_Error,
                AppResources.OnboardingViewModel_InvalidIdError, AppResources.Dialog_OK_Text);
                await SetBackendDisable();
                return;
            }

            if (multiuserIdInput == MultiuserId)
            {
                var confirm = await DialogService.ShowRequestDialog(AppResources.OnboardingViewModel_AlreadyIdError,
                AppResources.Dialog_Cancel_Text, AppResources.Dialog_OK_Text);

                if (!confirm)
                {
                    await SetBackendDisable();
                    return;
                }
            }
            else
            {
                //Sync data
                await _generalDatabaseSynchronizationManager.SyncSubscriptionFromFirebaseAsync(multiuserIdInput);
                //Subscription
                var subscriptionOk = await EnsureSubscriptionAsync();
                if (!subscriptionOk) return;

                var confirm = await DialogService.ShowRequestDialog(AppResources.OnboardingViewModel_ClearDataSaved,
                 AppResources.Dialog_Cancel_Text, AppResources.Dialog_OK_Text);

                if (!confirm)
                {
                    await SetBackendDisable();
                    return;
                }
            }

            var success = await _generalInformationManager.UpdateTheMultiuserIdAsync(multiuserIdInput);
            if (!success)
            {
                await _toastService.DisplayToast(AppResources.OnboardingViewModel_SettingMultiIdError);
                await SetBackendDisable();
                return;
            }

            MultiuserId = multiuserIdInput;

            var result = await DialogService.ShowActivityIndicatorAndReturnResult(
            AppResources.OnboardingViewModel_DownloadingText,
            async () =>
            {
                await _databaseManager.ClearStorageBasketOrderedAsync();
                await _backendDatabaseManager.ClearDatabaseAsync();
                await _generalInformationManager.UpdateIsBackendUsedAsync(true);

                return await _generalDatabaseSynchronizationManager
                     .SynchronizeAppDataAsync();
            });

            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                if (result is bool successResult && successResult)
                {
                    await _generalInformationManager.UpdateOnboardingProgressAsync(OnboardingProgress.OnboardingCompleted);
                    await NavigationService.Navigate<RootView>();
                }
                else
                {
                    await SetBackendDisable();
                    await _toastService.DisplayToast(AppResources.OnboardingViewModel_DownloadFailed);
                }
            });

        });

        public AsyncRelayCommand BackCommand => new AsyncRelayCommand(async () =>
        {

            if (!IsFromApp)
            {
                Application.Current.Quit();
                return;
            }

            try
            {
                Console.WriteLine("BackCommand executing...");

                bool disableNeeded = !await IsSubscriptionActiveAsync();

                Console.WriteLine("BackCommand: About to navigate back");

                BackNavigationCommand.Execute(null);

                Console.WriteLine("BackCommand: Navigation initiated");

                // ✅ CRITICAL FIX
                if (disableNeeded)
                {
                    await Task.Delay(50); // give MAUI time to finish layout

                    await SetBackendDisable();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"BackCommand error: {ex}");
            }
        });

        private async Task<bool> EnsureSubscriptionAsync()
        {
        
            if (await IsSubscriptionActiveAsync())
                return true;

            var confirm = await DialogService.ShowRequestDialog(AppResources.OnboardingViewModel_SubscriptionError,
                AppResources.Dialog_Cancel_Text,AppResources.Dialog_OK_Text);

            if (!confirm)
            {
                await SetBackendDisable();
                return false;
            }

            await NavigationService.Navigate<SubscriptionView>(true);
            return false;
        }

        private async Task<bool> IsSubscriptionActiveAsync()
        {

            var list = await _databaseManager.GetListAsync<SubscriptionEntity>();

            if (list == null || list.Count == 0)
                return false;

            var subscription = list.FirstOrDefault();

            if (subscription == null)
                return false;

            return subscription.IsSubscribed;

        }

        private async Task SetBackendDisable()
        {
            _displayOnce = false;

            if (Application.Current?.MainPage == null)
                return; // safety during navigation

            // ✅ UI thread safe
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                IsMultiuserFunctionalityEnabled = false;
            });

            await _generalInformationManager.UpdateIsBackendUsedAsync(false);

        }

    }
}