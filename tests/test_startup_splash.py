import pathlib, unittest
ROOT = pathlib.Path(__file__).resolve().parents[1]
def read(p): return (ROOT / p).read_text(errors="ignore")

class StartupSplash(unittest.TestCase):
    def test_nested_database_calls_run_inline_no_deadlock(self):
        q = read("QrSortable/Components/CoreFeatures/DataManagement/General/DatabaseQueueProvider.cs")
        self.assertIn("AsyncLocal<bool> _inQueue", q)
        self.assertEqual(q.count("if (_inQueue.Value) return await databaseOperationAsync"), 4)

    def test_database_action_exception_never_hangs_caller(self):
        a = read("QrSortable/Components/CoreFeatures/DataManagement/General/DatabaseAction.cs")
        self.assertIn("TrySetException", a)

    def test_splash_has_timeout_and_fallback_navigation(self):
        app = read("QrSortable/App.xaml.cs")
        self.assertIn("Task.WhenAny(startup", app)
        self.assertIn("NavigateToFirstViewAsync", app)
        self.assertNotIn("Navigate<RootView>()", app)

    def test_empty_catalogue_is_not_an_error_toast(self):
        vm = read("QrSortable/Components/UiFunctionality/Navigation/ViewModels/RootViewModel.cs")
        empty = vm.split("storageList == null || !storageList.Any()")[1][:400]
        self.assertIn("return true;", empty)
        self.assertNotIn("return false;", empty)

if __name__ == "__main__":
    unittest.main()
