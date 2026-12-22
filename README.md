# OCR — Adım Adım Sayısal Görüntü İşleme Boru Hattı

Telefon kamerasıyla çekilmiş veya taranmış belge fotoğraflarını doğrudan OCR motoruna vermek yerine, temel sayısal görüntü işleme adımlarından geçirerek metne dönüştüren ve her aşamayı canlı olarak görselleştiren çevrimdışı C# (.NET 9 WinForms) uygulaması.

## Özellikler

- **Otomatik Kağıt Kırpma:** Otsu maskesi ve morfolojik kapama-açma ile masa ve arka planı ayıklama
- **Gri Tonlama:** Ağırlıklı parlaklık dönüşümü (`Y = 0.299R + 0.587G + 0.114B`)
- **Gürültü Giderme:** Ayarlanabilir çekirdek boyutlu `Gaussian Blur` ve `Median Blur`
- **İkileştirme (Eşikleme):** `Otsu` (global), `Adaptif Gaussian`, `Adaptif Mean` ve `Sabit Eşik` karşılaştırması
- **Eğrilik Düzeltme (Deskewing) ve Morfoloji:** `MinAreaRect` medyan açısıyla satır hizalama, `Opening`, `Closing`, `Dilation`, `Erosion`
- **Metin Bölütleme:** Yatay genişletme ve `FindContours` ile satır/blok sınır kutuları
- **Çevrimdışı Türkçe & İngilizce OCR:** `Tesseract 5.2.0` (`tur.traineddata`, `eng.traineddata`)
- **Ham vs. Ön İşlemeli Karşılaştırma:** Güven skoru, süre (ms) ve karakter sayısı karşılaştırması + histogram görüntüleme

## Gereksinimler

- Windows (x64)
- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)

## Çalıştırma

```bash
dotnet restore OcrGoruntuIslemeDemo.sln
dotnet run --project OcrGoruntuIslemeDemo/OcrGoruntuIslemeDemo.csproj
```

Komut satırından hızlı doğrulama testi için:

```bash
dotnet run --project OcrGoruntuIslemeDemo/OcrGoruntuIslemeDemo.csproj -- --self-test
```

## Kullanılan Kütüphaneler

- `OpenCvSharp4`, `OpenCvSharp4.Extensions`, `OpenCvSharp4.runtime.win` (`4.10.0.20241108`)
- `Tesseract` (`5.2.0`)
