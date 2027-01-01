import pathlib, re, secrets, unittest
ROOT = pathlib.Path(__file__).resolve().parents[1]
def read(p): return (ROOT / p).read_text(errors="ignore")

APP = "QrSortable/Components/CoreFeatures/AppStart/AppService.cs"
VM = "QrSortable/Components/CoreFeatures/Onboarding/ViewModels/OnboardingViewModel.cs"
XAML = "QrSortable/Components/CoreFeatures/Onboarding/Views/OnboardingView.xaml"
SVC = "QrSortable/Components/CoreFeatures/Cloud/BackendCommunication/BackendCommunicationService.cs"
IFACE = "QrSortable/Components/CoreFeatures/Cloud/BackendCommunication/IBackendCommunicationService.cs"

class MultiuserId(unittest.TestCase):
    def test_new_id_short_original_format_crypto_rng(self):
        app = read(APP)
        self.assertIn("RandomNumberGenerator.GetInt32(1000, 10000)", app)
        self.assertIn("RandomNumberGenerator.GetInt32(10000, 100000)", app)
        self.assertIn('return $"QS-{first}-{second}";', app)
        self.assertNotIn("RandomNumberGenerator.GetBytes(16)", app)
        # Mirror of the generation ranges: format + first digits non-zero.
        pat = re.compile(r"^QS-[1-9]\d{3}-[1-9]\d{4}$")
        ids = {f"QS-{1000+secrets.randbelow(9000)}-{10000+secrets.randbelow(90000)}" for _ in range(2000)}
        self.assertTrue(all(pat.match(i) for i in ids))
        self.assertGreater(len(ids), 1990)

    def test_existing_id_preserved_only_generate_when_missing(self):
        app = read(APP)
        self.assertIn("bool needsMultiuserId = string.IsNullOrWhiteSpace(generalInfo?.MultiUserId);", app)
        # EnsureMultiuserIdAsync preserves existing, generates only if blank
        self.assertIn("EnsureMultiuserIdAsync(GenerateUniqueMultiuserIdAsync)", app)
        self.assertIn("Existing long", app)

    def test_collision_check_bounded_never_blocks_offline(self):
        app, svc, iface = read(APP), read(SVC), read(IFACE)
        self.assertIn("Task<bool?> IsMultiuserIdInUseAsync", iface)
        for coll in ("StorageEntries", "Orders", "Subscriptions"):
            self.assertIn(f'"{coll}"', svc)
        self.assertIn("attempt < 5", app)
        self.assertIn("Task.WhenAny(check, Task.Delay(TimeSpan.FromSeconds(4)))", app)
        self.assertIn("never block first install", app)

    def test_input_normalization_accepts_short_and_legacy_long(self):
        vm = read(VM)
        self.assertIn("NormalizeMultiuserIdInput(MultiuserIdInput)", vm)
        self.assertIn('Replace(" ", string.Empty)', vm)
        self.assertIn("body.Length == 32", vm)
        self.assertIn("parts[1].Length == 4 && parts[2].Length == 5", vm)
        # Mirror cases
        def norm(s):
            c = s.strip().upper().replace(" ", "")
            if re.fullmatch(r"\d{9}", c): return f"QS-{c[:4]}-{c[4:]}"
            if re.fullmatch(r"QS-\d{4}-\d{5}", c): return c
            body = c[3:].replace("-", "") if c.startswith("QS-") else c.replace("-", "")
            if re.fullmatch(r"[0-9A-F]{32}", body): return "QS-" + body
            return c
        self.assertEqual(norm(" qs-1234-56789 "), "QS-1234-56789")
        self.assertEqual(norm("123456789"), "QS-1234-56789")
        long_id = "QS-" + "A1"*16
        grouped = "QS-" + "-".join(long_id[3:][i:i+4] for i in range(0, 32, 4))
        self.assertEqual(norm(grouped.lower()), long_id)
        self.assertEqual(norm(long_id), long_id)

    def test_layout_id_copy_share_contained(self):
        x = read(XAML); vm = read(VM)
        self.assertIn('Text="{Binding MultiuserIdDisplay}"', x)
        self.assertIn('FontSize="{Binding MultiuserIdFontSize}"', x)
        self.assertIn('LineBreakMode="WordWrap"', x)
        self.assertIn('Padding="16,5"', x)
        self.assertIn("ShareMultiuserCodeCommand", x)
        self.assertIn("CopyMultiuserCodeCommand", x)
        self.assertNotIn('ColumnDefinitions="Auto,Auto"', x)
        self.assertIn('ColumnSpacing="12"', x)
        self.assertIn("FormatMultiuserIdForDisplay", vm)
        self.assertIn("Share.Default.RequestAsync", vm)
        # Copy/Share use raw id, not grouped display
        self.assertIn("Clipboard.Default.SetTextAsync(MultiuserId)", vm)
        self.assertIn("Text = MultiuserId", vm)

    def test_short_id_display_exact_not_grouped_441(self):
        vm = read(VM)
        # QS-####-##### is 13 chars; <=12 check grouped it as QS-####-####-#
        self.assertIn("id.Length <= 13", vm)
        self.assertIn("Length <= 13 ? 32 : 20", vm)
        def fmt(i):
            if len(i) <= 13: return i
            body = i[3:].replace("-", "")
            return "QS-" + "-".join(body[k:k+4] for k in range(0, len(body), 4))
        self.assertEqual(fmt("QS-1234-56789"), "QS-1234-56789")
        self.assertEqual(fmt("QS-"+"AB"*16), "QS-ABAB-ABAB-ABAB-ABAB-ABAB-ABAB-ABAB-ABAB")

    def test_version_205_22_everywhere(self):
        self.assertIn("<ApplicationDisplayVersion>2.0.7</ApplicationDisplayVersion>", read("QrSortable/QrSortable.csproj"))
        self.assertIn("<ApplicationVersion>24</ApplicationVersion>", read("QrSortable/QrSortable.csproj"))
        man = read("QrSortable/Platforms/Android/AndroidManifest.xml")
        self.assertIn('android:versionCode="24"', man); self.assertIn('android:versionName="2.0.7"', man)
        plist = read("QrSortable/Platforms/iOS/Info.plist")
        self.assertIn("<string>2.0.7</string>", plist); self.assertIn("<string>24</string>", plist)

if __name__ == "__main__":
    unittest.main()
