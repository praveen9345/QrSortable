import pathlib, re, unittest
ROOT = pathlib.Path(__file__).resolve().parents[1]
def read(p): return (ROOT/p).read_text(encoding='utf-8-sig', errors='ignore')
class PaymentIdAndGqb(unittest.TestCase):
    def test_reused_uuids_are_deeplink_ids_not_mollie_payment_ids(self):
        consts = read('QrSortable/Components/CoreFeatures/OrdersPayments/Constants/PaymentConstants.cs')
        self.assertIn('PaymentShipmentVmDeeplinkId = "f49fad94-672f-4502-95e8-efc9091d5ef8"', consts)
        self.assertIn('SubscriptionVmDeeplinkId = "1aeefeea-3b6b-4735-bab1-5e08dc8759ba"', consts)
        mollie = read('QrSortable/Components/CoreFeatures/OrdersPayments/MollieService.cs')
        # Redirect carries deeplink routing id; real payment created fresh each call
        self.assertIn('mollie-return?id={deeplinkId}', mollie)
        self.assertIn('_paymentClient.CreatePaymentAsync(paymentRequest)', mollie)
        self.assertNotIn('Idempotency', mollie)
        for vm in ['PaymentShipmentViewModel.cs','SubscriptionViewModel.cs']:
            t = read(f'QrSortable/Components/CoreFeatures/OrdersPayments/ViewModels/{vm}')
            self.assertIn('Preferences.Set(PrefKeyPaymentId, payment.Id)', t)
    def test_gqb_is_12_per_a4_standard_pack_is_48(self):
        gen = read('QrSortable/Components/CoreFeatures/CodeGenerator/ViewModels/CodeGeneratorViewModel.cs')
        self.assertIn('"A4(12 code)"', gen); self.assertIn('_priceEachA4Paper = 3', gen)
        self.assertIn('_pageCount = 1', gen)
        sel = read('QrSortable/Components/CoreFeatures/CodeGenerator/ViewModels/SelectProductViewModel.cs')
        self.assertIn('GenrateOfA4QRcodeTitle', sel)
        self.assertIn('StandardPack48QRTitle', sel)  # separate product
        resx = read('QrSortable/Components/UiFunctionality/Localization/AppResources.resx')
        self.assertIn('Standard Pack (48 QR Labels) (SQR)', resx)
        self.assertIn('Generate A4 QR or bar codes yourself! (GQB)', resx)
if __name__ == '__main__': unittest.main()
