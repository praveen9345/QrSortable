import pathlib, re, unittest, urllib.request
ROOT=pathlib.Path(__file__).resolve().parents[1]
class Smoke(unittest.TestCase):
    def test_app_identity_exact(self):
        cs=(ROOT/'QrSortable/QrSortable.csproj').read_text(errors='ignore')
        self.assertIn('net9.0-android;net9.0-ios',cs)
        self.assertIn('<ApplicationId>com.danfe.qrsortable</ApplicationId>',cs)
        self.assertIn('<ApplicationDisplayVersion>2.0.3</ApplicationDisplayVersion>',cs)
    def test_website_test_site(self):
        for path in ['/','/articles','/checkout','/product/business-pack']:
            req=urllib.request.Request('https://qrsortable-test.pages.dev'+path,headers={'User-Agent':'QrSortable-CI'})
            with urllib.request.urlopen(req,timeout=30) as r:
                self.assertEqual(r.status,200,path)
    def test_no_master_workflow_change(self):
        self.assertTrue((ROOT/'.github/workflows/rebuild-test.yml').exists())
if __name__=='__main__': unittest.main()
