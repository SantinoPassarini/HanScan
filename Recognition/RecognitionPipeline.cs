using System.Text;
using HanScan.OCR;
using HanScan.Translation;

namespace HanScan.Recognition
{
    /// <summary>
    /// Pipeline compartido por la consola y la interfaz gráfica:
    /// OCR → normalización → romanización → traducción.
    /// </summary>
    internal sealed class RecognitionPipeline
    {
        private readonly OcrService _ocr;
        private readonly OcrAutoSelector _autoSelector;
        private readonly int _pageSegmentationMode;
        private readonly bool _raw;
        private readonly ProxyTranslator? _translator;

        public RecognitionPipeline(
            OcrService ocr,
            int pageSegmentationMode,
            bool raw,
            ProxyTranslator? translator)
        {
            _ocr = ocr;
            _autoSelector = new OcrAutoSelector(ocr);
            _pageSegmentationMode = pageSegmentationMode;
            _raw = raw;
            _translator = translator;
        }

        public RecognitionResult Recognize(string imagePath)
        {
            // PSM automático: prueba varios modos y se queda con el mejor.
            // Cualquier otro valor fuerza una sola pasada con ese modo.
            var ocrResult = _pageSegmentationMode == OcrService.AutoPageSegmentationMode
                ? _autoSelector.Recognize(imagePath)
                : _ocr.Recognize(imagePath, _pageSegmentationMode);
            var korean = _raw
                ? ocrResult.Text.Trim()
                : HangulTextNormalizer.Normalize(ocrResult);

            if (string.IsNullOrWhiteSpace(korean))
                return RecognitionResult.Failure("No se detectó texto en la imagen.");

            // NFC recompone jamo separados (NFD) en sílabas reales. Sin esto,
            // ni la romanización ni la traducción reconocen el texto.
            if (!_raw)
                korean = korean.Normalize(NormalizationForm.FormC);

            // --raw es diagnóstico puro: no romaniza ni traduce.
            if (_raw)
                return new RecognitionResult { Korean = korean };

            var romanization = Romanizer.ToLatin(korean);

            string? spanish = null;
            string? translationError = null;

            // Con al menos una letra alcanza: el servicio traduce hangul, jamo,
            // hanja o latín, y así no se manda solo ruido como ". 300".
            if (_translator is not null && HasLetter(korean))
            {
                try
                {
                    spanish = _translator.TranslateAsync(korean).GetAwaiter().GetResult();
                }
                catch (TranslationException ex)
                {
                    // Si falla la traducción, el OCR y la romanización no se pierden.
                    translationError = ex.Message;
                }
            }

            return new RecognitionResult
            {
                Korean = korean,
                Romanization = romanization,
                Spanish = spanish,
                TranslationError = translationError,
            };
        }

        private static bool HasLetter(string text)
        {
            foreach (var character in text)
            {
                if (char.IsLetter(character))
                    return true;
            }

            return false;
        }
    }
}
