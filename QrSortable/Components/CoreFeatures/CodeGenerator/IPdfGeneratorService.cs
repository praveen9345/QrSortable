namespace QrSortable.Components.CoreFeatures.CodeGenerator
{
    public interface IPdfGeneratorService
    {
        Task<byte[]> GenerateQrPdfA4Async(List<ImageSource> qrcodes, string hexColor = "#000000");
        Task<byte[]> GenerateBarcodePdfA4Async(List<ImageSource> barcodes, string hexColor = "#000000");
        Task<byte[]> GenerateQrPdfA5Async(List<ImageSource> qrcodes, string hexColor = "#000000");
        Task<byte[]> GenerateBarcodePdfA5Async(List<ImageSource> barcodes, string hexColor = "#000000");

        /// <summary>
        /// Free sample sheet(s): one framed QR page in the selected colour
        /// plus one whole-label black-and-white barcode page, both clearly
        /// marked SAMPLE. pageType "A5" selects A5, anything else A4.
        /// No payment, subscription, backend or database involvement.
        /// </summary>
        Task<byte[]> GenerateSamplePdfAsync(List<ImageSource> qrcodes, List<ImageSource> barcodes,
            string pageType = "A4", string hexColor = "#000000");
    }
}
