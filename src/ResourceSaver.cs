// ResourceSaver.cs - ปรับ RAM และลดการใช้ทรัพยากร PC สำหรับ Roblox หลายหน้าต่าง
// External Win32 + official GlobalBasicSettings XML only (no DLL/memory injection).
// C# 5 compatible (.NET Framework 4.x csc.exe).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Xml;

namespace RobloxMulti
{
    internal enum RamMode
    {
        Unlimited = 0,
        AutoTrim = 1,
        Cap512MB = 2,
        Cap1024MB = 3,
        Cap1536MB = 4,
        Cap2048MB = 5
    }

    internal enum CpuPriorityPreset
    {
        Normal = 0,
        BelowNormal = 1,
        Idle = 2
    }

    internal enum AffinityPreset
    {
        All = 0,
        LeaveTwo = 1,
        Half = 2,
        Economy = 3
    }

    internal static class ResourceNative
    {
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const uint PROCESS_SET_QUOTA = 0x0100;
        public const uint PROCESS_SET_INFORMATION = 0x0200;
        public const uint RAM_ACCESS = PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SET_QUOTA;
        public const uint CPU_ACCESS = PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SET_INFORMATION;

        // Soft working set limits (HARDWS_MIN_DISABLE | HARDWS_MAX_DISABLE)
        public const uint QUOTA_LIMITS_SOFT = 0x0000000A;
        public const ulong DEFAULT_WS_MIN = 204800UL;
        public const ulong DEFAULT_WS_MAX = 1413120UL;

        public const uint NORMAL_PRIORITY_CLASS = 0x00000020;
        public const uint IDLE_PRIORITY_CLASS = 0x00000040;
        public const uint BELOW_NORMAL_PRIORITY_CLASS = 0x00004000;

        // PROCESS_INFORMATION_CLASS::ProcessPowerThrottling is 4 (NOT 9).
        public const int ProcessPowerThrottling = 4;
        public const uint PROCESS_POWER_THROTTLING_CURRENT_VERSION = 1;
        public const uint PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 0x1;

