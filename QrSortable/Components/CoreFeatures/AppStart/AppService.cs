namespace QrSortable.Components.CoreFeatures.AppStart
{
    using QrSortable.Components.CoreFeatures.DataManagement;
    using QrSortable.Components.CoreFeatures.DataManagement.Backend;
    using QrSortable.Components.CoreFeatures.DataManagement.General;
    using QrSortable.Components.CoreFeatures.Cloud.BackendCommunication;
    using QrSortable.Components.CoreFeatures.DataManagement.General.Models;
    using QrSortable.Components.CoreFeatures.Onboarding.Views;
    using QrSortable.Components.CoreFeatures.Settings;
    using QrSortable.Components.CoreFeatures.Settings.Models;
    using QrSortable.Components.Logging;
    using QrSortable.Components.PlatformUtils;
    using QrSortable.Components.PlatformUtils.Wrappers;
    using QrSortable.Components.UiFunctionality.Navigation;
    using QrSortable.Components.UiFunctionality.Navigation.Views;

    /// <summary>
    /// Represents a service responsible for initializing and managing various application components.
    /// We use this in favor of the base class to migrate the databases on app start and to initialize
    /// the connection to App Center for error logging.
    /// </summary>
    public class AppService : IAppService
    {
        private readonly IDatabaseManager _databaseManager;
        private readonly INavigationService _navigationService;
        private readonly IFileManager _fileManager;
        private readonly IMauiEssentialsWrapper _mauiEssentialsWrapper;
        private readonly IGeneralInformationManager _generalInformationManager;
        private readonly ILanguageProvider _languageProvider;
        private readonly IBackendDatabaseManager _backendDatabaseManager;
        private readonly ILogger _logger;

        private const string DatabaseName = "QrSortable.sqlite3";
        private const string BackendDatabaseName = "QrSortableBackend.sqlite3";

        private bool _initialized;
        private readonly SemaphoreSlim _startupSemaphore = new(1, 1);
        private int _firstNavigationClaimed;

        /// <summary>
        ///     Initializes the application.
        /// </summary>
        public AppService()
        {
            _logger = ServiceHelper.GetService<ILogger>();

            _logger.Log("AppService Constructor START");

            _navigationService = ServiceHelper.GetService<INavigationService>();
            _logger.Log("INavigationService resolved");
            _mauiEssentialsWrapper = ServiceHelper.GetService<IMauiEssentialsWrapper>();
            _databaseManager = ServiceHelper.GetService<IDatabaseManager>();
            _logger.Log("IDatabaseManager resolved");
            _fileManager = ServiceHelper.GetService<IFileManager>();
            _generalInformationManager = ServiceHelper.GetService<IGeneralInformationManager>();
            _logger.Log("IGeneralInformationManager resolved");
            _languageProvider = ServiceHelper.GetService<ILanguageProvider>();
            _backendDatabaseManager = ServiceHelper.GetService<IBackendDatabaseManager>();

            _logger.Log("AppService Constructor END");

        }

        /// <summary>
        ///     The method used for
        ///     - Performing the initial download of the ifu
        ///     - Redirecting to the Login screen.
        ///     - Setting the default culture
        /// </summary>
        public async Task OnStartAsync()
        {
            _logger.Log("OnStartAsync START");
            var splashStarted = DateTime.UtcNow;

            await EnsureInitializedAsync();

            _logger.Log("EnsureInitializedAsync completed");

            // Keep the branded splash (MainPage logo) visible briefly so the
            // first-install flow is splash -> Select Language -> Home, never
            // a flash straight to Home. 1.2s total keeps old users snappy.
            var splashElapsed = DateTime.UtcNow - splashStarted;
            var splashMinimum = TimeSpan.FromMilliseconds(1200);
            if (splashElapsed < splashMinimum)
                await Task.Delay(splashMinimum - splashElapsed);

            await NavigateToFirstViewAsync();

            _logger.Log("NavigateToFirstViewModelAsync completed");

            _logger.Log("OnStartAsync END");
        }

        /// <summary>
        /// Deterministic first-screen routing, also used by the App startup
        /// safety net on timeout/exception: NotStarted -> Select Language,
        /// Started/Completed -> Home. Only the first call navigates, so a
        /// late-finishing startup can never double-navigate. If onboarding
        /// state cannot be read, Select Language is the safe fallback
        /// (selecting a language goes Home; no data is touched).
        /// </summary>
        public async Task NavigateToFirstViewAsync()
        {
            if (Interlocked.Exchange(ref _firstNavigationClaimed, 1) == 1)
            {
                _logger.Log("First navigation already claimed - skipping");
                return;
            }

            try
            {
                await NavigateToFirstViewModelAsync();
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                await _navigationService.Navigate<SelectLanguageView>(false);
            }
        }

        /// <summary>
        /// Ensures initialization runs only once and completes before navigation.
        /// </summary>
        private async Task EnsureInitializedAsync()
        {
            if (_initialized)
                return;

            await _startupSemaphore.WaitAsync();

            try
            {
                if (_initialized)
                    return;
                _logger.Log("EnsureInitializedAsync START");

                _logger.Log("Backend DB Initialize START");
                _backendDatabaseManager.Initialize(CreateNewBackendDbContext);
                _logger.Log("Backend DB Initialize END");

                _logger.Log("ResetStorage START");
                await ResetStorageAndDatabaseAfterReinstallAsync();
                _logger.Log("ResetStorage END");

                // Self-heal blank MultiUserId every startup (existing
                // preserved); initialization completes only after this.
                await _generalInformationManager.EnsureMultiuserIdAsync(GenerateUniqueMultiuserIdAsync);

                _logger.Log("SetLanguage START");
                await SetLanguageAsync();

                _logger.Log("SetLanguage END");

                _initialized = true;
            }
            finally
            {
                _startupSemaphore.Release();
            }
        }

        /// <summary>
        ///     The method used for
        ///     - Choosing and navigating to our first ViewModel
        /// </summary>
        private async Task NavigateToFirstViewModelAsync()
        {
            _logger.Log("NavigateToFirstViewModelAsync START");

            var generalInformation = await _generalInformationManager.GetGeneralInformationAsync();

            _logger.Log($"Onboarding State = {generalInformation.OnboardingProgress}");

            switch (generalInformation.OnboardingProgress)
            {
                case OnboardingProgress.NotStarted:
                    await _navigationService.Navigate<SelectLanguageView>(false);
                    break;
                case OnboardingProgress.OnboardingStarted:
                case OnboardingProgress.OnboardingCompleted:
                    _logger.Log("Navigate RootView");
                    await _navigationService.Navigate<RootView>();
                    break;
            }
        }

        private BaseDatabaseContext CreateNewDbContext()
        {
            var path = GetDatabasePathForCurrentPlatform(DatabaseName);

            return new DatabaseContext(path);
        }

        private BaseDatabaseContext CreateNewBackendDbContext()
        {
            var path = GetDatabasePathForCurrentPlatform(BackendDatabaseName);
            return new BackendDatabaseContext(path);
        }


        private string GetDatabasePathForCurrentPlatform(string name)
        {
            var currentPlatform = _mauiEssentialsWrapper.GetDevicePlatform();
            if (currentPlatform == _mauiEssentialsWrapper.AndroidDevicePlatform || currentPlatform == _mauiEssentialsWrapper.WindowsDevicePlatform)
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name);
            }

            if (currentPlatform == _mauiEssentialsWrapper.IosDevicePlatform)
            {
                var folder = Path.Combine(
                     Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "..", "Library", "Database");

                // IMPORTANT: ensure folder exists on iOS
                Directory.CreateDirectory(folder);

                return Path.Combine(folder, name);
            }
            throw new NotImplementedException("The current platform is not supported");
        }

        private async Task ResetStorageAndDatabaseAfterReinstallAsync()
        {
            // Initialize the database first

            _logger.Log("Database Initialize START");
            _databaseManager.Initialize(CreateNewDbContext);

            _logger.Log("Database Initialize END");

            // Check if this is the first run using Preferences
            bool isFirstRun = !Preferences.ContainsKey("AppInitialized");

            _logger.Log("Before GetGeneralInformationAsync");
            // Also check if multiuser ID exists in the database
            var generalInfo = await _generalInformationManager.GetGeneralInformationAsync();
            _logger.Log("After GetGeneralInformationAsync");

            bool needsMultiuserId = string.IsNullOrWhiteSpace(generalInfo?.MultiUserId);

            if (isFirstRun || needsMultiuserId)
            {

                // Upgrade safety: if a database with an existing MultiuserId
                // survived (in-place upgrade, backup restore) but Preferences
                // did not, this is an existing user - never wipe their data.
                bool hasExistingData = !string.IsNullOrWhiteSpace(generalInfo?.MultiUserId)
                    || await HasAnyExistingUserDataAsync();
                if (isFirstRun && !hasExistingData)
                {
                    // Only clear on true first run
                    _mauiEssentialsWrapper.ClearSecureStorage();
                    await _databaseManager.ClearDatabaseAsync();
                    // Drop cached entity wiped by the clear, else later
                    // updates hit a deleted row and the id is lost.
                    _generalInformationManager.ResetGeneralInformation();
                }

                // Set initial onboarding state (only if not already set)
                if (generalInfo == null || generalInfo.OnboardingProgress == OnboardingProgress.NotStarted || (isFirstRun && !hasExistingData))
                {
                    await _generalInformationManager.UpdateOnboardingProgressAsync(OnboardingProgress.NotStarted);
                }

                // Generate + persist + verify id; AppInitialized only
                // after it is stored so failure retries next launch.
                await _generalInformationManager.EnsureMultiuserIdAsync(GenerateUniqueMultiuserIdAsync);
                Preferences.Set("AppInitialized", true);
            }
        }


        // Upgrade safety: any surviving user row means existing user.
        // On any doubt return true - never wipe data we cannot inspect.
        private async Task<bool> HasAnyExistingUserDataAsync()
        {
            try
            {
                return (await _databaseManager.GetListAsync<StorageEntry>())?.Count > 0
                    || (await _databaseManager.GetListAsync<YoursOrderData>())?.Count > 0
                    || (await _databaseManager.GetListAsync<AddToBasketData>())?.Count > 0
                    || (await _databaseManager.GetListAsync<SubscriptionEntity>())?.Count > 0;
            }
            catch { return true; }
        }

        private string GenerateMultiuserId()
        {
            // Original short format QS-####-##### (user decision 2027-01-01,
            // easy to read/share/type). Cryptographic RNG; first digit of
            // each segment is non-zero, exactly like the original ids.
            // RESIDUAL RISK (accepted by user after warning): ~810M
            // possibilities is guessable/enumerable while Firestore rules
            // are public - see docs/FIREBASE-SECURITY.md. Existing long
            // (QS-<32 hex>) and short ids are preserved unchanged; a new
            // id is generated only when MultiUserId is missing.
            int first = System.Security.Cryptography.RandomNumberGenerator.GetInt32(1000, 10000);
            int second = System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000, 100000);
            return $"QS-{first}-{second}";
        }

        // Collision safety for the short id space: when online, check
        // Firestore (StorageEntries/Orders/Subscriptions) and regenerate
        // on a hit, bounded retries. Offline/timeout/error accepts the
        // candidate - onboarding must never block indefinitely. A user
        // whose id has no cloud documents yet cannot be detected.
        private async Task<string> GenerateUniqueMultiuserIdAsync()
        {
            string candidate = GenerateMultiuserId();
            try
            {
                var backend = ServiceHelper.GetService<IBackendCommunicationService>();
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    var check = backend.IsMultiuserIdInUseAsync(candidate);
                    var finished = await Task.WhenAny(check, Task.Delay(TimeSpan.FromSeconds(4)));
                    if (finished != check)
                        break; // timeout: accept candidate, never block first install
                    bool? inUse = await check;
                    if (inUse != true)
                        break; // false = free, null = unknown/offline: accept
                    candidate = GenerateMultiuserId();
                }
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
            }
            return candidate;
        }

        /// <summary>
        ///     Sets the language saved in <see cref="GeneralInformation"/>.
        /// </summary>
        private async Task SetLanguageAsync()
        {
            var generalInfo = await _generalInformationManager.GetGeneralInformationAsync();
            // Use the string code from DB to recreate the LanguageItem
            if (string.IsNullOrEmpty(generalInfo.SelectedLanguageCode))
            {
                _languageProvider.SetDefaultLanguage();
            }
            else
            {
                _languageProvider.SelectedLanguage = new LanguageItem(generalInfo.SelectedLanguageCode);
            }
        }
    }
}
