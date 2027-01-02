namespace QrSortable.Components.CoreFeatures.CodeGenerator
{
    using PdfSharpCore.Drawing;
    using PdfSharpCore.Pdf;

    /// <summary>
    /// Branding v3 label PDFs (A4/A5, QR/barcode).
    ///
    /// Every QR label cell gets a thick rounded frame in the user-selected
    /// colour; barcode labels are whole-label black-and-white (frame, code,
    /// tag, logo, qrsortable.com and bars all black). Inside the frame, on
    /// the left, a small logo mark sits in front of the rotated text
    /// "qrsortable.com" (same colour, reading bottom-to-top). The code image (human-readable code on top,
    /// QR/barcode in the middle, tag below, drawn by CodeGeneratorService)
    /// is centred, aspect-preserved, in the remaining space inside the
    /// frame, so the frame/branding never touches the code's quiet zone.
    ///
    /// This service only lays out images: it never changes the encoded
    /// payload, the database, or Firestore data, so labels printed by older
    /// versions keep scanning exactly as before.
    /// </summary>
    public class PdfGeneratorService : IPdfGeneratorService
    {
        // ── A4 label sheet physical dimensions (mm) ──────────────────────────
        private const double PageWidthMm = 210.0;
        private const double PageHeightMm = 297.0;
        private const double CellWidthMm = 70.0;   // 3 × 70 = 210 → no side margin
        private const double CellHeightMm = 67.7;
        private const double TopMarginMm = 13.1;   // top white strip

        // ── A5 label sheet physical dimensions (mm) ──────────────────────────
        private const double A5PageWidthMm = 148.0;
        private const double A5PageHeightMm = 210.0;
        private const double A5CellWidthMm = 74.0;   // 2 × 74 = 148 → no side margin
        private const double A5CellHeightMm = 66.3;   // (210 - 10.1 top margin) / 3 rows
        private const double A5TopMarginMm = 10.1;

        // ── Branding v3 frame / left vertical branding (mm) ──────────────────
        private const double FrameInsetMm = 1.2;       // frame outer edge inside the cell
        private const double FrameThicknessMm = 1.4;   // thick frame stroke
        private const double FrameCornerRadiusMm = 2.2;
        private const double LeftStripMm = 7.0;        // vertical logo + qrsortable.com strip
        private const double InnerPadMm = 2.0;         // quiet padding inside the frame
        private const double LogoSizeMm = 4.2;         // small logo mark in front of the text
        private const double LogoTextGapMm = 1.6;
        private const double BrandFontPt = 8.5;
        private const string BrandText = "qrsortable.com";

        private static double Mm(double mm) => XUnit.FromMillimeter(mm).Point;

        // ────────────────────────────────────────────────────────────────────
        //  Public entry points (signatures kept; hexColor is optional so any
        //  older call site still compiles and renders black branding).
        // ────────────────────────────────────────────────────────────────────
        public Task<byte[]> GenerateQrPdfA4Async(List<ImageSource> qrcodes, string hexColor = "#000000") =>
            GeneratePdfAsync(qrcodes, PageWidthMm, PageHeightMm, CellWidthMm, CellHeightMm,
                TopMarginMm, cols: 3, perPage: 12, hexColor);

        public Task<byte[]> GenerateBarcodePdfA4Async(List<ImageSource> barcodes, string hexColor = "#000000") =>
            // Whole barcode label B/W: ignore any selected colour.
            GeneratePdfAsync(barcodes, PageWidthMm, PageHeightMm, CellWidthMm, CellHeightMm,
                TopMarginMm, cols: 3, perPage: 12, "#000000");

        public Task<byte[]> GenerateQrPdfA5Async(List<ImageSource> qrcodes, string hexColor = "#000000") =>
            GeneratePdfAsync(qrcodes, A5PageWidthMm, A5PageHeightMm, A5CellWidthMm, A5CellHeightMm,
                A5TopMarginMm, cols: 2, perPage: 6, hexColor);

        public Task<byte[]> GenerateBarcodePdfA5Async(List<ImageSource> barcodes, string hexColor = "#000000") =>
            // Whole barcode label B/W: ignore any selected colour.
            GeneratePdfAsync(barcodes, A5PageWidthMm, A5PageHeightMm, A5CellWidthMm, A5CellHeightMm,
                A5TopMarginMm, cols: 2, perPage: 6, "#000000");

        public Task<byte[]> GenerateSamplePdfAsync(List<ImageSource> qrcodes, List<ImageSource> barcodes,
            string pageType = "A4", string hexColor = "#000000")
        {
            bool a5 = !string.IsNullOrWhiteSpace(pageType) &&
                      pageType.Contains("A5", StringComparison.OrdinalIgnoreCase);
            return Task.Run(() =>
            {
                using var document = new PdfDocument();
                // QR page in selected colour, then barcode page forced B/W.
                AddPages(document, qrcodes,
                    a5 ? A5PageWidthMm : PageWidthMm, a5 ? A5PageHeightMm : PageHeightMm,
                    a5 ? A5CellWidthMm : CellWidthMm, a5 ? A5CellHeightMm : CellHeightMm,
                    a5 ? A5TopMarginMm : TopMarginMm, a5 ? 2 : 3, a5 ? 6 : 12, hexColor, sample: true);
                AddPages(document, barcodes,
                    a5 ? A5PageWidthMm : PageWidthMm, a5 ? A5PageHeightMm : PageHeightMm,
                    a5 ? A5CellWidthMm : CellWidthMm, a5 ? A5CellHeightMm : CellHeightMm,
                    a5 ? A5TopMarginMm : TopMarginMm, a5 ? 2 : 3, a5 ? 6 : 12, "#000000", sample: true);
                using var ms = new MemoryStream();
                document.Save(ms);
                return ms.ToArray();
            });
        }

        // ────────────────────────────────────────────────────────────────────
        //  Shared layout for QR and barcode, A4 and A5.
        // ────────────────────────────────────────────────────────────────────
        private static Task<byte[]> GeneratePdfAsync(
            List<ImageSource> codes,
            double pageWidthMm, double pageHeightMm,
            double cellWidthMm, double cellHeightMm, double topMarginMm,
            int cols, int perPage, string hexColor)
        {
            return Task.Run(() =>
            {
                using var document = new PdfDocument();
                AddPages(document, codes, pageWidthMm, pageHeightMm, cellWidthMm,
                    cellHeightMm, topMarginMm, cols, perPage, hexColor, sample: false);
                using var ms = new MemoryStream();
                document.Save(ms);
                return ms.ToArray();
            });
        }

        private static void AddPages(
            PdfDocument document, List<ImageSource> codes,
            double pageWidthMm, double pageHeightMm,
            double cellWidthMm, double cellHeightMm, double topMarginMm,
            int cols, int perPage, string hexColor, bool sample)
        {
            {

                double cellW = Mm(cellWidthMm);
                double cellH = Mm(cellHeightMm);
                double topM = Mm(topMarginMm);
                XColor brandColor = ParseHexColor(hexColor);

                for (int i = 0; i < codes.Count; i += perPage)
                {
                    var page = document.AddPage();
                    page.Width = Mm(pageWidthMm);
                    page.Height = Mm(pageHeightMm);
                    using var gfx = XGraphics.FromPdfPage(page);

                    for (int j = 0; j < perPage && i + j < codes.Count; j++)
                    {
                        double cellX = (j % cols) * cellW;
                        double cellY = topM + (j / cols) * cellH;

                        using var stream = ((StreamImageSource)codes[i + j])
                            .Stream(CancellationToken.None).Result;
                        using var img = XImage.FromStream(() => stream);

                        DrawBrandedLabel(gfx, img, cellX, cellY, cellW, cellH, brandColor);
                    }

                    if (sample) DrawSampleHeader(gfx, pageWidthMm, topMarginMm);
                }
            }
        }

        /// <summary>Clearly mark free sample sheets in the top white strip.</summary>
        private static void DrawSampleHeader(XGraphics gfx, double pageWidthMm, double topMarginMm)
        {
            var font = new XFont("OpenSans", 14, XFontStyle.Bold);
            gfx.DrawString("SAMPLE", font, XBrushes.Red,
                new XRect(0, 0, Mm(pageWidthMm), Mm(topMarginMm)), XStringFormats.Center);
        }

        private static void DrawBrandedLabel(
            XGraphics gfx, XImage img,
            double cellX, double cellY, double cellW, double cellH,
            XColor brandColor)
        {
            // Frame outer edge, inset inside the cell so neighbouring frames
            // never merge and the stroke is never clipped by the cell edge.
            double frameX = cellX + Mm(FrameInsetMm);
            double frameY = cellY + Mm(FrameInsetMm);
            double frameW = cellW - 2 * Mm(FrameInsetMm);
            double frameH = cellH - 2 * Mm(FrameInsetMm);
            double thickness = Mm(FrameThicknessMm);

            var framePen = new XPen(brandColor, thickness);
            gfx.DrawRoundedRectangle(
                framePen,
                new XRect(frameX + thickness / 2, frameY + thickness / 2,
                          frameW - thickness, frameH - thickness),
                new XSize(Mm(FrameCornerRadiusMm), Mm(FrameCornerRadiusMm)));

            // Left vertical branding inside the frame.
            double innerLeft = frameX + thickness;
            DrawVerticalBranding(gfx, innerLeft + Mm(LeftStripMm) / 2,
                frameY + frameH / 2, brandColor);

            // Code image: centred (both axes), aspect preserved, in the
            // space right of the branding strip, with quiet padding on
            // every side so nothing encroaches on the scan quiet zone.
            double contentX = innerLeft + Mm(LeftStripMm);
            double contentY = frameY + thickness + Mm(InnerPadMm);
            double contentW = frameX + frameW - thickness - Mm(InnerPadMm) - contentX;
            double contentH = frameH - 2 * thickness - 2 * Mm(InnerPadMm);

            double aspect = img.PixelHeight > 0
                ? (double)img.PixelWidth / img.PixelHeight
                : 1.0;
            double drawW = Math.Min(contentW, contentH * aspect);
            double drawH = drawW / aspect;
            double drawX = contentX + (contentW - drawW) / 2;
            double drawY = contentY + (contentH - drawH) / 2;

            gfx.DrawImage(img, drawX, drawY, drawW, drawH);
        }

        /// <summary>
        /// Small logo mark in front of "qrsortable.com", the pair rotated
        /// -90 degrees (reading bottom-to-top) and centred as one group on
        /// the left strip. Logo and text use the label colour (black for
        /// whole-label B/W barcode labels).
        /// </summary>
        private static void DrawVerticalBranding(
            XGraphics gfx, double stripCenterX, double centerY, XColor brandColor)
        {
            var font = new XFont("OpenSans", BrandFontPt, XFontStyle.Bold);
            var brush = new XSolidBrush(brandColor);
            double textW = gfx.MeasureString(BrandText, font).Width;
            double logo = Mm(LogoSizeMm);
            double gap = Mm(LogoTextGapMm);
            double groupW = logo + gap + textW;

            var state = gfx.Save();
            try
            {
                gfx.TranslateTransform(stripCenterX, centerY);
                gfx.RotateTransform(-90);

                // Logo first ("in front of" the text when reading the
                // rotated line), then the text after it. In rotated
                // coordinates x runs along the strip, y across it.
                double logoX = -groupW / 2;
                DrawLogoMark(gfx, logoX, -logo / 2, logo, brandColor);

                // Baseline offset roughly centres the text across the strip.
                gfx.DrawString(BrandText, font, brush,
                    new XPoint(logoX + logo + gap, BrandFontPt * 0.35));
            }
            finally
            {
                gfx.Restore(state);
            }
        }

        /// <summary>
        /// Minimal QrSortable logo mark drawn as vectors (no raster asset
        /// needed at print size): rounded square outline with three QR
        /// finder squares, all in the label colour on white (black for barcode).
        /// </summary>
        private static void DrawLogoMark(
            XGraphics gfx, double x, double y, double size, XColor brandColor)
        {
            var pen = new XPen(brandColor, size * 0.09);
            var brush = new XSolidBrush(brandColor);
            gfx.DrawRoundedRectangle(pen,
                new XRect(x + size * 0.045, y + size * 0.045, size * 0.91, size * 0.91),
                new XSize(size * 0.18, size * 0.18));

            double finder = size * 0.24;
            double inset = size * 0.16;
            double far = size - inset - finder;
            gfx.DrawRectangle(brush, x + inset, y + inset, finder, finder); // top-left
            gfx.DrawRectangle(brush, x + far, y + inset, finder, finder);   // top-right
            gfx.DrawRectangle(brush, x + inset, y + far, finder, finder);   // bottom-left
            gfx.DrawRectangle(brush, x + far + finder * 0.35, y + far + finder * 0.35,
                finder * 0.65, finder * 0.65);                               // bottom-right module
        }

        /// <summary>Parse "#RRGGBB" (or "RRGGBB"); anything else is black.</summary>
        private static XColor ParseHexColor(string hexColor)
        {
            if (!string.IsNullOrWhiteSpace(hexColor))
            {
                string hex = hexColor.Trim().TrimStart('#');
                if (hex.Length == 6 &&
                    int.TryParse(hex.Substring(0, 2), System.Globalization.NumberStyles.HexNumber, null, out int r) &&
                    int.TryParse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber, null, out int g) &&
                    int.TryParse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber, null, out int b))
                {
                    return XColor.FromArgb(r, g, b);
                }
            }
            return XColors.Black;
        }
    }
}
