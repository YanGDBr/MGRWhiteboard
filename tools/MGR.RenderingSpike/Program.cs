using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;

using SkiaSharp;

namespace MGR.RenderingSpike;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        string output = args.Length == 1 ? args[0] : DefaultOutput();
        Directory.CreateDirectory(output);
        AppBuilder.Configure<Application>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        Console.WriteLine($"Avalonia {typeof(Application).Assembly.GetName().Version}; " +
            $"SkiaSharp {typeof(SKCanvas).Assembly.GetName().Version}");
        BackendCase.Run(output);
    }

    private static string DefaultOutput()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MGR.RenderingSpike.csproj")))
            {
                return Path.Combine(directory.FullName, "out");
            }
        }

        throw new InvalidOperationException("Forneça o diretório de saída ao executar fora do projeto.");
    }

    internal static SKBitmap Capture(Control content, string? path)
    {
        var window = new Window
        {
            Width = 520,
            Height = 150,
            Background = Brushes.White,
            Content = content,
        };
        window.Show();
        try
        {
            using WriteableBitmap frame = window.CaptureRenderedFrame()
                ?? throw new InvalidOperationException("O Avalonia não produziu um quadro.");
            using var buffer = new MemoryStream();
            frame.Save(buffer, PngBitmapEncoderOptions.Default);
            buffer.Position = 0;
            SKBitmap bitmap = SKBitmap.Decode(buffer)
                ?? throw new InvalidOperationException("O quadro do Avalonia não pôde ser lido.");
            try
            {
                // Valida tinta real antes de guardar a imagem, inclusive no caso da operação Skia.
                _ = FindInk(bitmap, new Rect(0, 0, bitmap.Width, bitmap.Height));
                if (path is not null)
                {
                    File.WriteAllBytes(path, buffer.ToArray());
                    Console.WriteLine($"PNG: {path}");
                }
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }
        finally
        {
            window.Content = null;
            window.Close();
        }
    }

    internal static Point FindInk(SKBitmap bitmap, Rect bounds)
    {
        int right = Math.Min(bitmap.Width, (int)Math.Ceiling(bounds.Right));
        int bottom = Math.Min(bitmap.Height, (int)Math.Ceiling(bounds.Bottom));
        for (int y = Math.Max(0, (int)bounds.Top); y < bottom; y++)
        {
            for (int x = Math.Max(0, (int)bounds.Left); x < right; x++)
            {
                var pixel = new Point(x + 0.5, y + 0.5);
                SKColor color = bitmap.GetPixel(x, y);
                if (bounds.Contains(pixel) && color.Alpha > 200 && color.Red < 100 && color.Green < 100 && color.Blue < 100)
                {
                    return pixel;
                }
            }
        }

        throw new InvalidOperationException($"Nenhuma tinta encontrada em {bounds}.");
    }

    internal static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}