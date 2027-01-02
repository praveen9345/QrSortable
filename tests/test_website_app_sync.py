import pathlib, unittest, xml.etree.ElementTree as ET
ROOT=pathlib.Path(__file__).resolve().parents[1]
def read(p): return (ROOT/p).read_text(encoding="utf-8-sig")
class SyncTests(unittest.TestCase):
    def test_pack_prices_match_website(self):
        s=read("QrSortable/Components/CoreFeatures/CodeGenerator/ViewModels/SelectProductViewModel.cs")
        self.assertEqual(s.count("GetFormattedPrice(14.99m)"),2)
        self.assertIn("GetFormattedPrice(24.99m)",s)
        self.assertIn("{price:0.00}",s)
    def test_voucher_no_client_discount(self):
        s=read("QrSortable/Components/CoreFeatures/OrdersPayments/ViewModels/PaymentShipmentViewModel.cs")
        self.assertIn("NormalizeVoucherCode",s); self.assertIn('Preferences.Set("qrs_voucher_code"',s)
        seg=s[s.index("ApplyVoucherCommand"):s.index("PaymentByCardCommand")]
        self.assertNotIn("TotalPrice",seg); self.assertNotIn("discount",seg.lower().replace("no discount",""))
        x=read("QrSortable/Components/CoreFeatures/OrdersPayments/Views/PaymentShipmentView.xaml")
        self.assertIn("ApplyVoucherCommand",x); self.assertIn("VoucherCode",x)
    def test_guide_reviews_links_prod_routes(self):
        s=read("QrSortable/Components/CoreFeatures/CodeGenerator/ViewModels/CodeGeneratorViewModel.cs")
        self.assertIn("https://www.qrsortable.com/features/qr-code-generator-storage",s)
        self.assertIn("https://www.qrsortable.com/app-feedback",s)
        x=read("QrSortable/Components/CoreFeatures/CodeGenerator/Views/CodeGeneratorView.xaml")
        self.assertIn("OpenGuideCommand",x); self.assertIn("OpenReviewsCommand",x)
    def test_localized_sync_strings(self):
        keys=["CodeGeneratorViewModel_GuideText","CodeGeneratorViewModel_ReviewsText","PaymentShipmentViewModel_VoucherText","PaymentShipmentViewModel_VoucherApplyText","PaymentShipmentViewModel_VoucherSavedText","PaymentShipmentViewModel_VoucherInvalidText"]
        for fn in ("AppResources.resx","AppResources.de.resx","AppResources.fr.resx","AppResources.es.resx"):
            root=ET.parse(ROOT/f"QrSortable/Components/UiFunctionality/Localization/{fn}").getroot()
            vals={d.get("name"):(d.findtext("value") or "") for d in root.findall("data")}
            for k in keys: self.assertTrue(vals.get(k),f"{fn} {k}")
if __name__=="__main__": unittest.main()
