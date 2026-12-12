using System.Runtime.InteropServices;
using WinForms = System.Windows.Forms;

namespace JesusNations.Screens.Windows;

/// The monitors on this PC, by device name ("\\.\DISPLAY2"), with their bounds in physical pixels.
public static class Displays
{
    public sealed record Display(string DeviceName, int Number, int X, int Y, int Width, int Height, bool Primary)
    {
        public string Title => $"Display {Number} ({Width} × {Height}){(Primary ? ", main display" : "")}";
    }

    public static IReadOnlyList<Display> All()
    {
        var list = new List<Display>();
        foreach (var s in WinForms.Screen.AllScreens)
        {
            var digits = new string(s.DeviceName.Where(char.IsDigit).ToArray());
            var number = int.TryParse(digits, out var n) ? n : list.Count + 1;
            list.Add(new Display(s.DeviceName, number, s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height, s.Primary));
        }
        return list.OrderBy(d => d.Number).ToList();
    }

    public static Display? Find(string deviceName) =>
        All().FirstOrDefault(d => d.DeviceName.Equals(deviceName, StringComparison.OrdinalIgnoreCase));

    /// The display a window is mostly on.
    public static string? DeviceNameOf(System.Windows.Window w)
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        return hwnd == IntPtr.Zero ? null : WinForms.Screen.FromHandle(hwnd).DeviceName;
    }

    // MARK: Placing a window in physical pixels, whatever the monitor's scale

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    private const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010, SWP_FRAMECHANGED = 0x0020;

    public static void Cover(System.Windows.Window w, Display d)
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        if (hwnd != IntPtr.Zero)
            SetWindowPos(hwnd, IntPtr.Zero, d.X, d.Y, d.Width, d.Height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }
}
