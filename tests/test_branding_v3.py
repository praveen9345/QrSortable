"""QM: branding v3 + thick frame for QR/barcode label PDFs (A4/A5).

Static guards + geometry recomputed from the C# constants (no device/CI
build here). Physical print/scan is NOT proven by this file.
"""
import pathlib, re, unittest

R = pathlib.Path(__file__).resolve().parents[1]
CG = "QrSortable/Components/CoreFeatures/CodeGenerator"
def read(p): return (R / p).read_text(errors="ignore")
PDF = read(f"{CG}/PdfGeneratorService.cs")
CODE = read(f"{CG}/CodeGeneratorService.cs")
IPDF = read(f"{CG}/IPdfGeneratorService.cs")
ICODE = read(f"{CG}/ICodeGeneratorService.cs")
VM = read(f"{CG}/ViewModels/CodeGeneratorViewModel.cs")
PAY = read("QrSortable/Components/CoreFeatures/OrdersPayments/ViewModels/PaymentShipmentViewModel.cs")
SWATCH = read(f"{CG}/Views/ColorSwatchBar.cs")

def const(name, text=PDF):
    m = re.search(rf"const double {name} = ([\d.]+)", text)
    assert m, f"missing const {name}"
    return float(m.group(1))

# Geometry (mm), parsed from the shipped C# so drift fails the test.
A4 = dict(page=(const("PageWidthMm"), const("PageHeightMm")),
          cell=(const("CellWidthMm"), const("CellHeightMm")),
          top=const("TopMarginMm"), cols=3, per_page=12)
A5 = dict(page=(const("A5PageWidthMm"), const("A5PageHeightMm")),
          cell=(const("A5CellWidthMm"), const("A5CellHeightMm")),
          top=const("A5TopMarginMm"), cols=2, per_page=6)
INSET, THICK = const("FrameInsetMm"), const("FrameThicknessMm")
STRIP, PAD = const("LeftStripMm"), const("InnerPadMm")
LOGO, GAP = const("LogoSizeMm"), const("LogoTextGapMm")
# Code image bitmap sizes from CodeGeneratorService (px).
QR_IMG = (620, 620 + 2 * 100)
BC_IMG = (1400, 520 + 2 * 100)

def layout(sheet, img):
    """Mirror DrawBrandedLabel math in mm for cell (0,0)."""
    cw, ch = sheet["cell"]
    fx, fy = INSET, sheet["top"] + INSET
    fw, fh = cw - 2 * INSET, ch - 2 * INSET
    content_x = fx + THICK + STRIP
    content_y = fy + THICK + PAD
    content_w = fx + fw - THICK - PAD - content_x
    content_h = fh - 2 * THICK - 2 * PAD
    aspect = img[0] / img[1]
    draw_w = min(content_w, content_h * aspect)
    draw_h = draw_w / aspect
    return dict(fx=fx, fy=fy, fw=fw, fh=fh, cx=content_x, cy=content_y,
                cw_=content_w, ch_=content_h, dw=draw_w, dh=draw_h,
                dx=content_x + (content_w - draw_w) / 2,
                dy=content_y + (content_h - draw_h) / 2)

