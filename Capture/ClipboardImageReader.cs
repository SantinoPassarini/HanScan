using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HanScan.Capture
{
    internal static class ClipboardImageReader
    {
        private const int ClipboardRetryCount = 5;
        private const int ClipboardRetryDelayMilliseconds = 100;

        /// <summary>
        /// Devuelve la ruta de un PNG temporal con la imagen actual del portapapeles,
        /// o null si el portapapeles no contiene ninguna imagen.
        /// </summary>
        public static string? SaveCurrentImageToTempPng()
        {
            using var image = ReadImage();
            if (image is null)
                return null;

            var tempPath = Path.Combine(
                Path.GetTempPath(),
                $"hanscan-{Guid.NewGuid():N}.png");

            image.Save(tempPath, ImageFormat.Png);
            return tempPath;
        }

        public static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (IOException)
            {
                // Si Windows todavía tiene el archivo tomado, queda en %TEMP%.
            }
            catch (UnauthorizedAccessException)
            {
                // Lo mismo: no es un error grave para el flujo principal.
            }
        }

        private static Image? ReadImage()
        {
            ExternalException? lastError = null;

            for (var attempt = 1; attempt <= ClipboardRetryCount; attempt++)
            {
                try
                {
                    if (!Clipboard.ContainsImage())
                        return null;

                    return Clipboard.GetImage();
                }
                catch (ExternalException ex)
                {
                    // El portapapeles puede estar bloqueado por otra aplicación.
                    lastError = ex;

                    if (attempt < ClipboardRetryCount)
                        Thread.Sleep(ClipboardRetryDelayMilliseconds);
                }
            }

            throw new InvalidOperationException(
                "No se pudo acceder al portapapeles. " +
                "Cerrá la aplicación que lo esté usando y probá de nuevo.",
                lastError);
        }
    }
}
