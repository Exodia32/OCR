using System.Diagnostics;
using OpenCvSharp;
using Tesseract;

namespace OcrGoruntuIslemeDemo.Services;

/// <summary>
/// Tesseract OCR motorunu çevrimdışı (tessdata) üzerinden çalıştıran servis.
/// </summary>
public sealed class TesseractOcrService
{
    public string ResolveTessdataPath()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "tessdata"),
            Path.Combine(Environment.CurrentDirectory, "tessdata"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "tessdata"))
        };

        foreach (var path in candidates)
        {
            if (Directory.Exists(path) && Directory.GetFiles(path, "*.traineddata").Length > 0)
                return path;
        }

        throw new DirectoryNotFoundException(
            $"Tesseract dil veri klasörü ('tessdata') bulunamadı. Kontrol edilen yollar: {string.Join("; ", candidates)}");
    }

    public (string Text, float ConfidencePercent, long ElapsedMs) Recognize(
        Mat image,
        string language = "tur",
        PageSegMode pageSegMode = PageSegMode.Auto)
    {
        if (image is null || image.Empty())
            throw new ArgumentException("OCR için verilen görüntü boş.", nameof(image));

        string tessdataPath = ResolveTessdataPath();
        var sw = Stopwatch.StartNew();

        Cv2.ImEncode(".png", image, out byte[] pngBytes);
        using var pix = Pix.LoadFromMemory(pngBytes);
        using var engine = new TesseractEngine(tessdataPath, language, EngineMode.Default);
        using var page = engine.Process(pix, pageSegMode);

        string text = page.GetText() ?? string.Empty;
        float confidence = page.GetMeanConfidence() * 100f;

        sw.Stop();
        return (text.Trim(), confidence, sw.ElapsedMilliseconds);
    }
}
