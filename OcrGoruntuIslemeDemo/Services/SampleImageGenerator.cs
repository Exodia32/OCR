using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using OpenCvSharp;
using OpenCvSharp.Extensions;

namespace OcrGoruntuIslemeDemo.Services;

/// <summary>
/// Sunum ve test için gerçekçi (gölgeli, gürültülü ve hafif eğik) Türkçe sınav kağıdı görüntüsü üretir.
/// </summary>
public static class SampleImageGenerator
{
    public const string DefaultSampleFileName = "ornek_ders_notu.jpg";

    public static string? ResolveDefaultSamplePath()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Ornekler", DefaultSampleFileName),
            Path.Combine(Environment.CurrentDirectory, "Ornekler", DefaultSampleFileName),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Ornekler", DefaultSampleFileName))
        };

        return candidates.FirstOrDefault(File.Exists);
    }

    public static Mat LoadDefaultSampleDocument()
    {
        string? samplePath = ResolveDefaultSamplePath();
        if (samplePath is not null)
        {
            using var raw = Cv2.ImRead(samplePath, ImreadModes.Color);
            if (!raw.Empty())
            {
                return ResizeIfNeeded(raw, maxDimension: 1600);
            }
        }

        return CreateSampleExamSheet();
    }

    public static Mat ResizeIfNeeded(Mat src, int maxDimension = 1600)
    {
        int maxSide = Math.Max(src.Width, src.Height);
        if (maxSide <= maxDimension)
            return src.Clone();

        double scale = maxDimension / (double)maxSide;
        int newW = Math.Max(1, (int)Math.Round(src.Width * scale));
        int newH = Math.Max(1, (int)Math.Round(src.Height * scale));
        var resized = new Mat();
        Cv2.Resize(src, resized, new OpenCvSharp.Size(newW, newH), 0, 0, InterpolationFlags.Area);
        return resized;
    }

    public static Mat CreateSampleExamSheet()
    {
        const int width = 1100;
        const int height = 780;

        using var bmp = new Bitmap(width, height);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(248, 248, 245));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            using var titleFont = new Font("Segoe UI", 22, FontStyle.Bold);
            using var subFont = new Font("Segoe UI", 13, FontStyle.Bold);
            using var bodyFont = new Font("Segoe UI", 14, FontStyle.Regular);
            using var darkBrush = new SolidBrush(Color.FromArgb(25, 25, 28));
            using var linePen = new Pen(Color.FromArgb(60, 60, 65), 2);

            g.DrawString("SAYISAL GÖRÜNTÜ İŞLEME - ÖRNEK SINAV KAĞIDI", titleFont, darkBrush, 95, 55);
            g.DrawLine(linePen, 95, 102, 1000, 102);

            g.DrawString("Ders: Bilgisayarlı Görü ve Görüntü İşleme    Tarih: 08.12.2026", subFont, darkBrush, 95, 118);

            g.DrawString("SORU 1:", subFont, darkBrush, 95, 175);
            g.DrawString(
                "Aydınlatması eşit olmayan bir belge fotoğrafında karakterleri arka plandan\n" +
                "ayırmak için hangi ikileştirme (thresholding) yöntemi en başarılı sonucu verir?",
                bodyFont, darkBrush, 95, 208);

            g.DrawString("A) Sabit Eşikleme (Global Fixed Threshold)", bodyFont, darkBrush, 120, 275);
            g.DrawString("B) Adaptif Eşikleme (Adaptive Gaussian Threshold)", bodyFont, darkBrush, 120, 310);
            g.DrawString("C) Görüntüyü Ters Çevirme (Bitwise Negation)", bodyFont, darkBrush, 120, 345);
            g.DrawString("D) Histogram Eşitleme Olmadan Kırpma", bodyFont, darkBrush, 120, 380);

            g.DrawString("SORU 2:", subFont, darkBrush, 95, 455);
            g.DrawString(
                "İkili (binary) görüntüdeki küçük siyah nokta gürültülerini temizlemek ve\n" +
                "kopuk harf çizgilerini birleştirmek için hangi işlemler kullanılır?",
                bodyFont, darkBrush, 95, 488);

            g.DrawString("A) Morfolojik Açma (Opening) ve Kapama (Closing)", bodyFont, darkBrush, 120, 555);
            g.DrawString("B) Yalnızca Renk Kanalı Ayırma", bodyFont, darkBrush, 120, 590);
            g.DrawString("C) JPEG Sıkıştırma Oranını Düşürme", bodyFont, darkBrush, 120, 625);
            g.DrawString("D) Görüntüyü Küçültme (Downsampling)", bodyFont, darkBrush, 120, 660);
        }

        using var cleanMat = BitmapConverter.ToMat(bmp);
        using var bgrMat = new Mat();
        Cv2.CvtColor(cleanMat, bgrMat, ColorConversionCodes.BGRA2BGR);

        // 1. Gerçekçi kamera gölgesi / aydınlatma gradyanı ekle (sağ alta doğru kararma)
        using var illumination = new Mat(height, width, MatType.CV_32FC3);
        for (int y = 0; y < height; y++)
        {
            float ny = y / (float)height;
            for (int x = 0; x < width; x++)
            {
                float nx = x / (float)width;
                // Sol üst parlak (1.0), sağ alt gölgeli (~0.48)
                float factor = 1.0f - 0.30f * nx - 0.24f * ny;
                illumination.Set(y, x, new Vec3f(factor, factor, factor));
            }
        }

        using var bgrFloat = new Mat();
        bgrMat.ConvertTo(bgrFloat, MatType.CV_32FC3);
        using var shadowedFloat = bgrFloat.Mul(illumination).ToMat();
        using var shadowed = new Mat();
        shadowedFloat.ConvertTo(shadowed, MatType.CV_8UC3);

        // 2. Hafif Gaussian tarama gürültüsü + tuz-biber (salt & pepper) gürültüsü ekle
        using var noise = new Mat(height, width, MatType.CV_16SC3);
        Cv2.Randn(noise, Scalar.All(0), Scalar.All(7));
        using var shadowed16 = new Mat();
        shadowed.ConvertTo(shadowed16, MatType.CV_16SC3);
        Cv2.Add(shadowed16, noise, shadowed16);
        using var noisy = new Mat();
        shadowed16.ConvertTo(noisy, MatType.CV_8UC3);

        var rng = new Random(42);
        for (int i = 0; i < 1800; i++)
        {
            int rx = rng.Next(0, width);
            int ry = rng.Next(0, height);
            byte val = (i % 2 == 0) ? (byte)15 : (byte)245;
            noisy.Set(ry, rx, new Vec3b(val, val, val));
        }

        // 3. Tarayıcı / telefon çekimi eğriliği (-3.2 derece) uygula (kenar çizgisi oluşturmamak için Replicate)
        var center = new Point2f(width / 2f, height / 2f);
        using var rotMatrix = Cv2.GetRotationMatrix2D(center, -3.2, 1.0);
        var degraded = new Mat();
        Cv2.WarpAffine(
            noisy,
            degraded,
            rotMatrix,
            new OpenCvSharp.Size(width, height),
            InterpolationFlags.Linear,
            BorderTypes.Replicate);

        return degraded;
    }
}
