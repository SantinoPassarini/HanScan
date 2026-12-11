using System.Drawing;

namespace HanScan.Gui
{
    /// <summary>
    /// Tokens visuales del rediseño: colores, tipografías y medidas comunes.
    /// Las fuentes se crean una sola vez y viven mientras dure la aplicación.
    /// </summary>
    internal static class Theme
    {
        public static readonly Color Background = Hex("#F3F4F6");
        public static readonly Color Card = Hex("#FFFFFF");
        public static readonly Color Subtle = Hex("#F9FAFB");
        public static readonly Color Border = Hex("#E5E7EB");
        public static readonly Color StrongBorder = Hex("#D1D5DB");
        public static readonly Color PrimaryText = Hex("#111827");
        public static readonly Color SecondaryText = Hex("#4B5563");
        public static readonly Color MutedText = Hex("#6B7280");
        public static readonly Color DisabledText = Hex("#9CA3AF");
        public static readonly Color Accent = Hex("#2563EB");
        public static readonly Color AccentHover = Hex("#1D4ED8");
        public static readonly Color AccentPressed = Hex("#1E40AF");
        public static readonly Color Error = Hex("#DC2626");
        public static readonly Color SuccessText = Hex("#15803D");
        public static readonly Color SuccessBackground = Hex("#F0FDF4");
        public static readonly Color SuccessBorder = Hex("#86EFAC");
        public static readonly Color PausedBackground = Hex("#FEF3C7");
        public static readonly Color PausedText = Hex("#B45309");
        public static readonly Color ListeningBackground = Hex("#D1FAE5");
        public static readonly Color ListeningText = Hex("#047857");
        public static readonly Color ProcessingBackground = Hex("#DBEAFE");
        public static readonly Color ProcessingText = Hex("#1D4ED8");
        public static readonly Color DarkMark = Hex("#1E293B");

        public static readonly string UiFamily = PickFamily(
            "Segoe UI Variable Text", "Segoe UI", "Tahoma", "Arial");
        public static readonly string KoreanFamily = PickFamily(
            "Malgun Gothic", "Segoe UI", "Tahoma");
        public static readonly string IconFamily = PickFamily(
            "Segoe Fluent Icons", "Segoe MDL2 Assets", "Segoe UI Symbol");

        public static readonly Font Title = new(UiFamily, 15f, FontStyle.Bold);
        public static readonly Font HistoryTitle = new(UiFamily, 11f, FontStyle.Bold);
        public static readonly Font SectionLabel = new(UiFamily, 8.5f, FontStyle.Bold);
        public static readonly Font KoreanMain = new(KoreanFamily, 16f, FontStyle.Bold);
        public static readonly Font KoreanHistory = new(KoreanFamily, 13.5f, FontStyle.Bold);
        public static readonly Font RomanizationMain = new(UiFamily, 10.5f, FontStyle.Italic);
        public static readonly Font SpanishMain = new(UiFamily, 11.5f);
        public static readonly Font RomanizationHistory = new(UiFamily, 9.5f, FontStyle.Italic);
        public static readonly Font SpanishHistory = new(UiFamily, 10.5f);
        public static readonly Font Timestamp = new(UiFamily, 8f);
        public static readonly Font Body = new(UiFamily, 9f);
        public static readonly Font BodySmall = new(UiFamily, 8.5f);
        public static readonly Font Button = new(UiFamily, 9f);
        public static readonly Font ButtonSmall = new(UiFamily, 8.5f);
        public static readonly Font Badge = new(UiFamily, 8.5f, FontStyle.Bold);
        public static readonly Font Kbd = new(UiFamily, 8f);
        public static readonly Font EmptyTitle = new(UiFamily, 10.5f, FontStyle.Bold);
        public static readonly Font Icon9 = new(IconFamily, 9f);
        public static readonly Font Icon10 = new(IconFamily, 10f);
        public static readonly Font Chip = new(UiFamily, 7.5f, FontStyle.Bold);
        public static readonly Font ChipKorean = new(KoreanFamily, 8f, FontStyle.Bold);

        private static Color Hex(string value) => ColorTranslator.FromHtml(value);

        private static string PickFamily(params string[] candidates)
        {
            try
            {
                var installed = new HashSet<string>(
                    FontFamily.Families.Select(family => family.Name),
                    StringComparer.OrdinalIgnoreCase);

                foreach (var candidate in candidates)
                {
                    if (installed.Contains(candidate))
                        return candidate;
                }
            }
            catch
            {
                // Si no se puede enumerar la lista de fuentes, caemos al final.
            }

            return candidates.Length > 0 ? candidates[^1] : FontFamily.GenericSansSerif.Name;
        }
    }
}
