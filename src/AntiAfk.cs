// AntiAfk.cs - กันหลุด AFK 20 นาที สำหรับ Roblox หลายหน้าต่าง
// External Win32 only (no injection, no file modification). C# 5 compatible.
//
// How it works: every N minutes each RobloxPlayerBeta window gets a short real
// keyboard nudge (Right arrow then Left arrow = tiny camera turn and back).
// Roblox ignores PostMessage to unfocused windows, so the window is given real
// foreground focus for ~0.4 s, keys are sent with SendInput (VK + scan code),
// then focus goes back to the window the user was using. Minimized windows are
// made fully transparent while they are briefly restored, then re-minimized.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RobloxMulti
{
    internal static class Native
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSG
        {
            public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam;
            public uint time; public POINT pt; public uint lPrivate;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo;
        }

        // Union must contain MOUSEINPUT (largest member) so sizeof(INPUT) is 40 on x64 / 28 on x86.
        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT { public uint type; public InputUnion u; }

        public const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001, KEYEVENTF_KEYUP = 0x0002;
        public const uint MOUSEEVENTF_MOVE = 0x0001;
        public const int SW_SHOWMINNOACTIVE = 7, SW_RESTORE = 9;
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        public const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010, SWP_ASYNCWINDOWPOS = 0x4000;
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_LAYERED = 0x00080000;
        public const uint LWA_ALPHA = 0x2;
        public const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;
        public const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x00000001;
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const uint TOKEN_QUERY = 0x0008;
        public const int TokenElevation = 20;
        public const uint DESKTOP_READOBJECTS = 0x0001;
        public const int UOI_NAME = 2;

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] inputs, int cbSize);
        [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO lii);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int index, int value);
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint crKey, byte alpha, uint flags);
        [DllImport("user32.dll")] public static extern bool GetLayeredWindowAttributes(IntPtr hWnd, out uint crKey, out byte alpha, out uint flags);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hWnd, int attr, ref int value, int size);
        [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);
        [DllImport("user32.dll")] public static extern bool PeekMessage(out MSG msg, IntPtr hWnd, uint min, uint max, uint remove);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
        [DllImport("user32.dll")] public static extern bool CloseDesktop(IntPtr hDesk);
        [DllImport("user32.dll", EntryPoint = "GetUserObjectInformationW")]
        public static extern bool GetUserObjectInformation(IntPtr hObj, int index, [Out] byte[] info, uint len, out uint needed);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("advapi32.dll")] public static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32.dll")] public static extern bool GetTokenInformation(IntPtr token, int cls, out int info, int len, out int retLen);
    }

    /// <summary>
    /// Background Anti-AFK worker. All public members are safe to call from the UI thread.
    /// All window/input work happens on one dedicated background thread (no overlapping cycles).
    /// </summary>
    internal sealed class AntiAfkEngine : IDisposable
    {
        const string RobloxProcessName = "RobloxPlayerBeta";
        const string RobloxWindowClass = "WINDOWSCLIENT";
        const int UserIdleRequiredMs = 3000;
        const ushort VK_LEFT = 0x25, VK_RIGHT = 0x27;

        volatile bool enabled = true;
        volatile int intervalMinutes = 14;
        volatile bool includeMinimized = true;
        volatile bool keepAwake = true;
        volatile bool nudgeNowRequested;
        volatile bool cycleRunning;
        volatile bool nudgeImminent;
        volatile string status = "กำลังเริ่ม...";

        readonly Thread worker;
        readonly ManualResetEvent stopEvent = new ManualResetEvent(false);
        readonly AutoResetEvent wakeEvent = new AutoResetEvent(false);

        internal readonly object WindowFocusLock = new object();

        // ---- worker-thread-only state ----
        readonly Dictionary<IntPtr, DateTime> lastActivity = new Dictionary<IntPtr, DateTime>();
        string lastCycleText;
        uint ownInputEndTick;
        long lastCycleEndUtcTicks;
        bool awakeSet;
        bool selfElevated;

        public AntiAfkEngine()
        {
            worker = new Thread(Run);
            worker.IsBackground = true;
            worker.Name = "AntiAfk";
        }

        public bool Enabled { get { return enabled; } set { enabled = value; wakeEvent.Set(); } }
        public int IntervalMinutes
        {
            get { return intervalMinutes; }
            set { intervalMinutes = Math.Max(1, Math.Min(18, value)); wakeEvent.Set(); }
        }
        public bool IncludeMinimized { get { return includeMinimized; } set { includeMinimized = value; wakeEvent.Set(); } }
        public bool KeepAwake { get { return keepAwake; } set { keepAwake = value; wakeEvent.Set(); } }
        public bool CycleRunning { get { return cycleRunning; } }
        public bool NudgeImminent { get { return nudgeImminent || cycleRunning; } }
        public DateTime LastCycleEndUtc
        {
            get
            {
                long t = Interlocked.Read(ref lastCycleEndUtcTicks);
                return t == 0 ? DateTime.MinValue : new DateTime(t, DateTimeKind.Utc);
            }
        }
        public string Status { get { return status; } }

        public void Start() { worker.Start(); }

        public void NudgeNow()
        {
            nudgeNowRequested = true;
            wakeEvent.Set();
        }

        public void Dispose()
        {
            stopEvent.Set();
            bool exited = true;
            try
            {
                // A running cycle always finishes its cleanup (re-minimize/restore styles) first.
                if (worker.IsAlive) exited = worker.Join(5000);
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
            Native.MSG msg;
            Native.PeekMessage(out msg, IntPtr.Zero, 0, 0, 0); // make sure this thread has a message queue (AttachThreadInput)
            selfElevated = IsSelfElevated();
            ownInputEndTick = unchecked((uint)Environment.TickCount);
            try
            {
                while (true)
                {
                    try { Tick(); }
                    catch (Exception ex) { status = "ข้อผิดพลาด: " + ex.Message; }
                    if (WaitHandle.WaitAny(new WaitHandle[] { stopEvent, wakeEvent }, 1000) == 0) break;
                }
            }
            finally
            {
                SetAwake(false);
            }
        }

        void Tick()
        {
            bool manual = nudgeNowRequested;
            bool on = enabled;

            if (!on && !manual)
            {
                nudgeImminent = false;
                SetAwake(false);
                status = "ปิดอยู่ (Anti-AFK disabled)";
                return;
            }

            List<IntPtr> wins = FindRobloxWindows();
            DateTime now = DateTime.Now;

            // forget closed windows, start the clock for new ones
            List<IntPtr> gone = new List<IntPtr>();
            foreach (IntPtr h in lastActivity.Keys) if (!wins.Contains(h)) gone.Add(h);
            foreach (IntPtr h in gone) lastActivity.Remove(h);
            foreach (IntPtr h in wins) if (!lastActivity.ContainsKey(h)) lastActivity[h] = now;

            SetAwake(on && keepAwake && wins.Count > 0);

            if (wins.Count == 0)
            {
                nudgeImminent = false;
                nudgeNowRequested = false;
                status = "ไม่พบหน้าต่าง Roblox" + (lastCycleText != null ? "\n" + lastCycleText : "");
                return;
            }

            // The user is playing in the foreground Roblox window => its idle timer is being reset by the user.
            IntPtr fg = Native.GetForegroundWindow();
            if (lastActivity.ContainsKey(fg))
            {
                Native.LASTINPUTINFO li = GetLastInput();
                if (unchecked((int)(li.dwTime - ownInputEndTick)) > 0 && UserIdleMs(li) < 1500)
                    lastActivity[fg] = now;
            }

            bool incMin = includeMinimized;
            TimeSpan interval = TimeSpan.FromMinutes(intervalMinutes);
            TimeSpan deadline = interval + TimeSpan.FromMinutes(3);
            if (deadline > TimeSpan.FromMinutes(18.5)) deadline = TimeSpan.FromMinutes(18.5);

            List<IntPtr> due = new List<IntPtr>();
            bool forced = manual;
            int skippedMin = 0;
            TimeSpan nextIn = TimeSpan.MaxValue;
            foreach (IntPtr h in wins)
            {
                if (!incMin && Native.IsIconic(h)) { skippedMin++; continue; }
                TimeSpan age = now - lastActivity[h];
                if (manual || age >= interval)
                {
                    due.Add(h);
                    if (age >= deadline) forced = true;
                }
                else if (interval - age < nextIn)
                {
                    nextIn = interval - age;
                }
            }
            string skipText = skippedMin > 0 ? " (ข้ามที่ย่ออยู่ " + skippedMin + ")" : "";
            nudgeImminent = due.Count > 0 || (nextIn != TimeSpan.MaxValue && nextIn.TotalSeconds <= 10.0);

            bool anyElevated = false;
            if (!selfElevated)
            {
                foreach (IntPtr h in wins)
                {
                    uint pid;
                    Native.GetWindowThreadProcessId(h, out pid);
                    if (IsProcessKnownElevated(pid)) { anyElevated = true; break; }
                }
            }
            string elevWarn = anyElevated
                ? "\n⚠ พบ Roblox รันแบบ Admin — กรุณาเปิดโปรแกรมนี้แบบ Run as administrator"
                : "";

            if (due.Count == 0)
            {
                if (manual && skippedMin > 0)
                    lastCycleText = "ไม่ได้ขยับ: หน้าต่าง Roblox ทั้งหมดถูกย่ออยู่ (เปิดตัวเลือก \"ขยับหน้าต่างที่ย่ออยู่ด้วย\" ก่อน)";
                nudgeNowRequested = false;
                string head = on
                    ? "ทำงานอยู่ • Roblox " + wins.Count + " หน้าต่าง" + skipText +
                      (nextIn != TimeSpan.MaxValue ? " • รอบถัดไปใน " + FormatSpan(nextIn) : "")
                    : "ปิดอยู่ (Anti-AFK disabled)";
                status = head + elevWarn + (lastCycleText != null ? "\n" + lastCycleText : "");
                return;
            }

            if (IsInputDesktopLocked())
            {
                nudgeNowRequested = false;
                status = "หน้าจอถูกล็อก (Win+L/UAC) — ขยับไม่ได้ รอปลดล็อก\n" +
                         "Screen locked: input cannot reach Roblox";
                return;
            }

            if (AnyInputHeld())
            {
                status = "รอให้ปล่อยปุ่มเมาส์/คีย์บอร์ดก่อน... (ครบกำหนด " + due.Count + " หน้าต่าง)";
                return;
            }
            if (!forced)
            {
                uint idle = UserIdleMs(GetLastInput());
                if (idle < UserIdleRequiredMs)
                {
                    status = "รอผู้ใช้หยุดพิมพ์/ขยับเมาส์ 3 วินาที... (ครบกำหนด " + due.Count + " หน้าต่าง)" +
                             (lastCycleText != null ? "\n" + lastCycleText : "");
                    return;
                }
            }

            RunCycle(due);
        }

        void RunCycle(List<IntPtr> due)
        {
            lock (WindowFocusLock)
            {
                RunCycleLocked(due);
            }
        }

        void RunCycleLocked(List<IntPtr> due)
        {
            cycleRunning = true;
            nudgeNowRequested = false;
            status = "กำลังขยับ Roblox " + due.Count + " หน้าต่าง...";

            IntPtr original = Native.GetForegroundWindow();
            Native.POINT cursor;
            bool haveCursor = Native.GetCursorPos(out cursor);
            List<HiddenWindow> hidden = new List<HiddenWindow>();
            int ok = 0, fail = 0, elevated = 0;

            try
            {
                foreach (IntPtr h in due)
                {
                    if (stopEvent.WaitOne(0)) break;
                    if (!Native.IsWindow(h)) continue;

                    uint pid;
                    Native.GetWindowThreadProcessId(h, out pid);
                    if (!selfElevated && IsProcessKnownElevated(pid))
                    {
                        elevated++;
                        continue; // UIPI would silently drop our input
                    }

                    bool wasMinimized = Native.IsIconic(h);
                    if (wasMinimized)
                    {
                        HiddenWindow hw = MakeInvisible(h);
                        hidden.Add(hw);
                        Native.ShowWindow(h, Native.SW_RESTORE);
                        Thread.Sleep(120);
                    }

                    bool success = false;
                    if (ForceForeground(h))
                    {
                        if (wasMinimized)
                        {
                            // Keep invisible restored window tucked behind other windows while holding keyboard focus.
                            Native.SetWindowPos(h, Native.HWND_BOTTOM, 0, 0, 0, 0,
                                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_ASYNCWINDOWPOS);
                        }
                        Thread.Sleep(180); // let Roblox page-in, pump messages, and recognize focus
                        if (Native.GetForegroundWindow() == h)
                            success = SendNudge(h);
                    }
                    if (success) { ok++; lastActivity[h] = DateTime.Now; }
                    else fail++;
                    Thread.Sleep(150);
                }
            }
            finally
            {
                // 1) give focus back to what the user was using
                try
                {
                    if (original != IntPtr.Zero && Native.IsWindow(original) && Native.GetForegroundWindow() != original)
                        ForceForeground(original);
                }
                catch { }
                // 2) re-minimize without activating anything, then make visible again
                foreach (HiddenWindow hw in hidden)
                {
                    try
                    {
                        Native.ShowWindow(hw.Hwnd, Native.SW_SHOWMINNOACTIVE);
                        RestoreVisibility(hw);
                    }
                    catch { }
                }
                // 3) Roblox may warp the cursor (shift-lock / first person)
                if (haveCursor)
                {
                    Native.POINT nowPos;
                    if (Native.GetCursorPos(out nowPos) && (nowPos.X != cursor.X || nowPos.Y != cursor.Y))
                        Native.SetCursorPos(cursor.X, cursor.Y);
                }
                ownInputEndTick = unchecked((uint)Environment.TickCount);
                Interlocked.Exchange(ref lastCycleEndUtcTicks, DateTime.UtcNow.Ticks);
                cycleRunning = false;
            }

            string text = "ขยับล่าสุด " + DateTime.Now.ToString("HH:mm:ss") + " • สำเร็จ " + ok + "/" + due.Count;
            if (fail > 0) text += " • ล้มเหลว " + fail + " (ถ้า Roblox รันแบบ Admin ให้เปิดโปรแกรมนี้แบบ Run as administrator)";
            if (elevated > 0) text += " • ข้าม " + elevated + " (Roblox รันแบบ Admin — ให้เปิดโปรแกรมนี้แบบ Run as administrator)";
            lastCycleText = text;
            status = "ขยับเสร็จแล้ว\n" + text;
        }

        // ---------------------------- input ----------------------------
        bool SendNudge(IntPtr h)
        {
            if (!TapKey(VK_RIGHT, h)) return false;
            Thread.Sleep(50);
            TapKey(VK_LEFT, h); // turn the camera back (best effort)
            return true;
        }

        static bool TapKey(ushort vk, IntPtr target)
        {
            if (Native.GetForegroundWindow() != target) return false; // never type into another app
            ushort scan = (ushort)Native.MapVirtualKey(vk, 0);
            bool down = SendKey(vk, scan, Native.KEYEVENTF_EXTENDEDKEY);
            Thread.Sleep(65);
            SendKey(vk, scan, Native.KEYEVENTF_EXTENDEDKEY | Native.KEYEVENTF_KEYUP); // always release
            return down;
        }

        static bool SendKey(ushort vk, ushort scan, uint flags)
        {
            Native.INPUT[] inp = new Native.INPUT[1];
            inp[0].type = Native.INPUT_KEYBOARD;
            inp[0].u.ki.wVk = vk;
            inp[0].u.ki.wScan = scan;
            inp[0].u.ki.dwFlags = flags;
            return Native.SendInput(1, inp, Marshal.SizeOf(typeof(Native.INPUT))) == 1;
        }

        static void SendZeroMouseMove()
        {
            Native.INPUT[] inp = new Native.INPUT[1];
            inp[0].type = Native.INPUT_MOUSE;
            inp[0].u.mi.dwFlags = Native.MOUSEEVENTF_MOVE;
            Native.SendInput(1, inp, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        static bool ForceForeground(IntPtr h)
        {
            if (Native.GetForegroundWindow() == h) return true;
            uint me = Native.GetCurrentThreadId();
            for (int attempt = 0; attempt < 3; attempt++)
            {
                uint dummy;
                IntPtr fg = Native.GetForegroundWindow();
                uint fgThread = fg == IntPtr.Zero ? 0 : Native.GetWindowThreadProcessId(fg, out dummy);
                uint targetThread = Native.GetWindowThreadProcessId(h, out dummy);
                bool a1 = false, a2 = false;
                try
                {
                    if (fgThread != 0 && fgThread != me) a1 = Native.AttachThreadInput(me, fgThread, true);
                    if (targetThread != 0 && targetThread != me && targetThread != fgThread)
                        a2 = Native.AttachThreadInput(me, targetThread, true);
                    Native.BringWindowToTop(h);
                    Native.SetForegroundWindow(h);
                }
                finally
                {
                    if (a1) Native.AttachThreadInput(me, fgThread, false);
                    if (a2) Native.AttachThreadInput(me, targetThread, false);
                }
                Thread.Sleep(30);
                if (Native.GetForegroundWindow() == h) return true;
                SendZeroMouseMove(); // gives this process "last input" rights for SetForegroundWindow
                Thread.Sleep(30);
            }
            return Native.GetForegroundWindow() == h;
        }

        static bool AnyInputHeld()
        {
            int[] keys = { 0x01, 0x02, 0x04, 0x10, 0x11, 0x12, 0x5B, 0x5C }; // mouse L/R/M, Shift, Ctrl, Alt, Win
            foreach (int k in keys)
                if ((Native.GetAsyncKeyState(k) & 0x8000) != 0) return true;
            return false;
        }

        static Native.LASTINPUTINFO GetLastInput()
        {
            Native.LASTINPUTINFO li = new Native.LASTINPUTINFO();
            li.cbSize = (uint)Marshal.SizeOf(typeof(Native.LASTINPUTINFO));
            Native.GetLastInputInfo(ref li);
            return li;
        }

        static uint UserIdleMs(Native.LASTINPUTINFO li)
        {
            return unchecked((uint)Environment.TickCount - li.dwTime);
        }

        // ---------------------------- windows ----------------------------
        internal static List<IntPtr> FindRobloxWindows()
        {
            List<IntPtr> result = new List<IntPtr>();
            HashSet<uint> pids = new HashSet<uint>();
            Process[] ps = null;
            try
            {
                ps = Process.GetProcessesByName(RobloxProcessName);
                foreach (Process p in ps) pids.Add((uint)p.Id);
            }
            catch { }
            finally
            {
                if (ps != null) foreach (Process p in ps) p.Dispose();
            }
            if (pids.Count == 0) return result;

            StringBuilder sb = new StringBuilder(64);
            Native.EnumWindowsProc cb = delegate(IntPtr h, IntPtr l)
            {
                if (!Native.IsWindowVisible(h)) return true; // minimized windows are still "visible"
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if (!pids.Contains(pid)) return true;
                sb.Length = 0;
                Native.GetClassName(h, sb, sb.Capacity);
                if (sb.ToString() == RobloxWindowClass) result.Add(h);
                return true;
            };
            Native.EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return result;
        }

        sealed class HiddenWindow
        {
            public IntPtr Hwnd;
            public bool WasLayered;
            public bool HadAttributes;
            public uint Key;
            public byte Alpha;
            public uint Flags;
        }

        static HiddenWindow MakeInvisible(IntPtr h)
        {
            HiddenWindow hw = new HiddenWindow();
            hw.Hwnd = h;
            int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
            hw.WasLayered = (ex & Native.WS_EX_LAYERED) != 0;
            if (hw.WasLayered)
                hw.HadAttributes = Native.GetLayeredWindowAttributes(h, out hw.Key, out hw.Alpha, out hw.Flags);
            SetTransitions(h, false);
            Native.SetWindowLong(h, Native.GWL_EXSTYLE, ex | Native.WS_EX_LAYERED);
            Native.SetLayeredWindowAttributes(h, 0, 0, Native.LWA_ALPHA);
            return hw;
        }

        static void RestoreVisibility(HiddenWindow hw)
        {
            if (hw.WasLayered)
            {
                if (hw.HadAttributes) Native.SetLayeredWindowAttributes(hw.Hwnd, hw.Key, hw.Alpha, hw.Flags);
                else Native.SetLayeredWindowAttributes(hw.Hwnd, 0, 255, Native.LWA_ALPHA);
            }
            else
            {
                int ex = Native.GetWindowLong(hw.Hwnd, Native.GWL_EXSTYLE);
                Native.SetWindowLong(hw.Hwnd, Native.GWL_EXSTYLE, ex & ~Native.WS_EX_LAYERED);
            }
            SetTransitions(hw.Hwnd, true);
        }

        static void SetTransitions(IntPtr h, bool enable)
        {
            try
            {
                int v = enable ? 0 : 1;
                Native.DwmSetWindowAttribute(h, Native.DWMWA_TRANSITIONS_FORCEDISABLED, ref v, 4);
            }
            catch { }
        }

        // ---------------------------- system ----------------------------
        void SetAwake(bool on)
        {
            if (on == awakeSet) return;
            Native.SetThreadExecutionState(on ? (Native.ES_CONTINUOUS | Native.ES_SYSTEM_REQUIRED) : Native.ES_CONTINUOUS);
            awakeSet = on;
        }

        static bool IsInputDesktopLocked()
        {
            IntPtr d = Native.OpenInputDesktop(0, false, Native.DESKTOP_READOBJECTS);
            if (d == IntPtr.Zero) return true; // Winlogon / secure desktop is active
            try
            {
                byte[] buf = new byte[256];
                uint needed;
                if (!Native.GetUserObjectInformation(d, Native.UOI_NAME, buf, (uint)buf.Length, out needed)) return false;
                int len = (int)Math.Min(needed, (uint)buf.Length);
                string name = Encoding.Unicode.GetString(buf, 0, len).TrimEnd('\0');
                return !string.Equals(name, "Default", StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Native.CloseDesktop(d);
            }
        }

        static bool IsSelfElevated()
        {
            IntPtr token;
            if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_QUERY, out token)) return false;
            try
            {
                int elev, len;
                return Native.GetTokenInformation(token, Native.TokenElevation, out elev, 4, out len) && elev != 0;
            }
            finally { Native.CloseHandle(token); }
        }

        // True only when we can positively read the token and it is elevated.
        // (If access is denied we don't guess: Roblox's anti-tamper may also deny it.)
        static bool IsProcessKnownElevated(uint pid)
        {
            IntPtr hp = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hp == IntPtr.Zero) return false;
            try
            {
                IntPtr token;
                if (!Native.OpenProcessToken(hp, Native.TOKEN_QUERY, out token)) return false;
                try
                {
                    int elev, len;
                    return Native.GetTokenInformation(token, Native.TokenElevation, out elev, 4, out len) && elev != 0;
                }
                finally { Native.CloseHandle(token); }
            }
            finally { Native.CloseHandle(hp); }
        }

        static string FormatSpan(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            return ((int)t.TotalMinutes) + ":" + t.Seconds.ToString("00") + " นาที";
        }
    }
}
