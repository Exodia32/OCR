using System.Diagnostics;
using System.Drawing;
using OcrGoruntuIslemeDemo.Models;
using OpenCvSharp;
using OpenCvSharp.Extensions;

namespace OcrGoruntuIslemeDemo.Services;

/// <summary>
/// Sayısal Görüntü İşleme ders müfredatına uygun adım adım OCR ön işleme boru hattı.
/// 1) Gri Tonlama -> 2) Gürültü Giderme -> 3) Eşikleme (Otsu/Adaptif/Sabit)
/// -> 4) Eğrilik Düzeltme (Deskew) -> 5) Morfolojik İşlemler -> 6) Bölütleme (Bounding Box)
/// </summary>
public sealed class ImagePreprocessingService
{
    public OcrPipelineResult Process(Mat sourceMat, OcrPipelineOptions options, out Mat finalForOcr)
    {
        if (sourceMat is null || sourceMat.Empty())
            throw new ArgumentException("Kaynak görüntü boş olamaz.", nameof(sourceMat));

        var sw = Stopwatch.StartNew();
        var result = new OcrPipelineResult();

        using var rawBgr = EnsureBgr(sourceMat);
        using var originalBgr = (rawBgr.Width > 1800 || rawBgr.Height > 1800)
            ? SampleImageGenerator.ResizeIfNeeded(rawBgr, 1600)
            : rawBgr.Clone();

        result.ImageWidth = originalBgr.Width;
        result.ImageHeight = originalBgr.Height;
        result.OriginalImage = BitmapConverter.ToBitmap(originalBgr);

        // Opsiyonel: Masa/arka plandan beyaz kağıt alanını otomatik tespit edip kırp
        using var workingBgr = options.EnableDocumentCrop
            ? CropDocumentRegion(originalBgr)
            : originalBgr.Clone();

        // 1. AŞAMA: Gri Tonlama (Grayscale Conversion)
        // Formül: Y = 0.299*R + 0.587*G + 0.114*B (3 kanal yerine tek parlaklık kanalı)
        using var gray = new Mat();
        Cv2.CvtColor(workingBgr, gray, ColorConversionCodes.BGR2GRAY);
        Cv2.MeanStdDev(gray, out Scalar meanScalar, out Scalar stdScalar);
        result.MeanIntensity = meanScalar.Val0;
        result.StdDevIntensity = stdScalar.Val0;
        result.GrayscaleImage = BitmapConverter.ToBitmap(gray);

        // 2. AŞAMA: Gürültü Giderme (Spatial Filtering: Gaussian / Median Blur)
        using var denoised = ApplyNoiseFilter(gray, options);
        result.DenoisedImage = BitmapConverter.ToBitmap(denoised);

        // 3. AŞAMA: İkileştirme / Eşikleme (Binarization / Thresholding)
        using var binary = ApplyThreshold(denoised, options, out double computedThreshold, out double? histogramThresholdLine);
        result.ComputedThreshold = computedThreshold;
        result.BinaryImage = BitmapConverter.ToBitmap(binary);

        // 4. AŞAMA: Eğrilik Düzeltme (Deskewing via MinAreaRect + WarpAffine)
        using var deskewed = options.EnableDeskew
            ? DeskewBinary(binary, out double detectedAngle)
            : CreateNoDeskewCopy(binary, out detectedAngle);
        result.DetectedSkewAngle = detectedAngle;

        // 5. AŞAMA: Morfolojik İşlemler (Erosion / Dilation / Opening / Closing)
        using var morphed = ApplyMorphology(deskewed, options);
        result.DeskewedMorphImage = BitmapConverter.ToBitmap(morphed);

        long totalPixels = (long)morphed.Width * morphed.Height;
        long whitePixels = Cv2.CountNonZero(morphed);
        result.BlackPixelRatio = totalPixels > 0
            ? (double)(totalPixels - whitePixels) / totalPixels * 100.0
            : 0.0;

        // 6. AŞAMA: Bölütleme (Metin Satırı / Blok Kutulama - Segmentation & Bounding Boxes)
        using var segmented = SegmentTextRegions(morphed, options, out var regions);
        result.DetectedRegions = regions;
        result.DetectedRegionCount = regions.Count;
        result.SegmentedImage = BitmapConverter.ToBitmap(segmented);

        // Histogram Görselleştirme
        using var histogramMat = RenderHistogramMat(gray, histogramThresholdLine);
        result.HistogramImage = BitmapConverter.ToBitmap(histogramMat);

        sw.Stop();
        result.PreprocessingElapsedMs = sw.ElapsedMilliseconds;

        finalForOcr = morphed.Clone();
        return result;
    }

