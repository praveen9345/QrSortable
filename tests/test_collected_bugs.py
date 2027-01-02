import pathlib, unittest
R = pathlib.Path(__file__).resolve().parents[1]
def read(p): return (R/p).read_text(errors="ignore")

class CollectedBugs(unittest.TestCase):
    def test_firestore_query_allows_customer_email_scope(self):
        t = read("QrSortable/Components/CoreFeatures/Cloud/AccessManagement/FirestoreRestClient.cs")
        self.assertIn('f.Field == "CustomerId"', t)
        self.assertIn('f.Field == "Email"', t)
    def test_subscription_orphan_repair_and_queue(self):
        t = read("QrSortable/Components/CoreFeatures/Cloud/BackendCommunication/BackendCommunicationService.cs")
        self.assertIn("Legacy orphan repair", t)
        self.assertIn("QueueForRetry(data, storageEntry, orderEntry, subscriptionEntry", t)
    def test_subscription_sync_toggle_visible_failure(self):
        t = read("QrSortable/Components/CoreFeatures/OrdersPayments/SubscriptionService.cs")
        self.assertIn("SyncSubscriptionToBackendAsync", t)
        self.assertIn("UpdateIsBackendUsedAsync(true)", t)
        self.assertIn("Cloud sync pending", t)
        vm = read("QrSortable/Components/CoreFeatures/OrdersPayments/ViewModels/SubscriptionViewModel.cs")
        self.assertIn("SyncSubscriptionToBackendAsync", vm)
        self.assertIn("Cancel Premium subscription?", vm)
        self.assertIn("Preferences.Remove(PrefKeyPaymentId)", vm)
    def test_currency_not_language(self):
        t = read("QrSortable/Components/PlatformUtils/SharedMethodService.cs")
        self.assertIn('Preferences.Get("SelectedCurrencyItem", "Euro(€)")', t)
        self.assertNotIn('languageCode == "en")? "$"', t)
        s = read("QrSortable/Components/CoreFeatures/CodeGenerator/ViewModels/SelectProductViewModel.cs")
        self.assertNotIn('selectedLanguage == "en" ? "$"', s)
    def test_feedback_loading_and_toasts(self):
        x = read("QrSortable/Components/CoreFeatures/Settings/Views/WebView.xaml")
        self.assertIn("ActivityIndicator", x); self.assertIn("OnNavigated", x)
        r = read("QrSortable/Components/UiFunctionality/Navigation/ViewModels/RootViewModel.cs")
        self.assertIn("SettingViewModel_DataSync", r)
        s = read("QrSortable/Components/CoreFeatures/Settings/ViewModels/SettingViewModel.cs")
        self.assertGreaterEqual(s.count("DisplayToast"), 3)
    def test_version(self):
        self.assertIn("<ApplicationDisplayVersion>2.0.8</ApplicationDisplayVersion>",
                      read("QrSortable/QrSortable.csproj"))
        self.assertIn("<ApplicationVersion>25</ApplicationVersion>",
                      read("QrSortable/QrSortable.csproj"))

if __name__ == "__main__":
    unittest.main()
