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
    def test_strong_multiuser_id(self):
        self.assertIn("RandomNumberGenerator.GetBytes(16)",
                      self.read("QrSortable/Components/CoreFeatures/AppStart/AppService.cs"))
if __name__ == "__main__":
    unittest.main()
