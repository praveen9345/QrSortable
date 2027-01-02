import pathlib, unittest, xml.etree.ElementTree as ET
ROOT = pathlib.Path(__file__).resolve().parents[1]
def read(p): return (ROOT/p).read_text(encoding="utf-8-sig")
VM="QrSortable/Components/CoreFeatures/CodeGenerator/ViewModels/CodeGeneratorViewModel.cs"
XAML="QrSortable/Components/CoreFeatures/CodeGenerator/Views/CodeGeneratorView.xaml"
PDF="QrSortable/Components/CoreFeatures/CodeGenerator/PdfGeneratorService.cs"
IPDF="QrSortable/Components/CoreFeatures/CodeGenerator/IPdfGeneratorService.cs"
LOC="QrSortable/Components/UiFunctionality/Localization/"

class FreeSamplePdfTests(unittest.TestCase):
    def test_interface_and_service_sample(self):
        self.assertIn("GenerateSamplePdfAsync", read(IPDF))
        s=read(PDF)
        self.assertIn("GenerateSamplePdfAsync", s)
        self.assertIn('DrawString("SAMPLE"', s)          # clearly marked
        self.assertIn("sample: true", s)
        self.assertIn("sample: false", s)                # paid path unchanged
        # barcode sample forced B/W, QR uses selected colour
        self.assertIn('a5 ? 6 : 12, "#000000", sample: true', s)
        self.assertIn("a5 ? 6 : 12, hexColor, sample: true", s)
        # A4/A5 selection
        self.assertIn('pageType.Contains("A5"', s)
    def test_vm_command_offline_no_payment(self):
        s=read(VM)
        self.assertIn("DownloadFreeSampleCommand", s)
        self.assertIn('tag: "SAMPLE"', s)
        self.assertIn("GenerateSamplePdfAsync", s)
        self.assertIn("ShareFileRequest", s)
        self.assertIn("QrSortable-Free-Sample-", s)
        self.assertIn("IsDownloadingSample", s)          # double-tap guard
        cmd=s[s.index("DownloadFreeSampleCommand"):s.index("BuyNowCommand")]
        for bad in ("Mollie","Payment","Subscription","Firestore","Database","Multiuser"):
            self.assertNotIn(bad, cmd)
    def test_ui_entry(self):
        x=read(XAML)
        self.assertIn("DownloadFreeSampleCommand", x)
        self.assertIn("CodeGeneratorViewModel_FreeSampleText", x)
    def test_localized_all_languages(self):
        for fn in ("AppResources.resx","AppResources.de.resx","AppResources.fr.resx","AppResources.es.resx"):
            root=ET.parse(ROOT/(LOC+fn)).getroot()
            vals={d.get("name"):(d.findtext("value") or "") for d in root.findall("data")}
            self.assertTrue(vals.get("CodeGeneratorViewModel_FreeSampleText"), fn)
            self.assertTrue(vals.get("CodeGeneratorViewModel_FreeSampleErrorText"), fn)
        d=read(LOC+"AppResources.Designer.cs")
        self.assertIn("CodeGeneratorViewModel_FreeSampleText", d)
        self.assertIn("CodeGeneratorViewModel_FreeSampleErrorText", d)
    def test_upgrade_safety_no_schema_change(self):
        # Sample feature touches no DB/schema/identity code paths
        for p in (VM,PDF,IPDF):
            s=read(p)
            self.assertNotIn("CreateTable", s); self.assertNotIn("MultiuserId", s)
if __name__=="__main__": unittest.main()
