using System;
using System.Runtime.InteropServices;

namespace GameDock;

/// <summary>Legge dalle risorse di un eseguibile le dimensioni del suo gruppo di icone principale.</summary>
internal static class ExeIcons
{
    private const uint LOAD_LIBRARY_AS_DATAFILE = 0x2, LOAD_LIBRARY_AS_IMAGE_RESOURCE = 0x20;
    private static readonly IntPtr RT_GROUP_ICON = new(14);

    private delegate bool EnumResNameProc(IntPtr hModule, IntPtr type, IntPtr name, IntPtr param);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
    [DllImport("kernel32.dll")] private static extern bool FreeLibrary(IntPtr module);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumResourceNames(IntPtr module, IntPtr type, EnumResNameProc callback, IntPtr param);
    [DllImport("kernel32.dll")] private static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);
    [DllImport("kernel32.dll")] private static extern IntPtr LoadResource(IntPtr module, IntPtr resInfo);
    [DllImport("kernel32.dll")] private static extern IntPtr LockResource(IntPtr resData);
    [DllImport("kernel32.dll")] private static extern uint SizeofResource(IntPtr module, IntPtr resInfo);

    /// <summary>Lato massimo (in px) delle icone del primo gruppo, quello che Windows usa per il file; 0 se non ce ne sono.</summary>
    public static int MaxSize(string path)
    {
        IntPtr module = LoadLibraryEx(path, IntPtr.Zero, LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_IMAGE_RESOURCE);
        if (module == IntPtr.Zero) return 0;
        try
        {
            int max = 0;
            EnumResourceNames(module, RT_GROUP_ICON, (m, type, name, _) =>
            {
                IntPtr info = FindResource(m, name, type);
                if (info == IntPtr.Zero) return false;
                IntPtr data = LockResource(LoadResource(m, info));
                int size = (int)SizeofResource(m, info);
                if (data == IntPtr.Zero || size < 6) return false;

                var bytes = new byte[size];
                Marshal.Copy(data, bytes, 0, size);
                // GRPICONDIR: 6 byte di intestazione, poi voci da 14 byte (larghezza 0 = 256)
                int count = BitConverter.ToUInt16(bytes, 4);
                for (int i = 0; i < count && 6 + 14 * i + 14 <= size; i++)
                {
                    int w = bytes[6 + 14 * i];
                    max = Math.Max(max, w == 0 ? 256 : w);
                }
                return false; // basta il primo gruppo
            }, IntPtr.Zero);
            return max;
        }
        finally
        {
            FreeLibrary(module);
        }
    }
}