    private static Mat EnsureBgr(Mat src)
    {
        var dst = new Mat();
        if (src.Channels() == 3)
        {
            src.CopyTo(dst);
        }
        else if (src.Channels() == 4)
        {
            Cv2.CvtColor(src, dst, ColorConversionCodes.BGRA2BGR);
        }
        else if (src.Channels() == 1)
        {
            Cv2.CvtColor(src, dst, ColorConversionCodes.GRAY2BGR);
        }
        else
        {
            src.CopyTo(dst);
        }

        return dst;
    }

    private static Mat CropDocumentRegion(Mat originalBgr)
    {
        using var gray = new Mat();
        Cv2.CvtColor(originalBgr, gray, ColorConversionCodes.BGR2GRAY);
        using var blurred = new Mat();
        Cv2.GaussianBlur(gray, blurred, new OpenCvSharp.Size(7, 7), 0);

        using var mask = new Mat();
        Cv2.Threshold(blurred, mask, 0, 255, ThresholdTypes.Binary | ThresholdTypes.Otsu);

        // Metin ve katlanma boşluklarını kapatıp arka plan gürültülerini temizle
        using var kernel = Cv2.GetStructuringElement(MorphShapes.Rect, new OpenCvSharp.Size(15, 15));
        using var closed = new Mat();
        Cv2.MorphologyEx(mask, closed, MorphTypes.Close, kernel);
        using var cleaned = new Mat();
        Cv2.MorphologyEx(closed, cleaned, MorphTypes.Open, kernel);

        Cv2.FindContours(
            cleaned,
            out OpenCvSharp.Point[][] contours,
            out _,
            RetrievalModes.External,
            ContourApproximationModes.ApproxSimple);

        double totalArea = (double)originalBgr.Width * originalBgr.Height;
        double bestArea = 0;
        OpenCvSharp.Point[]? bestContour = null;

        foreach (var contour in contours)
        {
            double area = Cv2.ContourArea(contour);
            if (area > bestArea && area >= totalArea * 0.20 && area <= totalArea * 0.95)
            {
                bestArea = area;
                bestContour = contour;
            }
        }

        if (bestContour is null)
            return originalBgr.Clone();

        Rect rect = Cv2.BoundingRect(bestContour);
        if (rect.Width < originalBgr.Width * 0.35 || rect.Height < originalBgr.Height * 0.35)
            return originalBgr.Clone();

        // Kenar metinlerinin kesilmemesi için küçük bir güvenlik payı (padding) ekle
        int pad = Math.Max(4, Math.Min(originalBgr.Width, originalBgr.Height) / 100);
        int x1 = Math.Max(0, rect.X - pad);
        int y1 = Math.Max(0, rect.Y - pad);
        int x2 = Math.Min(originalBgr.Width, rect.X + rect.Width + pad);
        int y2 = Math.Min(originalBgr.Height, rect.Y + rect.Height + pad);
        var safeRect = new Rect(x1, y1, x2 - x1, y2 - y1);

        using var cropped = new Mat(originalBgr, safeRect);
        return cropped.Clone();
    }

    private static Mat ApplyNoiseFilter(Mat gray, OcrPipelineOptions options)
    {
        var denoised = new Mat();
        int k = Math.Max(1, options.NoiseKernelSize);
        if (k % 2 == 0) k++;

        switch (options.NoiseFilter)
        {
            case NoiseFilterType.Gaussian:
                if (k <= 1)
                    gray.CopyTo(denoised);
                else
                    Cv2.GaussianBlur(gray, denoised, new OpenCvSharp.Size(k, k), 0);
                break;

            case NoiseFilterType.Median:
                int mk = Math.Max(3, k);
                Cv2.MedianBlur(gray, denoised, mk);
                break;

            case NoiseFilterType.None:
            default:
                gray.CopyTo(denoised);
                break;
        }

        return denoised;
    }

