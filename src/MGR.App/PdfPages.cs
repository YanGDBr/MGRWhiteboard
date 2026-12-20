using PDFtoImage;

using SkiaSharp;

namespace MGR.App;

/// <summary>
/// Leitura de PDF pelo PDFium (pacote PDFtoImage), sem rede: quantas páginas o arquivo tem e cada página como
/// imagem PNG com fundo branco, em resolução boa para dar zoom. O app é para Windows (o PDFium vem para ele).
/// </summary>
internal static class PdfPages
{
    /// <summary>Resolução das páginas (pontos por polegada).</summary>
    public const int Dpi = 150;

    public static int Count(byte[] pdf)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        return Conversion.GetPageCount(pdf);
    }

    public static byte[] RenderPng(byte[] pdf, int index)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        using var stream = new MemoryStream();
        Conversion.SavePng(stream, pdf, index, options: new RenderOptions(Dpi: Dpi, WithAnnotations: true, BackgroundColor: SKColors.White));
        return stream.ToArray();
    }
}
