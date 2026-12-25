using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;
using SpeedMeter.App.State;
using SpeedMeter.App.Theme;

namespace SpeedMeter.App.Meter;

/// <summary>
/// The tray menu in the app's light or dark theme, from Onyx's palette: a
/// popover with a strong edge, hover in hover-fill, ticks in the accent.
/// </summary>
/// <remarks>
/// Onyx's tray reference (TrayHost, MenuTheme) themes a Win32 menu through
/// H.NotifyIcon; this meter's menu is a WinForms ContextMenuStrip, opened by
/// hand for the first-click fix (see MeterHost.ShowMenu), so it is painted by
/// a renderer instead. It follows the APP's theme, as the rulebook asks of a
/// tray menu, not the taskbar's, which the readout and the icon follow.
/// </remarks>
internal static class MenuStyle
{
    public static void Apply(ContextMenuStrip menu)
    {
        var palette = OnyxPalette.For(!IsLight(), OnyxAccent.Green);
        menu.Renderer = new Renderer(palette);
        Paint(menu.Items, palette);
    }

    private static void Paint(ToolStripItemCollection items, OnyxPalette palette)
    {
        foreach (ToolStripItem item in items)
        {
            item.ForeColor = item.Enabled ? palette.Text : palette.TextFaint;
            if (item is ToolStripMenuItem { HasDropDownItems: true } sub)
            {
                sub.DropDown.BackColor = palette.Popover;
                Paint(sub.DropDownItems, palette);
            }
        }
    }

    /// <summary>The app's choice in app-settings.json, "system" read from Windows' app mode.</summary>
    private static bool IsLight()
    {
        var choice = UiSettings.Load().Theme;
        if (choice != "system") return choice == "light";
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value != 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private sealed class Renderer(OnyxPalette p) : ToolStripProfessionalRenderer(new Colours(p))
    {
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? p.Text : p.TextFaint;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = p.TextDim;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            // A plain tick in the accent, where the stock one draws a framed box.
            var r = e.ImageRectangle;
            using var pen = new Pen(p.Accent, Math.Max(1.6f, r.Height / 8f)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.DrawLines(pen, new PointF[]
            {
                new(r.Left + r.Width * 0.22f, r.Top + r.Height * 0.52f),
                new(r.Left + r.Width * 0.42f, r.Top + r.Height * 0.72f),
                new(r.Left + r.Width * 0.78f, r.Top + r.Height * 0.30f),
            });
        }
    }

    private sealed class Colours(OnyxPalette p) : ProfessionalColorTable
    {
        // Solid: WinForms paints an item's border over its fill, and a see-through one would show twice.
        private readonly Color _hover = Over(p.Popover, p.HoverFill);

        private static Color Over(Color ground, Color fill)
        {
            int Blend(int below, int above) => (int)Math.Round(below + (above - below) * fill.A / 255.0);
            return Color.FromArgb(Blend(ground.R, fill.R), Blend(ground.G, fill.G), Blend(ground.B, fill.B));
        }

        public override Color ToolStripDropDownBackground => p.Popover;
        public override Color ImageMarginGradientBegin => p.Popover;
        public override Color ImageMarginGradientMiddle => p.Popover;
        public override Color ImageMarginGradientEnd => p.Popover;
        public override Color MenuBorder => p.BorderStrong;
        public override Color MenuItemBorder => _hover;
        public override Color MenuItemSelected => _hover;
        public override Color MenuItemSelectedGradientBegin => _hover;
        public override Color MenuItemSelectedGradientEnd => _hover;
        public override Color MenuItemPressedGradientBegin => _hover;
        public override Color MenuItemPressedGradientEnd => _hover;
        public override Color SeparatorDark => p.Border;
        public override Color SeparatorLight => p.Popover;
        public override Color CheckBackground => p.Popover;
        public override Color CheckSelectedBackground => _hover;
        public override Color CheckPressedBackground => _hover;
        public override Color ButtonSelectedBorder => _hover;
    }
}
