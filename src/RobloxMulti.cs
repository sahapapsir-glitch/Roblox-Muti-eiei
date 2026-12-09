// RobloxMulti - เปิด Roblox หลายหน้าต่าง + ล็อกอิน/เปิดเกมหลายจอ (VIP/ปกติ) + Auto-Rejoin + Anti-AFK + ปรับ RAM
// C# 5 compatible (builds with .NET Framework csc.exe v4.0.30319)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("RobloxMulti")]
[assembly: System.Reflection.AssemblyProduct("RobloxMulti")]
[assembly: System.Reflection.AssemblyVersion("1.3.0.0")]

namespace RobloxMulti
{
    static class Program
    {
        const string SelfMutexName = "Local\\RobloxMulti_Tool_SingleInstance_8F3A2C";

        [STAThread]
        static void Main()
        {
            RobloxHttp.EnsureTls12();

            bool createdNew;
            Mutex self = new Mutex(true, SelfMutexName, out createdNew);
            if (!createdNew)
            {
                MessageBox.Show(
                    "RobloxMulti กำลังทำงานอยู่แล้ว (ดูที่ไอคอนในถาดระบบมุมขวาล่าง)\n\nRobloxMulti is already running (check the system tray).",
                    "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Information);
                self.Dispose();
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                Application.Run(new MainForm());
            }
            finally
            {
                try { self.ReleaseMutex(); } catch { }
                self.Dispose();
            }
        }
    }

    class MainForm : Form
    {
        const string RobloxProcessName = "RobloxPlayerBeta";
        const string RobloxMutexName = "ROBLOX_singletonMutex";
        const string RobloxEventName = "ROBLOX_singletonEvent";

        Mutex robloxMutex;
        bool mutexOwned;
        // Must be a MUTEX (not an event): Roblox calls CreateEvent("ROBLOX_singletonEvent"),
        // which fails when the name is already taken by an object of a different type.
        Mutex robloxEvent;
        string eventError;
        string mutexError;

        static readonly int[] IntervalChoices = new int[] { 10, 14, 15, 17 };
        static readonly int[] AutoMinChoices = new int[] { 0, 15, 30, 60 };
        static readonly int[] StaggerChoices = new int[] { 5, 7, 10, 15 };

        readonly AccountStore accountStore = new AccountStore();
        List<RobloxAccount> accounts = new List<RobloxAccount>();

        AntiAfkEngine antiAfk;
        ResourceSaverEngine resourceSaver;
        RobloxLauncherEngine launcher;

        Label lblStatus;
        Label lblDetail;
        Label lblCount;
        Button btnKill;
        Button btnRetry;

        TabControl tabs;
        TabPage tabLaunch;
        TabPage tabAfk;
        TabPage tabRam;
        TabPage tabResource;

        // Tab 1: Accounts & Multi-Launcher
        Button btnLoginEdge;
        Button btnImportCookie;
        Button btnRemoveAccount;
        Button btnRefreshAccounts;
        CheckedListBox lstAccounts;
        RadioButton rbNormal;
        RadioButton rbVip;
        CheckBox chkAutoRejoin;
        Label lblServerInput;
        TextBox txtServerInput;
        Label lblJobId;
        TextBox txtJobId;
        Label lblStagger;
        ComboBox cmbStagger;
        Label lblLaunchStatus;
        Button btnLaunchSelected;
        Button btnStopQueue;

        // Tab 2: Anti-AFK
        CheckBox chkAfkEnabled;
        Label lblInterval;
        ComboBox cmbInterval;
        CheckBox chkIncludeMin;
        CheckBox chkKeepAwake;
        Label lblAfkStatus;
        Button btnNudgeNow;

        // Tab 3: RAM Control
        Label lblRamMode;
        ComboBox cmbRamMode;
        CheckBox chkSkipFgRam;
        Label lblRamStatus;
        Label lblRamNote;
        Button btnTrimRamNow;

        // Tab 4: PC Resource Saver
        CheckBox chkResourceEnabled;
        Label lblCpuPriority;
        ComboBox cmbCpuPriority;
        CheckBox chkEcoQoS;
        Label lblAffinity;
        ComboBox cmbAffinity;
        Label lblAutoMin;
        ComboBox cmbAutoMin;
        CheckBox chkBoostFg;
        Label lblResourceStatus;
        Button btnEconomyXml;

        Button btnHide;
        Button btnExit;
        NotifyIcon tray;
        ToolStripMenuItem trayAfkToggle;
        ToolStripMenuItem trayNudgeNow;
        ToolStripMenuItem trayResourceToggle;
        ToolStripMenuItem trayTrimRamNow;
        System.Windows.Forms.Timer timer;
        bool reallyExit;
        bool balloonShown;
        bool syncingAfkToggle;
        bool syncingResourceToggle;
        bool loadingAccountsList;
        int uiTickCount;
        int cachedRobloxCount;
        int cachedVisibleWindows;
        Icon appIcon;

