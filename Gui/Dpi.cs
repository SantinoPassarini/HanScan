using System.Windows.Forms;

namespace HanScan.Gui
{
    /// <summary>
    /// Convierte medidas pensadas a 96 DPI al DPI actual del control.
    /// Los controles creados en tiempo de ejecución no pasan por el escalado
    /// automático de WinForms, así que usan este helper.
    /// </summary>
    internal static class Dpi
    {
        public static int Scale(Control control, int value) =>
            (int)Math.Round(value * control.DeviceDpi / 96.0);

        public static Padding Scale(Control control, int left, int top, int right, int bottom) =>
            new(
                Scale(control, left),
                Scale(control, top),
                Scale(control, right),
                Scale(control, bottom));
    }
}
