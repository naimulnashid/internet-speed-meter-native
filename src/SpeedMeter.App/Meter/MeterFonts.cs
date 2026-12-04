using System.Drawing;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace SpeedMeter.App.Meter;

/// <summary>
/// Geist for the flyout, from the bundled variable file. GDI+ lists each named
/// instance of a variable font as a family of its own ("Geist", "Geist
/// SemiBold"), so a weight is chosen by family name. The taskbar readout does
/// not use it: it matches the Windows clock's font, as a taskbar widget must.
/// </summary>
internal static class MeterFonts
{
    // Kept for the life of the process: a Font made from a private collection
    // stops drawing once its collection is disposed.
    private static readonly PrivateFontCollection Collection = Load();

    private static PrivateFontCollection Load()
    {
        var collection = new PrivateFontCollection();
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "Geist-Variable.ttf");
        try
        {
            collection.AddFontFile(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or ArgumentException or ExternalException)
        {
            // A missing font is no reason to lose the meter: Segoe UI stands in.
        }
        return collection;
    }

    /// <summary>Geist at <paramref name="pixels"/>; <paramref name="semibold"/> for figures and links.</summary>
    public static Font Of(float pixels, bool semibold = false)
    {
        var name = semibold ? "Geist SemiBold" : "Geist";
        var family = Collection.Families.FirstOrDefault(f => f.Name == name);
        return family is not null
            ? new Font(family, pixels, FontStyle.Regular, GraphicsUnit.Pixel)
            : new Font(semibold ? "Segoe UI Semibold" : "Segoe UI", pixels, FontStyle.Regular, GraphicsUnit.Pixel);
    }
}
