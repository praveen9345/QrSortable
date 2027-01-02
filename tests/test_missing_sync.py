import pathlib, unittest
R=pathlib.Path(__file__).resolve().parents[1]
def read(p): return (R/p).read_text(errors="ignore")
class MissingSync(unittest.TestCase):
    def test_voucher_disabled_no_endpoint(self):
        s=read("QrSortable/Components/CoreFeatures/OrdersPayments/VoucherService.cs")
        self.assertIn('EndpointUrl = ""',s); self.assertIn('"unavailable"',s)
    def test_voucher_parse_mocked_valid_capped(self):
        s=read("QrSortable/Components/CoreFeatures/OrdersPayments/VoucherService.cs")
        self.assertIn("Math.Min(discount, subtotalEur)",s); self.assertIn("discount <= 0m",s)
    def test_voucher_parse_invalid_reasons(self):
        s=read("QrSortable/Components/CoreFeatures/OrdersPayments/VoucherService.cs")
        self.assertIn('Fail(reason)',s); self.assertIn('Fail("invalid")',s)
    def test_voucher_no_client_trust(self):
        s=read("QrSortable/Components/CoreFeatures/OrdersPayments/ViewModels/PaymentShipmentViewModel.cs")
        self.assertIn("VoucherService.ValidateAsync",s); self.assertIn("result.Valid",s)
        self.assertIn("Math.Max(0m, _product.TotalPrice - VoucherDiscountEur)",s)
    def test_reviews_proxy_no_email(self):
        s=read("QrSortable/Components/CoreFeatures/CodeGenerator/ReviewsService.cs")
        self.assertIn("https://www.qrsortable.com/api/reviews",s)
        self.assertNotIn('Cap(e, "email"',s); self.assertIn("never read",s)
    def test_reviews_parse_caps_clamp_failclosed(self):
        s=read("QrSortable/Components/CoreFeatures/CodeGenerator/ReviewsService.cs")
        self.assertIn("Math.Clamp(rv, 0, 5)",s); self.assertIn("Take(1000)",s)
        self.assertIn("return new List<AppReview>()",s)
    def test_reviews_display_wired(self):
        vm=read("QrSortable/Components/CoreFeatures/CodeGenerator/ViewModels/CodeGeneratorViewModel.cs")
        x=read("QrSortable/Components/CoreFeatures/CodeGenerator/Views/CodeGeneratorView.xaml")
        self.assertIn("LoadReviewsCommand",vm); self.assertIn("ReviewsService.FetchAsync",vm)
        self.assertIn('ItemsSource="{Binding Reviews}"',x); self.assertNotIn("Binding Email",x)
    def test_guide_link_correct_production(self):
        s=read("QrSortable/Components/CoreFeatures/CodeGenerator/ReviewsService.cs")
        self.assertIn("https://www.qrsortable.com/features/qr-code-generator-storage",s)
        vm=read("QrSortable/Components/CoreFeatures/CodeGenerator/ViewModels/CodeGeneratorViewModel.cs")
        self.assertIn("ReviewsService.GuideUrl",vm)
    def test_no_seo_articles_cart_amazon_in_app(self):
        import subprocess
        out=subprocess.run(["grep","-RinE","amazon|ArticleDetail|CartDrawer",
          str(R/"QrSortable/Components/CoreFeatures/CodeGenerator"),
          str(R/"QrSortable/Components/CoreFeatures/OrdersPayments")],
          capture_output=True,text=True).stdout
        self.assertEqual(out.strip(),"")
    def test_voucher_applied_localized(self):
        for f in ["AppResources.resx","AppResources.de.resx","AppResources.fr.resx","AppResources.es.resx"]:
            s=read(f"QrSortable/Components/UiFunctionality/Localization/{f}")
            self.assertIn("VoucherAppliedText",s)
if __name__=="__main__": unittest.main()
