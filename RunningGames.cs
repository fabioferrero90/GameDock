using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace GameDock;

/// <summary>Quali elementi della dock sono in esecuzione e come riportarne in primo piano la finestra.</summary>
internal static class RunningGames
{
    /// <summary>Per ogni elemento in esecuzione, i processi che gli appartengono (eseguibile o cartella del gioco).</summary>
    public static Dictionary<DockItem, List<uint>> Find(IReadOnlyList<DockItem> items)
    {
        var result = new Dictionary<DockItem, List<uint>>();
        var processes = Snapshot();
        HashSet<uint>? withWindows = null;

        foreach (var item in items)
        {
            if (item.Kind != DockItemKind.App) continue;
            var info = GameLocator.Locate(item);
            if (info.Target == null && info.Folder == null) continue;
            string? folder = info.Folder?.TrimEnd('\\') + "\\";

            List<uint>? pids = null;
            foreach (var (pid, path) in processes)
            {
                bool match = (info.Target != null && path.Equals(info.Target, StringComparison.OrdinalIgnoreCase)) ||
                             (info.Folder != null && path.StartsWith(folder!, StringComparison.OrdinalIgnoreCase));
                if (match) (pids ??= new()).Add(pid);
            }
            if (pids == null) continue;

            // Programmi di Windows sempre attivi (es. Esplora file): contano solo se hanno una finestra aperta
            if (info.Folder == null && info.Target != null && IsWindowsProgram(info.Target))
            {
                withWindows ??= WindowOwners();
                pids.RemoveAll(p => !withWindows.Contains(p));
                if (pids.Count == 0) continue;
            }
            result[item] = pids;
        }
        return result;
    }

    private static bool IsWindowsProgram(string path) =>
        path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    private static readonly uint OwnPid = (uint)Environment.ProcessId;

    private static List<(uint Pid, string Path)> Snapshot()
    {
        var list = new List<(uint, string)>();
        var buffer = new StringBuilder(1024);
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                uint pid = (uint)p.Id;
                if (pid <= 4 || pid == OwnPid) continue;
                IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (h == IntPtr.Zero) continue;
                try
                {
                    int size = buffer.Capacity;
                    if (Native.QueryFullProcessImageName(h, 0, buffer, ref size)) list.Add((pid, buffer.ToString(0, size)));
                }
                finally { Native.CloseHandle(h); }
            }
        }
        return list;
    }

    // ------------------------------------------------------------------ finestre

    /// <summary>Finestre principali visibili (niente strumenti, finestre della shell o nascoste), con il loro processo.</summary>
    private static List<(IntPtr Hwnd, uint Pid)> MainWindows()
    {
        var list = new List<(IntPtr, uint)>();
        Native.EnumWindows((hwnd, _) =>
        {
            if (!Native.IsWindowVisible(hwnd) || Native.GetWindow(hwnd, Native.GW_OWNER) != IntPtr.Zero) return true;
            if (Native.GetWindowTextLength(hwnd) == 0) return true;
            if ((Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) & Native.WS_EX_TOOLWINDOW) != 0) return true;
            if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            string cls = Native.ClassName(hwnd);
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return true;
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            list.Add((hwnd, pid));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static HashSet<uint> WindowOwners() => MainWindows().Select(w => w.Pid).ToHashSet();

    /// <summary>Porta in primo piano la finestra più recente di uno dei processi; false se non ne hanno.</summary>
    public static bool Activate(IEnumerable<uint> pids)
    {
        var set = pids.ToHashSet();
        // EnumWindows elenca le finestre dalla più in alto: la prima trovata è quella usata più di recente
        var window = MainWindows().FirstOrDefault(w => set.Contains(w.Pid)).Hwnd;
        if (window == IntPtr.Zero) return false;
        if (Native.IsIconic(window)) Native.ShowWindow(window, Native.SW_RESTORE);
        Native.SetForegroundWindow(window);
        return true;
    }
}
