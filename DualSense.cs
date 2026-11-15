using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace GameDock;

/// <summary>
/// Lettura diretta dei controller PlayStation (DualSense, DualSense Edge, DualShock 4) come dispositivi HID,
/// via USB o Bluetooth: Windows non li espone come controller Xbox (XInput).
/// </summary>
internal sealed class DualSense : IDisposable
{
    private static readonly (string Vid, string Pid)[] Supported =
    {
        ("054c", "0ce6"), // DualSense
        ("054c", "0df2"), // DualSense Edge
        ("054c", "05c4"), ("054c", "09cc") // DualShock 4
    };

    private volatile int _buttons = -1; // -1 = nessun controller
    private Thread? _thread;
    private volatile bool _stop;

    /// <summary>Stato attuale dei tasti (stessi valori di Gamepad.Buttons); null se nessun controller PlayStation.</summary>
    public Gamepad.Buttons? State => _buttons < 0 ? null : (Gamepad.Buttons)_buttons;

    public void Start()
    {
        if (_thread != null) return;
        _thread = new Thread(Run) { IsBackground = true, Name = "DualSense", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    public void Dispose() => _stop = true;

    private void Run()
    {
        while (!_stop)
        {
            string? path = FindDevice();
            if (path == null) { Thread.Sleep(3000); continue; }
            try { ReadLoop(path); }
            catch (Exception ex) { App.Log($"Controller PlayStation: {ex.Message}"); }
            _buttons = -1;
            Thread.Sleep(1000);
        }
    }

    private bool _isDualSense, _bluetooth;

    private void ReadLoop(string path)
    {
        string p = path.ToLowerInvariant();
        _isDualSense = p.Contains("0ce6") || p.Contains("0df2");
        _bluetooth = p.Contains("{00001124-");
        using var handle = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            using var readOnly = CreateFile(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (readOnly.IsInvalid) throw new IOException($"impossibile aprire il dispositivo (errore {Marshal.GetLastWin32Error()})");
            Read(readOnly);
            return;
        }
        Read(handle);
    }

    private void Read(SafeFileHandle handle)
    {
        int length = 128;
        if (HidD_GetPreparsedData(handle, out var data))
        {
            if (HidP_GetCaps(data, out var caps) == HIDP_STATUS_SUCCESS && caps.InputReportByteLength > 0) length = caps.InputReportByteLength;
            HidD_FreePreparsedData(data);
        }
        using var stream = new FileStream(handle, FileAccess.Read, length, false);
        var buffer = new byte[length];
        App.Log("Controller PlayStation collegato");
        while (!_stop)
        {
            int n = stream.Read(buffer, 0, buffer.Length);
            if (n <= 0) break;
            if (Parse(buffer, n, _isDualSense, _bluetooth) is { } b) _buttons = (int)b;
        }
    }

    /// <summary>
    /// Formati dei report: 0x01 via USB (completo), 0x01 via Bluetooth (ridotto, come il DualShock 4),
    /// 0x31 via Bluetooth (completo, attivato per esempio da Steam).
    /// </summary>
    internal static Gamepad.Buttons? Parse(byte[] r, int n, bool dualSense, bool bluetooth)
    {
        int stick, dpadFace;
        if (n < 12) return null;
        if (dualSense && r[0] == 0x31) { stick = 2; dpadFace = 9; }               // Bluetooth completo
        else if (dualSense && !bluetooth && r[0] == 0x01) { stick = 1; dpadFace = 8; } // USB
        else if (r[0] == 0x01) { stick = 1; dpadFace = 5; }                       // Bluetooth ridotto e DualShock 4 via USB
        else if (!dualSense && r[0] == 0x11) { stick = 3; dpadFace = 8; }          // DualShock 4 via Bluetooth
        else return null;

        // In tutti i formati: croce+tasti, poi dorsali e Create/Options, poi il tasto PS
        byte face = r[dpadFace], shoulders = r[dpadFace + 1];
        var b = Gamepad.Buttons.None;
        switch (face & 0x0F)
        {
            case 0: b |= Gamepad.Buttons.Up; break;
            case 1: b |= Gamepad.Buttons.Up | Gamepad.Buttons.Right; break;
            case 2: b |= Gamepad.Buttons.Right; break;
            case 3: b |= Gamepad.Buttons.Right | Gamepad.Buttons.Down; break;
            case 4: b |= Gamepad.Buttons.Down; break;
            case 5: b |= Gamepad.Buttons.Down | Gamepad.Buttons.Left; break;
            case 6: b |= Gamepad.Buttons.Left; break;
            case 7: b |= Gamepad.Buttons.Left | Gamepad.Buttons.Up; break;
        }
        if ((face & 0x10) != 0) b |= Gamepad.Buttons.X;      // Quadrato
        if ((face & 0x20) != 0) b |= Gamepad.Buttons.A;      // Croce
        if ((face & 0x40) != 0) b |= Gamepad.Buttons.B;      // Cerchio
        if ((face & 0x80) != 0) b |= Gamepad.Buttons.Y;      // Triangolo
        if ((shoulders & 0x01) != 0) b |= Gamepad.Buttons.LB;
        if ((shoulders & 0x02) != 0) b |= Gamepad.Buttons.RB;
        if ((shoulders & 0x10) != 0) b |= Gamepad.Buttons.Back;  // Create / Share
        if ((shoulders & 0x20) != 0) b |= Gamepad.Buttons.Start; // Options

        // Levetta sinistra (0-255, centro 128) come croce direzionale
        byte lx = r[stick], ly = r[stick + 1];
        if (lx < 64) b |= Gamepad.Buttons.Left;
        if (lx > 192) b |= Gamepad.Buttons.Right;
        if (ly < 64) b |= Gamepad.Buttons.Up;
        if (ly > 192) b |= Gamepad.Buttons.Down;
        return b;
    }

    // ------------------------------------------------------------------ ricerca del dispositivo

    private static string? FindDevice()
    {
        HidD_GetHidGuid(out var guid);
        IntPtr set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == new IntPtr(-1)) return null;
        try
        {
            var iface = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref iface); i++)
            {
                SetupDiGetDeviceInterfaceDetail(set, ref iface, IntPtr.Zero, 0, out int size, IntPtr.Zero);
                if (size <= 0) continue;
                IntPtr detail = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6); // cbSize di SP_DEVICE_INTERFACE_DETAIL_DATA
                    if (!SetupDiGetDeviceInterfaceDetail(set, ref iface, detail, size, out _, IntPtr.Zero)) continue;
                    string path = Marshal.PtrToStringUni(detail + 4) ?? "";
                    string p = path.ToLowerInvariant();
                    // USB: "vid_054c&pid_0ce6"; Bluetooth: "vid&0002054c_pid&0ce6"
                    if (Supported.Any(s => (p.Contains($"vid_{s.Vid}") && p.Contains($"pid_{s.Pid}")) ||
                                           (p.Contains($"{s.Vid}_pid&{s.Pid}"))))
                        return path;
                }
                finally { Marshal.FreeHGlobal(detail); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return null;
    }

    // ------------------------------------------------------------------ Win32

    private const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, OPEN_EXISTING = 3;
    private const uint DIGCF_PRESENT = 0x2, DIGCF_DEVICEINTERFACE = 0x10;
    private const int HIDP_STATUS_SUCCESS = 0x00110000;

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVICE_INTERFACE_DATA
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDP_CAPS
    {
        public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices,
            NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices,
            NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
    }

    [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll")] private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr data);
    [DllImport("hid.dll")] private static extern bool HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")] private static extern int HidP_GetCaps(IntPtr data, out HIDP_CAPS caps);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid guid, IntPtr enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid guid, uint index, ref SP_DEVICE_INTERFACE_DATA data);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int size, out int required, IntPtr info);
    [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
}
