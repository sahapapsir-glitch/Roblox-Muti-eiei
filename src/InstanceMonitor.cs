// InstanceMonitor.cs - ควบคุมหน้าต่าง Roblox รายบัญชี (Focus/Kill), วัด RAM/Uptime และตรวจจับหน้าต่างค้าง (Freeze Detector)
// External Win32 P/Invoke only (64-bit safe IntPtr/UIntPtr, no injection). C# 5 compatible (.NET Framework 4.x csc.exe).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace RobloxMulti
{
    internal static class InstanceMonitorNative
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        public const int SW_SHOW = 5;
        public const int SW_RESTORE = 9;

        public const uint WM_NULL = 0x0000;
        public const uint SMTO_NORMAL = 0x0000;
        public const uint SMTO_ABORTIFHUNG = 0x0002;

        public const int ERROR_ACCESS_DENIED = 5;
        public const int ERROR_INVALID_WINDOW_HANDLE = 1400;
        public const int ERROR_TIMEOUT = 1460;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, [MarshalAs(UnmanagedType.Bool)] bool fAttach);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsHungAppWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessageTimeout(
            IntPtr hWnd,
            uint Msg,
            IntPtr wParam,
            IntPtr lParam,
            uint fuFlags,
            uint uTimeout,
            out UIntPtr lpdwResult);
    }

    internal sealed class AccountRuntimeMetrics
    {
        public int Pid { get; set; }
        public long UserId { get; set; }
        public double RamMB { get; set; }
        public TimeSpan Uptime { get; set; }
        public bool IsRunning { get; set; }
        public bool IsHung { get; set; }
        public int HungSeconds { get; set; }
        public IntPtr WindowHandle { get; set; }

        public AccountRuntimeMetrics()
        {
            Uptime = TimeSpan.Zero;
            WindowHandle = IntPtr.Zero;
        }

        public string FormatBadgeSummary()
        {
            if (!IsRunning || Pid <= 0) return "";
            if (IsHung && HungSeconds >= 5)
            {
                if (RamMB > 0.5)
                    return "ค้าง " + HungSeconds + "s • " + ((int)Math.Round(RamMB)) + " MB";
                return "ค้าง " + HungSeconds + "s • PID " + Pid;
            }
            string up = FormatUptime(Uptime);
            if (RamMB > 0.5)
                return "PID " + Pid + " • " + ((int)Math.Round(RamMB)) + " MB • " + up;
            return "PID " + Pid + " • " + up;
        }

        public static string FormatUptime(TimeSpan uptime)
        {
            if (uptime < TimeSpan.Zero) uptime = TimeSpan.Zero;
            if (uptime.TotalHours >= 1.0)
                return ((int)uptime.TotalHours) + "h " + uptime.Minutes + "m";
            if (uptime.TotalMinutes >= 1.0)
                return ((int)uptime.TotalMinutes) + "m";
            return uptime.Seconds + "s";
        }
    }

    internal static class InstanceWindowController
    {
        const string RobloxProcessName = "RobloxPlayerBeta";
        const string RobloxWindowClass = "WINDOWSCLIENT";
        const uint DefaultHungProbeTimeoutMs = 1500u;
        const double BytesPerMb = 1024.0 * 1024.0;

        /// <summary>
        /// Finds the visible Roblox WINDOWSCLIENT top-level window handle for a specific PID.
        /// Returns IntPtr.Zero if not found.
        /// </summary>
        public static IntPtr FindWindowHandleForPid(int pid)
        {
            if (pid <= 0) return IntPtr.Zero;
            uint targetPid = (uint)pid;
            IntPtr found = IntPtr.Zero;
            StringBuilder classBuf = new StringBuilder(64);

            InstanceMonitorNative.EnumWindowsProc cb = delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!InstanceMonitorNative.IsWindow(hWnd) || !InstanceMonitorNative.IsWindowVisible(hWnd))
                    return true;

                uint winPid;
                InstanceMonitorNative.GetWindowThreadProcessId(hWnd, out winPid);
                if (winPid != targetPid)
                    return true;

                classBuf.Length = 0;
                InstanceMonitorNative.GetClassName(hWnd, classBuf, classBuf.Capacity);
                if (classBuf.ToString() == RobloxWindowClass)
                {
                    found = hWnd;
                    return false;
                }
                return true;
            };

            try
            {
                InstanceMonitorNative.EnumWindows(cb, IntPtr.Zero);
            }
            catch { }
            GC.KeepAlive(cb);
            return found;
        }

        /// <summary>
        /// Enumerates all visible RobloxPlayerBeta WINDOWSCLIENT windows once, mapped by PID.
        /// </summary>
        public static Dictionary<int, IntPtr> FindRobloxWindowHandlesByPid()
        {
            Dictionary<int, IntPtr> map = new Dictionary<int, IntPtr>();
            HashSet<uint> robloxPids = new HashSet<uint>();
            Process[] procs = null;
            try
            {
                procs = Process.GetProcessesByName(RobloxProcessName);
                for (int i = 0; i < procs.Length; i++)
                {
                    try { robloxPids.Add((uint)procs[i].Id); } catch { }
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

            if (robloxPids.Count == 0) return map;

            StringBuilder classBuf = new StringBuilder(64);
            InstanceMonitorNative.EnumWindowsProc cb = delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!InstanceMonitorNative.IsWindow(hWnd) || !InstanceMonitorNative.IsWindowVisible(hWnd))
                    return true;

                uint winPid;
                InstanceMonitorNative.GetWindowThreadProcessId(hWnd, out winPid);
                if (!robloxPids.Contains(winPid))
                    return true;

                classBuf.Length = 0;
                InstanceMonitorNative.GetClassName(hWnd, classBuf, classBuf.Capacity);
                if (classBuf.ToString() != RobloxWindowClass)
                    return true;

                int key = (int)winPid;
                if (!map.ContainsKey(key))
                    map[key] = hWnd;
                return true;
            };

            try
            {
                InstanceMonitorNative.EnumWindows(cb, IntPtr.Zero);
            }
            catch { }
            GC.KeepAlive(cb);
            return map;
        }

        /// <summary>
        /// Restores (if minimized) and brings the visible Roblox window for the given PID to the foreground.
        /// Uses 64-bit safe IntPtr handles and detaches AttachThreadInput safely in finally.
        /// </summary>
        public static bool FocusPid(int pid)
        {
            IntPtr hwnd = FindWindowHandleForPid(pid);
            if (hwnd == IntPtr.Zero) return false;

            try
            {
                if (!InstanceMonitorNative.IsWindow(hwnd)) return false;

                if (InstanceMonitorNative.IsIconic(hwnd))
                    InstanceMonitorNative.ShowWindow(hwnd, InstanceMonitorNative.SW_RESTORE);

                InstanceMonitorNative.BringWindowToTop(hwnd);
                bool fgSet = InstanceMonitorNative.SetForegroundWindow(hwnd);
                if (fgSet && InstanceMonitorNative.GetForegroundWindow() == hwnd)
                    return true;

                // Safe AttachThreadInput fallback when foreground lock prevents direct SetForegroundWindow
                uint curThread = InstanceMonitorNative.GetCurrentThreadId();
                IntPtr fgHwnd = InstanceMonitorNative.GetForegroundWindow();
                uint dummyPid;
                uint fgThread = fgHwnd != IntPtr.Zero
                    ? InstanceMonitorNative.GetWindowThreadProcessId(fgHwnd, out dummyPid)
                    : 0u;
                uint targetThread = InstanceMonitorNative.GetWindowThreadProcessId(hwnd, out dummyPid);

                bool attachedFg = false;
                bool attachedTarget = false;
                try
                {
                    if (fgThread != 0u && fgThread != curThread)
                        attachedFg = InstanceMonitorNative.AttachThreadInput(curThread, fgThread, true);
                    if (targetThread != 0u && targetThread != curThread && targetThread != fgThread)
                        attachedTarget = InstanceMonitorNative.AttachThreadInput(curThread, targetThread, true);

                    if (InstanceMonitorNative.IsIconic(hwnd))
                        InstanceMonitorNative.ShowWindow(hwnd, InstanceMonitorNative.SW_RESTORE);

                    InstanceMonitorNative.BringWindowToTop(hwnd);
                    if (InstanceMonitorNative.SetForegroundWindow(hwnd))
                        fgSet = true;
                }
                finally
                {
                    if (attachedTarget)
                        InstanceMonitorNative.AttachThreadInput(curThread, targetThread, false);
                    if (attachedFg)
                        InstanceMonitorNative.AttachThreadInput(curThread, fgThread, false);
                }

                return InstanceMonitorNative.GetForegroundWindow() == hwnd || fgSet;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Safely terminates ONLY the specified RobloxPlayerBeta PID (verifies ProcessName to guard against PID reuse).
        /// </summary>
        public static bool KillPid(int pid, out string error)
        {
            error = null;
            if (pid <= 0)
            {
                error = "ไม่พบ PID ของหน้าต่างเกม";
                return false;
            }

            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    if (p.HasExited)
                    {
                        error = "หน้าต่างเกมปิดอยู่แล้ว";
                        return false;
                    }

                    string procName = "";
                    try { procName = p.ProcessName ?? ""; } catch { }
                    if (!string.IsNullOrEmpty(procName) &&
                        !string.Equals(procName, RobloxProcessName, StringComparison.OrdinalIgnoreCase))
                    {
                        error = "PID " + pid + " ไม่ใช่โปรเซส Roblox (" + procName + ") — ยกเลิกการปิดเพื่อความปลอดภัย";
                        return false;
                    }

                    p.Kill();
                    p.WaitForExit(2500);
                    return true;
                }
            }
            catch (ArgumentException)
            {
                error = "ไม่พบโปรเซสเกม (อาจปิดไปแล้ว)";
                return false;
            }
            catch (InvalidOperationException)
            {
                error = "โปรเซสเกมปิดตัวลงแล้ว";
                return false;
            }
            catch (Exception ex)
            {
                error = "ปิดโปรเซสไม่สำเร็จ: " + ex.Message + " (ลองเปิดโปรแกรมแบบ Run as administrator)";
                return false;
            }
        }

        /// <summary>
        /// Checks whether a top-level window is currently hung (Not Responding) using IsHungAppWindow
        /// and 64-bit safe SendMessageTimeout(WM_NULL, SMTO_ABORTIFHUNG, 1500ms).
        /// Returns false for destroyed windows or UIPI ACCESS_DENIED to avoid false positives.
        /// </summary>
        public static bool IsWindowHung(IntPtr hwnd)
        {
            return IsWindowHung(hwnd, DefaultHungProbeTimeoutMs);
        }

        public static bool IsWindowHung(IntPtr hwnd, uint timeoutMs)
        {
            if (hwnd == IntPtr.Zero) return false;
            try
            {
                if (!InstanceMonitorNative.IsWindow(hwnd)) return false;
                if (InstanceMonitorNative.IsHungAppWindow(hwnd)) return true;

                uint clampedTimeout = timeoutMs;
                if (clampedTimeout < 200u) clampedTimeout = 200u;
                if (clampedTimeout > 5000u) clampedTimeout = 5000u;

                UIntPtr result;
                IntPtr ret = InstanceMonitorNative.SendMessageTimeout(
                    hwnd,
                    InstanceMonitorNative.WM_NULL,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    InstanceMonitorNative.SMTO_ABORTIFHUNG,
                    clampedTimeout,
                    out result);

                if (ret != IntPtr.Zero) return false;

                int err = Marshal.GetLastWin32Error();
                if (!InstanceMonitorNative.IsWindow(hwnd)) return false;
                if (err == InstanceMonitorNative.ERROR_ACCESS_DENIED ||
                    err == InstanceMonitorNative.ERROR_INVALID_WINDOW_HANDLE)
                {
                    return false;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Safely reads a process's WorkingSet64 in MB. Returns 0 on exit/access denied.
        /// </summary>
        public static double GetProcessRamMb(int pid)
        {
            if (pid <= 0) return 0.0;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    if (p.HasExited) return 0.0;
                    long ws = p.WorkingSet64;
                    return ws > 0 ? (ws / BytesPerMb) : 0.0;
                }
            }
            catch
            {
                return 0.0;
            }
        }

        /// <summary>
        /// Reads WorkingSet64 (in MB) for all running RobloxPlayerBeta processes in a single pass.
        /// Alive processes whose WorkingSet cannot be read (e.g. elevated) are still present with 0.0 MB.
        /// </summary>
        public static Dictionary<int, double> GetRobloxProcessRamMbMap()
        {
            Dictionary<int, double> map = new Dictionary<int, double>();
            Process[] procs = null;
            try
            {
                procs = Process.GetProcessesByName(RobloxProcessName);
                for (int i = 0; i < procs.Length; i++)
                {
                    Process p = procs[i];
                    try
                    {
                        int id = p.Id;
                        double mb = 0.0;
                        try
                        {
                            long ws = p.WorkingSet64;
                            if (ws > 0) mb = ws / BytesPerMb;
                        }
                        catch { }
                        map[id] = mb;
                    }
                    catch { }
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
            return map;
        }

        /// <summary>
        /// Builds a list of (Pid, Hwnd) pairs for active launcher-owned Roblox sessions ONLY,
        /// suitable for passing directly to FreezeDetector.CheckForFrozenPids.
        /// </summary>
        public static List<KeyValuePair<int, IntPtr>> GetLauncherPidHwnds(RobloxLauncherEngine launcher)
        {
            List<KeyValuePair<int, IntPtr>> result = new List<KeyValuePair<int, IntPtr>>();
            if (launcher == null) return result;

            List<int> activePids = launcher.GetActiveSessionPids();
            if (activePids == null || activePids.Count == 0) return result;

            Dictionary<int, IntPtr> hwndByPid = FindRobloxWindowHandlesByPid();
            if (hwndByPid.Count == 0) return result;

            HashSet<int> seen = new HashSet<int>();
            for (int i = 0; i < activePids.Count; i++)
            {
                int pid = activePids[i];
                if (pid <= 0 || !seen.Add(pid)) continue;
                IntPtr hwnd;
                if (hwndByPid.TryGetValue(pid, out hwnd) && hwnd != IntPtr.Zero)
                {
                    result.Add(new KeyValuePair<int, IntPtr>(pid, hwnd));
                }
            }
            return result;
        }

        /// <summary>
        /// Computes per-account runtime metrics (RAM MB, Uptime, WindowHandle, Hung state)
        /// from a launcher PID->account snapshot without performing blocking hung probes.
        /// </summary>
        public static Dictionary<long, AccountRuntimeMetrics> CollectAccountMetrics(
            IDictionary<int, LaunchedAccountInfo> pidToAccount,
            FreezeDetector freezeDetector,
            DateTime utcNow)
        {
            Dictionary<long, AccountRuntimeMetrics> result = new Dictionary<long, AccountRuntimeMetrics>();
            if (pidToAccount == null || pidToAccount.Count == 0) return result;

            Dictionary<int, double> ramByPid = GetRobloxProcessRamMbMap();
            if (ramByPid.Count == 0) return result;

            Dictionary<int, IntPtr> hwndByPid = FindRobloxWindowHandlesByPid();
            Dictionary<int, int> hungByPid = freezeDetector != null
                ? freezeDetector.GetHungSecondsSnapshot(utcNow)
                : null;
            Dictionary<long, DateTime> bestLaunchByUser = new Dictionary<long, DateTime>();

            foreach (KeyValuePair<int, LaunchedAccountInfo> kv in pidToAccount)
            {
                int pid = kv.Key;
                LaunchedAccountInfo info = kv.Value;
                if (pid <= 0 || info == null || info.UserId <= 0) continue;

                double ramMb;
                if (!ramByPid.TryGetValue(pid, out ramMb)) continue;

                DateTime prevLaunch;
                if (bestLaunchByUser.TryGetValue(info.UserId, out prevLaunch) && info.LaunchTimeUtc < prevLaunch)
                    continue;

                AccountRuntimeMetrics m = new AccountRuntimeMetrics();
                m.Pid = pid;
                m.UserId = info.UserId;
                m.RamMB = ramMb;
                TimeSpan up = info.LaunchTimeUtc > DateTime.MinValue ? (utcNow - info.LaunchTimeUtc) : TimeSpan.Zero;
                m.Uptime = up < TimeSpan.Zero ? TimeSpan.Zero : up;
                m.IsRunning = true;

                IntPtr hwnd;
                if (hwndByPid.TryGetValue(pid, out hwnd))
                    m.WindowHandle = hwnd;

                int hungSec;
                if (hungByPid != null && hungByPid.TryGetValue(pid, out hungSec))
                {
                    m.IsHung = true;
                    m.HungSeconds = hungSec;
                }

                result[info.UserId] = m;
                bestLaunchByUser[info.UserId] = info.LaunchTimeUtc;
            }

            return result;
        }
    }

    /// <summary>
    /// Thread-safe Freeze (Not Responding) detector with consecutive hung duration tracking
    /// and per-PID trigger cooldown to avoid false kills during map loading screens.
    /// </summary>
    internal sealed class FreezeDetector
    {
        public const int MinThresholdSeconds = 15;
        public const int MaxThresholdSeconds = 300;
        public const int DefaultThresholdSeconds = 45;
        public const int MinCooldownSeconds = 10;
        public const int MaxCooldownSeconds = 600;
        public const int DefaultCooldownSeconds = 60;

        readonly object sync = new object();
        readonly Func<IntPtr, bool> hungProbe;
        readonly Dictionary<int, DateTime> hungSinceUtc = new Dictionary<int, DateTime>();
        readonly Dictionary<int, DateTime> cooldownUntilUtc = new Dictionary<int, DateTime>();

        volatile bool enabled = true;
        volatile int hungThresholdSeconds = DefaultThresholdSeconds;
        volatile int cooldownSeconds = DefaultCooldownSeconds;

        public FreezeDetector()
            : this(InstanceWindowController.IsWindowHung)
        {
        }

        public FreezeDetector(Func<IntPtr, bool> hungProbe)
        {
            this.hungProbe = hungProbe != null ? hungProbe : new Func<IntPtr, bool>(InstanceWindowController.IsWindowHung);
        }

        public bool Enabled
        {
            get { return enabled; }
            set
            {
                enabled = value;
                if (!value)
                {
                    lock (sync)
                    {
                        hungSinceUtc.Clear();
                    }
                }
            }
        }

        public int HungThresholdSeconds
        {
            get { return hungThresholdSeconds; }
            set
            {
                int v = value;
                if (v < MinThresholdSeconds) v = MinThresholdSeconds;
                if (v > MaxThresholdSeconds) v = MaxThresholdSeconds;
                hungThresholdSeconds = v;
            }
        }

        public int CooldownSeconds
        {
            get { return cooldownSeconds; }
            set
            {
                int v = value;
                if (v < MinCooldownSeconds) v = MinCooldownSeconds;
                if (v > MaxCooldownSeconds) v = MaxCooldownSeconds;
                cooldownSeconds = v;
            }
        }

        /// <summary>
        /// Checks all given (Pid, Hwnd) entries for hung state.
        /// Reports a PID ONLY after it has been continuously hung for >= HungThresholdSeconds.
        /// Immediately resets the streak when responsive again and applies a per-PID cooldown after reporting.
        /// Safe to call from a background thread (probes run outside the internal lock).
        /// </summary>
        public List<int> CheckForFrozenPids(IEnumerable<KeyValuePair<int, IntPtr>> pidHwnds, DateTime utcNow)
        {
            List<int> frozen = new List<int>();
            if (!enabled)
            {
                lock (sync)
                {
                    hungSinceUtc.Clear();
                }
                return frozen;
            }

            // Deduplicate input snapshot outside lock
            List<KeyValuePair<int, IntPtr>> candidates = new List<KeyValuePair<int, IntPtr>>();
            HashSet<int> presentPids = new HashSet<int>();
            if (pidHwnds != null)
            {
                foreach (KeyValuePair<int, IntPtr> kv in pidHwnds)
                {
                    if (kv.Key <= 0 || kv.Value == IntPtr.Zero) continue;
                    if (presentPids.Add(kv.Key))
                        candidates.Add(kv);
                }
            }

            // Determine which PIDs are currently in cooldown and prune expired cooldowns/missing streaks
            HashSet<int> skipCooldownPids = new HashSet<int>();
            lock (sync)
            {
                PruneMissingStreaksLocked(presentPids);
                PruneExpiredCooldownsLocked(utcNow);

                for (int i = 0; i < candidates.Count; i++)
                {
                    int pid = candidates[i].Key;
                    DateTime until;
                    if (cooldownUntilUtc.TryGetValue(pid, out until) && utcNow < until)
                    {
                        skipCooldownPids.Add(pid);
                        hungSinceUtc.Remove(pid);
                    }
                }
            }

            // Probe windows outside lock so slow SendMessageTimeout calls never block readers
            Dictionary<int, bool> probeResults = new Dictionary<int, bool>();
            for (int i = 0; i < candidates.Count; i++)
            {
                int pid = candidates[i].Key;
                if (skipCooldownPids.Contains(pid)) continue;
                bool isHung = false;
                try { isHung = hungProbe(candidates[i].Value); }
                catch { isHung = false; }
                probeResults[pid] = isHung;
            }

            int threshold = hungThresholdSeconds;
            int cooldown = cooldownSeconds;

            lock (sync)
            {
                if (!enabled)
                {
                    hungSinceUtc.Clear();
                    return frozen;
                }

                for (int i = 0; i < candidates.Count; i++)
                {
                    int pid = candidates[i].Key;
                    bool isHung;
                    if (!probeResults.TryGetValue(pid, out isHung))
                        continue;

                    DateTime cdUntil;
                    if (cooldownUntilUtc.TryGetValue(pid, out cdUntil) && utcNow < cdUntil)
                    {
                        hungSinceUtc.Remove(pid);
                        continue;
                    }

                    if (!isHung)
                    {
                        hungSinceUtc.Remove(pid);
                        continue;
                    }

                    DateTime startedUtc;
                    if (!hungSinceUtc.TryGetValue(pid, out startedUtc) || utcNow < startedUtc)
                    {
                        hungSinceUtc[pid] = utcNow;
                        startedUtc = utcNow;
                    }

                    double elapsed = (utcNow - startedUtc).TotalSeconds;
                    if (elapsed >= threshold)
                    {
                        frozen.Add(pid);
                        hungSinceUtc.Remove(pid);
                        cooldownUntilUtc[pid] = utcNow.AddSeconds(cooldown);
                    }
                }
            }

            return frozen;
        }

        public bool TryGetHungDuration(int pid, DateTime utcNow, out int hungSeconds)
        {
            hungSeconds = 0;
            if (pid <= 0 || !enabled) return false;
            lock (sync)
            {
                DateTime startedUtc;
                if (!hungSinceUtc.TryGetValue(pid, out startedUtc)) return false;
                double sec = (utcNow - startedUtc).TotalSeconds;
                hungSeconds = sec > 0.0 ? (int)Math.Floor(sec) : 0;
                return true;
            }
        }

        public Dictionary<int, int> GetHungSecondsSnapshot(DateTime utcNow)
        {
            Dictionary<int, int> snap = new Dictionary<int, int>();
            if (!enabled) return snap;
            lock (sync)
            {
                foreach (KeyValuePair<int, DateTime> kv in hungSinceUtc)
                {
                    double sec = (utcNow - kv.Value).TotalSeconds;
                    snap[kv.Key] = sec > 0.0 ? (int)Math.Floor(sec) : 0;
                }
            }
            return snap;
        }

        public void ClearPid(int pid)
        {
            if (pid <= 0) return;
            lock (sync)
            {
                hungSinceUtc.Remove(pid);
                cooldownUntilUtc.Remove(pid);
            }
        }

        public void ClearAll()
        {
            lock (sync)
            {
                hungSinceUtc.Clear();
                cooldownUntilUtc.Clear();
            }
        }

        void PruneMissingStreaksLocked(HashSet<int> presentPids)
        {
            if (hungSinceUtc.Count == 0) return;
            List<int> stale = null;
            foreach (int pid in hungSinceUtc.Keys)
            {
                if (!presentPids.Contains(pid))
                {
                    if (stale == null) stale = new List<int>();
                    stale.Add(pid);
                }
            }
            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++)
                    hungSinceUtc.Remove(stale[i]);
            }
        }

        void PruneExpiredCooldownsLocked(DateTime utcNow)
        {
            if (cooldownUntilUtc.Count == 0) return;
            List<int> expired = null;
            foreach (KeyValuePair<int, DateTime> kv in cooldownUntilUtc)
            {
                if (utcNow >= kv.Value)
                {
                    if (expired == null) expired = new List<int>();
                    expired.Add(kv.Key);
                }
            }
            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++)
                    cooldownUntilUtc.Remove(expired[i]);
            }
        }
    }
}
