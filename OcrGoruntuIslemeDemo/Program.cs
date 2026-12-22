using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using OcrGoruntuIslemeDemo.Models;
using OcrGoruntuIslemeDemo.Services;
using Tesseract;

namespace OcrGoruntuIslemeDemo;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Any(a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase)))
        {
            return RunSelfTest();
        }

        int exportIdx = Array.FindIndex(args, a => a.Equals("--export-assets", StringComparison.OrdinalIgnoreCase));
        if (exportIdx >= 0)
        {
            string outDir = exportIdx + 1 < args.Length
                ? args[exportIdx + 1]
                : Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "..", "Teslim"));
            return RunExportAssets(outDir);
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }

    private static int RunSelfTest()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine("=== OcrGoruntuIslemeDemo Self-Test ===");

        try
        {
            var preprocessing = new ImagePreprocessingService();
            var ocr = new TesseractOcrService();

            using var sample = SampleImageGenerator.LoadDefaultSampleDocument();
            Console.WriteLine($"Sample loaded: {sample.Width}x{sample.Height}");

            // Ham görüntü OCR
            var raw = ocr.Recognize(sample, "tur", PageSegMode.Auto);
            Console.WriteLine($"[RAW OCR] Confidence: {raw.ConfidencePercent:F1}%, Time: {raw.ElapsedMs} ms, Length: {raw.Text.Length}");

            // Test 1: Otsu (Varsayılan)
            var otsuOpts = new OcrPipelineOptions
            {
                NoiseFilter = NoiseFilterType.Gaussian,
                NoiseKernelSize = 3,
                ThresholdMethod = ThresholdMethod.Otsu,
                EnableDocumentCrop = true,
                EnableDeskew = true
            };
            using var otsuRes = preprocessing.Process(sample, otsuOpts, out var otsuMat);
            using (otsuMat)
            {
                var otsuOcr = ocr.Recognize(otsuMat, "tur", PageSegMode.Auto);
                Console.WriteLine($"[OTSU] Thresh={otsuRes.ComputedThreshold:F0}, Skew={otsuRes.DetectedSkewAngle:F2}°, Regions={otsuRes.DetectedRegionCount}, Confidence={otsuOcr.ConfidencePercent:F1}%, Time={otsuOcr.ElapsedMs} ms");
            }

            // Test 2: Median + Adaptive Gaussian (Gölgeli / katlanmış belge fotoğrafı)
            var adaptOpts = new OcrPipelineOptions
            {
                NoiseFilter = NoiseFilterType.Median,
                NoiseKernelSize = 3,
                ThresholdMethod = ThresholdMethod.AdaptiveGaussian,
                AdaptiveBlockSize = 31,
                AdaptiveC = 12,
                EnableDocumentCrop = true,
                EnableDeskew = true
            };
            using var adaptRes = preprocessing.Process(sample, adaptOpts, out var adaptMat);
            using (adaptMat)
            {
                var adaptOcr = ocr.Recognize(adaptMat, "tur", PageSegMode.Auto);
                Console.WriteLine($"[ADAPTIVE GAUSSIAN] Skew={adaptRes.DetectedSkewAngle:F2}°, Regions={adaptRes.DetectedRegionCount}, Confidence={adaptOcr.ConfidencePercent:F1}%, Time={adaptOcr.ElapsedMs} ms");
                Console.WriteLine("--- Adaptive OCR Output Preview ---");
                Console.WriteLine(adaptOcr.Text);

                bool hasKeywords =
                    adaptOcr.Text.Contains("FOTOMETR", StringComparison.OrdinalIgnoreCase) ||
                    adaptOcr.Text.Contains("KOLOR", StringComparison.OrdinalIgnoreCase) ||
                    adaptOcr.Text.Contains("UYGULAMA", StringComparison.OrdinalIgnoreCase) ||
                    adaptOcr.Text.Contains("Spektrofotometre", StringComparison.OrdinalIgnoreCase);

                bool regionsOk = adaptRes.DetectedRegionCount > 0;
                bool textOk = adaptOcr.Text.Length > 200;

                Console.WriteLine($"Checks -> Keywords:{hasKeywords}, TextOk:{textOk}, RegionsOk:{regionsOk}");
                return (hasKeywords && textOk && regionsOk) ? 0 : 1;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"SELF-TEST FAILED: {ex}");
            return 1;
        }
    }

    private static int RunExportAssets(string teslimDir)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine($"=== Exporting Pipeline Assets to {teslimDir} ===");

        try
        {
            string imgDir = Path.Combine(teslimDir, "Gorseller");
            Directory.CreateDirectory(imgDir);

            var preprocessing = new ImagePreprocessingService();
            var ocr = new TesseractOcrService();

            using var sample = SampleImageGenerator.LoadDefaultSampleDocument();

            // 1. Raw OCR
            var rawOcr = ocr.Recognize(sample, "tur", PageSegMode.Auto);

            // 2. Otsu + Gaussian (Default)
            var otsuOpts = new OcrPipelineOptions
            {
                NoiseFilter = NoiseFilterType.Gaussian,
                NoiseKernelSize = 3,
                ThresholdMethod = ThresholdMethod.Otsu,
                EnableDocumentCrop = true,
                EnableDeskew = true
            };
            using var otsuRes = preprocessing.Process(sample, otsuOpts, out var otsuMat);
            (string Text, float ConfidencePercent, long ElapsedMs) otsuOcr;
            using (otsuMat)
            {
                otsuOcr = ocr.Recognize(otsuMat, "tur", PageSegMode.Auto);
            }

            // 3. Adaptive Gaussian + Median (Recommended)
            var adaptOpts = new OcrPipelineOptions
            {
                NoiseFilter = NoiseFilterType.Median,
                NoiseKernelSize = 3,
                ThresholdMethod = ThresholdMethod.AdaptiveGaussian,
                AdaptiveBlockSize = 31,
                AdaptiveC = 12,
                EnableDocumentCrop = true,
                EnableDeskew = true
            };
            using var adaptRes = preprocessing.Process(sample, adaptOpts, out var adaptMat);
            (string Text, float ConfidencePercent, long ElapsedMs) adaptOcr;
            using (adaptMat)
            {
                adaptOcr = ocr.Recognize(adaptMat, "tur", PageSegMode.Auto);
            }

            // Save individual stage PNGs
            SavePng(adaptRes.OriginalImage, Path.Combine(imgDir, "01_Orijinal.png"));
            SavePng(adaptRes.GrayscaleImage, Path.Combine(imgDir, "02_GriTonlama.png"));
            SavePng(adaptRes.DenoisedImage, Path.Combine(imgDir, "03_GurultuGiderme_Median.png"));
            SavePng(otsuRes.BinaryImage, Path.Combine(imgDir, "04_Esikleme_Otsu.png"));
            SavePng(adaptRes.BinaryImage, Path.Combine(imgDir, "04b_Esikleme_AdaptifGaussian.png"));
            SavePng(adaptRes.DeskewedMorphImage, Path.Combine(imgDir, "05_EgrilikVeMorfoloji.png"));
            SavePng(adaptRes.SegmentedImage, Path.Combine(imgDir, "06_Bolutleme_Kutular.png"));
            SavePng(otsuRes.HistogramImage, Path.Combine(imgDir, "07_Histogram_Otsu.png"));

            // Save composite 08: Otsu vs Adaptive Gaussian
            if (otsuRes.BinaryImage is not null && adaptRes.BinaryImage is not null)
            {
                CreateComparisonComposite(
                    otsuRes.BinaryImage,
                    adaptRes.BinaryImage,
                    $"Global Otsu Eşikleme (T = {otsuRes.ComputedThreshold:F0})",
                    "Katlanma gölgesi ve kenar koyuluğu etkisi",
                    "Adaptif Gaussian Eşikleme (Blok: 31x31, C: 12)",
                    "Yerel eşikleme ile gölgeli bölgelerde temiz metin",
                    Path.Combine(imgDir, "08_Otsu_vs_Adaptif.png"));
            }

            // Save composite 09: 2x3 Pipeline Summary
            if (adaptRes.OriginalImage is not null &&
                adaptRes.GrayscaleImage is not null &&
                adaptRes.DenoisedImage is not null &&
                adaptRes.BinaryImage is not null &&
                adaptRes.DeskewedMorphImage is not null &&
                adaptRes.SegmentedImage is not null)
            {
                var panels = new (Bitmap Image, string Title)[]
                {
                    (adaptRes.OriginalImage, "1. Orijinal Telefon Fotoğrafı"),
                    (adaptRes.GrayscaleImage, "2. Kağıt Kırpma + Gri Tonlama"),
                    (adaptRes.DenoisedImage, "3. Gürültü Giderme (Median 3x3)"),
                    (adaptRes.BinaryImage, "4. Adaptif Gaussian (31x31, C=12)"),
                    (adaptRes.DeskewedMorphImage, $"5. Eğrilik Düzeltme ({adaptRes.DetectedSkewAngle:+0.00;-0.00;0.00}°)"),
                    (adaptRes.SegmentedImage, $"6. Bölütleme ({adaptRes.DetectedRegionCount} Bölge)")
                };
                CreatePipelineGridComposite(panels, Path.Combine(imgDir, "09_BoruHatti_Ozet.png"));
            }

            // Gather hardware & environment info
            double totalRamGb = Math.Round(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024.0 * 1024.0 * 1024.0), 2);
            string cpuName = GetCpuNameFromRegistry();

            var metrics = new
            {
                generatedAtUtc = DateTime.UtcNow.ToString("O"),
                hardwareAndEnvironment = new
                {
                    cpuModel = cpuName,
                    logicalProcessors = Environment.ProcessorCount,
                    ramGb = totalRamGb,
                    osVersion = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                    osArchitecture = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),
                    dotNetRuntime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                    dotNetSdkVersion = "9.0.321",
                    targetFramework = "net9.0-windows (x64)",
                    openCvSharpVersion = "4.10.0.20241108",
                    tesseractVersion = "5.2.0",
                    tessdataLanguages = new[] { "tur", "eng" }
                },
                sampleImage = new
                {
                    fileName = SampleImageGenerator.DefaultSampleFileName,
                    description = "KMÜ Tıp Fakültesi Tıbbi Biyokimya AD Uygulama Ders Notu (gerçek telefon fotoğrafı)",
                    width = adaptRes.ImageWidth,
                    height = adaptRes.ImageHeight,
                    croppedWidth = adaptRes.GrayscaleImage?.Width ?? 0,
                    croppedHeight = adaptRes.GrayscaleImage?.Height ?? 0,
                    documentCropEnabled = true,
                    meanIntensity = Math.Round(adaptRes.MeanIntensity, 2),
                    stdDevIntensity = Math.Round(adaptRes.StdDevIntensity, 2)
                },
                benchmarks = new
                {
                    rawOcr = new
                    {
                        confidencePercent = Math.Round(rawOcr.ConfidencePercent, 1),
                        ocrElapsedMs = rawOcr.ElapsedMs,
                        charCount = rawOcr.Text.Length,
                        textSnippet = rawOcr.Text
                    },
                    otsuGaussian = new
                    {
                        noiseFilter = "Gaussian (3x3)",
                        thresholdMethod = "Otsu",
                        computedThreshold = Math.Round(otsuRes.ComputedThreshold, 0),
                        detectedSkewAngle = Math.Round(otsuRes.DetectedSkewAngle, 2),
                        detectedRegionCount = otsuRes.DetectedRegionCount,
                        blackPixelRatioPercent = Math.Round(otsuRes.BlackPixelRatio, 2),
                        preprocessingElapsedMs = otsuRes.PreprocessingElapsedMs,
                        confidencePercent = Math.Round(otsuOcr.ConfidencePercent, 1),
                        ocrElapsedMs = otsuOcr.ElapsedMs,
                        charCount = otsuOcr.Text.Length,
                        textSnippet = otsuOcr.Text
                    },
                    adaptiveGaussianMedian = new
                    {
                        noiseFilter = "Median (3x3)",
                        thresholdMethod = "AdaptiveGaussian (block=31, C=12)",
                        detectedSkewAngle = Math.Round(adaptRes.DetectedSkewAngle, 2),
                        detectedRegionCount = adaptRes.DetectedRegionCount,
                        blackPixelRatioPercent = Math.Round(adaptRes.BlackPixelRatio, 2),
                        preprocessingElapsedMs = adaptRes.PreprocessingElapsedMs,
                        confidencePercent = Math.Round(adaptOcr.ConfidencePercent, 1),
                        ocrElapsedMs = adaptOcr.ElapsedMs,
                        charCount = adaptOcr.Text.Length,
                        textSnippet = adaptOcr.Text
                    }
                }
            };

            string metricsPath = Path.Combine(teslimDir, "metrics.json");
            var jsonOpts = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };
            File.WriteAllText(metricsPath, JsonSerializer.Serialize(metrics, jsonOpts), new UTF8Encoding(false));

            Console.WriteLine($"Assets exported to: {imgDir}");
            Console.WriteLine($"Metrics saved to: {metricsPath}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"EXPORT FAILED: {ex}");
            return 1;
        }
    }

    private static string GetCpuNameFromRegistry()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            return key?.GetValue("ProcessorNameString")?.ToString()?.Trim() ?? "Unknown CPU";
        }
        catch
        {
            return "Unknown CPU";
        }
    }

    private static void SavePng(Bitmap? bmp, string path)
    {
        if (bmp is null)
            throw new InvalidOperationException($"Görüntü oluşturulamadı: {path}");
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    private static void CreateComparisonComposite(
        Bitmap leftImg,
        Bitmap rightImg,
        string leftTitle,
        string leftSub,
        string rightTitle,
        string rightSub,
        string outputPath)
    {
        const int pad = 28;
        const int gap = 24;
        const int headerH = 74;
        const int panelW = 620;
        int panelH = (int)Math.Round(panelW * ((double)leftImg.Height / leftImg.Width));
        int totalW = pad * 2 + panelW * 2 + gap;
        int totalH = pad * 2 + headerH + panelH;

        using var canvas = new Bitmap(totalW, totalH);
        using var g = Graphics.FromImage(canvas);
        g.Clear(Color.FromArgb(245, 247, 250));
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using var titleFont = new Font("Segoe UI", 16, FontStyle.Bold);
        using var subFont = new Font("Segoe UI", 11.5f, FontStyle.Regular);
        using var leftAccent = new SolidBrush(Color.FromArgb(192, 57, 43));
        using var rightAccent = new SolidBrush(Color.FromArgb(30, 132, 73));
        using var darkText = new SolidBrush(Color.FromArgb(26, 35, 50));
        using var borderPen = new Pen(Color.FromArgb(200, 208, 218), 2);

        // Left panel
        int lx = pad;
        g.FillRectangle(leftAccent, lx, pad, 6, 52);
        g.DrawString(leftTitle, titleFont, darkText, lx + 16, pad);
        g.DrawString(leftSub, subFont, leftAccent, lx + 16, pad + 30);
        g.DrawImage(leftImg, lx, pad + headerH, panelW, panelH);
        g.DrawRectangle(borderPen, lx, pad + headerH, panelW, panelH);

        // Right panel
        int rx = pad + panelW + gap;
        g.FillRectangle(rightAccent, rx, pad, 6, 52);
        g.DrawString(rightTitle, titleFont, darkText, rx + 16, pad);
        g.DrawString(rightSub, subFont, rightAccent, rx + 16, pad + 30);
        g.DrawImage(rightImg, rx, pad + headerH, panelW, panelH);
        g.DrawRectangle(borderPen, rx, pad + headerH, panelW, panelH);

        canvas.Save(outputPath, System.Drawing.Imaging.ImageFormat.Png);
    }

    private static void CreatePipelineGridComposite((Bitmap Image, string Title)[] panels, string outputPath)
    {
        const int cols = 3;
        const int rows = 2;
        const int pad = 24;
        const int gapX = 20;
        const int gapY = 24;
        const int labelH = 38;
        const int cellW = 460;
        int cellH = (int)Math.Round(cellW * ((double)panels[0].Image.Height / panels[0].Image.Width));
        int totalW = pad * 2 + cols * cellW + (cols - 1) * gapX;
        int totalH = pad * 2 + rows * (labelH + cellH) + (rows - 1) * gapY;

        using var canvas = new Bitmap(totalW, totalH);
        using var g = Graphics.FromImage(canvas);
        g.Clear(Color.FromArgb(245, 247, 250));
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using var labelFont = new Font("Segoe UI", 12f, FontStyle.Bold);
        using var headerBg = new SolidBrush(Color.FromArgb(26, 46, 76));
        using var cellBg = new SolidBrush(Color.White);
        using var whiteText = new SolidBrush(Color.White);
        using var borderPen = new Pen(Color.FromArgb(195, 204, 216), 2);

        for (int i = 0; i < panels.Length && i < cols * rows; i++)
        {
            int r = i / cols;
            int c = i % cols;
            int x = pad + c * (cellW + gapX);
            int y = pad + r * (labelH + cellH + gapY);

            g.FillRectangle(headerBg, x, y, cellW, labelH);
            g.DrawString(panels[i].Title, labelFont, whiteText, x + 10, y + 8);
            g.FillRectangle(cellBg, x, y + labelH, cellW, cellH);

            var img = panels[i].Image;
            double scale = Math.Min((double)cellW / img.Width, (double)cellH / img.Height);
            int drawW = (int)Math.Round(img.Width * scale);
            int drawH = (int)Math.Round(img.Height * scale);
            int drawX = x + (cellW - drawW) / 2;
            int drawY = y + labelH + (cellH - drawH) / 2;

            g.DrawImage(img, drawX, drawY, drawW, drawH);
            g.DrawRectangle(borderPen, x, y, cellW, labelH + cellH);
        }

        canvas.Save(outputPath, System.Drawing.Imaging.ImageFormat.Png);
    }
}
