using Microsoft.UI.Xaml.Media;

namespace Arto.Cad;

/// <summary>
/// A name plate colour as the title block designer shows it. These colours are printed from the drawing, not taken from
/// the theme, so the design token check leaves this file out.
/// </summary>
internal static class PlateSwatch
{
    public static SolidColorBrush Brush(uint argb) =>
        new(Windows.UI.Color.FromArgb(255, (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
}
