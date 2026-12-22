namespace OcrGoruntuIslemeDemo.Models;

/// <summary>
/// Gürültü giderme (uzamsal filtreleme) yöntemi.
/// </summary>
public enum NoiseFilterType
{
    None,
    Gaussian,
    Median
}

/// <summary>
/// İkileştirme (binarization / thresholding) yöntemi.
/// </summary>
public enum ThresholdMethod
{
    Otsu,
    AdaptiveGaussian,
    AdaptiveMean,
    Fixed
}

/// <summary>
/// İkili görüntü üzerinde uygulanacak morfolojik işlem türü.
/// </summary>
public enum MorphologyType
{
    None,
    Open,
    Close,
    Dilate,
    Erode
}

/// <summary>
/// Sayısal görüntü işleme + OCR boru hattı parametreleri.
/// </summary>
public sealed class OcrPipelineOptions
{
    // 1. Gürültü Giderme
    public NoiseFilterType NoiseFilter { get; set; } = NoiseFilterType.Gaussian;
    public int NoiseKernelSize { get; set; } = 3; // Tek sayı (>= 1)

    // 2. Eşikleme (İkileştirme)
    public ThresholdMethod ThresholdMethod { get; set; } = ThresholdMethod.Otsu;
    public int FixedThreshold { get; set; } = 128; // 0-255
    public int AdaptiveBlockSize { get; set; } = 31; // Tek sayı (>= 3)
    public double AdaptiveC { get; set; } = 12;

    // 3. Belge Kırpma, Eğrilik Düzeltme & Morfoloji
    public bool EnableDocumentCrop { get; set; } = true;
    public bool EnableDeskew { get; set; } = true;
    public MorphologyType Morphology { get; set; } = MorphologyType.None;
    public int MorphKernelSize { get; set; } = 3; // Tek sayı (>= 1)

    // 4. Bölütleme (Metin Satırı / Blok Kutulama)
    public int SegmentationDilateX { get; set; } = 24;
    public int SegmentationDilateY { get; set; } = 4;
    public int MinContourArea { get; set; } = 100;

    // 5. OCR Motoru Ayarları
    public string Language { get; set; } = "tur";
    public int PageSegMode { get; set; } = 3; // Tesseract.PageSegMode.Auto = 3
}
