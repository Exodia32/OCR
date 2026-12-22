using System.Drawing;

namespace OcrGoruntuIslemeDemo.Models;

/// <summary>
/// Boru hattının tüm ara görüntü çıktılarını, istatistiklerini ve OCR karşılaştırma sonuçlarını taşır.
/// </summary>
public sealed class OcrPipelineResult : IDisposable
{
    // Görsel Aşama Çıktıları
    public Bitmap? OriginalImage { get; set; }
    public Bitmap? GrayscaleImage { get; set; }
    public Bitmap? DenoisedImage { get; set; }
    public Bitmap? BinaryImage { get; set; }
    public Bitmap? DeskewedMorphImage { get; set; }
    public Bitmap? SegmentedImage { get; set; }
    public Bitmap? HistogramImage { get; set; }

    // Sayısal Görüntü İşleme Metrikleri
    public int ImageWidth { get; set; }
    public int ImageHeight { get; set; }
    public double MeanIntensity { get; set; }
    public double StdDevIntensity { get; set; }
    public double ComputedThreshold { get; set; }
    public double DetectedSkewAngle { get; set; }
    public double BlackPixelRatio { get; set; }
    public int DetectedRegionCount { get; set; }
    public List<Rectangle> DetectedRegions { get; set; } = new();
    public long PreprocessingElapsedMs { get; set; }

    // OCR Karşılaştırma Sonuçları
    public bool HasOcrResults { get; set; }
    public string RawOcrText { get; set; } = string.Empty;
    public float RawConfidence { get; set; }
    public long RawElapsedMs { get; set; }

    public string PreprocessedOcrText { get; set; } = string.Empty;
    public float PreprocessedConfidence { get; set; }
    public long PreprocessedElapsedMs { get; set; }

    public void Dispose()
    {
        OriginalImage?.Dispose();
        GrayscaleImage?.Dispose();
        DenoisedImage?.Dispose();
        BinaryImage?.Dispose();
        DeskewedMorphImage?.Dispose();
        SegmentedImage?.Dispose();
        HistogramImage?.Dispose();

        OriginalImage = null;
        GrayscaleImage = null;
        DenoisedImage = null;
        BinaryImage = null;
        DeskewedMorphImage = null;
        SegmentedImage = null;
        HistogramImage = null;
    }
}
