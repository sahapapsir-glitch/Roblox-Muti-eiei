// WindowArranger.cs - จัดเรียงหน้าต่าง Roblox (Grid / Cascade / ย่อ-กู้คืน) และตั้งชื่อหน้าต่างตามบัญชี
// External Win32 only (no focus stealing, DPI-safe DWM border compensation). C# 5 compatible (.NET Framework 4.x csc.exe).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace RobloxMulti
{
    internal static class WinArrangerNative
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szDevice;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public ushort dmSpecVersion;
            public ushort dmDriverVersion;
            public ushort dmSize;
            public ushort dmDriverExtra;
            public uint dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public uint dmDisplayOrientation;
            public uint dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel;
            public uint dmPelsWidth;
            public uint dmPelsHeight;
            public uint dmDisplayFlags;
            public uint dmDisplayFrequency;
            public uint dmICMMethod;
            public uint dmICMIntent;
            public uint dmMediaType;
            public uint dmDitherType;
            public uint dmReserved1;
            public uint dmReserved2;
            public uint dmPanningWidth;
            public uint dmPanningHeight;
        }

        public const int SW_SHOWNOACTIVATE = 4;
        public const int SW_SHOWMINNOACTIVE = 7;

        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;

        public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        public const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
        public const int ENUM_CURRENT_SETTINGS = -1;

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool SetWindowText(IntPtr hWnd, string lpString);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int X,
            int Y,
            int cx,
            int cy,
            uint uFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);
    }

    internal sealed class MonitorInfo
    {
        public int Index { get; private set; }
        public string DeviceName { get; private set; }
        public bool IsPrimary { get; private set; }
        public Rectangle Bounds { get; private set; }
        public Rectangle WorkingArea { get; private set; }
        public string DisplayName { get; private set; }

        public MonitorInfo(int index, Screen screen)
        {
            Index = index;
            DeviceName = screen != null ? (screen.DeviceName ?? "") : "";
            IsPrimary = screen != null && screen.Primary;
            Bounds = screen != null ? screen.Bounds : Rectangle.Empty;
            WorkingArea = screen != null ? screen.WorkingArea : Rectangle.Empty;
            string primaryTag = IsPrimary ? " (หลัก)" : "";
            DisplayName = "จอ " + (index + 1) + primaryTag + " — " + Bounds.Width + "x" + Bounds.Height;
        }

        public override string ToString()
        {
            return DisplayName;
        }
    }

    internal sealed class RobloxWindowInfo
    {
        public IntPtr Hwnd { get; private set; }
        public int Pid { get; private set; }
        public string Title { get; private set; }
        public bool IsMinimized { get; private set; }
        public bool IsMaximized { get; private set; }

        public RobloxWindowInfo(IntPtr hwnd, int pid, string title, bool isMinimized, bool isMaximized)
        {
            Hwnd = hwnd;
            Pid = pid;
            Title = title ?? "";
            IsMinimized = isMinimized;
            IsMaximized = isMaximized;
        }
    }

    /// <summary>
    /// Tiles/cascades visible RobloxPlayerBeta main windows without stealing focus
    /// and renames launched Roblox windows to match their account display names.
    /// Safe to call from the UI thread or a background thread.
    /// </summary>
    internal static class WindowArranger
    {
        const string RobloxProcessName = "RobloxPlayerBeta";
        const string RobloxWindowClass = "WINDOWSCLIENT";
        public const string DefaultRobloxTitle = "Roblox";
        public const string TitlePrefix = "Roblox — ";

        struct FrameInsets
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public bool EqualsInsets(FrameInsets other)
            {
                return Left == other.Left && Top == other.Top &&
                       Right == other.Right && Bottom == other.Bottom;
            }
        }

        // ---------------------------- Monitors ----------------------------
        public static List<MonitorInfo> GetMonitors()
        {
            List<MonitorInfo> list = new List<MonitorInfo>();
            try
            {
                Screen[] screens = Screen.AllScreens;
                if (screens != null)
                {
                    for (int i = 0; i < screens.Length; i++)
                    {
                        list.Add(new MonitorInfo(i, screens[i]));
                    }
                }
            }
            catch { }
            return list;
        }

        static bool TryGetMonitorWorkingArea(int monitorIndex, out Rectangle workArea)
        {
            workArea = Rectangle.Empty;
            try
            {
                Screen[] screens = Screen.AllScreens;
                if (screens == null || screens.Length == 0) return false;
                int idx = monitorIndex;
                if (idx < 0) idx = 0;
                if (idx >= screens.Length) idx = screens.Length - 1;
                workArea = screens[idx].WorkingArea;
                return workArea.Width > 0 && workArea.Height > 0;
            }
            catch
            {
                return false;
            }
        }

        // ---------------------------- Window Discovery ----------------------------
        public static List<RobloxWindowInfo> FindRobloxWindows()
        {
            List<RobloxWindowInfo> result = new List<RobloxWindowInfo>();
            HashSet<uint> pids = new HashSet<uint>();
            Process[] procs = null;
            try
            {
                procs = Process.GetProcessesByName(RobloxProcessName);
                for (int i = 0; i < procs.Length; i++)
                {
                    try { pids.Add((uint)procs[i].Id); } catch { }
                }
            }
            catch { }
            finally
            {
                if (procs != null)
                {
                    for (int i = 0; i < procs.Length; i++)
                    {
                        try { procs[i].Dispose(); } catch { }
                    }
                }
            }

            if (pids.Count == 0) return result;

            StringBuilder classBuf = new StringBuilder(64);
            WinArrangerNative.EnumWindowsProc cb = delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!WinArrangerNative.IsWindow(hWnd) || !WinArrangerNative.IsWindowVisible(hWnd))
                    return true;
                uint pid;
                WinArrangerNative.GetWindowThreadProcessId(hWnd, out pid);
                if (!pids.Contains(pid))
                    return true;
                classBuf.Length = 0;
                WinArrangerNative.GetClassName(hWnd, classBuf, classBuf.Capacity);
                if (classBuf.ToString() != RobloxWindowClass)
                    return true;

                string title = ReadWindowTitle(hWnd);
                bool min = WinArrangerNative.IsIconic(hWnd);
                bool max = WinArrangerNative.IsZoomed(hWnd);
                result.Add(new RobloxWindowInfo(hWnd, (int)pid, title, min, max));
                return true;
            };

            try
            {
                WinArrangerNative.EnumWindows(cb, IntPtr.Zero);
            }
            catch { }
            GC.KeepAlive(cb);
            return result;
        }

        public static int CountWindowsForPids(ICollection<int> pids)
        {
            if (pids == null || pids.Count == 0) return 0;
            HashSet<int> targets = new HashSet<int>(pids);
            HashSet<int> found = new HashSet<int>();
            List<RobloxWindowInfo> wins = FindRobloxWindows();
            for (int i = 0; i < wins.Count; i++)
            {
                if (targets.Contains(wins[i].Pid))
                    found.Add(wins[i].Pid);
            }
            return found.Count;
        }

        // ---------------------------- Grid / Cascade / Min / Restore ----------------------------
        public static int ArrangeGrid(int columns, int monitorIndex)
        {
            return ArrangeGrid(columns, monitorIndex, null);
        }

        public static int ArrangeGrid(int columns, int monitorIndex, IList<int> pidOrder)
        {
            List<RobloxWindowInfo> wins = FindRobloxWindows();
            if (wins.Count == 0) return 0;

            Rectangle workArea;
            if (!TryGetMonitorWorkingArea(monitorIndex, out workArea))
                return 0;

            SortWindowsStably(wins, pidOrder);
            Rectangle[] cells = ComputeGridCells(workArea, wins.Count, columns);
            return PositionWindows(wins, cells);
        }

        public static int ArrangeCascade(int monitorIndex, IList<int> pidOrder)
        {
            List<RobloxWindowInfo> wins = FindRobloxWindows();
            if (wins.Count == 0) return 0;

            Rectangle workArea;
            if (!TryGetMonitorWorkingArea(monitorIndex, out workArea))
                return 0;

            SortWindowsStably(wins, pidOrder);
            Rectangle[] cells = ComputeCascadeCells(workArea, wins.Count);
            return PositionWindows(wins, cells);
        }

        public static int MinimizeAll()
        {
            List<RobloxWindowInfo> wins = FindRobloxWindows();
            int count = 0;
            for (int i = 0; i < wins.Count; i++)
            {
                IntPtr h = wins[i].Hwnd;
                if (!WinArrangerNative.IsWindow(h)) continue;
                if (!WinArrangerNative.IsIconic(h))
                {
                    if (WinArrangerNative.ShowWindow(h, WinArrangerNative.SW_SHOWMINNOACTIVE))
                        count++;
                }
            }
            return count;
        }

        public static int RestoreAll()
        {
            List<RobloxWindowInfo> wins = FindRobloxWindows();
            int count = 0;
            for (int i = 0; i < wins.Count; i++)
            {
                IntPtr h = wins[i].Hwnd;
                if (!WinArrangerNative.IsWindow(h)) continue;
                if (WinArrangerNative.IsIconic(h))
                {
                    if (WinArrangerNative.ShowWindow(h, WinArrangerNative.SW_SHOWNOACTIVATE))
                        count++;
                }
            }
            return count;
        }

        // ---------------------------- Window Titles ----------------------------
        public static string FormatAccountTitle(RobloxAccount account)
        {
            if (account == null) return DefaultRobloxTitle;
            return FormatAccountTitle(account.DisplayName, account.Username, account.UserId);
        }

        public static string FormatAccountTitle(string displayName, string username, long userId)
        {
            string dn = (displayName ?? "").Trim();
            string un = (username ?? "").Trim();
            if (!string.IsNullOrEmpty(dn) && !string.IsNullOrEmpty(un))
            {
                if (string.Equals(dn, un, StringComparison.OrdinalIgnoreCase))
                    return TitlePrefix + dn;
                return TitlePrefix + dn + " (@" + un + ")";
            }
            if (!string.IsNullOrEmpty(dn)) return TitlePrefix + dn;
            if (!string.IsNullOrEmpty(un)) return TitlePrefix + "@" + un;
            if (userId > 0) return TitlePrefix + "ID " + userId;
            return DefaultRobloxTitle;
        }

        /// <summary>
        /// Re-applies titles to visible Roblox windows whose PID exists in pidToTitle.
        /// Windows not present in pidToTitle keep their existing title.
        /// SetWindowText is only called when the current title differs.
        /// </summary>
        public static int ApplyTitles(IDictionary<int, string> pidToTitle)
        {
            if (pidToTitle == null || pidToTitle.Count == 0) return 0;

            List<RobloxWindowInfo> wins = FindRobloxWindows();
            if (wins.Count == 0) return 0;

            int changed = 0;
            for (int i = 0; i < wins.Count; i++)
            {
                RobloxWindowInfo w = wins[i];
                string desiredTitle;
                if (!pidToTitle.TryGetValue(w.Pid, out desiredTitle))
                    continue;
                if (string.IsNullOrEmpty(desiredTitle))
                    continue;
                if (!WinArrangerNative.IsWindow(w.Hwnd))
                    continue;

                if (!string.Equals(w.Title, desiredTitle, StringComparison.Ordinal))
                {
                    if (WinArrangerNative.SetWindowText(w.Hwnd, desiredTitle))
                        changed++;
                }
            }
            return changed;
        }

        /// <summary>
        /// Restores the default "Roblox" title for launched windows previously renamed by ApplyTitles.
        /// Windows not in launchedPids or not prefixed with "Roblox — " are left untouched.
        /// </summary>
        public static int RestoreDefaultTitles(ICollection<int> launchedPids)
        {
            if (launchedPids == null || launchedPids.Count == 0) return 0;

            HashSet<int> pidSet = new HashSet<int>(launchedPids);
            List<RobloxWindowInfo> wins = FindRobloxWindows();
            int restored = 0;
            for (int i = 0; i < wins.Count; i++)
            {
                RobloxWindowInfo w = wins[i];
                if (!pidSet.Contains(w.Pid)) continue;
                if (!WinArrangerNative.IsWindow(w.Hwnd)) continue;
                if (w.Title.StartsWith(TitlePrefix, StringComparison.Ordinal) &&
                    !string.Equals(w.Title, DefaultRobloxTitle, StringComparison.Ordinal))
                {
                    if (WinArrangerNative.SetWindowText(w.Hwnd, DefaultRobloxTitle))
                        restored++;
                }
            }
            return restored;
        }

        // ---------------------------- Layout Math & Positioning ----------------------------
        internal static void SortWindowsStably(List<RobloxWindowInfo> windows, IList<int> pidOrder)
        {
            if (windows == null || windows.Count <= 1) return;

            Dictionary<int, int> rankByPid = new Dictionary<int, int>();
            if (pidOrder != null)
            {
                for (int i = 0; i < pidOrder.Count; i++)
                {
                    int pid = pidOrder[i];
                    if (!rankByPid.ContainsKey(pid))
                        rankByPid[pid] = i;
                }
            }

            windows.Sort(delegate(RobloxWindowInfo a, RobloxWindowInfo b)
            {
                int rankA;
                if (!rankByPid.TryGetValue(a.Pid, out rankA)) rankA = int.MaxValue;
                int rankB;
                if (!rankByPid.TryGetValue(b.Pid, out rankB)) rankB = int.MaxValue;

                int cmp = rankA.CompareTo(rankB);
                if (cmp != 0) return cmp;
                cmp = a.Pid.CompareTo(b.Pid);
                if (cmp != 0) return cmp;
                return a.Hwnd.ToInt64().CompareTo(b.Hwnd.ToInt64());
            });
        }

        internal static Rectangle[] ComputeGridCells(Rectangle workArea, int count, int columns)
        {
            if (count <= 0) return new Rectangle[0];

            int cols = columns > 0 ? columns : (int)Math.Ceiling(Math.Sqrt(count));
            if (cols < 1) cols = 1;
            int rows = (count + cols - 1) / cols;
            if (rows < 1) rows = 1;

            Rectangle[] cells = new Rectangle[count];
            for (int i = 0; i < count; i++)
            {
                int row = i / cols;
                int col = i % cols;
                int x0 = workArea.Left + (col * workArea.Width) / cols;
                int x1 = workArea.Left + ((col + 1) * workArea.Width) / cols;
                int y0 = workArea.Top + (row * workArea.Height) / rows;
                int y1 = workArea.Top + ((row + 1) * workArea.Height) / rows;
                int w = Math.Max(1, x1 - x0);
                int h = Math.Max(1, y1 - y0);
                cells[i] = new Rectangle(x0, y0, w, h);
            }
            return cells;
        }

        internal static Rectangle[] ComputeCascadeCells(Rectangle workArea, int count)
        {
            if (count <= 0) return new Rectangle[0];

            int winW = Math.Min(workArea.Width, Math.Max(320, (workArea.Width * 7) / 10));
            int winH = Math.Min(workArea.Height, Math.Max(240, (workArea.Height * 7) / 10));
            int stepX = 32;
            int stepY = 32;
            int maxOffsetX = Math.Max(0, workArea.Width - winW);
            int maxOffsetY = Math.Max(0, workArea.Height - winH);
            int maxStepsX = stepX > 0 ? (maxOffsetX / stepX) + 1 : 1;
            int maxStepsY = stepY > 0 ? (maxOffsetY / stepY) + 1 : 1;
            int cycle = Math.Max(1, Math.Min(maxStepsX, maxStepsY));

            Rectangle[] cells = new Rectangle[count];
            for (int i = 0; i < count; i++)
            {
                int k = i % cycle;
                int x = workArea.Left + k * stepX;
                int y = workArea.Top + k * stepY;
                cells[i] = new Rectangle(x, y, Math.Max(1, winW), Math.Max(1, winH));
            }
            return cells;
        }

        static int PositionWindows(List<RobloxWindowInfo> wins, Rectangle[] cells)
        {
            int arranged = 0;
            int count = Math.Min(wins.Count, cells.Length);
            uint swpFlags = WinArrangerNative.SWP_NOACTIVATE | WinArrangerNative.SWP_NOZORDER;

            for (int i = 0; i < count; i++)
            {
                IntPtr h = wins[i].Hwnd;
                if (!WinArrangerNative.IsWindow(h)) continue;

                // Restore minimized or maximized windows without stealing foreground focus.
                if (WinArrangerNative.IsIconic(h) || WinArrangerNative.IsZoomed(h))
                {
                    WinArrangerNative.ShowWindow(h, WinArrangerNative.SW_SHOWNOACTIVATE);
                }

                Rectangle cell = cells[i];
                IntPtr prevMon = WinArrangerNative.MonitorFromWindow(h, WinArrangerNative.MONITOR_DEFAULTTONEAREST);
                FrameInsets insets = GetInvisibleFrameInsets(h);

                int targetX = cell.X - insets.Left;
                int targetY = cell.Y - insets.Top;
                int targetW = Math.Max(1, cell.Width + insets.Left + insets.Right);
                int targetH = Math.Max(1, cell.Height + insets.Top + insets.Bottom);

                bool ok = WinArrangerNative.SetWindowPos(
                    h,
                    IntPtr.Zero,
                    targetX,
                    targetY,
                    targetW,
                    targetH,
                    swpFlags);

                if (ok)
                {
                    arranged++;
                    // If the window crossed onto a monitor with a different DPI scale, re-measure
                    // the DWM frame insets once so visible edges stay flush.
                    IntPtr newMon = WinArrangerNative.MonitorFromWindow(h, WinArrangerNative.MONITOR_DEFAULTTONEAREST);
                    if (newMon != IntPtr.Zero && newMon != prevMon)
                    {
                        FrameInsets updatedInsets = GetInvisibleFrameInsets(h);
                        if (!updatedInsets.EqualsInsets(insets))
                        {
                            WinArrangerNative.SetWindowPos(
                                h,
                                IntPtr.Zero,
                                cell.X - updatedInsets.Left,
                                cell.Y - updatedInsets.Top,
                                Math.Max(1, cell.Width + updatedInsets.Left + updatedInsets.Right),
                                Math.Max(1, cell.Height + updatedInsets.Top + updatedInsets.Bottom),
                                swpFlags);
                        }
                    }
                }
            }

            return arranged;
        }

        // ---------------------------- DWM Border & DPI Helpers ----------------------------
        static FrameInsets GetInvisibleFrameInsets(IntPtr hWnd)
        {
            FrameInsets empty = new FrameInsets();
            if (hWnd == IntPtr.Zero || !WinArrangerNative.IsWindow(hWnd) || WinArrangerNative.IsIconic(hWnd))
                return empty;

            WinArrangerNative.RECT winRect;
            if (!WinArrangerNative.GetWindowRect(hWnd, out winRect))
                return empty;
            int winW = winRect.Right - winRect.Left;
            int winH = winRect.Bottom - winRect.Top;
            if (winW <= 0 || winH <= 0) return empty;

            WinArrangerNative.RECT extRect;
            int hr;
            try
            {
                hr = WinArrangerNative.DwmGetWindowAttribute(
                    hWnd,
                    WinArrangerNative.DWMWA_EXTENDED_FRAME_BOUNDS,
                    out extRect,
                    Marshal.SizeOf(typeof(WinArrangerNative.RECT)));
            }
            catch
            {
                return empty;
            }
            if (hr != 0) return empty;

            int extW = extRect.Right - extRect.Left;
            int extH = extRect.Bottom - extRect.Top;
            if (extW <= 0 || extH <= 0) return empty;

            double scaleX, scaleY;
            bool sameSpace = IsSameCoordinateSpace(hWnd, out scaleX, out scaleY);

            if (sameSpace)
            {
                int left = extRect.Left - winRect.Left;
                int top = extRect.Top - winRect.Top;
                int right = winRect.Right - extRect.Right;
                int bottom = winRect.Bottom - extRect.Bottom;

                if (left < 0 || top < 0 || right < 0 || bottom < 0) return empty;
                if (left > 32 || top > 32 || right > 32 || bottom > 32) return empty;
                if (left + right >= winW / 2 || top + bottom >= winH / 2) return empty;

                FrameInsets res = new FrameInsets();
                res.Left = left;
                res.Top = top;
                res.Right = right;
                res.Bottom = bottom;
                return res;
            }
            else
            {
                // Process is DPI-virtualized while DwmGetWindowAttribute returns physical pixels:
                // convert physical extended frame dimensions back into logical pixels.
                if (scaleX < 0.5 || scaleX > 4.0 || scaleY < 0.5 || scaleY > 4.0) return empty;
                if (Math.Abs(scaleX - scaleY) > 0.15) return empty;

                double horizTotal = (double)winW - ((double)extW / scaleX);
                double vertTotal = (double)winH - ((double)extH / scaleY);
                int side = (int)Math.Round(horizTotal * 0.5);
                int bottom = (int)Math.Round(vertTotal);

                if (side < 0 || bottom < 0 || side > 24 || bottom > 24) return empty;
                if (side * 2 >= winW / 2 || bottom >= winH / 2) return empty;

                FrameInsets res = new FrameInsets();
                res.Left = side;
                res.Top = 0;
                res.Right = side;
                res.Bottom = bottom;
                return res;
            }
        }

        static bool IsSameCoordinateSpace(IntPtr hWnd, out double scaleX, out double scaleY)
        {
            scaleX = 1.0;
            scaleY = 1.0;
            try
            {
                IntPtr hMon = WinArrangerNative.MonitorFromWindow(hWnd, WinArrangerNative.MONITOR_DEFAULTTONEAREST);
                if (hMon == IntPtr.Zero) return true;

                WinArrangerNative.MONITORINFOEX mi = new WinArrangerNative.MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(WinArrangerNative.MONITORINFOEX));
                if (!WinArrangerNative.GetMonitorInfo(hMon, ref mi)) return true;

                int logW = mi.rcMonitor.Right - mi.rcMonitor.Left;
                int logH = mi.rcMonitor.Bottom - mi.rcMonitor.Top;
                if (logW <= 0 || logH <= 0 || string.IsNullOrEmpty(mi.szDevice)) return true;

                WinArrangerNative.DEVMODE dm = new WinArrangerNative.DEVMODE();
                dm.dmSize = (ushort)Marshal.SizeOf(typeof(WinArrangerNative.DEVMODE));
                if (!WinArrangerNative.EnumDisplaySettings(mi.szDevice, WinArrangerNative.ENUM_CURRENT_SETTINGS, ref dm))
                    return true;
                if (dm.dmPelsWidth == 0 || dm.dmPelsHeight == 0) return true;

                if (Math.Abs((int)dm.dmPelsWidth - logW) <= 2 && Math.Abs((int)dm.dmPelsHeight - logH) <= 2)
                    return true;

                scaleX = (double)dm.dmPelsWidth / (double)logW;
                scaleY = (double)dm.dmPelsHeight / (double)logH;
                return false;
            }
            catch
            {
                scaleX = 1.0;
                scaleY = 1.0;
                return true;
            }
        }

        static string ReadWindowTitle(IntPtr hWnd)
        {
            try
            {
                int len = WinArrangerNative.GetWindowTextLength(hWnd);
                if (len <= 0) return "";
                StringBuilder sb = new StringBuilder(len + 1);
                int copied = WinArrangerNative.GetWindowText(hWnd, sb, sb.Capacity);
                return copied > 0 ? sb.ToString(0, copied) : "";
            }
            catch
            {
                return "";
            }
        }
    }
}
