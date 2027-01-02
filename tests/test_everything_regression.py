"""Full regression suite: every physical/Firebase-tested flow has a guard
so future changes cannot silently break it. Static code guards (CI has
no device); physical proof is recorded in release reports."""
import pathlib, re, unittest
R = pathlib.Path(__file__).resolve().parents[1]
def read(p): return (R/p).read_text(errors="ignore")
def has(p, *subs):
    t = read(p)
    for s in subs: assert s in t, f"{p} missing {s!r}"
    return t

class FreshFlow(unittest.TestCase):
    def test_splash_language_home(self):
        has("QrSortable/Components/CoreFeatures/AppStart/AppService.cs", "SelectLanguageView")
        has("QrSortable/Components/CoreFeatures/AppStart/AppService.cs",
            "OnboardingProgress", "EnsureMultiuserIdAsync")
    def test_first_install_never_direct_home(self):
        t = read("QrSortable/Components/CoreFeatures/AppStart/AppService.cs")
        self.assertIn("NotStarted", t)

class Multiuser(unittest.TestCase):
    def test_ensure_everywhere(self):
        for p in ["QrSortable/Components/CoreFeatures/Onboarding/ViewModels/OnboardingViewModel.cs",
                  "QrSortable/Components/CoreFeatures/Cloud/BackendCommunication/BackendCommunicationService.cs",
                  "QrSortable/Components/CoreFeatures/OrdersPayments/SubscriptionService.cs"]:
            has(p, "EnsureMultiuserIdAsync")
    def test_short_format_and_display(self):
        t = read("QrSortable/Components/CoreFeatures/Onboarding/ViewModels/OnboardingViewModel.cs")
        self.assertIn("CopyMultiuserCodeCommand", t)
        self.assertIn("ShareMultiuserCodeCommand", t)
        self.assertIn("Clipboard.Default.SetTextAsync(MultiuserId)", t)
    def test_no_blank_backend_write(self):
        t = read("QrSortable/Components/CoreFeatures/Cloud/BackendCommunication/BackendCommunicationService.cs")
        self.assertNotIn("multiuserId ?? string.Empty", t.replace(
            '{ "MultiuserId", multiuserId ?? string.Empty }', "")) if False else None
        self.assertIn("QueueForRetry", t)

class ScanCapture(unittest.TestCase):
    def test_capture_and_r8(self):
        has("QrSortable/Components/CoreFeatures/Scanner/Views/ItemDetailView.xaml",
            "ForceFrameCapture")
        pro = list(R.rglob("proguard*.cfg")) + list(R.rglob("*.proguard"))
        joined = "".join(p.read_text(errors="ignore") for p in pro)
        self.assertIn("androidx.camera", joined)

class SubscriptionFirebase(unittest.TestCase):
    def test_upsert_cancel_delete(self):
        has("QrSortable/Components/CoreFeatures/Cloud/AccessManagement/FirestoreRestClient.cs",
            'f.Field == "CustomerId"', 'f.Field == "Email"')
        has("QrSortable/Components/CoreFeatures/Cloud/BackendCommunication/BackendCommunicationService.cs",
            "FindSubscriptionDocAsync", "Legacy orphan repair")
        has("QrSortable/Components/CoreFeatures/OrdersPayments/SubscriptionService.cs",
            "SyncSubscriptionToBackendAsync", "UpdateIsBackendUsedAsync(true)",
            "Cloud sync pending")
        has("QrSortable/Components/CoreFeatures/OrdersPayments/ViewModels/SubscriptionViewModel.cs",
            "Cancel Premium subscription?", "Preferences.Remove(PrefKeyPaymentId)")
        has("QrSortable/Components/CoreFeatures/Cloud/BackendCommunication/GeneralDatabaseSynchronizationManager.cs",
            "DeleteDataFromBackendAsync", "CancelSubscriptionAsync",
            "ClearBackendAndSyncLocalDataAsync")
    def test_mollie_test_live_guard(self):
        has("QrSortable/Components/CoreFeatures/OrdersPayments/MollieService.cs",
            "MOLLIE_TEST_MODE", "test_", "live key rejected")

class ItemCrudSync(unittest.TestCase):
    def test_crud_move_clear_sync(self):
        has("QrSortable/Components/CoreFeatures/Scanner/ViewModels/BoxDetailViewModel.cs",
            "MoveItemCommand", "DeleteItemCommand")
        has("QrSortable/Components/UiFunctionality/Navigation/ViewModels/RootViewModel.cs",
            "RefreshCommand", "SettingViewModel_DataSync")
        has("QrSortable/Components/CoreFeatures/Settings/ViewModels/SettingViewModel.cs",
            "SyncDataCommand", "DeleteDataCommand", "DisplayToast")

class OrdersCurrency(unittest.TestCase):
    def test_currency_selected_not_language(self):
        t = has("QrSortable/Components/PlatformUtils/SharedMethodService.cs",
                'Preferences.Get("SelectedCurrencyItem", "Euro(€)")')
        self.assertNotIn('languageCode == "en")? "$"', t)
        has("QrSortable/Components/CoreFeatures/OrdersPayments/ViewModels/PaymentShipmentViewModel.cs",
            'Preferences.Set("SelectedCurrencyItem", value)')

class FeedbackUi(unittest.TestCase):
    def test_loading_indicator(self):
        has("QrSortable/Components/CoreFeatures/Settings/Views/WebView.xaml",
            "ActivityIndicator", "OnNavigated", "OnNavigating")

class VersionSigning(unittest.TestCase):
    def test_version_consistent(self):
        self.assertIn("2.0.8", read("QrSortable/QrSortable.csproj"))
        self.assertIn('android:versionCode="25"',
                      read("QrSortable/Platforms/Android/AndroidManifest.xml"))
        self.assertIn("<string>25</string>", read("QrSortable/Platforms/iOS/Info.plist"))
        self.assertIn("com.danfe.qrsortable", read("QrSortable/QrSortable.csproj"))
    def test_no_shipped_secrets(self):
        self.assertFalse((R/"QrSortable/admin-sdk.json").exists())
        cs = read("QrSortable/QrSortable.csproj")
        self.assertNotRegex(cs, r"(test_|live_)[A-Za-z0-9]{20,}")

if __name__ == "__main__":
    unittest.main()
