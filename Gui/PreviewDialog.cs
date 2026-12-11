using System.Drawing;
using System.Windows.Forms;

namespace HanScan.Gui
{
    /// <summary>
    /// Visor simple de la captura en grande. Se cierra con Esc o con un clic.
    /// </summary>
    internal sealed class PreviewDialog : Form
    {
        public PreviewDialog(Image image)
        {
            Text = "HanScan";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            WindowState = FormWindowState.Maximized;
            BackColor = Color.FromArgb(15, 17, 21);
            KeyPreview = true;
            DoubleBuffered = true;

            var picture = new PictureBox
            {
                Dock = DockStyle.Fill,
                Image = image,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.FromArgb(15, 17, 21),
            };

            Controls.Add(picture);

            KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                    Close();
            };

            picture.Click += (_, _) => Close();
            Click += (_, _) => Close();
        }
    }
}
