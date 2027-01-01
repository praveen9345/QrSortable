import pathlib, unittest
R = pathlib.Path(__file__).resolve().parent.parent
def read(p): return (R/p).read_text(encoding='utf-8-sig')

class BlankMultiuserIdTests(unittest.TestCase):
    def test_ensure_idempotent_preserve_verify(self):
        m = read("QrSortable/Components/CoreFeatures/DataManagement/General/GeneralInformationManager.cs")
        self.assertIn("EnsureMultiuserIdAsync", m)
        self.assertIn("Fresh read, never trust cache", m)
        self.assertIn("MultiuserId was not persisted", m)
        self.assertIn("RandomNumberGenerator.GetInt32(1000, 10000)", m)
        # wiped-row re-insert fallback
        self.assertIn("Row wiped by ClearDatabaseAsync", m)
        i = read("QrSortable/Components/CoreFeatures/DataManagement/General/IGeneralInformationManager.cs")
        self.assertIn("EnsureMultiuserIdAsync", i)

    def test_startup_ordering(self):
        a = read("QrSortable/Components/CoreFeatures/AppStart/AppService.cs")
        clear = a.index("ClearDatabaseAsync()")
        reset = a.index("ResetGeneralInformation()", clear)
        ensure = a.index("EnsureMultiuserIdAsync(GenerateUniqueMultiuserIdAsync)", reset)
        prefs = a.index('Preferences.Set("AppInitialized", true)', ensure)
        self.assertLess(clear, reset); self.assertLess(ensure, prefs)
        # ensure also in EnsureInitialized before _initialized
        self.assertGreaterEqual(a.count("EnsureMultiuserIdAsync"), 2)

    def test_onboarding_self_heal_visible_error(self):
        o = read("QrSortable/Components/CoreFeatures/Onboarding/ViewModels/OnboardingViewModel.cs")
        self.assertIn("MultiuserId = await _generalInformationManager.EnsureMultiuserIdAsync();", o)
        self.assertIn("Multiuser Id could not be created", o)
        done = o[o.index("DoneCommand"):]
        self.assertLess(done.index("EnsureMultiuserIdAsync"), done.index("EnsureSubscriptionAsync"))

    def test_backend_never_writes_blank(self):
        b = read("QrSortable/Components/CoreFeatures/Cloud/BackendCommunication/BackendCommunicationService.cs")
        ins = b[b.index("InsertAsync<T>"):b.index("UpdateAsync<T>")]
        self.assertIn("EnsureMultiuserIdAsync", ins)
        self.assertIn("QueueForRetry", ins)
        self.assertNotIn('"MultiuserId", multiuserId ?? string.Empty', b)
        # subscription upsert repair keyed by CustomerId
        self.assertIn("FindSubscriptionDocAsync", b)
        self.assertIn('WhereEqualTo("CustomerId"', b)

    def test_subscription_finalize_ensure_and_repair(self):
        s = read("QrSortable/Components/CoreFeatures/OrdersPayments/SubscriptionService.cs")
        fin = s[s.index("FinalizeSubscriptionAsync"):]
        self.assertLess(fin.index("EnsureMultiuserIdAsync"), fin.index("CreateSubscriptionAsync"))
        self.assertIn("repairing backend subscription doc", s)
        self.assertNotIn("async void SaveToTheDatabase", s)
        self.assertNotIn("async void UpdateDatabase", s)

    def test_version_206_23(self):
        self.assertIn("<ApplicationDisplayVersion>2.0.6</ApplicationDisplayVersion>",
                      read("QrSortable/QrSortable.csproj"))
        self.assertIn("<ApplicationVersion>23</ApplicationVersion>",
                      read("QrSortable/QrSortable.csproj"))
        man = read("QrSortable/Platforms/Android/AndroidManifest.xml")
        self.assertIn('android:versionCode="23"', man)
        self.assertIn('android:versionName="2.0.6"', man)
        plist = read("QrSortable/Platforms/iOS/Info.plist")
        self.assertIn("<string>2.0.6</string>", plist)
        self.assertIn("<string>23</string>", plist)

if __name__ == "__main__":
    unittest.main()
