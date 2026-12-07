namespace HanScan.OCR
{
    /// <summary>
    /// Procesa imágenes de a una en un hilo de fondo.
    /// Si llega una imagen nueva mientras otra se está procesando, reemplaza
    /// a la que estaba esperando: siempre gana la última captura.
    /// </summary>
    internal sealed class SequentialOcrRunner : IDisposable
    {
        private readonly Action<string> _process;
        private readonly Action<string> _release;
        private readonly object _gate = new();

        private string? _pendingPath;
        private bool _running;
        private bool _disposed;

        /// <param name="process">Procesa una imagen (por ejemplo, corre el OCR e imprime).</param>
        /// <param name="release">Libera la imagen (por ejemplo, borra el PNG temporal).</param>
        public SequentialOcrRunner(Action<string> process, Action<string> release)
        {
            _process = process;
            _release = release;
        }

        public void Enqueue(string imagePath)
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    _release(imagePath);
                    return;
                }

                // La captura anterior que todavía esperaba ya no interesa.
                if (_pendingPath is not null)
                    _release(_pendingPath);

                _pendingPath = imagePath;

                if (_running)
                    return;

                _running = true;
            }

            Task.Run(RunLoop);
        }

        private void RunLoop()
        {
            while (true)
            {
                string? next;

                lock (_gate)
                {
                    next = _pendingPath;
                    _pendingPath = null;

                    if (next is null)
                    {
                        _running = false;
                        return;
                    }
                }

                try
                {
                    _process(next);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"Error: {ex.Message}");
                }
                finally
                {
                    _release(next);
                }
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;

                if (_pendingPath is not null)
                {
                    _release(_pendingPath);
                    _pendingPath = null;
                }
            }
        }
    }
}
