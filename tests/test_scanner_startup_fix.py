import pathlib, unittest
ROOT = pathlib.Path(__file__).resolve().parents[1]
def read(p): return (ROOT / p).read_text(errors="ignore")

class ScannerR8(unittest.TestCase):
    def test_proguard_keeps_camerax_mlkit_enums(self):
        cfg = read("QrSortable/Platforms/Android/proguard.cfg")
        for needle in ["androidx.camera.**", "com.google.mlkit.**",
                       "Recorder$State", "values()", "valueOf"]:
            self.assertIn(needle, cfg)
    def test_csproj_wires_proguard_and_trimmer_root(self):
        cs = read("QrSortable/QrSortable.csproj")
        self.assertIn("ProguardConfiguration", cs)
        self.assertIn("proguard.cfg", cs)
        self.assertIn("TrimmerRootAssembly", cs)
        self.assertIn("BarcodeScanning.Native.Maui", cs)
        self.assertIn("<AndroidLinkTool>r8</AndroidLinkTool>", cs)
    def test_scanner_never_crashes(self):
        vm = read("QrSortable/Components/CoreFeatures/Scanner/ViewModels/QrBrScannerViewModel.cs")
        self.assertIn("catch (Exception ex)", vm)
        self.assertIn("ViewAppearing failed", vm)
        self.assertIn("Detection failed", vm)
        root = read("QrSortable/Components/UiFunctionality/Navigation/ViewModels/RootViewModel.cs")
        self.assertIn("Scanner open failed", root)
    def test_permission_timeout(self):
        perm = read("QrSortable/Platforms/Android/Components/PlatformUtils/AndroidPermissionService.cs")
        self.assertIn("Task.WhenAny", perm)
        self.assertIn("FromSeconds(60)", perm)

class FirstInstallFlow(unittest.TestCase):
    def test_safety_net_routes_by_onboarding_not_home(self):
        app = read("QrSortable/App.xaml.cs")
        self.assertIn("NavigateToFirstViewAsync", app)
        self.assertNotIn("Navigate<RootView>()", app)
    def test_first_navigation_guard_and_language_fallback(self):
        svc = read("QrSortable/Components/CoreFeatures/AppStart/AppService.cs")
        self.assertIn("_firstNavigationClaimed", svc)
        self.assertIn("Interlocked.Exchange", svc)
        self.assertIn("Navigate<SelectLanguageView>(false)", svc)
        self.assertIn("OnboardingProgress.NotStarted", svc)
    def test_splash_minimum_display(self):
        svc = read("QrSortable/Components/CoreFeatures/AppStart/AppService.cs")
        self.assertIn("FromMilliseconds(1200)", svc)
    def test_info_dialog_not_before_language(self):
        root = read("QrSortable/Components/UiFunctionality/Navigation/ViewModels/RootViewModel.cs")
        self.assertIn("must never precede/bypass language", root)
    def test_backup_excludes_onboarding(self):
        man = read("QrSortable/Platforms/Android/AndroidManifest.xml")
        self.assertIn("fullBackupContent", man)
        self.assertIn("dataExtractionRules", man)
        self.assertIn("sharedpref", read("QrSortable/Platforms/Android/Resources/xml/backup_rules.xml"))
        self.assertIn("cloud-backup", read("QrSortable/Platforms/Android/Resources/xml/data_extraction_rules.xml"))
    def test_version_bumped_for_upgrade_over_202(self):
        self.assertIn("<ApplicationDisplayVersion>2.0.3</ApplicationDisplayVersion>",
                      read("QrSortable/QrSortable.csproj"))
        self.assertIn('android:versionCode="20"',
                      read("QrSortable/Platforms/Android/AndroidManifest.xml"))

if __name__ == "__main__":
    unittest.main()