    private static Mat ApplyThreshold(
        Mat denoised,
        OcrPipelineOptions options,
        out double computedThreshold,
        out double? histogramThresholdLine)
    {
        var binary = new Mat();
        computedThreshold = -1;
        histogramThresholdLine = null;

        switch (options.ThresholdMethod)
        {
            case ThresholdMethod.Otsu:
                computedThreshold = Cv2.Threshold(denoised, binary, 0, 255, ThresholdTypes.Binary | ThresholdTypes.Otsu);
                histogramThresholdLine = computedThreshold;
                break;

            case ThresholdMethod.AdaptiveGaussian:
            {
                int blockSize = Math.Max(3, options.AdaptiveBlockSize);
                if (blockSize % 2 == 0) blockSize++;
                Cv2.AdaptiveThreshold(
                    denoised,
                    binary,
                    255,
                    AdaptiveThresholdTypes.GaussianC,
                    ThresholdTypes.Binary,
                    blockSize,
                    options.AdaptiveC);
                break;
            }

            case ThresholdMethod.AdaptiveMean:
            {
                int blockSize = Math.Max(3, options.AdaptiveBlockSize);
                if (blockSize % 2 == 0) blockSize++;
                Cv2.AdaptiveThreshold(
                    denoised,
                    binary,
                    255,
                    AdaptiveThresholdTypes.MeanC,
                    ThresholdTypes.Binary,
                    blockSize,
                    options.AdaptiveC);
                break;
            }

            case ThresholdMethod.Fixed:
            default:
                int fixedThresh = Math.Clamp(options.FixedThreshold, 0, 255);
                computedThreshold = Cv2.Threshold(denoised, binary, fixedThresh, 255, ThresholdTypes.Binary);
                histogramThresholdLine = computedThreshold;
                break;
        }

        return binary;
    }

    private static Mat CreateNoDeskewCopy(Mat binary, out double detectedAngle)
    {
        detectedAngle = 0.0;
        return binary.Clone();
    }

    private static Mat DeskewBinary(Mat binary, out double detectedSkewAngle)
    {
        detectedSkewAngle = 0.0;

        // İkili görüntüde kağıt beyaz (255), yazı siyah (0).
        // Ön plan piksellerini bulmak için görüntüyü tersliyoruz (yazı = 255).
        using var inverted = new Mat();
        Cv2.BitwiseNot(binary, inverted);

        // Tek piksellik tuz-biber gürültülerini açıyı bozmadan temizle
        using var cleaned = new Mat();
        Cv2.MedianBlur(inverted, cleaned, 3);

        // Yatayda harfleri birleştirip metin satırı blokları oluştur (gölgeli köşelerden etkilenmez)
        using var lineKernel = Cv2.GetStructuringElement(MorphShapes.Rect, new OpenCvSharp.Size(25, 3));
        using var textLines = new Mat();
        Cv2.Dilate(cleaned, textLines, lineKernel);

        Cv2.FindContours(
            textLines,
            out OpenCvSharp.Point[][] contours,
            out _,
            RetrievalModes.External,
            ContourApproximationModes.ApproxSimple);

        var lineAngles = new List<double>();
        foreach (var contour in contours)
        {
            Rect bounding = Cv2.BoundingRect(contour);
            // Yalnızca yatay metin satırına benzeyen konturları dikkate al
            if (bounding.Width < 60 || bounding.Height < 8)
                continue;
            if (bounding.Height > binary.Height * 0.25 || bounding.Width < bounding.Height * 2.0)
                continue;

            RotatedRect box = Cv2.MinAreaRect(contour);
            double a = NormalizeMinAreaAngle(box);
            if (Math.Abs(a) <= 20.0)
                lineAngles.Add(a);
        }

        double angle;
        if (lineAngles.Count >= 2)
        {
            lineAngles.Sort();
            angle = lineAngles[lineAngles.Count / 2]; // Medyan açı (aykırı değerlere dayanıklı)
        }
        else
        {
            int marginX = Math.Max(2, cleaned.Width / 50);
            int marginY = Math.Max(2, cleaned.Height / 50);
            using var roi = new Mat(cleaned, new Rect(marginX, marginY, cleaned.Width - 2 * marginX, cleaned.Height - 2 * marginY));
            using var nonZero = new Mat();
            Cv2.FindNonZero(roi, nonZero);

            if (nonZero.Rows < 25)
                return binary.Clone();

            RotatedRect box = Cv2.MinAreaRect(nonZero);
            angle = NormalizeMinAreaAngle(box);
        }

        // Çok küçük gürültüleri (<0.3°) veya aşırı büyük yanlış tespitleri (>20°) döndürme
        if (Math.Abs(angle) < 0.3 || Math.Abs(angle) > 20.0)
        {
            detectedSkewAngle = 0.0;
            return binary.Clone();
        }

        // Görüntünün mevcut eğriliği düzeltme açısının tersidir (bilgilendirme amaçlı)
        detectedSkewAngle = -angle;

        var center = new Point2f(binary.Width / 2f, binary.Height / 2f);
        using var rotMatrix = Cv2.GetRotationMatrix2D(center, angle, 1.0);
        using var rotated = new Mat();
        Cv2.WarpAffine(
            binary,
            rotated,
            rotMatrix,
            binary.Size(),
            InterpolationFlags.Cubic,
            BorderTypes.Constant,
            Scalar.White);

        // Enterpolasyon sonrası gri kenarları yeniden keskin ikili (0/255) hale getir
        var crispBinary = new Mat();
        Cv2.Threshold(rotated, crispBinary, 128, 255, ThresholdTypes.Binary);
        return crispBinary;
    }

