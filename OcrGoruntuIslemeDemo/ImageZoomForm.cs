using System.Drawing;
using System.Windows.Forms;

namespace OcrGoruntuIslemeDemo;

/// <summary>
/// Boru hattındaki herhangi bir aşama görüntüsünü sunumda tam ekran/büyük boy incelemek için pencere.
/// </summary>
public sealed class ImageZoomForm : Form
{
    private readonly Bitmap _clonedBitmap;

    public ImageZoomForm(string stageTitle, Image sourceImage)
    {
        Text = $"Yakınlaştırılmış Görünüm — {stageTitle}";
        Width = 1050;
        Height = 760;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(24, 26, 30);

        _clonedBitmap = new Bitmap(sourceImage);

        var header = new Label
        {
            Text = stageTitle,
            Dock = DockStyle.Top,
            Height = 36,
            ForeColor = Color.White,
            BackColor = Color.FromArgb(35, 39, 46),
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 0, 0)
        };

        var pictureBox = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            Image = _clonedBitmap,
            BackColor = Color.FromArgb(24, 26, 30)
        };

        Controls.Add(pictureBox);
        Controls.Add(header);

        FormClosed += (_, _) => _clonedBitmap.Dispose();
    }
}