        public const int SW_SHOWMINNOACTIVE = 7;

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESS_POWER_THROTTLING_STATE
        {
            public uint Version;
            public uint ControlMask;
            public uint StateMask;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetProcessWorkingSetSizeEx(
            IntPtr hProcess, UIntPtr dwMinimumWorkingSetSize, UIntPtr dwMaximumWorkingSetSize, uint Flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetProcessWorkingSetSizeEx(
            IntPtr hProcess, out UIntPtr lpMinimumWorkingSetSize, out UIntPtr lpMaximumWorkingSetSize, out uint Flags);

        [DllImport("psapi.dll", SetLastError = true)]
        public static extern bool EmptyWorkingSet(IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetPriorityClass(IntPtr hProcess, uint dwPriorityClass);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetProcessInformation(
            IntPtr hProcess, int ProcessInformationClass, ref PROCESS_POWER_THROTTLING_STATE ProcessInformation, uint ProcessInformationSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetProcessAffinityMask(
            IntPtr hProcess, out UIntPtr lpProcessAffinityMask, out UIntPtr lpSystemAffinityMask);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetProcessAffinityMask(
            IntPtr hProcess, UIntPtr dwProcessAffinityMask);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    }

    internal sealed class AffinityInfo
    {
        public bool Supported;
        public int LogicalCount;
        public ulong AllMask;
        public ulong LeaveTwoMask;
        public ulong HalfMask;
        public ulong EconomyMask;
        public int EconomyThreadCount;

        public ulong GetMask(AffinityPreset preset)
        {
            if (!Supported) return AllMask;
            switch (preset)
            {
                case AffinityPreset.LeaveTwo: return LeaveTwoMask;
                case AffinityPreset.Half: return HalfMask;
                case AffinityPreset.Economy: return EconomyMask;
                default: return AllMask;
            }
        }

        public static AffinityInfo Query()
        {
            AffinityInfo info = new AffinityInfo();
            info.LogicalCount = Environment.ProcessorCount;
            if (Environment.ProcessorCount > 64)
            {
                info.Supported = false;
                return info;
            }

            try
            {
                UIntPtr procMaskPtr, sysMaskPtr;
                if (!ResourceNative.GetProcessAffinityMask(ResourceNative.GetCurrentProcess(), out procMaskPtr, out sysMaskPtr))
                {
                    info.Supported = false;
                    return info;
                }
                ulong sys = sysMaskPtr.ToUInt64();
                if (sys == 0)
                {
                    info.Supported = false;
                    return info;
                }

                List<int> bits = new List<int>();
                for (int i = 0; i < 64; i++)
                {
                    if ((sys & (1UL << i)) != 0) bits.Add(i);
                }

                info.Supported = bits.Count >= 2;
                info.LogicalCount = bits.Count;
                info.AllMask = sys;
                // Keep highest-index cores so OS/UI keep CPU 0..1 and EcoQoS keeps E-cores available.
                info.LeaveTwoMask = bits.Count >= 4 ? BuildTopMask(bits, bits.Count - 2) : sys;
                info.HalfMask = bits.Count >= 4 ? BuildTopMask(bits, Math.Max(2, bits.Count / 2)) : sys;
                info.EconomyThreadCount = bits.Count <= 4 ? Math.Min(2, bits.Count) : 4;
                info.EconomyMask = bits.Count >= 3 ? BuildTopMask(bits, info.EconomyThreadCount) : sys;
                return info;
            }
            catch
            {
                info.Supported = false;
                return info;
            }
        }

        static ulong BuildTopMask(List<int> bits, int takeCount)
        {
            ulong mask = 0;
            int start = Math.Max(0, bits.Count - takeCount);
            for (int i = start; i < bits.Count; i++) mask |= (1UL << bits[i]);
            return mask;
        }
    }

    internal sealed class ResourceSnapshot
    {
        public int ProcessCount;
        public long TotalWorkingSetBytes;
        public long TotalCommitBytes;
        public string RamStatus;
        public string ResourceStatus;
        public bool EcoQoSSupported;
    }

    /// <summary>
    /// Background worker for safe Roblox RAM trimming/soft-caps, CPU priority,
    /// Windows EcoQoS, CPU affinity, and auto-minimizing idle background windows.
    /// Never uses injection, memory tampering, NtSuspendProcess, or hard commit limits.
    /// </summary>
    internal sealed class ResourceSaverEngine : IDisposable
    {
        const string DefaultProcessName = "RobloxPlayerBeta";
        const int AutoTrimIntervalSeconds = 60;
        const int SoftCapCheckIntervalSeconds = 15;
        const ulong SoftCapMinBytes = 32UL * 1024UL * 1024UL;

        readonly AntiAfkEngine antiAfk;
        readonly string processName;
        readonly AffinityInfo affinityInfo;
        readonly Thread worker;
        readonly ManualResetEvent stopEvent = new ManualResetEvent(false);
        readonly AutoResetEvent wakeEvent = new AutoResetEvent(false);

        // ---- settings read by worker (thread-safe volatile) ----
        volatile bool enabled = true;
        volatile int ramMode = (int)RamMode.Cap1536MB;
        volatile bool skipForegroundRam = true;
        volatile int cpuPriority = (int)CpuPriorityPreset.BelowNormal;
        volatile bool ecoQoS = true;
        volatile int affinity = (int)AffinityPreset.All;
        volatile int autoMinimizeSeconds = 30;
        volatile bool boostForegroundWindow = true;
        volatile bool trimNowRequested;
        volatile bool ecoUnsupported;

        volatile ResourceSnapshot snapshot;

        // ---- worker-thread-only state ----
        sealed class AppliedCpu
        {
            public uint PriorityClass;
            public bool Eco;
            public ulong AffinityMask;
        }

        readonly Dictionary<uint, AppliedCpu> appliedCpu = new Dictionary<uint, AppliedCpu>();
        readonly Dictionary<uint, ulong> appliedRamCap = new Dictionary<uint, ulong>();
        readonly Dictionary<uint, DateTime> lastTrimUtc = new Dictionary<uint, DateTime>();
        readonly Dictionary<IntPtr, DateTime> lastFgSeenUtc = new Dictionary<IntPtr, DateTime>();
        uint stableFgPid;
        string lastManualTrimNote;
        int lastMinimizedCount;

        public ResourceSaverEngine(AntiAfkEngine antiAfk)
            : this(antiAfk, DefaultProcessName)
        {
        }

        internal ResourceSaverEngine(AntiAfkEngine antiAfk, string processName)
        {
            this.antiAfk = antiAfk;
            this.processName = processName;
            this.affinityInfo = AffinityInfo.Query();

            ResourceSnapshot initial = new ResourceSnapshot();
            initial.RamStatus = "กำลังตรวจสอบ RAM...";
            initial.ResourceStatus = "กำลังเริ่มโหมดประหยัดทรัพยากร...";
            initial.EcoQoSSupported = true;
            this.snapshot = initial;

            worker = new Thread(Run);
            worker.IsBackground = true;
            worker.Name = "ResourceSaver";
        }

        public AffinityInfo AffinityInfo { get { return affinityInfo; } }
        public ResourceSnapshot Snapshot { get { return snapshot; } }

        public bool Enabled { get { return enabled; } set { enabled = value; wakeEvent.Set(); } }
        public RamMode RamMode { get { return (RamMode)ramMode; } set { ramMode = (int)value; wakeEvent.Set(); } }
        public bool SkipForegroundRam { get { return skipForegroundRam; } set { skipForegroundRam = value; wakeEvent.Set(); } }
        public CpuPriorityPreset CpuPriority { get { return (CpuPriorityPreset)cpuPriority; } set { cpuPriority = (int)value; wakeEvent.Set(); } }
        public bool EcoQoS { get { return ecoQoS; } set { ecoQoS = value; wakeEvent.Set(); } }
        public AffinityPreset Affinity { get { return (AffinityPreset)affinity; } set { affinity = (int)value; wakeEvent.Set(); } }
        public int AutoMinimizeSeconds { get { return autoMinimizeSeconds; } set { autoMinimizeSeconds = Math.Max(0, value); wakeEvent.Set(); } }
        public bool BoostForegroundWindow { get { return boostForegroundWindow; } set { boostForegroundWindow = value; wakeEvent.Set(); } }

        public void Start() { worker.Start(); }

        public void TrimRamNow()
        {
            trimNowRequested = true;
            wakeEvent.Set();
        }

        public void Dispose()
        {
            stopEvent.Set();
            bool exited = true;
            try
            {
                if (worker.IsAlive) exited = worker.Join(4000);
            }
            catch { }
            if (exited)
            {
                try { stopEvent.Close(); } catch { }
                try { wakeEvent.Close(); } catch { }
            }
        }

        // ------------------------------------------------------------------
        void Run()
        {
            try
            {
                while (true)
                {
                    try { Tick(); }
                    catch (Exception ex)
                    {
                        ResourceSnapshot s = new ResourceSnapshot();
                        s.RamStatus = "ข้อผิดพลาด: " + ex.Message;
                        s.ResourceStatus = s.RamStatus;
                        s.EcoQoSSupported = !ecoUnsupported;
                        snapshot = s;
                    }
                    if (WaitHandle.WaitAny(new WaitHandle[] { stopEvent, wakeEvent }, 1000) == 0) break;
                }
            }
            finally
            {
                RestoreAllProcesses();
            }
        }

        struct ProcMem
        {
            public uint Pid;
            public long WorkingSet;
            public long Commit;
        }

        void Tick()
        {
            List<ProcMem> procs = ReadProcessMemoryStats();
            DateTime now = DateTime.UtcNow;

            HashSet<uint> alivePids = new HashSet<uint>();
            long totalWs = 0, totalCommit = 0;
            foreach (ProcMem pm in procs)
            {
                alivePids.Add(pm.Pid);
                totalWs += pm.WorkingSet;
                totalCommit += pm.Commit;
            }
            PruneDeadPids(alivePids);

            bool afkBusy = antiAfk != null &&
                (antiAfk.CycleRunning || (now - antiAfk.LastCycleEndUtc).TotalMilliseconds < 800);

            List<IntPtr> wins = processName == DefaultProcessName
                ? AntiAfkEngine.FindRobloxWindows()
                : new List<IntPtr>();
            PruneDeadWindows(wins);

            IntPtr fgHwnd = IntPtr.Zero;
            if (!afkBusy)
            {
                fgHwnd = ResourceNative.GetForegroundWindow();
                uint fgPid = 0;
                if (fgHwnd != IntPtr.Zero) ResourceNative.GetWindowThreadProcessId(fgHwnd, out fgPid);
                stableFgPid = alivePids.Contains(fgPid) ? fgPid : 0;

                foreach (IntPtr h in wins)
                {
                    if (!lastFgSeenUtc.ContainsKey(h) || h == fgHwnd)
                        lastFgSeenUtc[h] = now;
                }
            }

            if (procs.Count == 0)
            {
                trimNowRequested = false;
                lastMinimizedCount = 0;
                PublishSnapshot(0, 0, 0,
                    "ไม่พบ Roblox — รอเปิดเกม" + (lastManualTrimNote != null ? "\n" + lastManualTrimNote : ""),
                    enabled ? "ทำงานอยู่ • ไม่พบหน้าต่าง Roblox" : "ปิดอยู่ (โหมดประหยัดทรัพยากรปิด)");
                return;
            }

            bool on = enabled;
            int minCount = 0;
            int cpuFailed = 0;

            if (on)
            {
                // 1) Auto-minimize inactive windows (never during Anti-AFK cycle, never foreground)
                int minSecs = autoMinimizeSeconds;
                bool gotFocusLock = antiAfk == null || Monitor.TryEnter(antiAfk.WindowFocusLock);
                try
                {
                    foreach (IntPtr h in wins)
                    {
                        if (ResourceNative.IsIconic(h)) { minCount++; continue; }
                        if (gotFocusLock && minSecs > 0 && !afkBusy && h != fgHwnd)
                        {
                            DateTime seen;
                            if (lastFgSeenUtc.TryGetValue(h, out seen) && (now - seen).TotalSeconds >= minSecs)
                            {
                                if (ResourceNative.ShowWindow(h, ResourceNative.SW_SHOWMINNOACTIVE))
                                    minCount++;
                            }
                        }
                    }
                }
                finally
                {
                    if (antiAfk != null && gotFocusLock) Monitor.Exit(antiAfk.WindowFocusLock);
                }
                lastMinimizedCount = minCount;

                // 2) CPU Priority, EcoQoS, Affinity (with Active Window Boost)
                cpuFailed = ApplyCpuControls(alivePids);
            }
            else
            {
                RestoreCpuControls();
                lastMinimizedCount = 0;
            }

            // 3) RAM Trim / Soft WorkingSet Cap (independent of Tab 3 Resource Saver toggle,
            //    but paused within 10s before/during/after Anti-AFK nudges to prevent page-in stalls).
            int ramFailed = 0;
            bool skipRamForAfk = antiAfk != null &&
                (antiAfk.CycleRunning || antiAfk.NudgeImminent || (now - antiAfk.LastCycleEndUtc).TotalSeconds < 10.0);
            if (trimNowRequested)
            {
                if (antiAfk == null || !antiAfk.CycleRunning)
                {
                    ramFailed = ExecuteManualTrim(procs, now);
                    // Re-read after manual trim for immediate UI update
                    procs = ReadProcessMemoryStats();
                    totalWs = 0; totalCommit = 0;
                    foreach (ProcMem pm in procs) { totalWs += pm.WorkingSet; totalCommit += pm.Commit; }
                }
            }
            else if (!skipRamForAfk)
            {
                ramFailed = ApplyRamMode(procs, now);
            }

            string ramLine = FormatMemoryHeader(procs.Count, totalWs, totalCommit);
            string modeDesc = DescribeRamMode((RamMode)ramMode);
            if (ramFailed > 0) modeDesc += " (ล้มเหลว " + ramFailed + " — ลอง Run as administrator)";
            if (lastManualTrimNote != null) modeDesc += "\n" + lastManualTrimNote;

            string resDesc = on
                ? BuildResourceStatus(procs.Count, wins.Count, minCount, cpuFailed)
                : "ปิดอยู่ (คืนค่า CPU/EcoQoS/Core เป็นปกติแล้ว)";
            PublishSnapshot(procs.Count, totalWs, totalCommit, ramLine + "\n" + modeDesc, resDesc);
        }

        int ApplyCpuControls(HashSet<uint> alivePids)
        {
            uint basePri = MapPriority((CpuPriorityPreset)cpuPriority);
            bool baseEco = ecoQoS;
            ulong baseMask = affinityInfo.GetMask((AffinityPreset)affinity);
            bool boost = boostForegroundWindow;
            int failed = 0;

            foreach (uint pid in alivePids)
            {
                bool isFg = boost && stableFgPid != 0 && pid == stableFgPid;
                uint wantPri = isFg ? ResourceNative.NORMAL_PRIORITY_CLASS : basePri;
                bool wantEco = isFg ? false : baseEco;
                ulong wantMask = isFg ? affinityInfo.AllMask : baseMask;

                AppliedCpu cur;
                if (appliedCpu.TryGetValue(pid, out cur) &&
                    cur.PriorityClass == wantPri && cur.Eco == wantEco && cur.AffinityMask == wantMask)
                {
                    continue;
                }

                IntPtr hp = ResourceNative.OpenProcess(ResourceNative.CPU_ACCESS, false, pid);
                if (hp == IntPtr.Zero) { failed++; continue; }
                try
                {
                    bool okPri = ResourceNative.SetPriorityClass(hp, wantPri);
                    if (!ecoUnsupported) SetEcoQoS(hp, wantEco);
                    if (affinityInfo.Supported && wantMask != 0)
                        ResourceNative.SetProcessAffinityMask(hp, new UIntPtr(wantMask));

                    if (okPri)
                    {
                        AppliedCpu next = new AppliedCpu();
                        next.PriorityClass = wantPri;
                        next.Eco = wantEco;
                        next.AffinityMask = wantMask;
                        appliedCpu[pid] = next;
                    }
                    else
                    {
                        failed++;
                    }
                }
                finally
                {
                    ResourceNative.CloseHandle(hp);
                }
            }
            return failed;
        }

        int ExecuteManualTrim(List<ProcMem> procs, DateTime now)
        {
            trimNowRequested = false;
            int ok = 0, failed = 0;
            foreach (ProcMem pm in procs)
            {
                IntPtr hp = ResourceNative.OpenProcess(ResourceNative.RAM_ACCESS, false, pm.Pid);
                if (hp == IntPtr.Zero) { failed++; continue; }
                try
                {
                    if (ResourceNative.EmptyWorkingSet(hp))
                    {
                        ok++;
                        lastTrimUtc[pm.Pid] = now;
                    }
                    else
                    {
                        failed++;
                    }
                }
                finally
                {
                    ResourceNative.CloseHandle(hp);
                }
            }
            lastManualTrimNote = "ล้าง RAM ล่าสุด " + DateTime.Now.ToString("HH:mm:ss") + " • สำเร็จ " + ok + "/" + procs.Count + " จอ";
            return failed;
        }

        int ApplyRamMode(List<ProcMem> procs, DateTime now)
        {
            RamMode mode = (RamMode)ramMode;
            if (mode == RamMode.Unlimited)
            {
                return RestoreRamLimits();
            }

            int failed = 0;
            bool skipFg = skipForegroundRam;

            if (mode == RamMode.AutoTrim)
            {
                // If coming from a soft cap mode, clear the cap first.
                RestoreRamLimits();
                foreach (ProcMem pm in procs)
                {
                    if (skipFg && pm.Pid == stableFgPid) continue;
                    DateTime prev;
                    if (lastTrimUtc.TryGetValue(pm.Pid, out prev) && (now - prev).TotalSeconds < AutoTrimIntervalSeconds)
                        continue;

                    IntPtr hp = ResourceNative.OpenProcess(ResourceNative.RAM_ACCESS, false, pm.Pid);
                    if (hp == IntPtr.Zero) { failed++; continue; }
                    try
                    {
                        if (ResourceNative.EmptyWorkingSet(hp)) lastTrimUtc[pm.Pid] = now;
                        else failed++;
                    }
                    finally { ResourceNative.CloseHandle(hp); }
                }
                return failed;
            }

            ulong targetBytes = GetCapBytes(mode);
            foreach (ProcMem pm in procs)
            {
                if (skipFg && pm.Pid == stableFgPid)
                {
                    // If foreground window previously had a soft cap, give it back normal soft bounds.
                    if (appliedRamCap.ContainsKey(pm.Pid))
                        RestoreSingleRamLimit(pm.Pid);
                    continue;
                }

                ulong prevCap;
                bool capChanged = !appliedRamCap.TryGetValue(pm.Pid, out prevCap) || prevCap != targetBytes;
                DateTime prevTime;
                bool intervalElapsed = !lastTrimUtc.TryGetValue(pm.Pid, out prevTime) ||
                                       (now - prevTime).TotalSeconds >= SoftCapCheckIntervalSeconds;
                bool overCap = (ulong)Math.Max(0L, pm.WorkingSet) > targetBytes;

                if (!capChanged && !(intervalElapsed && overCap)) continue;

                IntPtr hp = ResourceNative.OpenProcess(ResourceNative.RAM_ACCESS, false, pm.Pid);
                if (hp == IntPtr.Zero) { failed++; continue; }
                try
                {
                    ulong minBytes = Math.Min(SoftCapMinBytes, targetBytes / 4);
                    if (ResourceNative.SetProcessWorkingSetSizeEx(hp, new UIntPtr(minBytes), new UIntPtr(targetBytes), ResourceNative.QUOTA_LIMITS_SOFT))
                    {
                        appliedRamCap[pm.Pid] = targetBytes;
                        lastTrimUtc[pm.Pid] = now;
                    }
                    else
                    {
                        failed++;
                    }
                }
                finally { ResourceNative.CloseHandle(hp); }
            }
            return failed;
        }

        void RestoreAllProcesses()
        {
            RestoreRamLimits();
            RestoreCpuControls();
        }

        void RestoreCpuControls()
        {
            if (appliedCpu.Count == 0) return;
            List<uint> pids = new List<uint>(appliedCpu.Keys);
            foreach (uint pid in pids)
            {
                IntPtr hp = ResourceNative.OpenProcess(ResourceNative.CPU_ACCESS, false, pid);
                if (hp == IntPtr.Zero) continue;
                try
                {
                    ResourceNative.SetPriorityClass(hp, ResourceNative.NORMAL_PRIORITY_CLASS);
                    if (!ecoUnsupported) SetEcoQoS(hp, false);
                    if (affinityInfo.Supported && affinityInfo.AllMask != 0)
                        ResourceNative.SetProcessAffinityMask(hp, new UIntPtr(affinityInfo.AllMask));
                }
                catch { }
                finally { ResourceNative.CloseHandle(hp); }
            }
            appliedCpu.Clear();
        }

        int RestoreRamLimits()
        {
            if (appliedRamCap.Count == 0) return 0;
            int failed = 0;
            List<uint> pids = new List<uint>(appliedRamCap.Keys);
            foreach (uint pid in pids)
            {
                if (!RestoreSingleRamLimit(pid)) failed++;
            }
            return failed;
        }

        bool RestoreSingleRamLimit(uint pid)
        {
            appliedRamCap.Remove(pid);
            IntPtr hp = ResourceNative.OpenProcess(ResourceNative.RAM_ACCESS, false, pid);
            if (hp == IntPtr.Zero) return false;
            try
            {
                return ResourceNative.SetProcessWorkingSetSizeEx(
                    hp,
                    new UIntPtr(ResourceNative.DEFAULT_WS_MIN),
                    new UIntPtr(ResourceNative.DEFAULT_WS_MAX),
                    ResourceNative.QUOTA_LIMITS_SOFT);
            }
            finally { ResourceNative.CloseHandle(hp); }
        }

        void SetEcoQoS(IntPtr hProcess, bool enable)
        {
            try
            {
                ResourceNative.PROCESS_POWER_THROTTLING_STATE st = new ResourceNative.PROCESS_POWER_THROTTLING_STATE();
                st.Version = ResourceNative.PROCESS_POWER_THROTTLING_CURRENT_VERSION;
                st.ControlMask = ResourceNative.PROCESS_POWER_THROTTLING_EXECUTION_SPEED;
                st.StateMask = enable ? ResourceNative.PROCESS_POWER_THROTTLING_EXECUTION_SPEED : 0u;
                bool ok = ResourceNative.SetProcessInformation(
                    hProcess,
                    ResourceNative.ProcessPowerThrottling,
                    ref st,
                    (uint)Marshal.SizeOf(typeof(ResourceNative.PROCESS_POWER_THROTTLING_STATE)));
                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    // Win8 / Win10 < 1709 returns ERROR_INVALID_PARAMETER (87) or ERROR_NOT_SUPPORTED (50).
                    if (err == 87 || err == 50) ecoUnsupported = true;
                }
            }
            catch (EntryPointNotFoundException)
            {
                ecoUnsupported = true;
            }
            catch { }
        }

        List<ProcMem> ReadProcessMemoryStats()
        {
            List<ProcMem> list = new List<ProcMem>();
            Process[] ps = null;
            try
            {
                ps = Process.GetProcessesByName(processName);
                foreach (Process p in ps)
                {
                    try
                    {
                        ProcMem pm;
                        pm.Pid = (uint)p.Id;
                        pm.WorkingSet = p.WorkingSet64;
                        pm.Commit = p.PrivateMemorySize64;
                        list.Add(pm);
                    }
                    catch { }
                }
            }
            catch { }
            finally
            {
                if (ps != null) foreach (Process p in ps) p.Dispose();
            }
            return list;
        }

        void PruneDeadPids(HashSet<uint> alive)
        {
            List<uint> dead = new List<uint>();
            foreach (uint k in appliedCpu.Keys) if (!alive.Contains(k)) dead.Add(k);
            foreach (uint k in dead) appliedCpu.Remove(k);

            dead.Clear();
            foreach (uint k in appliedRamCap.Keys) if (!alive.Contains(k)) dead.Add(k);
            foreach (uint k in dead) appliedRamCap.Remove(k);

            dead.Clear();
            foreach (uint k in lastTrimUtc.Keys) if (!alive.Contains(k)) dead.Add(k);
            foreach (uint k in dead) lastTrimUtc.Remove(k);
        }

        void PruneDeadWindows(List<IntPtr> alive)
        {
            List<IntPtr> dead = new List<IntPtr>();
            foreach (IntPtr h in lastFgSeenUtc.Keys) if (!alive.Contains(h)) dead.Add(h);
            foreach (IntPtr h in dead) lastFgSeenUtc.Remove(h);
        }

        void PublishSnapshot(int count, long ws, long commit, string ramText, string resText)
        {
            ResourceSnapshot s = new ResourceSnapshot();
            s.ProcessCount = count;
            s.TotalWorkingSetBytes = ws;
            s.TotalCommitBytes = commit;
            s.RamStatus = ramText;
            s.ResourceStatus = resText;
            s.EcoQoSSupported = !ecoUnsupported;
            snapshot = s;
        }

        string BuildResourceStatus(int procCount, int winCount, int minCount, int cpuFailed)
        {
            string boostText = (boostForegroundWindow && stableFgPid != 0) ? " • จอหลัก: พลังเต็ม" : "";
            string minText = winCount > 0 ? " • ย่ออยู่ " + minCount + "/" + winCount + " จอ" : "";
            string ecoText = ecoUnsupported ? " • EcoQoS: ไม่รองรับ (Windows รุ่นเก่า)" : (ecoQoS ? " • EcoQoS: เปิด" : "");
            string errText = cpuFailed > 0 ? "\n⚠ ปรับบางจอไม่สำเร็จ (" + cpuFailed + ") — ลอง Run as administrator" : "";
            return "ทำงานอยู่ • Roblox " + procCount + " จอ" + minText + ecoText + boostText + errText;
        }

        static string FormatMemoryHeader(int count, long ws, long commit)
        {
            double wsMb = ws / (1024.0 * 1024.0);
            double commitMb = commit / (1024.0 * 1024.0);
            return "RAM จริง (Working Set): " + wsMb.ToString("N0") + " MB • Commit: " + commitMb.ToString("N0") + " MB (" + count + " จอ)";
        }

        static string DescribeRamMode(RamMode mode)
        {
            switch (mode)
            {
                case RamMode.AutoTrim: return "Auto Trim พื้นหลังทุก ~60 วินาที";
                case RamMode.Cap512MB: return "จำกัดแบบยืดหยุ่น ~512 MB / จอ";
                case RamMode.Cap1024MB: return "จำกัดแบบยืดหยุ่น ~1 GB / จอ";
                case RamMode.Cap1536MB: return "จำกัดแบบยืดหยุ่น ~1.5 GB / จอ";
                case RamMode.Cap2048MB: return "จำกัดแบบยืดหยุ่น ~2 GB / จอ";
                default: return "ไม่จำกัด (ปกติ)";
            }
        }

        static ulong GetCapBytes(RamMode mode)
        {
            switch (mode)
            {
                case RamMode.Cap512MB: return 512UL * 1024UL * 1024UL;
                case RamMode.Cap1024MB: return 1024UL * 1024UL * 1024UL;
                case RamMode.Cap1536MB: return 1536UL * 1024UL * 1024UL;
                case RamMode.Cap2048MB: return 2048UL * 1024UL * 1024UL;
                default: return 0;
            }
        }

        static uint MapPriority(CpuPriorityPreset preset)
        {
            switch (preset)
            {
                case CpuPriorityPreset.Idle: return ResourceNative.IDLE_PRIORITY_CLASS;
                case CpuPriorityPreset.BelowNormal: return ResourceNative.BELOW_NORMAL_PRIORITY_CLASS;
                default: return ResourceNative.NORMAL_PRIORITY_CLASS;
            }
        }

        // ---------------------------- offline Roblox XML helper ----------------------------
        public static string DefaultGlobalSettingsPath
        {
            get
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(Path.Combine(local, "Roblox"), "GlobalBasicSettings_13.xml");
            }
        }

        public static bool ApplyEconomyGameSettings(out string message)
        {
            return ApplyEconomyGameSettingsToFile(DefaultGlobalSettingsPath, out message);
        }

        internal static bool ApplyEconomyGameSettingsToFile(string xmlPath, out string message)
        {
            if (string.IsNullOrEmpty(xmlPath) || !File.Exists(xmlPath))
            {
                message = "ไม่พบไฟล์ตั้งค่า GlobalBasicSettings_13.xml\n(ลองเปิดเกม Roblox อย่างน้อย 1 ครั้งก่อน)";
                return false;
            }

            try
            {
                string bakPath = xmlPath + ".bak";
                File.Copy(xmlPath, bakPath, true);

                XmlDocument doc = new XmlDocument();
                doc.PreserveWhitespace = true;
                doc.Load(xmlPath);

                XmlNode props = doc.SelectSingleNode("//Item[@class='UserGameSettings']/Properties");
                if (props == null) props = doc.SelectSingleNode("//Properties");
                if (props == null)
                {
                    message = "โครงสร้างไฟล์ GlobalBasicSettings_13.xml ไม่ตรงกับที่รองรับ";
                    return false;
                }

                SetXmlProperty(doc, props, "int", "FramerateCap", "30");
                SetXmlProperty(doc, props, "token", "SavedQualityLevel", "1");

                doc.Save(xmlPath);
                message = "ตั้งค่า Roblox เป็น 30 FPS และกราฟิกระดับ 1 เรียบร้อยแล้ว\nไฟล์สำรอง: " + bakPath;
                return true;
            }
            catch (Exception ex)
            {
                message = "บันทึกตั้งค่าไม่สำเร็จ: " + ex.Message;
                return false;
            }
        }

        static void SetXmlProperty(XmlDocument doc, XmlNode props, string tagName, string attrName, string value)
        {
            XmlNode node = props.SelectSingleNode(tagName + "[@name='" + attrName + "']");
            if (node != null)
            {
                node.InnerText = value;
                return;
            }
            XmlElement el = doc.CreateElement(tagName);
            el.SetAttribute("name", attrName);
            el.InnerText = value;
            props.AppendChild(el);
        }
    }
}
