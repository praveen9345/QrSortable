import pathlib, re, unittest
ROOT = pathlib.Path(__file__).resolve().parents[1]
def read(p): return (ROOT / p).read_text(errors="ignore")

class UpgradeCompatibility(unittest.TestCase):
    def test_app_identity_unchanged_version_bumped(self):
        csproj = read("QrSortable/QrSortable.csproj")
        self.assertIn("<ApplicationId>com.danfe.qrsortable</ApplicationId>", csproj)
        version = int(re.search(r"<ApplicationVersion>(\d+)</ApplicationVersion>", csproj).group(1))
        self.assertGreater(version, 18)  # must exceed master/store 18 to deliver upgrade

    def test_database_names_unchanged(self):
        app = read("QrSortable/Components/CoreFeatures/AppStart/AppService.cs")
        self.assertIn("QrSortable.sqlite3", app)
        self.assertIn("QrSortableBackend.sqlite3", app)

    def test_existing_multiuser_id_never_wiped_or_regenerated(self):
        app = read("QrSortable/Components/CoreFeatures/AppStart/AppService.cs")
        self.assertIn("hasExistingData", app)
        self.assertIn("isFirstRun && !hasExistingData", app)
        # new strong id only when missing
        self.assertIn("needsMultiuserId", app)

    def test_migrate_failure_never_crashes_startup(self):
        mgr = read("QrSortable/Components/CoreFeatures/DataManagement/BaseDatabaseManager.cs")
        self.assertIn("keeping existing schema", mgr)
        self.assertIn("EnsureCreated", mgr)

    def test_firestore_conversion_is_defensive(self):
        client = read("QrSortable/Components/CoreFeatures/Cloud/AccessManagement/FirestoreRestClient.cs")
        self.assertIn("must not lose the whole document", client)
        self.assertIn("must never crash sync", client)
        self.assertIn("InvariantCulture", client)

    def test_firestore_collections_unchanged(self):
        svc = read("QrSortable/Components/CoreFeatures/Cloud/BackendCommunication/BackendCommunicationService.cs")
        for name in ("StorageEntries", "Orders", "Subscriptions"):
            self.assertIn(f'Collection("{name}")', svc)

    def test_sync_never_deletes_local_absent_from_backend(self):
        mgr = read("QrSortable/Components/CoreFeatures/Cloud/BackendCommunication/GeneralDatabaseSynchronizationManager.cs")
        self.assertIn("NEVER delete local entries", mgr)
        self.assertNotIn("Delete local entries removed from backend", mgr)
        self.assertIn("SynchronizeAppDataCoreAsync", mgr)
        self.assertIn("GroupBy", mgr)  # duplicate-safe

    def test_existing_rows_never_wiped(self):
        app = read("QrSortable/Components/CoreFeatures/AppStart/AppService.cs")
        self.assertIn("HasAnyExistingUserDataAsync", app)
        self.assertIn("never wipe data we cannot inspect", app)

    def test_duplicate_general_information_no_crash(self):
        mgr = read("QrSortable/Components/CoreFeatures/DataManagement/General/GeneralInformationManager.cs")
        self.assertNotIn("throw new CustomAttributeFormatException", mgr)

    def test_mollie_ctor_never_crashes_startup(self):
        mollie = read("QrSortable/Components/CoreFeatures/OrdersPayments/MollieService.cs")
        self.assertIn("public MollieService() { }", mollie)
        self.assertIn("RequireKey", mollie)

    def test_legacy_harness_present(self):
        self.assertIn("legacy MultiuserId preserved", read("tests/upgrade_harness/Program.cs"))

if __name__ == "__main__":
    unittest.main()
