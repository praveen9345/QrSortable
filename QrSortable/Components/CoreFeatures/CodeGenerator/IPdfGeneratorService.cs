namespace QrSortable.Components.CoreFeatures.CodeGenerator
{
    public interface IPdfGeneratorService
    {
        Task<byte[]> GenerateQrPdfA4Async(List<ImageSource> qrcodes, string hexColor = "#000000");
        Task<byte[]> GenerateBarcodePdfA4Async(List<ImageSource> barcodes, string hexColor = "#000000");
        Task<byte[]> GenerateQrPdfA5Async(List<ImageSource> qrcodes, string hexColor = "#000000");
        Task<byte[]> GenerateBarcodePdfA5Async(List<ImageSource> barcodes, string hexColor = "#000000");
    }
}
