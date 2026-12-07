using System.ComponentModel;
using System.Runtime.InteropServices;

namespace HanScan.Capture
{
    /// <summary>
    /// Ventana oculta que escucha los cambios del portapapeles de Windows.
    /// No se muestra nunca: existe solo para recibir WM_CLIPBOARDUPDATE.
    /// </summary>
    internal sealed class ClipboardMonitor : NativeWindow, IDisposable
    {
        private const int WmClipboardUpdate = 0x031D;
        private const int WmAppQuit = 0x8000 + 1; // Mensaje propio para salir ordenadamente
        private const int DebounceMilliseconds = 250;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        private readonly System.Windows.Forms.Timer _debounceTimer;
        private bool _disposed;

        /// <summary>
        /// Se dispara cuando el portapapeles cambió y pasó el debounce.
        /// El suscriptor decide si el contenido es una imagen.
        /// </summary>
        public event Action? ClipboardImageAvailable;

        public ClipboardMonitor()
        {
            CreateHandle(new CreateParams { Caption = "HanScan clipboard listener" });

            _debounceTimer = new System.Windows.Forms.Timer { Interval = DebounceMilliseconds };
            _debounceTimer.Tick += OnDebounceTick;

            if (!AddClipboardFormatListener(Handle))
            {
                var error = Marshal.GetLastWin32Error();
                Dispose();
                throw new Win32Exception(error, "No se pudo registrar la escucha del portapapeles.");
            }
        }

        /// <summary>
        /// Pide salir del message loop desde cualquier hilo.
        /// El mensaje se procesa en el hilo de UI, que es el dueño de la ventana.
        /// </summary>
        public void RequestQuit()
        {
            if (_disposed || Handle == IntPtr.Zero)
                return;

            PostMessage(Handle, WmAppQuit, IntPtr.Zero, IntPtr.Zero);
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WmClipboardUpdate:
                    // Algunas apps escriben el portapapeles en varios pasos y Windows
                    // manda el aviso más de una vez. Reiniciar el timer agrupa esos
                    // avisos en una sola lectura.
                    _debounceTimer.Stop();
                    _debounceTimer.Start();
                    return;

                case WmAppQuit:
                    System.Windows.Forms.Application.ExitThread();
                    return;
            }

            base.WndProc(ref m);
        }

        private void OnDebounceTick(object? sender, EventArgs e)
        {
            _debounceTimer.Stop();
            ClipboardImageAvailable?.Invoke();
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;

            _debounceTimer.Stop();
            _debounceTimer.Dispose();

            if (Handle != IntPtr.Zero)
            {
                RemoveClipboardFormatListener(Handle);
                DestroyHandle();
            }
        }
    }
}