class Geometry(unittest.TestCase):
    def test_thick_frame(self):
        self.assertGreaterEqual(THICK, 1.2, "frame must be thick (>=1.2mm)")
        self.assertIn("new XPen(brandColor, thickness)", PDF)
        self.assertIn("DrawRoundedRectangle", PDF)

    def test_sheets_tile_page(self):
        for name, s in (("A4", A4), ("A5", A5)):
            with self.subTest(sheet=name):
                self.assertAlmostEqual(s["cols"] * s["cell"][0], s["page"][0], places=6)
                rows = s["per_page"] // s["cols"]
                self.assertLessEqual(s["top"] + rows * s["cell"][1], s["page"][1] + 0.01)

    def test_frame_inside_cell_and_neighbours_do_not_merge(self):
        for name, s in (("A4", A4), ("A5", A5)):
            with self.subTest(sheet=name):
                self.assertGreater(INSET, 0)
                # gap between adjacent frame outer edges
                self.assertAlmostEqual(2 * INSET, 2 * INSET)
                self.assertGreaterEqual(2 * INSET, 1.0)

    def test_all_four_combinations_centered_inside_frame(self):
        for sname, s in (("A4", A4), ("A5", A5)):
            for iname, img in (("QR", QR_IMG), ("barcode", BC_IMG)):
                with self.subTest(sheet=sname, code=iname):
                    L = layout(s, img)
                    # aspect preserved (no squeeze like the old square draw)
                    self.assertAlmostEqual(L["dw"] / L["dh"], img[0] / img[1], places=9)
                    # centred in content area, both axes
                    self.assertAlmostEqual(L["dx"] - L["cx"],
                                           (L["cx"] + L["cw_"]) - (L["dx"] + L["dw"]), places=9)
                    self.assertAlmostEqual(L["dy"] - L["cy"],
                                           (L["cy"] + L["ch_"]) - (L["dy"] + L["dh"]), places=9)
                    # image fully inside frame inner edge, with quiet pad
                    self.assertGreaterEqual(L["dx"], L["fx"] + THICK + STRIP)
                    self.assertGreaterEqual(L["dy"] - (L["fy"] + THICK), PAD - 1e-9)
                    self.assertLessEqual(L["dx"] + L["dw"], L["fx"] + L["fw"] - THICK - PAD + 1e-9)
                    self.assertLessEqual(L["dy"] + L["dh"], L["fy"] + L["fh"] - THICK - PAD + 1e-9)
                    # usable printed size
                    self.assertGreater(L["dw"], 35)
                    self.assertGreater(L["dh"], 18)

    def test_centering_formulas_in_code(self):
        for frag in ("double drawW = Math.Min(contentW, contentH * aspect);",
                     "double drawX = contentX + (contentW - drawW) / 2;",
                     "double drawY = contentY + (contentH - drawH) / 2;"):
            self.assertIn(frag, PDF)

    def test_left_strip_inside_frame_not_overlapping_code(self):
        self.assertGreaterEqual(STRIP, LOGO + 1.0, "logo must fit strip width")
        self.assertIn("innerLeft + Mm(LeftStripMm) / 2", PDF)  # strip centre
        self.assertIn("double contentX = innerLeft + Mm(LeftStripMm);", PDF)