    private static double NormalizeMinAreaAngle(RotatedRect box)
    {
        // OpenCV 4.5+ MinAreaRect açıyı (0, 90] aralığında döndürür.
        double angle = box.Angle;
        if (box.Size.Width < box.Size.Height)
            angle -= 90.0;

        if (angle > 45.0)
            angle -= 90.0;
        else if (angle < -45.0)
            angle += 90.0;

        return angle;
    }

    private static Mat ApplyMorphology(Mat binary, OcrPipelineOptions options)
    {
        if (options.Morphology == MorphologyType.None)
            return binary.Clone();

        int k = Math.Max(1, options.MorphKernelSize);
        if (k % 2 == 0) k++;
        if (k <= 1)
            return binary.Clone();

        // Kağıt=255, Yazı=0 olduğu için morfolojiyi metin (ön plan) üzerinde doğru uygulamak
        // amacıyla önce tersini (BitwiseNot) alıp sonra tekrar eski haline çeviriyoruz.
        using var inv = new Mat();
        Cv2.BitwiseNot(binary, inv);

        using var kernel = Cv2.GetStructuringElement(MorphShapes.Rect, new OpenCvSharp.Size(k, k));
        using var morphedInv = new Mat();

        switch (options.Morphology)
        {
            case MorphologyType.Dilate:
                Cv2.Dilate(inv, morphedInv, kernel);
                break;
            case MorphologyType.Erode:
                Cv2.Erode(inv, morphedInv, kernel);
                break;
            case MorphologyType.Open:
                Cv2.MorphologyEx(inv, morphedInv, MorphTypes.Open, kernel);
                break;
            case MorphologyType.Close:
                Cv2.MorphologyEx(inv, morphedInv, MorphTypes.Close, kernel);
                break;
            default:
                inv.CopyTo(morphedInv);
                break;
        }

        var output = new Mat();
        Cv2.BitwiseNot(morphedInv, output);
        return output;
    }

    private static Mat SegmentTextRegions(Mat binary, OcrPipelineOptions options, out List<Rectangle> regions)
    {
        regions = new List<Rectangle>();

        using var inv = new Mat();
        Cv2.BitwiseNot(binary, inv);

        int dx = Math.Max(1, options.SegmentationDilateX);
        int dy = Math.Max(1, options.SegmentationDilateY);

        // Yatayda genişletme (dilation) yaparak aynı satırdaki harf ve kelimeleri tek blokta birleştir
        using var kernel = Cv2.GetStructuringElement(MorphShapes.Rect, new OpenCvSharp.Size(dx, dy));
        using var dilated = new Mat();
        Cv2.Dilate(inv, dilated, kernel);

        Cv2.FindContours(
            dilated,
            out OpenCvSharp.Point[][] contours,
            out _,
            RetrievalModes.External,
            ContourApproximationModes.ApproxSimple);

        var filtered = new List<Rect>();
        foreach (var contour in contours)
        {
            Rect r = Cv2.BoundingRect(contour);
            long area = (long)r.Width * r.Height;

            bool notFullPageBorder = r.Width < binary.Width * 0.98 || r.Height < binary.Height * 0.98;
            if (area >= options.MinContourArea && notFullPageBorder && r.Width >= 8 && r.Height >= 8)
            {
                filtered.Add(r);
            }
        }

        // Yukarıdan aşağıya, aynı satırda soldan sağa sırala
        filtered = filtered
            .OrderBy(r => r.Y / 16)
            .ThenBy(r => r.X)
            .ToList();

        var canvas = new Mat();
        Cv2.CvtColor(binary, canvas, ColorConversionCodes.GRAY2BGR);

        for (int i = 0; i < filtered.Count; i++)
        {
            Rect r = filtered[i];
            regions.Add(new Rectangle(r.X, r.Y, r.Width, r.Height));

            Cv2.Rectangle(canvas, r, new Scalar(34, 177, 76), 2); // Yeşil kutu

            int labelY = Math.Max(14, r.Y - 4);
            Cv2.PutText(
                canvas,
                $"#{i + 1}",
                new OpenCvSharp.Point(r.X, labelY),
                HersheyFonts.HersheySimplex,
                0.45,
                new Scalar(0, 80, 220),
                1,
                LineTypes.AntiAlias);
        }

        return canvas;
    }

