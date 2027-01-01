import pathlib
import re
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[1]
PROD_WF = ROOT / ".github/workflows/build-production-apk-ipa.yml"
IOS_WF = ROOT / ".github/workflows/iOS-ipa-build.yml"
SERVICE = ROOT / "QrSortable/Components/CoreFeatures/OrdersPayments/MollieService.cs"


class ProductionMollieConfigTest(unittest.TestCase):
    def test_production_workflow_manual_only_live_secret(self):
        text = PROD_WF.read_text()
        self.assertIn("workflow_dispatch:", text)
        self.assertNotIn("\n  push:", text)
        self.assertNotIn("\n  pull_request:", text)
        self.assertIn("secrets.MOLLIE_LIVE_API_KEY", text)
        self.assertIn("-p:MollieTestMode=false", text)
        self.assertNotIn("MOLLIE_TEST_API_KEY", text)
        self.assertNotIn("MollieTestMode=true", text)

    def test_production_guard_rejects_test_key(self):
        for path in (PROD_WF, IOS_WF):
            text = path.read_text()
            self.assertIn("Production build must not use a Mollie test_ key", text)
            self.assertIn("live_*)", text)

    def test_ios_signed_ipa_injects_live_key(self):
        text = IOS_WF.read_text()
        self.assertIn("workflow_dispatch:", text)
        self.assertIn("-p:MollieTestMode=false", text)
        self.assertIn("secrets.MOLLIE_LIVE_API_KEY", text)

    def test_no_hardcoded_mollie_keys_in_service(self):
        text = SERVICE.read_text()
        self.assertIsNone(re.search(r"(live|test)_[A-Za-z0-9]{20,}", text))
        self.assertIn("Production build must not use a Mollie test_ key", text)
        self.assertIn("TEST MODE build requires a Mollie test_ key", text)


if __name__ == "__main__":
    unittest.main()