        public MainForm()
        {
            Text = "RobloxMulti - หลายหน้าต่าง + เปิดหลายบัญชี + Anti-AFK + ปรับ RAM";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(540, 560);
            Font = new Font("Leelawadee UI", 10f);
            AutoScaleMode = AutoScaleMode.Font;
            appIcon = CreateAppIcon();
            Icon = appIcon;

            antiAfk = new AntiAfkEngine();
            resourceSaver = new ResourceSaverEngine(antiAfk);
            launcher = new RobloxLauncherEngine();

            lblStatus = new Label();
            lblStatus.Location = new Point(16, 10);
            lblStatus.Size = new Size(508, 28);
            lblStatus.Font = new Font("Leelawadee UI", 13f, FontStyle.Bold);
            Controls.Add(lblStatus);

            lblDetail = new Label();
            lblDetail.Location = new Point(16, 40);
            lblDetail.Size = new Size(508, 48);
            Controls.Add(lblDetail);

            lblCount = new Label();
            lblCount.Location = new Point(16, 92);
            lblCount.Size = new Size(508, 24);
            lblCount.Font = new Font("Leelawadee UI", 11f);
            Controls.Add(lblCount);

            btnKill = new Button();
            btnKill.Text = "ปิด Roblox ทั้งหมด";
            btnKill.Location = new Point(16, 120);
            btnKill.Size = new Size(248, 32);
            btnKill.Click += delegate { KillAllRoblox(true); };
            Controls.Add(btnKill);

            btnRetry = new Button();
            btnRetry.Text = "ลองเปิดใช้งานอีกครั้ง";
            btnRetry.Location = new Point(276, 120);
            btnRetry.Size = new Size(248, 32);
            btnRetry.Click += delegate { ActivateSingleton(true); UpdateUi(true); };
            Controls.Add(btnRetry);

            tabs = new TabControl();
            tabs.Location = new Point(16, 162);
            tabs.Size = new Size(508, 340);
            Controls.Add(tabs);

            tabLaunch = new TabPage("เปิดเกม / บัญชี");
            tabLaunch.UseVisualStyleBackColor = true;
            tabAfk = new TabPage("กันหลุด AFK");
            tabAfk.UseVisualStyleBackColor = true;
            tabRam = new TabPage("ปรับแรม (RAM)");
            tabRam.UseVisualStyleBackColor = true;
            tabResource = new TabPage("ประหยัดทรัพยากร");
            tabResource.UseVisualStyleBackColor = true;
            tabs.TabPages.Add(tabLaunch);
            tabs.TabPages.Add(tabAfk);
            tabs.TabPages.Add(tabRam);
            tabs.TabPages.Add(tabResource);

            BuildLaunchTab();
            BuildAfkTab();
            BuildRamTab();
            BuildResourceTab();

            btnHide = new Button();
            btnHide.Text = "ซ่อนไปที่ถาดระบบ";
            btnHide.Location = new Point(16, 512);
            btnHide.Size = new Size(248, 34);
            btnHide.Click += delegate { HideToTray(); };
            Controls.Add(btnHide);

            btnExit = new Button();
            btnExit.Text = "ออก";
            btnExit.Location = new Point(276, 512);
            btnExit.Size = new Size(248, 34);
            btnExit.Click += delegate { ExitApp(); };
            Controls.Add(btnExit);

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("แสดงหน้าต่าง (Show)", null, delegate { ShowFromTray(); });
            menu.Items.Add(new ToolStripSeparator());

            trayAfkToggle = new ToolStripMenuItem("กันหลุด AFK (Anti-AFK)");
            trayAfkToggle.CheckOnClick = true;
            trayAfkToggle.Checked = true;
            trayAfkToggle.CheckedChanged += delegate { SetAfkEnabled(trayAfkToggle.Checked); };
            menu.Items.Add(trayAfkToggle);

            trayNudgeNow = new ToolStripMenuItem("ขยับ Roblox ตอนนี้");
            trayNudgeNow.Click += delegate { TriggerNudgeNow(); };
            menu.Items.Add(trayNudgeNow);

            menu.Items.Add(new ToolStripSeparator());

            trayResourceToggle = new ToolStripMenuItem("โหมดประหยัดทรัพยากร (Resource Saver)");
            trayResourceToggle.CheckOnClick = true;
            trayResourceToggle.Checked = true;
            trayResourceToggle.CheckedChanged += delegate { SetResourceEnabled(trayResourceToggle.Checked); };
            menu.Items.Add(trayResourceToggle);

            trayTrimRamNow = new ToolStripMenuItem("ล้าง RAM Roblox ตอนนี้");
            trayTrimRamNow.Click += delegate { TriggerTrimRamNow(); };
            menu.Items.Add(trayTrimRamNow);

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("ปิด Roblox ทั้งหมด (Close all Roblox)", null, delegate { KillAllRoblox(true); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("ออก (Exit)", null, delegate { ExitApp(); });

            tray = new NotifyIcon();
            tray.Icon = appIcon;
            tray.Text = "RobloxMulti";
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.DoubleClick += delegate { ShowFromTray(); };

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 1000;
            timer.Tick += delegate { OnTick(); };

            LoadSavedAccounts();
        }

        void BuildLaunchTab()
        {
            btnLoginEdge = new Button();
            btnLoginEdge.Text = "+ ล็อกอินในแอป (Edge)";
            btnLoginEdge.Location = new Point(10, 10);
            btnLoginEdge.Size = new Size(166, 30);
            btnLoginEdge.Click += delegate { OnLoginEdgeClick(); };
            tabLaunch.Controls.Add(btnLoginEdge);

            btnImportCookie = new Button();
            btnImportCookie.Text = "+ ใส่ Cookie";
            btnImportCookie.Location = new Point(182, 10);
            btnImportCookie.Size = new Size(110, 30);
            btnImportCookie.Click += delegate { OnImportCookieClick(); };
            tabLaunch.Controls.Add(btnImportCookie);

            btnRemoveAccount = new Button();
            btnRemoveAccount.Text = "ลบบัญชี";
            btnRemoveAccount.Location = new Point(298, 10);
            btnRemoveAccount.Size = new Size(92, 30);
            btnRemoveAccount.Click += delegate { OnRemoveSelectedAccount(); };
            tabLaunch.Controls.Add(btnRemoveAccount);

            btnRefreshAccounts = new Button();
            btnRefreshAccounts.Text = "เช็คสถานะ";
            btnRefreshAccounts.Location = new Point(396, 10);
            btnRefreshAccounts.Size = new Size(94, 30);
            btnRefreshAccounts.Click += delegate { OnValidateAllAccounts(); };
            tabLaunch.Controls.Add(btnRefreshAccounts);

            lstAccounts = new CheckedListBox();
            lstAccounts.Location = new Point(10, 46);
            lstAccounts.Size = new Size(480, 90);
            lstAccounts.CheckOnClick = true;
            lstAccounts.IntegralHeight = false;
            lstAccounts.ItemCheck += OnAccountItemCheck;
            tabLaunch.Controls.Add(lstAccounts);

            rbNormal = new RadioButton();
            rbNormal.Text = "เซิฟปกติ (Normal)";
            rbNormal.Location = new Point(10, 142);
            rbNormal.AutoSize = true;
            rbNormal.Checked = true;
            rbNormal.CheckedChanged += delegate { UpdateServerModeLabels(); };
            tabLaunch.Controls.Add(rbNormal);

            rbVip = new RadioButton();
            rbVip.Text = "เซิฟ VIP (Private Server)";
            rbVip.Location = new Point(168, 142);
            rbVip.AutoSize = true;
            rbVip.CheckedChanged += delegate { UpdateServerModeLabels(); };
            tabLaunch.Controls.Add(rbVip);

            chkAutoRejoin = new CheckBox();
            chkAutoRejoin.Text = "เข้าใหม่เมื่อหลุด";
            chkAutoRejoin.Location = new Point(358, 142);
            chkAutoRejoin.AutoSize = true;
            chkAutoRejoin.Checked = true;
            chkAutoRejoin.CheckedChanged += delegate { launcher.AutoRejoin = chkAutoRejoin.Checked; };
            tabLaunch.Controls.Add(chkAutoRejoin);

            lblServerInput = new Label();
            lblServerInput.Text = "Place ID / ลิงก์เกม:";
            lblServerInput.Location = new Point(10, 172);
            lblServerInput.Size = new Size(124, 22);
            tabLaunch.Controls.Add(lblServerInput);

            txtServerInput = new TextBox();
            txtServerInput.Location = new Point(138, 169);
            txtServerInput.Size = new Size(352, 24);
            tabLaunch.Controls.Add(txtServerInput);

            lblJobId = new Label();
            lblJobId.Text = "Job ID (ไม่บังคับ):";
            lblJobId.Location = new Point(10, 200);
            lblJobId.Size = new Size(124, 22);
            tabLaunch.Controls.Add(lblJobId);

            txtJobId = new TextBox();
            txtJobId.Location = new Point(138, 197);
            txtJobId.Size = new Size(176, 24);
            tabLaunch.Controls.Add(txtJobId);

            lblStagger = new Label();
            lblStagger.Text = "หน่วง/จอ:";
            lblStagger.Location = new Point(322, 200);
            lblStagger.AutoSize = true;
            tabLaunch.Controls.Add(lblStagger);

            cmbStagger = new ComboBox();
            cmbStagger.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbStagger.Location = new Point(394, 197);
            cmbStagger.Size = new Size(96, 24);
            foreach (int secs in StaggerChoices) cmbStagger.Items.Add(secs + " วิ");
            cmbStagger.SelectedIndex = 1; // 7 วิ
            cmbStagger.SelectedIndexChanged += delegate
            {
                int idx = cmbStagger.SelectedIndex;
                if (idx >= 0 && idx < StaggerChoices.Length)
                    launcher.StaggerSeconds = StaggerChoices[idx];
            };
            tabLaunch.Controls.Add(cmbStagger);

            lblLaunchStatus = new Label();
            lblLaunchStatus.Location = new Point(10, 228);
            lblLaunchStatus.Size = new Size(480, 40);
            lblLaunchStatus.ForeColor = Color.DarkSlateGray;
            lblLaunchStatus.Text = "พร้อมเปิดเกม (กด \"+ ล็อกอินในแอป (Edge)\" เพื่อเพิ่มบัญชี)";
            tabLaunch.Controls.Add(lblLaunchStatus);

            btnLaunchSelected = new Button();
            btnLaunchSelected.Text = "เปิดเกมบัญชีที่เลือก";
            btnLaunchSelected.Location = new Point(10, 272);
            btnLaunchSelected.Size = new Size(318, 34);
            btnLaunchSelected.Click += delegate { OnLaunchSelectedAccounts(); };
            tabLaunch.Controls.Add(btnLaunchSelected);

            btnStopQueue = new Button();
            btnStopQueue.Text = "หยุดคิว / Rejoin";
            btnStopQueue.Location = new Point(334, 272);
            btnStopQueue.Size = new Size(156, 34);
            btnStopQueue.Click += delegate { launcher.StopAllSessions(); UpdateLauncherUi(); };
            tabLaunch.Controls.Add(btnStopQueue);
        }

        void BuildAfkTab()
        {
            chkAfkEnabled = new CheckBox();
            chkAfkEnabled.Text = "เปิดกันหลุด AFK (ขยับกล้องอัตโนมัติ)";
            chkAfkEnabled.Location = new Point(12, 14);
            chkAfkEnabled.AutoSize = true;
            chkAfkEnabled.Checked = true;
            chkAfkEnabled.CheckedChanged += delegate { SetAfkEnabled(chkAfkEnabled.Checked); };
            tabAfk.Controls.Add(chkAfkEnabled);

            lblInterval = new Label();
            lblInterval.Text = "ทุกๆ:";
            lblInterval.Location = new Point(316, 16);
            lblInterval.AutoSize = true;
            tabAfk.Controls.Add(lblInterval);

            cmbInterval = new ComboBox();
            cmbInterval.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbInterval.Location = new Point(358, 12);
            cmbInterval.Size = new Size(126, 26);
            foreach (int mins in IntervalChoices) cmbInterval.Items.Add(mins + " นาที");
            cmbInterval.SelectedIndex = 1; // 14 นาที
            cmbInterval.SelectedIndexChanged += delegate
            {
                int idx = cmbInterval.SelectedIndex;
                if (idx >= 0 && idx < IntervalChoices.Length)
                    antiAfk.IntervalMinutes = IntervalChoices[idx];
            };
            tabAfk.Controls.Add(cmbInterval);

            chkIncludeMin = new CheckBox();
            chkIncludeMin.Text = "ขยับหน้าต่างที่ย่ออยู่ด้วย (ซ่อนไม่ให้กะพริบ)";
            chkIncludeMin.Location = new Point(12, 48);
            chkIncludeMin.AutoSize = true;
            chkIncludeMin.Checked = true;
            chkIncludeMin.CheckedChanged += delegate { antiAfk.IncludeMinimized = chkIncludeMin.Checked; };
            tabAfk.Controls.Add(chkIncludeMin);

            chkKeepAwake = new CheckBox();
            chkKeepAwake.Text = "ป้องกันคอมพิวเตอร์หลับ (Sleep) ระหว่างเปิดอยู่";
            chkKeepAwake.Location = new Point(12, 78);
            chkKeepAwake.AutoSize = true;
            chkKeepAwake.Checked = true;
            chkKeepAwake.CheckedChanged += delegate { antiAfk.KeepAwake = chkKeepAwake.Checked; };
            tabAfk.Controls.Add(chkKeepAwake);

            lblAfkStatus = new Label();
            lblAfkStatus.Location = new Point(12, 114);
            lblAfkStatus.Size = new Size(476, 144);
            lblAfkStatus.ForeColor = Color.DarkSlateGray;
            lblAfkStatus.Text = "กำลังเริ่ม Anti-AFK...";
            tabAfk.Controls.Add(lblAfkStatus);

            btnNudgeNow = new Button();
            btnNudgeNow.Text = "ขยับ Roblox ตอนนี้";
            btnNudgeNow.Location = new Point(12, 268);
            btnNudgeNow.Size = new Size(476, 34);
            btnNudgeNow.Click += delegate { TriggerNudgeNow(); };
            tabAfk.Controls.Add(btnNudgeNow);
        }

        void BuildRamTab()
        {
            lblRamMode = new Label();
            lblRamMode.Text = "โหมดจัดการ RAM:";
            lblRamMode.Location = new Point(12, 16);
            lblRamMode.AutoSize = true;
            tabRam.Controls.Add(lblRamMode);

            cmbRamMode = new ComboBox();
            cmbRamMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbRamMode.Location = new Point(146, 12);
            cmbRamMode.Size = new Size(338, 26);
            cmbRamMode.Items.Add("ไม่จำกัด (ปกติ)");
            cmbRamMode.Items.Add("Auto Trim (ลด RAM พื้นหลังทุก ~60 วิ)");
            cmbRamMode.Items.Add("จำกัด ~512 MB / จอ");
            cmbRamMode.Items.Add("จำกัด ~1 GB / จอ");
            cmbRamMode.Items.Add("จำกัด ~1.5 GB / จอ");
            cmbRamMode.Items.Add("จำกัด ~2 GB / จอ");
            cmbRamMode.SelectedIndex = (int)RamMode.Cap1536MB;
            cmbRamMode.SelectedIndexChanged += delegate
            {
                if (cmbRamMode.SelectedIndex >= 0)
                    resourceSaver.RamMode = (RamMode)cmbRamMode.SelectedIndex;
            };
            tabRam.Controls.Add(cmbRamMode);

            chkSkipFgRam = new CheckBox();
            chkSkipFgRam.Text = "ไม่ลดแรมหน้าต่างที่กำลังเล่นอยู่";
            chkSkipFgRam.Location = new Point(12, 50);
            chkSkipFgRam.AutoSize = true;
            chkSkipFgRam.Checked = true;
            chkSkipFgRam.CheckedChanged += delegate { resourceSaver.SkipForegroundRam = chkSkipFgRam.Checked; };
            tabRam.Controls.Add(chkSkipFgRam);

            lblRamStatus = new Label();
            lblRamStatus.Location = new Point(12, 84);
            lblRamStatus.Size = new Size(476, 118);
            lblRamStatus.ForeColor = Color.DarkSlateGray;
            lblRamStatus.Text = "กำลังตรวจสอบ RAM...";
            tabRam.Controls.Add(lblRamStatus);

            lblRamNote = new Label();
            lblRamNote.Location = new Point(12, 210);
            lblRamNote.Size = new Size(476, 48);
            lblRamNote.Font = new Font("Leelawadee UI", 8.5f);
            lblRamNote.ForeColor = Color.DimGray;
            lblRamNote.Text = "หมายเหตุ: ค่าเริ่มต้นจำกัดแบบยืดหยุ่น ~1.5 GB / จอ (และพักอัตโนมัติช่วง Anti-AFK ขยับจอ) เพื่อลดอาการแรมเต็มโดยไม่ทำให้เซิฟ VIP กระตุกหรือหลุด";
            tabRam.Controls.Add(lblRamNote);

            btnTrimRamNow = new Button();
            btnTrimRamNow.Text = "ล้าง RAM ตอนนี้";
            btnTrimRamNow.Location = new Point(12, 268);
            btnTrimRamNow.Size = new Size(476, 34);
            btnTrimRamNow.Click += delegate { TriggerTrimRamNow(); };
            tabRam.Controls.Add(btnTrimRamNow);
        }

        void BuildResourceTab()
        {
            chkResourceEnabled = new CheckBox();
            chkResourceEnabled.Text = "เปิดโหมดประหยัดทรัพยากร (Resource Saver)";
            chkResourceEnabled.Location = new Point(12, 10);
            chkResourceEnabled.AutoSize = true;
            chkResourceEnabled.Checked = true;
            chkResourceEnabled.CheckedChanged += delegate { SetResourceEnabled(chkResourceEnabled.Checked); };
            tabResource.Controls.Add(chkResourceEnabled);

            lblCpuPriority = new Label();
            lblCpuPriority.Text = "ระดับความสำคัญ CPU:";
            lblCpuPriority.Location = new Point(12, 40);
            lblCpuPriority.AutoSize = true;
            tabResource.Controls.Add(lblCpuPriority);

            cmbCpuPriority = new ComboBox();
            cmbCpuPriority.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbCpuPriority.Location = new Point(176, 36);
            cmbCpuPriority.Size = new Size(308, 26);
            cmbCpuPriority.Items.Add("ปกติ (Normal)");
            cmbCpuPriority.Items.Add("ต่ำกว่าปกติ (Below Normal)");
            cmbCpuPriority.Items.Add("ประหยัดสุด (Idle)");
            cmbCpuPriority.SelectedIndex = (int)CpuPriorityPreset.BelowNormal;
            cmbCpuPriority.SelectedIndexChanged += delegate
            {
                if (cmbCpuPriority.SelectedIndex >= 0)
                    resourceSaver.CpuPriority = (CpuPriorityPreset)cmbCpuPriority.SelectedIndex;
            };
            tabResource.Controls.Add(cmbCpuPriority);

            chkEcoQoS = new CheckBox();
            chkEcoQoS.Text = "โหมดประหยัดไฟ CPU (EcoQoS / Efficiency Mode)";
            chkEcoQoS.Location = new Point(12, 68);
            chkEcoQoS.AutoSize = true;
            chkEcoQoS.Checked = true;
            chkEcoQoS.CheckedChanged += delegate { resourceSaver.EcoQoS = chkEcoQoS.Checked; };
            tabResource.Controls.Add(chkEcoQoS);

            lblAffinity = new Label();
            lblAffinity.Text = "จำกัด Core CPU:";
            lblAffinity.Location = new Point(12, 96);
            lblAffinity.AutoSize = true;
            tabResource.Controls.Add(lblAffinity);

            cmbAffinity = new ComboBox();
            cmbAffinity.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbAffinity.Location = new Point(176, 92);
            cmbAffinity.Size = new Size(308, 26);
            AffinityInfo aff = resourceSaver.AffinityInfo;
            cmbAffinity.Items.Add("ทุก Core (ปกติ — " + aff.LogicalCount + " Threads)");
            if (aff.Supported)
            {
                cmbAffinity.Items.Add("เว้น 2 Threads ให้ระบบ");
                cmbAffinity.Items.Add("ใช้ 50% Cores");
                cmbAffinity.Items.Add("จำกัด " + aff.EconomyThreadCount + " Threads (ประหยัดสุด)");
            }
            else
            {
                cmbAffinity.Enabled = false;
            }
            cmbAffinity.SelectedIndex = 0;
            cmbAffinity.SelectedIndexChanged += delegate
            {
                if (cmbAffinity.SelectedIndex >= 0)
                    resourceSaver.Affinity = (AffinityPreset)cmbAffinity.SelectedIndex;
            };
            tabResource.Controls.Add(cmbAffinity);

            lblAutoMin = new Label();
            lblAutoMin.Text = "ย่อหน้าต่างที่ไม่ได้ใช้งาน:";
            lblAutoMin.Location = new Point(12, 126);
            lblAutoMin.AutoSize = true;
            tabResource.Controls.Add(lblAutoMin);

            cmbAutoMin = new ComboBox();
            cmbAutoMin.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbAutoMin.Location = new Point(176, 122);
            cmbAutoMin.Size = new Size(130, 26);
            cmbAutoMin.Items.Add("ปิด");
            cmbAutoMin.Items.Add("15 วิ");
            cmbAutoMin.Items.Add("30 วิ");
            cmbAutoMin.Items.Add("60 วิ");
            cmbAutoMin.SelectedIndex = 2; // 30 วิ
            cmbAutoMin.SelectedIndexChanged += delegate
            {
                int idx = cmbAutoMin.SelectedIndex;
                if (idx >= 0 && idx < AutoMinChoices.Length)
                    resourceSaver.AutoMinimizeSeconds = AutoMinChoices[idx];
            };
            tabResource.Controls.Add(cmbAutoMin);

            chkBoostFg = new CheckBox();
            chkBoostFg.Text = "คืนพลังเต็มเมื่อคลิกเข้าจอที่เล่นอยู่";
            chkBoostFg.Location = new Point(12, 154);
            chkBoostFg.AutoSize = true;
            chkBoostFg.Checked = true;
            chkBoostFg.CheckedChanged += delegate { resourceSaver.BoostForegroundWindow = chkBoostFg.Checked; };
            tabResource.Controls.Add(chkBoostFg);

            lblResourceStatus = new Label();
            lblResourceStatus.Location = new Point(12, 182);
            lblResourceStatus.Size = new Size(476, 76);
            lblResourceStatus.ForeColor = Color.DarkSlateGray;
            lblResourceStatus.Text = "กำลังเริ่มโหมดประหยัดทรัพยากร...";
            tabResource.Controls.Add(lblResourceStatus);

            btnEconomyXml = new Button();
            btnEconomyXml.Text = "ตั้งค่าประหยัดใน Roblox (30 FPS / กราฟิก 1)";
            btnEconomyXml.Location = new Point(12, 268);
            btnEconomyXml.Size = new Size(476, 34);
            btnEconomyXml.Click += delegate { ApplyEconomyXml(); };
            tabResource.Controls.Add(btnEconomyXml);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            int running = CountRoblox();
            if (running > 0)
            {
                int visible = AntiAfkEngine.FindRobloxWindows().Count;
                string hint = visible == 0
                    ? " (อาจเป็นโปรเซสพื้นหลัง / TrayMode ที่ไม่มีหน้าต่าง)"
                    : "";
                DialogResult r = MessageBox.Show(this,
                    "ตรวจพบ Roblox กำลังทำงานอยู่ " + running + " โปรเซส" + hint + "\n" +
                    "ต้องปิด Roblox ที่เปิดอยู่ก่อน โปรแกรมจึงจะเปิดหลายหน้าต่างได้\n\n" +
                    "ต้องการปิด Roblox ทั้งหมดตอนนี้เลยหรือไม่?\n\n" +
                    "Roblox is already running. It must be closed first. Close all Roblox processes now?",
                    "RobloxMulti", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r == DialogResult.Yes)
                {
                    KillAllRoblox(false);
                }
            }

            ActivateSingleton(false);
            antiAfk.Start();
            resourceSaver.Start();
            launcher.Start();
            UpdateUi(true);
            timer.Start();
        }

        // Create and hold the Roblox singleton objects strictly on the UI thread.
        void ActivateSingleton(bool userRequested)
        {
            if (robloxMutex == null)
            {
                try
                {
                    bool createdNew;
                    robloxMutex = new Mutex(true, RobloxMutexName, out createdNew);
                    mutexOwned = createdNew;
                    mutexError = null;
                }
                catch (Exception ex)
                {
                    robloxMutex = null;
                    mutexOwned = false;
                    mutexError = ex.Message;
                }
            }
            if (robloxMutex != null && !mutexOwned)
            {
                TryAcquireMutex();
            }

            if (robloxEvent == null)
            {
                try
                {
                    bool createdNew;
                    robloxEvent = new Mutex(true, RobloxEventName, out createdNew);
                    eventError = null;
                }
                catch (WaitHandleCannotBeOpenedException)
                {
                    robloxEvent = null;
                    eventError = "ROBLOX_singletonEvent ยังถูก Roblox ที่เปิดอยู่ใช้งาน";
                }
                catch (Exception ex)
                {
                    robloxEvent = null;
                    eventError = "ROBLOX_singletonEvent: " + ex.Message;
                }
            }

            if (userRequested && !IsActive && CountRoblox() > 0)
            {
                MessageBox.Show(this,
                    "ยังมี Roblox เปิดอยู่ กรุณาปิด Roblox ทั้งหมดก่อน (กดปุ่ม \"ปิด Roblox ทั้งหมด\")",
                    "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void TryAcquireMutex()
        {
            try
            {
                if (robloxMutex.WaitOne(0))
                {
                    mutexOwned = true;
                    mutexError = null;
                }
            }
            catch (AbandonedMutexException)
            {
                mutexOwned = true;
                mutexError = null;
            }
            catch (Exception ex)
            {
                mutexError = ex.Message;
            }
        }

        bool IsActive
        {
            get { return robloxMutex != null && mutexOwned && robloxEvent != null; }
        }

        void OnTick()
        {
            uiTickCount++;
            if (!IsActive) ActivateSingleton(false);
            UpdateUi((uiTickCount % 2) == 0);
        }

        void UpdateUi(bool refreshCount)
        {
            if (refreshCount)
            {
                cachedRobloxCount = CountRoblox();
                cachedVisibleWindows = cachedRobloxCount > 0 ? AntiAfkEngine.FindRobloxWindows().Count : 0;
            }
            int count = cachedRobloxCount;
            int visible = cachedVisibleWindows;
            bool active = IsActive;

            if (active)
            {
                lblStatus.Text = "● สถานะ: ทำงานอยู่ (Active)";
                lblStatus.ForeColor = Color.ForestGreen;
                lblDetail.Text = "เปิดเกม Roblox ได้หลายหน้าต่างแล้ว (จากตัวเปิดเกมในแอป เว็บ หรือแอป Roblox)\n" +
                                 "ห้ามปิดโปรแกรมนี้ระหว่างเล่น — ซ่อนไว้ที่ถาดระบบได้";
            }
            else
            {
                lblStatus.Text = "● สถานะ: ไม่สำเร็จ (Failed)";
                lblStatus.ForeColor = Color.Firebrick;
                if (count > 0 && visible == 0)
                {
                    lblDetail.Text = "พบ Roblox ทำงานเบื้องหลังแบบไม่มีหน้าต่าง (TrayMode) " + count + " โปรเซส\n" +
                                     "ยังถือสิทธิ์ ROBLOX_singletonEvent อยู่ — กด \"ปิด Roblox ทั้งหมด\" เพื่อเริ่มใช้งาน";
                }
                else
                {
                    string why;
                    if (mutexError != null)
                        why = "สร้าง ROBLOX_singletonMutex ไม่ได้: " + mutexError;
                    else if (eventError != null && (robloxMutex == null || mutexOwned))
                        why = eventError;
                    else
                        why = "Roblox ที่เปิดอยู่ก่อนหน้ายังถือสิทธิ์อยู่";
                    lblDetail.Text = why + "\nกรุณาปิด Roblox ทั้งหมด (โปรแกรมจะเปิดใช้งานเองอัตโนมัติ)";
                }
            }

            int headless = Math.Max(0, count - visible);
            lblCount.Text = headless > 0 && visible == 0
                ? "Roblox ที่กำลังเปิดอยู่: " + count + " โปรเซส (เบื้องหลัง/ไร้หน้าต่าง " + headless + ")"
                : "Roblox ที่กำลังเปิดอยู่: " + count + " หน้าต่าง";
            btnRetry.Enabled = !active;

            UpdateLauncherUi();
            UpdateAfkUi();
            UpdateResourceUi();
            UpdateTrayTooltip(active, count);
        }

        // ---------------------------- Accounts & Launcher UI ----------------------------
        void UpdateServerModeLabels()
        {
            if (rbVip.Checked)
            {
                lblServerInput.Text = "ลิงก์ VIP / Place ID:";
                lblJobId.Text = "LinkCode (ไม่บังคับ):";
            }
            else
            {
                lblServerInput.Text = "Place ID / ลิงก์เกม:";
                lblJobId.Text = "Job ID (ไม่บังคับ):";
            }
        }

        void LoadSavedAccounts()
        {
            string err;
            accounts = accountStore.Load(out err);
            RefreshAccountsList();
            if (!string.IsNullOrEmpty(err))
                lblLaunchStatus.Text = err;
            else if (accounts.Count > 0)
                lblLaunchStatus.Text = "โหลดบัญชีที่บันทึกไว้ " + accounts.Count + " บัญชี (เข้ารหัส DPAPI)";
        }

        void RefreshAccountsList()
        {
            loadingAccountsList = true;
            try
            {
                lstAccounts.Items.Clear();
                foreach (RobloxAccount acc in accounts)
                {
                    int idx = lstAccounts.Items.Add(acc.DisplayLabel());
                    lstAccounts.SetItemChecked(idx, acc.Checked);
                }
            }
            finally
            {
                loadingAccountsList = false;
            }
        }

        void OnAccountItemCheck(object sender, ItemCheckEventArgs e)
        {
            if (loadingAccountsList) return;
            if (e.Index >= 0 && e.Index < accounts.Count)
            {
                accounts[e.Index].Checked = (e.NewValue == CheckState.Checked);
                string err;
                accountStore.Save(accounts, out err);
            }
        }

        void OnLoginEdgeClick()
        {
            string edge = EdgeLoginSession.FindEdgeExecutable();
            if (string.IsNullOrEmpty(edge))
            {
                MessageBox.Show(this,
                    "ไม่พบ Microsoft Edge (msedge.exe) บนเครื่องนี้\nกรุณาใช้ปุ่ม \"+ ใส่ Cookie\" แทน",
                    "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using (Form waitDlg = new Form())
            using (ManualResetEvent cancelEv = new ManualResetEvent(false))
            {
                waitDlg.Text = "ล็อกอิน Roblox (Edge)";
                waitDlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                waitDlg.MaximizeBox = false;
                waitDlg.MinimizeBox = false;
                waitDlg.StartPosition = FormStartPosition.CenterParent;
                waitDlg.ClientSize = new Size(380, 130);
                waitDlg.Font = Font;

                Label lbl = new Label();
                lbl.Location = new Point(16, 16);
                lbl.Size = new Size(348, 56);
                lbl.Text = "กำลังเปิดหน้าต่าง Edge สำหรับล็อกอิน Roblox...\n(รองรับ CAPTCHA / 2FA / QR Code)";
                waitDlg.Controls.Add(lbl);

                Button btnCancel = new Button();
                btnCancel.Text = "ยกเลิก";
                btnCancel.Location = new Point(140, 82);
                btnCancel.Size = new Size(100, 32);
                btnCancel.Click += delegate
                {
                    cancelEv.Set();
                    waitDlg.DialogResult = DialogResult.Cancel;
                    waitDlg.Close();
                };
                waitDlg.Controls.Add(btnCancel);

                RobloxAccount captured = null;
                string loginErr = null;
                bool completed = false;

                waitDlg.FormClosing += delegate { cancelEv.Set(); };
                waitDlg.Shown += delegate
                {
                    Thread t = new Thread(delegate()
                    {
                        RobloxAccount acc;
                        string err;
                        bool ok = EdgeLoginSession.RunInteractiveLogin(
                            cancelEv,
                            delegate(string msg)
                            {
                                try
                                {
                                    if (waitDlg.IsHandleCreated && !waitDlg.IsDisposed)
                                        waitDlg.BeginInvoke(new MethodInvoker(delegate { lbl.Text = msg; }));
                                }
                                catch { }
                            },
                            out acc,
                            out err);
                        captured = acc;
                        loginErr = err;
                        completed = true;
                        try
                        {
                            if (waitDlg.IsHandleCreated && !waitDlg.IsDisposed)
                            {
                                waitDlg.BeginInvoke(new MethodInvoker(delegate
                                {
                                    waitDlg.DialogResult = ok ? DialogResult.OK : DialogResult.Cancel;
                                    waitDlg.Close();
                                }));
                            }
                        }
                        catch { }
                    });
                    t.IsBackground = true;
                    t.Start();
                };

                DialogResult res = waitDlg.ShowDialog(this);
                if (res == DialogResult.OK && captured != null)
                {
                    AccountStore.UpsertAccount(accounts, captured);
                    string saveErr;
                    accountStore.Save(accounts, out saveErr);
                    RefreshAccountsList();
                    lblLaunchStatus.Text = "เพิ่มบัญชีแล้ว: " + captured.DisplayLabel() +
                        (saveErr != null ? " (" + saveErr + ")" : "");
                }
                else if (completed && !string.IsNullOrEmpty(loginErr) && !cancelEv.WaitOne(0))
                {
                    MessageBox.Show(this, loginErr, "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        void OnImportCookieClick()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "นำเข้า Cookie (.ROBLOSECURITY)";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(430, 178);
                dlg.Font = Font;

                Label lbl = new Label();
                lbl.Location = new Point(14, 12);
                lbl.Size = new Size(402, 40);
                lbl.Text = "วางค่า Cookie (.ROBLOSECURITY) ด้านล่าง (จะถูกเข้ารหัส DPAPI เก็บไว้ในเครื่องนี้เท่านั้น):";
                dlg.Controls.Add(lbl);

                TextBox txt = new TextBox();
                txt.Location = new Point(14, 56);
                txt.Size = new Size(402, 26);
                txt.UseSystemPasswordChar = true;
                dlg.Controls.Add(txt);

                CheckBox chkShow = new CheckBox();
                chkShow.Text = "แสดงตัวอักษร Cookie";
                chkShow.Location = new Point(14, 88);
                chkShow.AutoSize = true;
                chkShow.CheckedChanged += delegate { txt.UseSystemPasswordChar = !chkShow.Checked; };
                dlg.Controls.Add(chkShow);

                Label lblNote = new Label();
                lblNote.Location = new Point(14, 114);
                lblNote.Size = new Size(210, 22);
                lblNote.ForeColor = Color.DimGray;
                lblNote.Text = "";
                dlg.Controls.Add(lblNote);

                Button btnOk = new Button();
                btnOk.Text = "ตรวจสอบและบันทึก";
                btnOk.Location = new Point(226, 134);
                btnOk.Size = new Size(118, 32);
                dlg.Controls.Add(btnOk);

                Button btnCancel = new Button();
                btnCancel.Text = "ยกเลิก";
                btnCancel.Location = new Point(350, 134);
                btnCancel.Size = new Size(66, 32);
                btnCancel.Click += delegate { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
                dlg.Controls.Add(btnCancel);

                RobloxAccount validated = null;
                btnOk.Click += delegate
                {
                    string raw = txt.Text;
                    if (string.IsNullOrEmpty((raw ?? "").Trim()))
                    {
                        MessageBox.Show(dlg, "กรุณาวางค่า Cookie ก่อน", "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    btnOk.Enabled = false;
                    lblNote.Text = "กำลังตรวจสอบกับ Roblox...";
                    Thread t = new Thread(delegate()
                    {
                        RobloxAccount acc;
                        string err;
                        bool ok = RobloxHttp.ValidateCookie(raw, out acc, out err);
                        try
                        {
                            if (dlg.IsHandleCreated && !dlg.IsDisposed)
                            {
                                dlg.BeginInvoke(new MethodInvoker(delegate
                                {
                                    btnOk.Enabled = true;
                                    lblNote.Text = "";
                                    if (ok)
                                    {
                                        validated = acc;
                                        dlg.DialogResult = DialogResult.OK;
                                        dlg.Close();
                                    }
                                    else
                                    {
                                        MessageBox.Show(dlg, err, "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                    }
                                }));
                            }
                        }
                        catch { }
                    });
                    t.IsBackground = true;
                    t.Start();
                };

                if (dlg.ShowDialog(this) == DialogResult.OK && validated != null)
                {
                    AccountStore.UpsertAccount(accounts, validated);
                    string saveErr;
                    accountStore.Save(accounts, out saveErr);
                    RefreshAccountsList();
                    lblLaunchStatus.Text = "เพิ่มบัญชีแล้ว: " + validated.DisplayLabel() +
                        (saveErr != null ? " (" + saveErr + ")" : "");
                }
            }
        }

        void OnRemoveSelectedAccount()
        {
            int idx = lstAccounts.SelectedIndex;
            if (idx < 0 || idx >= accounts.Count)
            {
                MessageBox.Show(this, "กรุณาคลิกเลือกแถวบัญชีที่ต้องการลบก่อน", "RobloxMulti",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            RobloxAccount target = accounts[idx];
            DialogResult r = MessageBox.Show(this,
                "ต้องการลบบัญชี \"" + target.DisplayLabel() + "\" ออกจากรายการหรือไม่?",
                "RobloxMulti", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;

            accounts.RemoveAt(idx);
            string err;
            accountStore.Save(accounts, out err);
            RefreshAccountsList();
            lblLaunchStatus.Text = "ลบบัญชี " + target.DisplayLabel() + " แล้ว";
        }

        void OnValidateAllAccounts()
        {
            if (accounts.Count == 0)
            {
                MessageBox.Show(this, "ยังไม่มีบัญชีที่บันทึกไว้", "RobloxMulti",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            btnRefreshAccounts.Enabled = false;
            lblLaunchStatus.Text = "กำลังตรวจสอบสถานะบัญชีทั้งหมด (" + accounts.Count + ")...";
            List<RobloxAccount> copy = new List<RobloxAccount>(accounts);
            Thread t = new Thread(delegate()
            {
                int okCount = 0;
                List<string> expired = new List<string>();
                foreach (RobloxAccount a in copy)
                {
                    RobloxAccount fresh;
                    string err;
                    if (RobloxHttp.ValidateCookie(a.Cookie, out fresh, out err))
                    {
                        a.Username = fresh.Username;
                        a.DisplayName = fresh.DisplayName;
                        a.LastValidatedUtcTicks = fresh.LastValidatedUtcTicks;
                        okCount++;
                    }
                    else
                    {
                        expired.Add(a.DisplayLabel());
                    }
                }
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                    {
                        BeginInvoke(new MethodInvoker(delegate
                        {
                            btnRefreshAccounts.Enabled = true;
                            string saveErr;
                            accountStore.Save(accounts, out saveErr);
                            RefreshAccountsList();
                            lblLaunchStatus.Text = expired.Count == 0
                                ? "บัญชีทั้งหมดใช้งานได้ปกติ (" + okCount + "/" + copy.Count + ")"
                                : "ใช้งานได้ " + okCount + "/" + copy.Count + " • หมดอายุ: " + string.Join(", ", expired.ToArray());
                        }));
                    }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void OnLaunchSelectedAccounts()
        {
            List<RobloxAccount> selected = new List<RobloxAccount>();
            for (int i = 0; i < lstAccounts.Items.Count && i < accounts.Count; i++)
            {
                if (lstAccounts.GetItemChecked(i)) selected.Add(accounts[i]);
            }
            if (selected.Count == 0)
            {
                MessageBox.Show(this, "กรุณาติ๊กเลือกบัญชีอย่างน้อย 1 บัญชี", "RobloxMulti",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            LaunchTargetSpec spec;
            string parseErr;
            if (!RobloxServerResolver.ParseTargetInput(rbVip.Checked, txtServerInput.Text, txtJobId.Text, out spec, out parseErr))
            {
                MessageBox.Show(this, parseErr, "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!IsActive)
            {
                DialogResult r = MessageBox.Show(this,
                    "สถานะ Multi-Instance ยังไม่พร้อม (Failed) — หากมี Roblox เดิมหรือโหมด TrayMode ค้างอยู่ อาจเปิดได้เพียงจอเดียว\n\n" +
                    "แนะนำให้กด \"ปิด Roblox ทั้งหมด\" ก่อน ต้องการดำเนินการเปิดต่อหรือไม่?",
                    "RobloxMulti", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r != DialogResult.Yes) return;
            }

            launcher.EnqueueLaunch(selected, spec);
            UpdateLauncherUi();
        }

        void UpdateLauncherUi()
        {
            if (launcher == null) return;
            string st = launcher.Status;
            lblLaunchStatus.Text = st;
            lblLaunchStatus.ForeColor = st.IndexOf("ไม่สำเร็จ") >= 0 || st.IndexOf("หมดอายุ") >= 0 ||
                st.IndexOf("Challenge") >= 0 || st.IndexOf("หยุด") >= 0 || st.IndexOf("ไม่มีสิทธิ์") >= 0
                ? Color.Firebrick : Color.DarkSlateGray;
        }

        // ---------------------------- Tray, Resource & AFK UI ----------------------------
        void UpdateTrayTooltip(bool active, int count)
        {
            string tip = "RobloxMulti - " + (active ? "ทำงานอยู่" : "ไม่สำเร็จ") +
                         " | AFK:" + (antiAfk != null && antiAfk.Enabled ? "ON" : "OFF") +
                         " | SAV:" + (resourceSaver != null && resourceSaver.Enabled ? "ON" : "OFF") +
                         " | " + count;
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            tray.Text = tip;
        }

        void UpdateResourceUi()
        {
            if (resourceSaver == null) return;
            ResourceSnapshot snap = resourceSaver.Snapshot;
            if (snap == null) return;

            lblRamStatus.Text = snap.RamStatus;
            lblRamStatus.ForeColor = snap.RamStatus.IndexOf("ล้มเหลว") >= 0 || snap.RamStatus.IndexOf("ข้อผิดพลาด") >= 0
                ? Color.Firebrick : Color.DarkSlateGray;

            lblResourceStatus.Text = snap.ResourceStatus;
            if (snap.ResourceStatus.IndexOf("Admin") >= 0 || snap.ResourceStatus.IndexOf("ข้อผิดพลาด") >= 0)
                lblResourceStatus.ForeColor = Color.Firebrick;
            else if (resourceSaver.Enabled)
                lblResourceStatus.ForeColor = Color.DarkSlateGray;
            else
                lblResourceStatus.ForeColor = Color.DimGray;

            if (!snap.EcoQoSSupported && chkEcoQoS.Enabled)
            {
                chkEcoQoS.Enabled = false;
                chkEcoQoS.Text = "โหมดประหยัดไฟ CPU (EcoQoS — Windows รุ่นนี้ไม่รองรับ)";
            }
        }

        void SetResourceEnabled(bool value)
        {
            if (syncingResourceToggle) return;
            syncingResourceToggle = true;
            try
            {
                if (chkResourceEnabled.Checked != value) chkResourceEnabled.Checked = value;
                if (trayResourceToggle.Checked != value) trayResourceToggle.Checked = value;
                if (resourceSaver != null) resourceSaver.Enabled = value;
                lblResourceStatus.Text = value ? "กำลังเปิดโหมดประหยัดทรัพยากร..." : "ปิดอยู่ (กำลังคืนค่าปกติ...)";
                lblResourceStatus.ForeColor = value ? Color.DarkSlateGray : Color.DimGray;
                UpdateTrayTooltip(IsActive, cachedRobloxCount);
            }
            finally
            {
                syncingResourceToggle = false;
            }
        }

        void TriggerTrimRamNow()
        {
            if (resourceSaver == null) return;
            resourceSaver.TrimRamNow();
            lblRamStatus.Text = "กำลังล้าง RAM...";
            lblRamStatus.ForeColor = Color.DarkSlateGray;
        }

        void ApplyEconomyXml()
        {
            int running = CountRoblox();
            if (running > 0)
            {
                MessageBox.Show(this,
                    "พบ Roblox กำลังเปิดอยู่ " + running + " หน้าต่าง\nกรุณาปิด Roblox ทั้งหมดก่อนตั้งค่า (Roblox จะเขียนทับไฟล์ตั้งค่าเมื่อปิดเกม)",
                    "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            DialogResult r = MessageBox.Show(this,
                "ต้องการตั้งค่าไฟล์ GlobalBasicSettings_13.xml ของ Roblox เป็น\n" +
                "• จำกัดเฟรมเรต: 30 FPS (FramerateCap = 30)\n" +
                "• คุณภาพกราฟิก: ระดับ 1 (SavedQualityLevel = 1)\n\n" +
                "(ระบบจะสำรองไฟล์เดิมเป็น .bak ไว้ให้ และมีผลกับทุกหน้าต่าง Roblox ที่เปิดใหม่)\nดำเนินการต่อหรือไม่?",
                "RobloxMulti", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;

            string msg;
            bool ok = ResourceSaverEngine.ApplyEconomyGameSettings(out msg);
            MessageBox.Show(this, msg, "RobloxMulti", MessageBoxButtons.OK,
                ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        void UpdateAfkUi()
        {
            if (antiAfk == null) return;
            string st = antiAfk.Status;
            lblAfkStatus.Text = st;
            if (st.IndexOf("ถูกล็อก") >= 0 || st.IndexOf("ข้อผิดพลาด") >= 0 ||
                st.IndexOf("ล้มเหลว") >= 0 || st.IndexOf("Admin") >= 0)
            {
                lblAfkStatus.ForeColor = Color.Firebrick;
            }
            else if (antiAfk.Enabled)
            {
                lblAfkStatus.ForeColor = Color.DarkSlateGray;
            }
            else
            {
                lblAfkStatus.ForeColor = Color.DimGray;
            }

            bool busy = antiAfk.CycleRunning;
            btnNudgeNow.Enabled = !busy;
            trayNudgeNow.Enabled = !busy;
        }

        void SetAfkEnabled(bool value)
        {
            if (syncingAfkToggle) return;
            syncingAfkToggle = true;
            try
            {
                if (chkAfkEnabled.Checked != value) chkAfkEnabled.Checked = value;
                if (trayAfkToggle.Checked != value) trayAfkToggle.Checked = value;
                if (antiAfk != null) antiAfk.Enabled = value;
                lblAfkStatus.Text = value ? "กำลังเปิดใช้งาน Anti-AFK..." : "ปิดอยู่ (Anti-AFK disabled)";
                lblAfkStatus.ForeColor = value ? Color.DarkSlateGray : Color.DimGray;
                UpdateTrayTooltip(IsActive, cachedRobloxCount);
            }
            finally
            {
                syncingAfkToggle = false;
            }
        }

        void TriggerNudgeNow()
        {
            if (antiAfk == null) return;
            antiAfk.NudgeNow();
            lblAfkStatus.Text = "กำลังเตรียมขยับ Roblox...";
            lblAfkStatus.ForeColor = Color.DarkSlateGray;
        }

        static int CountRoblox()
        {
            Process[] ps = null;
            try
            {
                ps = Process.GetProcessesByName(RobloxProcessName);
                return ps.Length;
            }
            catch
            {
                return 0;
            }
            finally
            {
                if (ps != null) foreach (Process p in ps) p.Dispose();
            }
        }

        void KillAllRoblox(bool confirm)
        {
            Process[] ps = Process.GetProcessesByName(RobloxProcessName);
            if (ps.Length == 0)
            {
                if (confirm)
                    MessageBox.Show(this, "ไม่มี Roblox เปิดอยู่", "RobloxMulti",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (confirm)
            {
                DialogResult r = MessageBox.Show(this,
                    "ต้องการปิด Roblox ทั้งหมด " + ps.Length + " โปรเซสหรือไม่?",
                    "RobloxMulti", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes)
                {
                    foreach (Process p in ps) p.Dispose();
                    return;
                }
            }

            // Stop Auto-Rejoin before killing so user-closed sessions do not respawn.
            if (launcher != null) launcher.StopAllSessions();

            int failed = 0;
            foreach (Process p in ps)
            {
                try
                {
                    p.Kill();
                    p.WaitForExit(3000);
                }
                catch
                {
                    failed++;
                }
                finally
                {
                    p.Dispose();
                }
            }
            if (failed > 0)
            {
                MessageBox.Show(this, "ปิดไม่สำเร็จ " + failed + " โปรเซส (ลองเปิดโปรแกรมแบบ Run as administrator)",
                    "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            if (!IsActive) ActivateSingleton(false);
            UpdateUi(true);
        }

        void HideToTray()
        {
            Hide();
            if (!balloonShown)
            {
                balloonShown = true;
                tray.ShowBalloonTip(3000, "RobloxMulti",
                    "โปรแกรมยังทำงานอยู่ที่ถาดระบบ ดับเบิลคลิกเพื่อเปิดหน้าต่าง", ToolTipIcon.Info);
            }
        }

        void ShowFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            UpdateUi(true);
        }

        void ExitApp()
        {
            reallyExit = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!reallyExit && e.CloseReason == CloseReason.UserClosing)
            {
                // The X button hides to tray; use "ออก" to really exit.
                e.Cancel = true;
                HideToTray();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            if (launcher != null)
            {
                launcher.Dispose();
                launcher = null;
            }
            if (resourceSaver != null)
            {
                resourceSaver.Dispose();
                resourceSaver = null;
            }
            if (antiAfk != null)
            {
                antiAfk.Dispose();
                antiAfk = null;
            }
            ReleaseAll();
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosed(e);
        }

        void ReleaseAll()
        {
            if (robloxMutex != null)
            {
                if (mutexOwned)
                {
                    try { robloxMutex.ReleaseMutex(); } catch { }
                }
                try { robloxMutex.Dispose(); } catch { }
                robloxMutex = null;
                mutexOwned = false;
            }
            if (robloxEvent != null)
            {
                try { robloxEvent.ReleaseMutex(); } catch { }
                try { robloxEvent.Dispose(); } catch { }
                robloxEvent = null;
            }
        }

        static Icon CreateAppIcon()
        {
            try
            {
                using (Bitmap bmp = new Bitmap(32, 32))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.Clear(Color.Transparent);
                        using (SolidBrush back = new SolidBrush(Color.FromArgb(40, 40, 40)))
                        using (SolidBrush front = new SolidBrush(Color.FromArgb(0, 162, 255)))
                        {
                            g.FillRectangle(back, 3, 3, 18, 18);
                            g.FillRectangle(front, 11, 11, 18, 18);
                        }
                    }
                    return Icon.FromHandle(bmp.GetHicon());
                }
            }
            catch
            {
                return SystemIcons.Application;
            }
        }
    }
}
