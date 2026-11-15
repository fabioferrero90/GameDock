using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace GameDock;

/// <summary>Un monitor collegato (coordinate in pixel fisici).</summary>
internal sealed record MonitorInfo(IntPtr Handle, string DeviceName, bool IsPrimary, Native.RECT Bounds, Native.RECT Work)
{
    public int Width => Bounds.Right - Bounds.Left;
    public int Height => Bounds.Bottom - Bounds.Top;
}

internal static class Monitors
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public Native.RECT rcMonitor, rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref Native.RECT rect, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfoEx(IntPtr monitor, ref MONITORINFOEX info);

    private const uint MONITORINFOF_PRIMARY = 1;

    /// <summary>Monitor collegati: prima il principale, poi da sinistra a destra.</summary>
    public static List<MonitorInfo> All()
    {
        var list = new List<MonitorInfo>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr handle, IntPtr _, ref Native.RECT _, IntPtr _) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfoEx(handle, ref info))
                list.Add(new MonitorInfo(handle, info.szDevice, (info.dwFlags & MONITORINFOF_PRIMARY) != 0, info.rcMonitor, info.rcWork));
            return true;
        }, IntPtr.Zero);
        return list.OrderByDescending(m => m.IsPrimary).ThenBy(m => m.Bounds.Left).ThenBy(m => m.Bounds.Top).ToList();
    }

    /// <summary>Il monitor salvato nelle impostazioni, oppure il principale se non è più collegato.</summary>
    public static MonitorInfo Find(string? deviceName)
    {
        var all = All();
        return all.FirstOrDefault(m => string.Equals(m.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(m => m.IsPrimary)
               ?? all.First();
    }

    /// <summary>Monitor che contiene il punto (pixel fisici).</summary>
    public static MonitorInfo? At(int x, int y)
    {
        IntPtr handle = Native.MonitorFromPoint(new Native.POINT { X = x, Y = y }, Native.MONITOR_DEFAULTTONEAREST);
        return All().FirstOrDefault(m => m.Handle == handle);
    }

    /// <summary>Nome leggibile: "Schermo 2 · 2560×1440 (principale)".</summary>
    public static string Label(MonitorInfo monitor, int index) =>
        Loc.Tr($"Schermo {index + 1}", $"Display {index + 1}") + $" · {monitor.Width}×{monitor.Height}" +
        (monitor.IsPrimary ? Loc.Tr(" (principale)", " (primary)") : "");
}
