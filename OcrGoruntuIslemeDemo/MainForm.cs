using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using OcrGoruntuIslemeDemo.Models;
using OcrGoruntuIslemeDemo.Services;
using OpenCvSharp;
using Tesseract;

namespace OcrGoruntuIslemeDemo;

public sealed class MainForm : Form
{
    private readonly ImagePreprocessingService _preprocessingService = new();
    private readonly TesseractOcrService _ocrService = new();

    private Mat? _currentSourceMat;
    private OcrPipelineResult? _currentResult;
    private bool _isRunning;

    // Üst araç çubuğu kontrolleri
    private Panel _leftScroll = null!;
    private Button _btnLoadImage = null!;
    private Button _btnGenerateSample = null!;
    private Button _btnRunOcr = null!;
    private Button _btnSaveStages = null!;
    private CheckBox _chkLivePreview = null!;

    // Sol parametre kontrolleri
    private ComboBox _cmbNoise = null!;
    private TrackBar _trkNoiseKernel = null!;
    private Label _lblNoiseKernel = null!;

    private ComboBox _cmbThreshold = null!;
    private TrackBar _trkFixedThresh = null!;
    private Label _lblFixedThresh = null!;
    private TrackBar _trkAdaptiveBlock = null!;
    private Label _lblAdaptiveBlock = null!;
    private TrackBar _trkAdaptiveC = null!;
    private Label _lblAdaptiveC = null!;
    private Label _lblComputedOtsu = null!;

    private CheckBox _chkDocumentCrop = null!;
    private CheckBox _chkDeskew = null!;
    private Label _lblSkewAngle = null!;
    private ComboBox _cmbMorph = null!;
    private TrackBar _trkMorphKernel = null!;
    private Label _lblMorphKernel = null!;

    private TrackBar _trkDilateX = null!;
    private Label _lblDilateX = null!;
    private TrackBar _trkDilateY = null!;
    private Label _lblDilateY = null!;
    private TrackBar _trkMinArea = null!;
    private Label _lblMinArea = null!;

    private ComboBox _cmbLanguage = null!;
    private ComboBox _cmbPsm = null!;

    // Sekme 1: 6 aşamalı boru hattı görselleri
    private PictureBox _picOriginal = null!;
    private PictureBox _picGrayscale = null!;
    private PictureBox _picDenoised = null!;
    private PictureBox _picBinary = null!;
    private PictureBox _picDeskewMorph = null!;
    private PictureBox _picSegmented = null!;

    // Sekme 2: Histogram ve metrikler
    private PictureBox _picHistogram = null!;
    private Label _lblMetricsSummary = null!;

    // Sekme 3: OCR Karşılaştırması
    private Label _lblRawOcrHeader = null!;
    private TextBox _txtRawOcr = null!;
    private Label _lblPreOcrHeader = null!;
    private Label? _lblOcrDelta;
    private TextBox _txtPreOcr = null!;

    // Alt durum çubuğu
    private ToolStripStatusLabel _statusLabel = null!;
    private ToolStripProgressBar _statusProgress = null!;

    public MainForm()
    {
        Text = "Sayısal Görüntü İşleme — Adım Adım OCR Boru Hattı (OpenCvSharp + Tesseract)";
        Width = 1420;
        Height = 900;
        MinimumSize = new System.Drawing.Size(1120, 720);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5F);
        BackColor = Color.FromArgb(245, 247, 250);