    private static Mat RenderHistogramMat(Mat gray, double? thresholdLine)
    {
        const int width = 560;
        const int height = 280;
        const int marginLeft = 40;
        const int marginRight = 20;
        const int marginTop = 28;
        const int marginBottom = 36;

        using var hist = new Mat();
        int[] histSize = { 256 };
        Rangef[] ranges = { new Rangef(0, 256) };
        Cv2.CalcHist(new[] { gray }, new[] { 0 }, null, hist, 1, histSize, ranges);

        Cv2.MinMaxLoc(hist, out _, out double maxVal);
        if (maxVal <= 0) maxVal = 1;

        var chart = new Mat(height, width, MatType.CV_8UC3, Scalar.White);

        int plotW = width - marginLeft - marginRight;
        int plotH = height - marginTop - marginBottom;
        int baseY = marginTop + plotH;

        // Eksenler
        Cv2.Line(chart, new OpenCvSharp.Point(marginLeft, marginTop), new OpenCvSharp.Point(marginLeft, baseY), new Scalar(120, 120, 120), 1);
        Cv2.Line(chart, new OpenCvSharp.Point(marginLeft, baseY), new OpenCvSharp.Point(marginLeft + plotW, baseY), new Scalar(120, 120, 120), 1);

        // Histogram çubukları
        for (int i = 0; i < 256; i++)
        {
            float binVal = hist.Get<float>(i);
            int barHeight = (int)Math.Round(binVal / maxVal * (plotH - 6));
            int x1 = marginLeft + (int)Math.Round(i / 256.0 * plotW);
            int x2 = marginLeft + (int)Math.Round((i + 1) / 256.0 * plotW);
            if (x2 <= x1) x2 = x1 + 1;

            Cv2.Rectangle(
                chart,
                new OpenCvSharp.Point(x1, baseY - barHeight),
                new OpenCvSharp.Point(x2, baseY),
                new Scalar(70, 90, 120),
                -1);
        }

        // X ekseni etiketleri
        int[] ticks = { 0, 64, 128, 192, 255 };
        foreach (int t in ticks)
        {
            int tx = marginLeft + (int)Math.Round(t / 255.0 * plotW);
            Cv2.Line(chart, new OpenCvSharp.Point(tx, baseY), new OpenCvSharp.Point(tx, baseY + 5), new Scalar(80, 80, 80), 1);
            Cv2.PutText(chart, t.ToString(), new OpenCvSharp.Point(tx - 10, baseY + 20), HersheyFonts.HersheySimplex, 0.4, new Scalar(60, 60, 60), 1);
        }

        Cv2.PutText(chart, "Gri Seviye Parlaklik Histogrami (0-255)", new OpenCvSharp.Point(marginLeft, 18), HersheyFonts.HersheySimplex, 0.5, new Scalar(30, 30, 30), 1);

        // Eşik çizgisi (Otsu veya Sabit)
        if (thresholdLine.HasValue)
        {
            double th = Math.Clamp(thresholdLine.Value, 0, 255);
            int tx = marginLeft + (int)Math.Round(th / 255.0 * plotW);
            Cv2.Line(chart, new OpenCvSharp.Point(tx, marginTop), new OpenCvSharp.Point(tx, baseY), new Scalar(30, 30, 220), 2);

            int textX = tx + 6 < width - 110 ? tx + 6 : tx - 105;
            Cv2.PutText(
                chart,
                $"Esik = {th:F0}",
                new OpenCvSharp.Point(textX, marginTop + 16),
                HersheyFonts.HersheySimplex,
                0.48,
                new Scalar(20, 20, 200),
                1,
                LineTypes.AntiAlias);
        }

        return chart;
    }
}
