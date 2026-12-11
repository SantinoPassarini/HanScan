using System.Drawing;

namespace HanScan.Gui
{
    /// <summary>
    /// Ícono de la aplicación. Se toma del recurso embebido en el ejecutable y,
    /// si por algún motivo no está, del ícono asociado al propio .exe.
    /// Así funciona igual en una publicación single-file o si falta la carpeta
    /// de assets junto al ejecutable.
    /// </summary>
    internal static class AppIcon
    {
        private const string ResourceName = "HanScan.AppIcon.ico";

        public static Icon Load()
        {
            var assembly = typeof(AppIcon).Assembly;

            using (var stream = assembly.GetManifestResourceStream(ResourceName))
            {
                if (stream is not null)
                    return new Icon(stream);
            }

            var executable = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(executable))
            {
                var icon = Icon.ExtractAssociatedIcon(executable);
                if (icon is not null)
                    return icon;
            }

            return SystemIcons.Application;
        }
    }
}