        BuildLayout();
        Load += MainForm_Load;
        FormClosing += MainForm_FormClosing;
    }

    private void BuildLayout()
    {
        // 1. Üst araç çubuğu
        var topBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 52,
            BackColor = Color.White,
            Padding = new Padding(10, 8, 10, 8),
            WrapContents = false
        };

        _btnLoadImage = CreateToolbarButton("Görüntü Yükle...", Color.FromArgb(238, 242, 247), Color.FromArgb(30, 41, 59));
        _btnLoadImage.Click += BtnLoadImage_Click;

        _btnGenerateSample = CreateToolbarButton("Örnek Ders Notu Yükle", Color.FromArgb(238, 242, 247), Color.FromArgb(30, 41, 59));
        _btnGenerateSample.Click += BtnGenerateSample_Click;

        _btnRunOcr = CreateToolbarButton("İşle ve OCR Çalıştır", Color.FromArgb(37, 99, 235), Color.White);
        _btnRunOcr.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        _btnRunOcr.Click += async (_, _) => await RunFullPipelineAsync();

        _btnSaveStages = CreateToolbarButton("Aşamaları Kaydet...", Color.FromArgb(238, 242, 247), Color.FromArgb(30, 41, 59));
        _btnSaveStages.Click += BtnSaveStages_Click;

        _chkLivePreview = new CheckBox
        {
            Text = "Canlı Ön İşleme (Sürgüleri anlık göster)",
            Checked = true,
            AutoSize = true,
            Margin = new Padding(14, 8, 6, 0),
            ForeColor = Color.FromArgb(51, 65, 85)
        };

        topBar.Controls.AddRange(new Control[]
        {
            _btnLoadImage,
            _btnGenerateSample,
            _btnRunOcr,
            _btnSaveStages,
            _chkLivePreview
        });

        // 2. Durum çubuğu
        var statusStrip = new StatusStrip
        {
            BackColor = Color.White
        };
        _statusLabel = new ToolStripStatusLabel("Hazır")
        {
            Spring = true,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _statusProgress = new ToolStripProgressBar
        {
            Style = ProgressBarStyle.Marquee,
            Visible = false,
            Width = 160
        };
        statusStrip.Items.AddRange(new ToolStripItem[] { _statusLabel, _statusProgress });

        // 3. Ana içerik bölümü (Sabit genişlikli Sol Kontrol Paneli + Ayırıcı + Sağ Sekmeler)
        _leftScroll = new Panel
        {
            Dock = DockStyle.Left,
            Width = 340,
            AutoScroll = true,
            BackColor = Color.FromArgb(248, 250, 252),
            Padding = new Padding(10, 8, 10, 12)
        };
        BuildLeftParameterPanel(_leftScroll);

        var leftDivider = new Panel
        {
            Dock = DockStyle.Left,
            Width = 1,
            BackColor = Color.FromArgb(203, 213, 225)
        };

        var rightTabs = BuildRightTabControl();

        // WinForms dock sıralaması: Fill en önce, dış kenarlar en sonra eklenir.
        Controls.Add(rightTabs);
        Controls.Add(leftDivider);
        Controls.Add(_leftScroll);
        Controls.Add(topBar);
        Controls.Add(statusStrip);
    }

    private static Button CreateToolbarButton(string text, Color backColor, Color foreColor)
    {
        return new Button
        {
            Text = text,
            AutoSize = true,
            Height = 34,
            Padding = new Padding(10, 0, 10, 0),
            Margin = new Padding(0, 0, 8, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = backColor,
            ForeColor = foreColor,
            Cursor = Cursors.Hand,
            FlatAppearance = { BorderColor = Color.FromArgb(203, 213, 225), BorderSize = 1 }
        };
    }

    private void BuildLeftParameterPanel(Panel parent)
    {
        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 0,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        // Grup 1: Gürültü Giderme
        _cmbNoise = CreateComboBox("Yok (Filtresiz)", "Gaussian Blur", "Median Blur");
        _cmbNoise.SelectedIndex = 1;
        _cmbNoise.SelectedIndexChanged += OnParameterChanged;

        _lblNoiseKernel = CreateParamLabel("Çekirdek Boyutu (Kernel): 3x3", topMargin: 6);
        _trkNoiseKernel = CreateTrackBar(0, 4, 1); // 0->1, 1->3, 2->5, 3->7, 4->9
        _trkNoiseKernel.ValueChanged += OnParameterChanged;

        var grpNoise = CreateGroupBox("1. Gürültü Giderme (Filtreleme)",
            _cmbNoise, _lblNoiseKernel, _trkNoiseKernel);

        // Grup 2: Eşikleme
        _cmbThreshold = CreateComboBox(
            "Otsu (Otomatik Global)",
            "Adaptif Gaussian (Gölgeli Kağıt)",
            "Adaptif Mean",
            "Sabit Eşik (Fixed)");
        _cmbThreshold.SelectedIndex = 0;
        _cmbThreshold.SelectedIndexChanged += OnParameterChanged;

        _lblComputedOtsu = new Label
        {
            Text = "Hesaplanan Otsu Eşiği: -",
            AutoSize = true,
            ForeColor = Color.FromArgb(37, 99, 235),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            Margin = new Padding(0, 6, 0, 2)
        };

        _lblFixedThresh = CreateParamLabel("Sabit Eşik Değeri: 128", topMargin: 4);
        _trkFixedThresh = CreateTrackBar(0, 255, 128);
        _trkFixedThresh.TickFrequency = 32;
        _trkFixedThresh.ValueChanged += OnParameterChanged;

        _lblAdaptiveBlock = CreateParamLabel("Adaptif Blok Boyutu: 31x31", topMargin: 4);
        _trkAdaptiveBlock = CreateTrackBar(1, 30, 15); // 2*val + 1 -> 3..61
        _trkAdaptiveBlock.ValueChanged += OnParameterChanged;

        _lblAdaptiveC = CreateParamLabel("Adaptif C Sabiti: 12", topMargin: 4);
        _trkAdaptiveC = CreateTrackBar(-10, 30, 12);
        _trkAdaptiveC.ValueChanged += OnParameterChanged;

        var grpThresh = CreateGroupBox("2. İkileştirme / Eşikleme (Threshold)",
            _cmbThreshold,
            _lblComputedOtsu,
            _lblFixedThresh, _trkFixedThresh,
            _lblAdaptiveBlock, _trkAdaptiveBlock,
            _lblAdaptiveC, _trkAdaptiveC);

        // Grup 3: Belge Kırpma, Eğrilik & Morfoloji
        _chkDocumentCrop = new CheckBox
        {
            Text = "Belge Alanını Otomatik Kırp",
            Checked = true,
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 2)
        };
        _chkDocumentCrop.CheckedChanged += OnParameterChanged;

        _chkDeskew = new CheckBox
        {
            Text = "Eğrilik Düzelt (Deskewing)",
            Checked = true,
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 2)
        };
        _chkDeskew.CheckedChanged += OnParameterChanged;

        _lblSkewAngle = new Label
        {
            Text = "Algılanan Eğrilik: 0.00°",
            AutoSize = true,
            ForeColor = Color.FromArgb(51, 65, 85),
            Margin = new Padding(0, 2, 0, 6)
        };

        _cmbMorph = CreateComboBox(
            "Yok",
            "Opening (Nokta Gürültüsü Temizle)",
            "Closing (Kopuk Harfleri Birleştir)",
            "Dilation (Yazıyı Kalınlaştır)",
            "Erosion (Yazıyı İncelt)");
        _cmbMorph.SelectedIndex = 0;
        _cmbMorph.SelectedIndexChanged += OnParameterChanged;

        _lblMorphKernel = CreateParamLabel("Morfoloji Çekirdeği: 3x3", topMargin: 6);
        _trkMorphKernel = CreateTrackBar(0, 3, 1); // 1, 3, 5, 7
        _trkMorphKernel.ValueChanged += OnParameterChanged;

        var grpMorph = CreateGroupBox("3. Kağıt Kırpma, Eğrilik && Morfoloji",
            _chkDocumentCrop, _chkDeskew, _lblSkewAngle, _cmbMorph, _lblMorphKernel, _trkMorphKernel);

        // Grup 4: Bölütleme
        _lblDilateX = CreateParamLabel("Yatay Birleştirme (X): 24 px");
        _trkDilateX = CreateTrackBar(5, 60, 24);
        _trkDilateX.ValueChanged += OnParameterChanged;

        _lblDilateY = CreateParamLabel("Dikey Birleştirme (Y): 4 px", topMargin: 4);
        _trkDilateY = CreateTrackBar(1, 20, 4);
        _trkDilateY.ValueChanged += OnParameterChanged;

        _lblMinArea = CreateParamLabel("Min Kontur Alanı: 100 px²", topMargin: 4);
        _trkMinArea = CreateTrackBar(20, 1000, 100);
        _trkMinArea.TickFrequency = 100;
        _trkMinArea.ValueChanged += OnParameterChanged;

        var grpSeg = CreateGroupBox("4. Bölütleme (Bounding Box)",
            _lblDilateX, _trkDilateX,
            _lblDilateY, _trkDilateY,
            _lblMinArea, _trkMinArea);

        // Grup 5: OCR Motoru
        _cmbLanguage = CreateComboBox("tur", "eng", "tur+eng");
        _cmbLanguage.SelectedIndex = 0;

        _cmbPsm = CreateComboBox(
            "Auto (Otomatik Sayfa Düzeni)",
            "SingleBlock (Tek Metin Bloğu)",
            "SparseText (Dağınık Metin)");
        _cmbPsm.SelectedIndex = 0;

        var grpOcr = CreateGroupBox("5. Tesseract OCR Ayarları",
            CreateParamLabel("Dil Modeli (tessdata):"),
            _cmbLanguage,
            CreateParamLabel("Sayfa Bölümleme Modu (PSM):", topMargin: 8),
            _cmbPsm);

        foreach (var grp in new[] { grpNoise, grpThresh, grpMorph, grpSeg, grpOcr })
        {
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(grp, 0, stack.RowCount++);
        }

        parent.Controls.Add(stack);

        UpdateThresholdControlStates();
    }

    private static ComboBox CreateComboBox(params object[] items)
    {
        var cmb = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 2, 0, 2)
        };
        cmb.Items.AddRange(items);
        return cmb;
    }

    private static Label CreateParamLabel(string text, int topMargin = 0)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            Margin = new Padding(0, topMargin, 0, 2)
        };
    }

    private static GroupBox CreateGroupBox(string title, params Control[] children)
    {
        var group = new GroupBox
        {
            Text = title,
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 8, 10, 10),
            Margin = new Padding(0, 0, 0, 10),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 41, 59)
        };

        var inner = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 0,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            Font = new Font("Segoe UI", 9F, FontStyle.Regular)
        };
        inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        foreach (var child in children)
        {
            if (child is ComboBox or TrackBar)
                child.Dock = DockStyle.Top;
            inner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            inner.Controls.Add(child, 0, inner.RowCount++);
        }

        group.Controls.Add(inner);
        return group;
    }

    private static TrackBar CreateTrackBar(int min, int max, int val)
    {
        return new TrackBar
        {
            Minimum = min,
            Maximum = max,
            Value = val,
            Height = 32,
            Dock = DockStyle.Top,
            TickStyle = TickStyle.BottomRight,
            AutoSize = false,
            Margin = new Padding(0, 0, 0, 2)
        };
    }

    private TabControl BuildRightTabControl()
    {
        var tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Padding = new System.Drawing.Point(12, 6)
        };

        // Sekme 1: 2x3 Boru Hattı Aşamaları
        var tabPipeline = new TabPage("Görüntü İşleme Aşamaları (Boru Hattı)")
        {
            BackColor = Color.FromArgb(241, 245, 249),
            Padding = new Padding(8)
        };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 2
        };
        for (int c = 0; c < 3; c++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        for (int r = 0; r < 2; r++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));

        grid.Controls.Add(CreateStageCard("1. Orijinal Görüntü (Çift tıkla: Büyüt)", out _picOriginal), 0, 0);
        grid.Controls.Add(CreateStageCard("2. Gri Tonlama (Grayscale)", out _picGrayscale), 1, 0);
        grid.Controls.Add(CreateStageCard("3. Gürültü Giderme (Denoised)", out _picDenoised), 2, 0);
        grid.Controls.Add(CreateStageCard("4. İkileştirme / Eşikleme (Binary)", out _picBinary), 0, 1);
        grid.Controls.Add(CreateStageCard("5. Eğrilik Düzeltme + Morfoloji", out _picDeskewMorph), 1, 1);
        grid.Controls.Add(CreateStageCard("6. Bölütleme (Metin Blokları / Bounding Box)", out _picSegmented), 2, 1);

        tabPipeline.Controls.Add(grid);

        // Sekme 2: Histogram & Metrikler
        var tabHistogram = new TabPage("Histogram & Sayısal Metrikler")
        {
            BackColor = Color.FromArgb(241, 245, 249),
            Padding = new Padding(12)
        };

        var histLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2
        };
        histLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 65F));
        histLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 35F));

        _picHistogram = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };

        var metricsCard = new GroupBox
        {
            Text = "Sayısal Görüntü Analiz Metrikleri",
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(12),
            Font = new Font("Segoe UI", 10F, FontStyle.Bold)
        };
        _lblMetricsSummary = new Label
        {
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 10.5F, FontStyle.Regular),
            ForeColor = Color.FromArgb(30, 41, 59),
            Text = "Henüz görüntü işlenmedi."
        };
        metricsCard.Controls.Add(_lblMetricsSummary);

        histLayout.Controls.Add(_picHistogram, 0, 0);
        histLayout.Controls.Add(metricsCard, 0, 1);
        tabHistogram.Controls.Add(histLayout);

        // Sekme 3: OCR Karşılaştırması
        var tabOcr = new TabPage("OCR Karşılaştırması (Ham vs. Ön İşlemeli)")
        {
            BackColor = Color.FromArgb(241, 245, 249),
            Padding = new Padding(10)
        };

        var ocrSplit = new SplitContainer
        {
            Dock = DockStyle.Fill
        };
        ocrSplit.SizeChanged += (_, _) =>
        {
            if (ocrSplit.Width > 200)
                ocrSplit.SplitterDistance = ocrSplit.Width / 2;
        };

        ocrSplit.Panel1.Controls.Add(CreateOcrComparePanel(
            "Ön İşlemesiz (Ham Görüntü) OCR",
            Color.FromArgb(100, 116, 139),
            out _lblRawOcrHeader,
            out _txtRawOcr,
            out _));

        ocrSplit.Panel2.Controls.Add(CreateOcrComparePanel(
            "Ön İşlemeli (Görüntü İşleme Boru Hattı) OCR",
            Color.FromArgb(22, 163, 74),
            out _lblPreOcrHeader,
            out _txtPreOcr,
            out _lblOcrDelta,
            includeDeltaBadge: true));

        tabOcr.Controls.Add(ocrSplit);

        tabs.TabPages.AddRange(new[] { tabPipeline, tabHistogram, tabOcr });
        return tabs;
    }

    private Panel CreateStageCard(string title, out PictureBox pictureBox)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Margin = new Padding(5),
            BorderStyle = BorderStyle.FixedSingle
        };

        var lbl = new Label
        {
            Text = title,
            Dock = DockStyle.Top,
            Height = 28,
            BackColor = Color.FromArgb(248, 250, 252),
            ForeColor = Color.FromArgb(30, 41, 59),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 0, 0)
        };

        pictureBox = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.FromArgb(250, 250, 252),
            Cursor = Cursors.Hand
        };

        var capturedBox = pictureBox;
        capturedBox.DoubleClick += (_, _) =>
        {
            if (capturedBox.Image is not null)
            {
                using var zoom = new ImageZoomForm(title, capturedBox.Image);
                zoom.ShowDialog(this);
            }
        };

        card.Controls.Add(pictureBox);
        card.Controls.Add(lbl);
        return card;
    }

    private static Panel CreateOcrComparePanel(
        string title,
        Color accentColor,
        out Label statsLabel,
        out TextBox textBox,
        out Label? deltaLabel,
        bool includeDeltaBadge = false)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(10),
            Margin = new Padding(4)
        };

        var topPanel = new Panel { Dock = DockStyle.Top, Height = 56 };
        var lblTitle = new Label
        {
            Text = title,
            Dock = DockStyle.Top,
            Height = 26,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = accentColor
        };

        statsLabel = new Label
        {
            Text = "Güven Skoru: -   |   Süre: -",
            Dock = DockStyle.Bottom,
            Height = 24,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
            ForeColor = Color.FromArgb(51, 65, 85)
        };

        deltaLabel = null;
        if (includeDeltaBadge)
        {
            deltaLabel = new Label
            {
                Text = "",
                AutoSize = true,
                Location = new System.Drawing.Point(330, 2),
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(22, 163, 74)
            };
            topPanel.Controls.Add(deltaLabel);
        }

        topPanel.Controls.Add(lblTitle);
        topPanel.Controls.Add(statsLabel);

        textBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            Font = new Font("Consolas", 10.5F),
            BackColor = Color.FromArgb(248, 250, 252),
            BorderStyle = BorderStyle.FixedSingle
        };

        panel.Controls.Add(textBox);
        panel.Controls.Add(topPanel);
        return panel;
    }

    private async void MainForm_Load(object? sender, EventArgs e)
    {
        ActiveControl = _btnRunOcr;
        _leftScroll.AutoScrollPosition = new System.Drawing.Point(0, 0);
        LoadGeneratedSample();
        await RunFullPipelineAsync();
    }

    private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        ClearPictureBoxes();
        _currentResult?.Dispose();
        _currentSourceMat?.Dispose();
    }

    private void BtnLoadImage_Click(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Ders Notu veya Belge Fotoğrafı Seç",
            Filter = "Görüntü Dosyaları|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|Tüm Dosyalar|*.*"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            var mat = Cv2.ImRead(dialog.FileName, ImreadModes.Color);
            if (mat.Empty())
            {
                MessageBox.Show(this, "Seçilen görüntü dosyası okunamadı.", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            _currentSourceMat?.Dispose();
            _currentSourceMat = mat;
            _statusLabel.Text = $"Yüklendi: {Path.GetFileName(dialog.FileName)} ({mat.Width}x{mat.Height})";

            RunPreprocessingOnly();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Görüntü yüklenirken hata: {ex.Message}", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void BtnGenerateSample_Click(object? sender, EventArgs e)
    {
        LoadGeneratedSample();
        await RunFullPipelineAsync();
    }

    private void LoadGeneratedSample()
    {
        _currentSourceMat?.Dispose();
        _currentSourceMat = SampleImageGenerator.LoadDefaultSampleDocument();
        _statusLabel.Text = $"Örnek belge fotoğrafı yüklendi ({_currentSourceMat.Width}x{_currentSourceMat.Height} — KMÜ Tıbbi Biyokimya Ders Notu).";
    }

    private void BtnSaveStages_Click(object? sender, EventArgs e)
    {
        if (_currentResult is null)
        {
            MessageBox.Show(this, "Kaydedilecek işlenmiş görüntü bulunamadı.", "Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var fbd = new FolderBrowserDialog
        {
            Description = "Sunum için tüm görüntü işleme aşamalarının kaydedileceği klasörü seçin"
        };

        if (fbd.ShowDialog(this) != DialogResult.OK)
            return;

        string dir = fbd.SelectedPath;
        SaveBitmapIfNotNull(_currentResult.OriginalImage, Path.Combine(dir, "01_Orijinal.png"));
        SaveBitmapIfNotNull(_currentResult.GrayscaleImage, Path.Combine(dir, "02_GriTonlama.png"));
        SaveBitmapIfNotNull(_currentResult.DenoisedImage, Path.Combine(dir, "03_GurultuGiderme.png"));
        SaveBitmapIfNotNull(_currentResult.BinaryImage, Path.Combine(dir, "04_Ikileme_Esikleme.png"));
        SaveBitmapIfNotNull(_currentResult.DeskewedMorphImage, Path.Combine(dir, "05_EgrilikVeMorfoloji.png"));
        SaveBitmapIfNotNull(_currentResult.SegmentedImage, Path.Combine(dir, "06_Bolutleme_Kutular.png"));
        SaveBitmapIfNotNull(_currentResult.HistogramImage, Path.Combine(dir, "07_Histogram.png"));

        _statusLabel.Text = $"Tüm aşama görselleri kaydedildi: {dir}";
        MessageBox.Show(this, $"7 aşama görseli başarıyla kaydedildi:\n{dir}", "Kayıt Tamamlandı", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static void SaveBitmapIfNotNull(Bitmap? bmp, string filePath)
    {
        bmp?.Save(filePath, System.Drawing.Imaging.ImageFormat.Png);
    }

    private void OnParameterChanged(object? sender, EventArgs e)
    {
        UpdateParameterLabels();
        UpdateThresholdControlStates();

        if (_chkLivePreview.Checked && _currentSourceMat is not null && !_isRunning)
        {
            RunPreprocessingOnly();
        }
    }

    private void UpdateParameterLabels()
    {
        int nk = _trkNoiseKernel.Value * 2 + 1;
        _lblNoiseKernel.Text = $"Çekirdek Boyutu (Kernel): {nk}x{nk}";

        _lblFixedThresh.Text = $"Sabit Eşik Değeri: {_trkFixedThresh.Value}";

        int block = _trkAdaptiveBlock.Value * 2 + 1;
        _lblAdaptiveBlock.Text = $"Adaptif Blok Boyutu: {block}x{block}";
        _lblAdaptiveC.Text = $"Adaptif C Sabiti: {_trkAdaptiveC.Value}";

        int mk = _trkMorphKernel.Value * 2 + 1;
        _lblMorphKernel.Text = $"Morfoloji Çekirdeği: {mk}x{mk}";

        _lblDilateX.Text = $"Yatay Birleştirme (X): {_trkDilateX.Value} px";
        _lblDilateY.Text = $"Dikey Birleştirme (Y): {_trkDilateY.Value} px";
        _lblMinArea.Text = $"Min Kontur Alanı: {_trkMinArea.Value} px²";
    }

    private void UpdateThresholdControlStates()
    {
        var method = (ThresholdMethod)_cmbThreshold.SelectedIndex;
        _trkFixedThresh.Enabled = method == ThresholdMethod.Fixed;
        _trkAdaptiveBlock.Enabled = method == ThresholdMethod.AdaptiveGaussian || method == ThresholdMethod.AdaptiveMean;
        _trkAdaptiveC.Enabled = _trkAdaptiveBlock.Enabled;
    }

    private OcrPipelineOptions ReadOptionsFromUi()
    {
        PageSegMode psm = _cmbPsm.SelectedIndex switch
        {
            1 => PageSegMode.SingleBlock,
            2 => PageSegMode.SparseText,
            _ => PageSegMode.Auto
        };

        return new OcrPipelineOptions
        {
            NoiseFilter = (NoiseFilterType)_cmbNoise.SelectedIndex,
            NoiseKernelSize = _trkNoiseKernel.Value * 2 + 1,
            ThresholdMethod = (ThresholdMethod)_cmbThreshold.SelectedIndex,
            FixedThreshold = _trkFixedThresh.Value,
            AdaptiveBlockSize = _trkAdaptiveBlock.Value * 2 + 1,
            AdaptiveC = _trkAdaptiveC.Value,
            EnableDocumentCrop = _chkDocumentCrop.Checked,
            EnableDeskew = _chkDeskew.Checked,
            Morphology = (MorphologyType)_cmbMorph.SelectedIndex,
            MorphKernelSize = _trkMorphKernel.Value * 2 + 1,
            SegmentationDilateX = _trkDilateX.Value,
            SegmentationDilateY = _trkDilateY.Value,
            MinContourArea = _trkMinArea.Value,
            Language = _cmbLanguage.SelectedItem?.ToString() ?? "tur",
            PageSegMode = (int)psm
        };
    }

    private void RunPreprocessingOnly()
    {
        if (_currentSourceMat is null || _currentSourceMat.Empty())
            return;

        var options = ReadOptionsFromUi();
        var result = _preprocessingService.Process(_currentSourceMat, options, out Mat finalForOcr);
        finalForOcr.Dispose();

        ApplyResultToUi(result, preserveOcrComparison: true);
        _statusLabel.Text = $"Canlı ön işleme güncellendi ({result.PreprocessingElapsedMs} ms) — Tespit edilen bölge: {result.DetectedRegionCount}";
    }

    private async Task RunFullPipelineAsync()
    {
        if (_isRunning || _currentSourceMat is null || _currentSourceMat.Empty())
            return;

        _isRunning = true;
        SetBusyUi(true, "Görüntü işleme ve Tesseract OCR karşılaştırması çalıştırılıyor...");

        var options = ReadOptionsFromUi();
        using var sourceClone = _currentSourceMat.Clone();

        try
        {
            var result = await Task.Run(() =>
            {
                var res = _preprocessingService.Process(sourceClone, options, out Mat finalForOcr);
                using (finalForOcr)
                {
                    var psm = (PageSegMode)options.PageSegMode;
                    var rawOcr = _ocrService.Recognize(sourceClone, options.Language, psm);
                    var preOcr = _ocrService.Recognize(finalForOcr, options.Language, psm);

                    res.HasOcrResults = true;
                    res.RawOcrText = rawOcr.Text;
                    res.RawConfidence = rawOcr.ConfidencePercent;
                    res.RawElapsedMs = rawOcr.ElapsedMs;

                    res.PreprocessedOcrText = preOcr.Text;
                    res.PreprocessedConfidence = preOcr.ConfidencePercent;
                    res.PreprocessedElapsedMs = preOcr.ElapsedMs;
                }
                return res;
            });

            ApplyResultToUi(result, preserveOcrComparison: false);
            _statusLabel.Text =
                $"Tamamlandı — Ön İşleme: {result.PreprocessingElapsedMs} ms | Ham OCR: %{result.RawConfidence:F1} ({result.RawElapsedMs} ms) | Ön İşlemeli OCR: %{result.PreprocessedConfidence:F1} ({result.PreprocessedElapsedMs} ms)";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"İşlem sırasında hata oluştu:\n{ex.Message}", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
            _statusLabel.Text = "Hata oluştu.";
        }
        finally
        {
            SetBusyUi(false, null);
            _isRunning = false;
        }
    }

    private void SetBusyUi(bool busy, string? statusText)
    {
        var savedScroll = new System.Drawing.Point(-_leftScroll.AutoScrollPosition.X, -_leftScroll.AutoScrollPosition.Y);
        if (busy)
            ActiveControl = _chkLivePreview;

        _btnRunOcr.Enabled = !busy;
        _btnLoadImage.Enabled = !busy;
        _btnGenerateSample.Enabled = !busy;
        _statusProgress.Visible = busy;
        _leftScroll.AutoScrollPosition = savedScroll;
        if (!string.IsNullOrEmpty(statusText))
            _statusLabel.Text = statusText;
    }

    private void ApplyResultToUi(OcrPipelineResult newResult, bool preserveOcrComparison)
    {
        if (preserveOcrComparison && _currentResult is { HasOcrResults: true })
        {
            newResult.HasOcrResults = true;
            newResult.RawOcrText = _currentResult.RawOcrText;
            newResult.RawConfidence = _currentResult.RawConfidence;
            newResult.RawElapsedMs = _currentResult.RawElapsedMs;
            newResult.PreprocessedOcrText = _currentResult.PreprocessedOcrText;
            newResult.PreprocessedConfidence = _currentResult.PreprocessedConfidence;
            newResult.PreprocessedElapsedMs = _currentResult.PreprocessedElapsedMs;
        }

        var oldResult = _currentResult;

        _picOriginal.Image = newResult.OriginalImage;
        _picGrayscale.Image = newResult.GrayscaleImage;
        _picDenoised.Image = newResult.DenoisedImage;
        _picBinary.Image = newResult.BinaryImage;
        _picDeskewMorph.Image = newResult.DeskewedMorphImage;
        _picSegmented.Image = newResult.SegmentedImage;
        _picHistogram.Image = newResult.HistogramImage;

        _currentResult = newResult;
        oldResult?.Dispose();

        _lblComputedOtsu.Text = newResult.ComputedThreshold >= 0
            ? $"Hesaplanan Eşik Değeri: {newResult.ComputedThreshold:F0}"
            : "Hesaplanan Eşik Değeri: Yerel (Adaptif)";

        _lblSkewAngle.Text = $"Algılanan Eğrilik: {newResult.DetectedSkewAngle:+0.00;-0.00;0.00}°";

        _lblMetricsSummary.Text =
            $"Çözünürlük            : {newResult.ImageWidth} x {newResult.ImageHeight} px\r\n" +
            $"Ortalama Parlaklık    : {newResult.MeanIntensity:F2}  (Std. Sapma: {newResult.StdDevIntensity:F2})\r\n" +
            $"Eşik Değeri           : {(newResult.ComputedThreshold >= 0 ? newResult.ComputedThreshold.ToString("F0") : "Adaptif (Bölgesel)")}\r\n" +
            $"Algılanan Eğrilik     : {newResult.DetectedSkewAngle:+0.00;-0.00;0.00}°\r\n" +
            $"Siyah (Mürekkep) Oranı: %{newResult.BlackPixelRatio:F2}\r\n" +
            $"Tespit Edilen Metin   : {newResult.DetectedRegionCount} adet satır/blok kutusu\r\n" +
            $"Ön İşleme Süresi      : {newResult.PreprocessingElapsedMs} ms";

        if (newResult.HasOcrResults)
        {
            _lblRawOcrHeader.Text = $"Güven Skoru: %{newResult.RawConfidence:F1}   |   Süre: {newResult.RawElapsedMs} ms";
            _txtRawOcr.Text = newResult.RawOcrText;

            _lblPreOcrHeader.Text = $"Güven Skoru: %{newResult.PreprocessedConfidence:F1}   |   Süre: {newResult.PreprocessedElapsedMs} ms";
            _txtPreOcr.Text = newResult.PreprocessedOcrText;

            float delta = newResult.PreprocessedConfidence - newResult.RawConfidence;
            if (_lblOcrDelta is not null)
            {
                _lblOcrDelta.Text = delta >= 0 ? $"▲ +{delta:F1}% iyileşme" : $"▼ {delta:F1}% fark";
                _lblOcrDelta.ForeColor = delta >= 0 ? Color.FromArgb(22, 163, 74) : Color.FromArgb(220, 38, 38);
            }
        }
    }

    private void ClearPictureBoxes()
    {
        _picOriginal.Image = null;
        _picGrayscale.Image = null;
        _picDenoised.Image = null;
        _picBinary.Image = null;
        _picDeskewMorph.Image = null;
        _picSegmented.Image = null;
        _picHistogram.Image = null;
    }
}
