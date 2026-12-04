using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using SpeedMeter.App.Theme;

namespace SpeedMeter.Core.Tests;

/// <summary>
/// The app's colours are Onyx's, exactly. The app paints only from
/// <c>OnyxPalette.cs</c>, copied from Onyx's <c>dist/windows/</c> and compiled
/// here too; Onyx/tokens.resolved.json is a copy of Onyx's
/// <c>dist/tokens.resolved.json</c> from the same commit. Take a newer Onyx
/// by copying both, and this says whether the two still agree.
/// </summary>
public partial class OnyxTests
{
    private static JsonElement Themes()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Onyx", "tokens.resolved.json");
        return JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("themes");
    }

    /// <summary>"#2f80ed", "#ffffff00" or "rgba(47, 128, 237, 0.16)" to ARGB.</summary>
    internal static (byte A, byte R, byte G, byte B) Argb(string value)
    {
        if (value.StartsWith('#'))
        {
            var hex = value[1..];
            var v = uint.Parse(hex[..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var a = hex.Length == 8 ? byte.Parse(hex[6..], NumberStyles.HexNumber, CultureInfo.InvariantCulture) : (byte)255;
            return (a, (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        }
        var parts = Rgba().Match(value).Groups;
        double P(int i) => double.Parse(parts[i].Value, CultureInfo.InvariantCulture);
        return ((byte)Math.Round(P(4) * 255), (byte)P(1), (byte)P(2), (byte)P(3));
    }

    [GeneratedRegex(@"rgba\(\s*(\d+),\s*(\d+),\s*(\d+),\s*([\d.]+)\s*\)")]
    private static partial Regex Rgba();

    /// <summary>A palette field's token: <c>AccentBlueBright</c> is <c>accent-blue-bright</c>, <c>Series1</c> is <c>series-1</c>.</summary>
    private static string TokenOf(string field) =>
        Regex.Replace(field, @"(?<=[a-z0-9])(?=[A-Z])|(?<=[a-z])(?=[0-9])", "-").ToLowerInvariant();

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    public void Every_colour_the_app_paints_matches_Onyx(string theme)
    {
        var onyx = Themes().GetProperty(theme);
        var palette = OnyxPalette.For(theme == "dark", OnyxAccent.Blue);
        var fields = typeof(OnyxPalette).GetFields(BindingFlags.Public | BindingFlags.Instance)
            .Where(f => f.FieldType == typeof(System.Drawing.Color)).ToList();
        Assert.True(fields.Count > 60);
        Assert.All(fields, f =>
        {
            var token = TokenOf(f.Name);
            Assert.True(onyx.TryGetProperty(token, out var value), $"{token} is not an Onyx token");
            var c = (System.Drawing.Color)f.GetValue(palette)!;
            Assert.Equal(Argb(value.GetString()!), (c.A, c.R, c.G, c.B));
        });
    }
}