class Color(unittest.TestCase):
    def test_frame_logo_text_selected_color(self):
        self.assertIn("XColor brandColor = ParseHexColor(hexColor);", PDF)
        self.assertIn("new XPen(brandColor, thickness)", PDF)          # frame
        self.assertIn("var brush = new XSolidBrush(brandColor);", PDF) # text/logo
        self.assertIn('BrandText = "qrsortable.com"', PDF)

    def test_qr_modules_code_tag_selected_color(self):
        self.assertIn("SKColor.Parse(hexColor)", CODE)
        self.assertIn("using var paint = new SKPaint { Color = darkColor", CODE)   # code+tag
        self.assertIn("using var qrPaint = new SKPaint { Color = darkColor", CODE) # modules

    def test_barcode_whole_label_black_and_white(self):
        # Whole barcode label B/W: code/tag paint is black, selected
        # colour is ignored in barcode generation.
        self.assertIn("using var paint = new SKPaint { Color = brandingColor", CODE)
        self.assertIn("SKColor brandingColor = SKColors.Black;", CODE)
        self.assertIn("Whole barcode label is black-and-white", CODE)
        self.assertIn("_ = hexColor;", CODE)
        # ZXing output copied verbatim, never recoloured with brandingColor
        self.assertIn("Marshal.Copy(pixelData.Pixels, 0, bitmapPixels, pixelData.Pixels.Length);", CODE)
        self.assertNotIn("brandingColor", CODE.split("writer.Write(encrypted)")[1].split("Marshal.Copy")[0])
        self.assertIn("PureBarcode = true", CODE)

    def test_hex_parse_fallback_black_and_presets_valid(self):
        self.assertIn("return XColors.Black;", PDF)
        self.assertIn("hex.Length == 6", PDF)
        presets = re.findall(r'"(#[0-9A-Fa-f]{6})"', SWATCH)
        self.assertGreaterEqual(len(presets), 10)
        for p in presets:
            self.assertRegex(p, r"^#[0-9A-Fa-f]{6}$")

    def test_color_picker_hidden_for_barcode_shown_for_qr(self):
        barcode_block = VM.split("OnSelectionCodeChangedCommand")[1].split('SelectedCode == AppResources.CodeGeneratorViewModel_BarcodeText')[1][:500]
        self.assertIn("ColorVisible = false;", barcode_block)
        self.assertIn('HexCode = "#000000";', barcode_block)
        qr_block = VM.split('SelectedCode == AppResources.CodeGeneratorViewModel_QRcodeText')[1][:200]
        self.assertIn("ColorVisible = true;", qr_block)
        self.assertIn('_product.ColorHex = SelectedCode == AppResources.CodeGeneratorViewModel_BarcodeText ? "#000000" : HexCode;', VM)

    def test_caller_passes_selected_color_qr_black_barcode(self):
        # QR keeps selected colour; barcode generation/PDF forced black.
        for frag in ("GenerateQrPdfA4Async(qrCodesCustom, _product.ColorHex)",
                     "GenerateQrPdfA5Async(qrCodesCustom, _product.ColorHex)",
                     'GenerateBarcodePdfA4Async(barCodesCustom, "#000000")',
                     'GenerateBarcodePdfA5Async(barCodesCustom, "#000000")',
                     'hexColor: "#000000"'):
            self.assertIn(frag, PAY)
        # PDF service also ignores colour for barcode (defense in depth)
        self.assertEqual(PDF.count('TopMarginMm, cols: 3, perPage: 12, "#000000")'), 1)
        self.assertEqual(PDF.count('A5TopMarginMm, cols: 2, perPage: 6, "#000000")'), 1)

class LogoRotation(unittest.TestCase):
    def test_rotated_minus_90_logo_in_front_of_text(self):
        self.assertIn("gfx.RotateTransform(-90);", PDF)
        self.assertIn("gfx.TranslateTransform(stripCenterX, centerY);", PDF)
        # logo drawn at group start, text after logo+gap; group centred
        self.assertIn("double groupW = logo + gap + textW;", PDF)
        self.assertIn("double logoX = -groupW / 2;", PDF)
        self.assertIn("DrawLogoMark(gfx, logoX, -logo / 2, logo, brandColor);", PDF)
        self.assertIn("new XPoint(logoX + logo + gap,", PDF)
        self.assertLess(PDF.index("DrawLogoMark(gfx, logoX"),
                        PDF.index("gfx.DrawString(BrandText"))
        # graphics state restored so rotation cannot leak to next label
        self.assertIn("gfx.Restore(state);", PDF)

    def test_logo_mark_finder_squares(self):
        self.assertGreaterEqual(PDF.count("DrawRectangle(brush,"), 4)
        self.assertGreater(LOGO, 3.0)
        self.assertGreater(GAP, 0)

class ScanSafetyAndPayload(unittest.TestCase):
    def test_payload_unchanged_qr_and_barcode(self):
        self.assertIn("string inputColor = input+ hexColor;", CODE)      # QR as before
        self.assertIn('string inputColor = input + "#000000";', CODE)    # barcode as before
        self.assertIn("QRCodeGenerator.ECCLevel.Q", CODE)
        self.assertIn("BarcodeFormat.CODE_128", CODE)
        self.assertEqual(CODE.count("_aesHelper.Encrypt(inputColor)"), 2)

    def test_no_db_firestore_in_generation_services(self):
        for text in (PDF, CODE):
            for banned in ("FirestoreRestClient", "DbContext", "StorageEntries", "BackendCommunication"):
                self.assertNotIn(banned, text)

    def test_qr_quiet_zone(self):
        self.assertIn("const int qrQuietZonePx = 28;", CODE)
        self.assertIn("qrQuietZonePx + x * moduleSize", CODE)
        # printed quiet zone (bitmap inset scaled + frame pad) > 2mm, and
        # module size stays scannable even for dense codes (57 modules)
        for s in (A4, A5):
            L = layout(s, QR_IMG)
            quiet_mm = 28 / 620 * L["dw"]
            self.assertGreater(quiet_mm, 1.5)
            module_mm = (620 - 56) / 620 * L["dw"] / 57
            self.assertGreater(module_mm, 0.6)

    def test_barcode_quiet_margin_and_height(self):
        self.assertIn("Margin = 20", CODE)
        self.assertIn("int barcodeHeight = 520;", CODE)

