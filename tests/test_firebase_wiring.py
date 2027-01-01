import pathlib, unittest
ROOT = pathlib.Path(__file__).resolve().parents[1]
class FirebaseWiring(unittest.TestCase):
    def read(self, p): return (ROOT / p).read_text(errors="ignore")
    def test_no_admin_key_in_app(self):
        self.assertFalse((ROOT/"QrSortable/Resources/Raw/admin-sdk.json").exists())
        for p in (ROOT/"QrSortable").rglob("*.cs"):
            self.assertNotIn("admin-sdk", p.read_text(errors="ignore"), str(p))
    def test_no_firestore_admin_sdk_package(self):
        self.assertNotIn("Google.Cloud.Firestore", self.read("QrSortable/QrSortable.csproj"))
    def test_queries_scoped_by_multiuser(self):
        client = self.read("QrSortable/Components/CoreFeatures/Cloud/AccessManagement/FirestoreRestClient.cs")
        self.assertIn("must be scoped by MultiuserId", client)
        self.assertIn("Unscoped collection reads are refused", client)
    def test_short_multiuser_id_crypto_rng_user_decision(self):
        # User chose original short QS-####-##### after guessability warning;
        # generation must still use cryptographic RNG + collision check.
        app = self.read("QrSortable/Components/CoreFeatures/AppStart/AppService.cs")
        self.assertIn("RandomNumberGenerator.GetInt32(1000, 10000)", app)
        self.assertIn("IsMultiuserIdInUseAsync", app)
if __name__ == "__main__":
    unittest.main()
