using System.Drawing;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SpeedMeter.App.State;
using SpeedMeter.Core.View;

namespace SpeedMeter.App.Meter;

/// <summary>
/// Shows the standard tray menu as Windows' own, in the app's light or dark
/// theme: the menu Onyx's TrayHost gives every other app.
/// </summary>
/// <remarks>
/// It was a WinForms menu painted in Onyx's colours. The rows and their order
/// were the shared ones, but its shape, font, spacing and hover were not, so it
/// was the one tray menu that looked different. The tray icon and the readout
/// stay the meter's own, so the menu is asked for here rather than through
/// TrayHost's library.
/// </remarks>
internal static partial class PopupMenu
{
    private const uint MF_GRAYED = 0x1, MF_CHECKED = 0x8, MF_POPUP = 0x10, MF_SEPARATOR = 0x800;
    private const uint TPM_BOTTOMALIGN = 0x20, TPM_NONOTIFY = 0x80, TPM_RETURNCMD = 0x100;

    /// <summary>
    /// Opens it above a point, as the others do, and runs the row picked. Returns when it has closed;
    /// the meter's timers go on meanwhile, since the menu runs the same message loop.
    /// </summary>
    /// <param name="owner">A window of this thread that has the foreground, or the menu does not close on a click elsewhere.</param>
    public static void Show(IntPtr owner, Point at, IReadOnlyList<TrayItem> items)
    {
        // Every time: the theme may have changed, and Explorer's restart gives the readout a new handle.
        MenuTheme.Apply(IsLight());
        MenuTheme.Allow(owner);

        var rows = new List<TrayItem>();
        var menu = Build(items, rows);
        int picked;
        try
        {
            picked = TrackPopupMenuEx(menu, TPM_BOTTOMALIGN | TPM_RETURNCMD | TPM_NONOTIFY, at.X, at.Y, owner, IntPtr.Zero);
        }
        finally
        {
            DestroyMenu(menu); // and its submenus
        }
        // Without a message after it, the next menu can close as it opens (documented for TrackPopupMenu).
        Native.PostMessage(owner, 0, IntPtr.Zero, IntPtr.Zero);
        if (picked > 0) rows[picked - 1].Run?.Invoke();
    }

    /// <summary>A row's id is its place in <paramref name="rows"/>, from 1: 0 is "nothing picked".</summary>
    private static IntPtr Build(IReadOnlyList<TrayItem> items, List<TrayItem> rows)
    {
        var menu = CreatePopupMenu();
        foreach (var item in items)
        {
            // An adapter's name may hold an ampersand, which would underline the next letter.
            var text = item.Text.Replace("&", "&&");
            switch (item.Kind)
            {
                case TrayItemKind.Separator:
                    AppendMenu(menu, MF_SEPARATOR, 0, null);
                    break;
                case TrayItemKind.Submenu:
                    AppendMenu(menu, MF_POPUP, Build(item.Items, rows), text);
                    break;
                default:
                    rows.Add(item);
                    // A row with nothing to run is information, shown disabled.
                    var state = (item.Run is null ? MF_GRAYED : 0) | (item.Checked?.Invoke() == true ? MF_CHECKED : 0);
                    AppendMenu(menu, state, rows.Count, text);
                    break;
            }
        }
        return menu;
    }

    /// <summary>
    /// The app's choice in app-settings.json, "system" read from Windows' app
    /// mode. Not MenuTheme.IsLight, which would load the WinRT projection into
    /// the meter for one registry value.
    /// </summary>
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

    [LibraryImport("user32.dll")]
    private static partial IntPtr CreatePopupMenu();

    [LibraryImport("user32.dll", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AppendMenu(IntPtr menu, uint flags, nint id, string? text);

    [LibraryImport("user32.dll")]
    private static partial int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr owner, IntPtr parameters);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyMenu(IntPtr menu);
}