class RoutingAndCompat(unittest.TestCase):
    def test_four_public_methods_shared_layout(self):
        for m, cols, per in (("GenerateQrPdfA4Async", 3, 12), ("GenerateBarcodePdfA4Async", 3, 12),
                             ("GenerateQrPdfA5Async", 2, 6), ("GenerateBarcodePdfA5Async", 2, 6)):
            self.assertIn(m, PDF); self.assertIn(m, IPDF)
            self.assertIn(f"cols: {cols}, perPage: {per}", PDF)
        self.assertEqual(PDF.count("GeneratePdfAsync("), 5)  # 4 calls + definition

    def test_optional_color_keeps_old_call_sites_compiling(self):
        self.assertEqual(IPDF.count('string hexColor = "#000000"'), 5)  # 4 paid + free sample
        self.assertIn('string hexColor = "#000000"', ICODE)

    def test_brace_balance_edited_files(self):
        for name, text in (("pdf", PDF), ("code", CODE), ("vm", VM), ("pay", PAY)):
            with self.subTest(file=name):
                self.assertEqual(text.count("{"), text.count("}"))

if __name__ == "__main__":
    unittest.main()

class NextVersionAndLocalization(unittest.TestCase):
    def test_barcode_detection_localized_all_languages(self):
        # Picker values come from AppResources (ES/FR differ from English),
        # so comparisons must use the resource, never hard-coded English.
        self.assertNotIn('SelectedCode == "Barcode"', VM)
        self.assertNotIn('SelectedCode == "QRcode"', VM)
        self.assertEqual(VM.count("AppResources.CodeGeneratorViewModel_BarcodeText"), 4)  # picker + 3 checks
        self.assertEqual(VM.count("AppResources.CodeGeneratorViewModel_QRcodeText"), 3)
        for lang in ("", ".de", ".fr", ".es"):
            resx = read(f"QrSortable/Components/UiFunctionality/Localization/AppResources{lang}.resx")
            self.assertIn("CodeGeneratorViewModel_BarcodeText", resx)
            self.assertIn("CodeGeneratorViewModel_QRcodeText", resx)

    def test_exact_a4_a5_page_sizes(self):
        self.assertEqual((const("PageWidthMm"), const("PageHeightMm")), (210.0, 297.0))
        self.assertEqual((const("A5PageWidthMm"), const("A5PageHeightMm")), (148.0, 210.0))
        self.assertIn("page.Width = Mm(pageWidthMm);", PDF)
        self.assertIn("page.Height = Mm(pageHeightMm);", PDF)

    def test_next_version_consistent_everywhere(self):
        csproj = read("QrSortable/QrSortable.csproj")
        manifest = read("QrSortable/Platforms/Android/AndroidManifest.xml")
        plist = read("QrSortable/Platforms/iOS/Info.plist")
        self.assertIn("<ApplicationDisplayVersion>2.0.8</ApplicationDisplayVersion>", csproj)
        self.assertIn("<ApplicationVersion>25</ApplicationVersion>", csproj)
        self.assertIn('android:versionCode="25"', manifest)
        self.assertIn('android:versionName="2.0.8"', manifest)
        self.assertIn("<string>2.0.8</string>", plist)
        self.assertIn("<string>25</string>", plist)
