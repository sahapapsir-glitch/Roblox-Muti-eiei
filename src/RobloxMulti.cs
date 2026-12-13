// RobloxMulti - Windows 11 Dark Dashboard (Multi-Instance, Quick Sign-In/Edge Login, Presets, Window Grid, VIP/Normal Launcher, Auto-Rejoin, Anti-AFK, RAM & PC Resource Saver)
// C# 5 compatible (builds with .NET Framework csc.exe v4.0.30319). Zero NuGet, zero CS1690 public primitive fields.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("RobloxMulti")]
[assembly: System.Reflection.AssemblyProduct("RobloxMulti")]
[assembly: System.Reflection.AssemblyVersion("1.7.0.0")]

namespace RobloxMulti
{
    static class Program
    {
        const string SelfMutexName = "Local\\RobloxMulti_Tool_SingleInstance_8F3A2C";

        [STAThread]
        static void Main(string[] args)
        {
            RobloxHttp.EnsureTls12();

            bool startInTrayArg = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = (args[i] ?? "").Trim();
                    if (string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "/tray", StringComparison.OrdinalIgnoreCase))
                    {
                        startInTrayArg = true;
                        break;
                    }
                }
            }

            bool createdNew;
            Mutex self = new Mutex(true, SelfMutexName, out createdNew);
            if (!createdNew)
            {
                if (!startInTrayArg)
                {
                    MessageBox.Show(
                        "RobloxMulti กำลังทำงานอยู่แล้ว (ดูที่ไอคอนในถาดระบบมุมขวาล่าง)\n\nRobloxMulti is already running (check the system tray).",
                        "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                self.Dispose();
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                Application.Run(new MainForm(startInTrayArg));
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
        static readonly int[] ArrangeColChoices = new int[] { 0, 2, 3, 4 };
        static readonly int[] FreezeThresholdChoices = new int[] { 30, 45, 60, 90 };

        readonly AccountStore accountStore = new AccountStore();
        readonly GamePresetStore presetStore = new GamePresetStore();
        readonly FreezeDetector freezeDetector = new FreezeDetector();
        List<RobloxAccount> accounts = new List<RobloxAccount>();

        AntiAfkEngine antiAfk;
        ResourceSaverEngine resourceSaver;
        RobloxLauncherEngine launcher;
        WebhookNotifier webhookNotifier;

        // Top Header & Status Strip
        DoubleBufferedPanel pnlHeader;
        PictureBox picAppIcon;
        Label lblTitle;
        Label lblSub;
        PillBadge pillStatus;
        PillBadge pillScreens;
        PillBadge pillRam;
        DarkButton btnKill;
        DarkButton btnHide;
        DarkButton btnExit;

        DoubleBufferedPanel pnlSidebar;
        SidebarButton navLaunch;
        SidebarButton navAfk;
        SidebarButton navRam;
        SidebarButton navResource;
        SidebarButton navWindowSettings;
        SidebarButton navCloud;
        DarkButton btnSidebarUpdate;
        Label lblSidebarHint;

        DarkCard cardInstanceStatus;
        Label lblDetail;
        DarkButton btnRetry;

        DoubleBufferedPanel pnlPages;
        DoubleBufferedPanel pageLaunch;
        DoubleBufferedPanel pageAfk;
        DoubleBufferedPanel pageRam;
        DoubleBufferedPanel pageResource;
        DoubleBufferedPanel pageWindowSettings;
        DoubleBufferedPanel pageCloud;

        // Page 1: Accounts & Launcher
        DarkCard cardAccounts;
        Label lblAccountsTitle;
        DarkButton btnAccountSecrets;
        DarkButton btnSelectAll;
        DarkButton btnDeselectAll;
        DarkButton btnQuickSignIn;
        DarkButton btnLoginEdge;
        DarkButton btnImportCookie;
        DarkButton btnRefreshAccounts;
        DarkButton btnRemoveAccount;
        DarkTextBox txtAccountSearch;
        DarkComboBox cmbAccountTagFilter;
        DarkButton btnBulkImport;
        DarkAccountListBox lstAccounts;
        ContextMenuStrip accountContextMenu;

        DarkCard cardLaunch;
        Label lblPreset;
        DarkComboBox cmbPreset;
        DarkButton btnLaunchPreset;
        DarkButton btnSavePreset;
        DarkButton btnEditPreset;
        DarkButton btnDeletePreset;
        RadioButton rbNormal;
        RadioButton rbVip;
        CheckBox chkAutoRejoin;
        Label lblServerInput;
        DarkTextBox txtServerInput;
        Label lblJobId;
        DarkTextBox txtJobId;
        Label lblStagger;
        DarkComboBox cmbStagger;
        Label lblLaunchStatus;
        DarkButton btnLaunchSelected;
        DarkButton btnStopQueue;

        // Page 2: Anti-AFK
        DarkCard cardAfkSettings;
        Label lblAfkTitle;
        CheckBox chkAfkEnabled;
        Label lblInterval;
        DarkComboBox cmbInterval;
        CheckBox chkIncludeMin;
        CheckBox chkKeepAwake;
        DarkCard cardAfkStatus;
        Label lblAfkStatusTitle;
        Label lblAfkStatus;
        DarkButton btnNudgeNow;

        // Page 3: RAM Control
        DarkCard cardRamSettings;
        Label lblRamTitle;
        Label lblRamMode;
        DarkComboBox cmbRamMode;
        CheckBox chkSkipFgRam;
        DarkCard cardRamStatus;
        Label lblRamStatusTitle;
        Label lblRamStatus;
        Label lblRamNote;
        DarkButton btnTrimRamNow;

        // Page 4: PC Resource Saver
        DarkCard cardResSettings;
        CheckBox chkResourceEnabled;
        Label lblCpuPriority;
        DarkComboBox cmbCpuPriority;
        CheckBox chkEcoQoS;
        Label lblAffinity;
        DarkComboBox cmbAffinity;
        Label lblAutoMin;
        DarkComboBox cmbAutoMin;
        CheckBox chkBoostFg;
        DarkCard cardResStatus;
        Label lblResStatusTitle;
        Label lblResourceStatus;
        DarkButton btnEconomyXml;

        // Page 5: Window Arrange & App Settings
        DarkCard cardWindows;
        Label lblWindowsTitle;
        Label lblArrangeCols;
        DarkComboBox cmbArrangeCols;
        Label lblArrangeMonitor;
        DarkComboBox cmbArrangeMonitor;
        CheckBox chkRenameWindows;
        CheckBox chkAutoArrange;
        DarkButton btnArrangeGrid;
        DarkButton btnArrangeCascade;
        DarkButton btnRestoreAll;
        Label lblWindowsStatus;

        DarkCard cardAppSettings;
        Label lblAppSettingsTitle;
        CheckBox chkStartWithWindows;
        CheckBox chkStartMinimizedToTray;
        CheckBox chkFreezeDetect;
        Label lblFreezeThreshold;
        DarkComboBox cmbFreezeThreshold;
        DarkButton btnWebhookSettings;
        Label lblWebhookStatus;
        DarkButton btnCheckUpdate;
        Label lblUpdateStatus;
        Label lblSettingsNote;

        // Page 6: Cloud Account & Vault Sync
        DarkCard cardCloudAuth;
        Label lblCloudTitle;
        Label lblCloudServer;
        DarkTextBox txtCloudServer;
        DarkButton btnOpenWebVault;
        Panel pnlCloudLoggedOut;
        Label lblCloudUser;
        DarkTextBox txtCloudUser;
        Label lblCloudPass;
        DarkTextBox txtCloudPass;
        CheckBox chkCloudRemember;
        Label lblCloudE2eeHint;
        DarkButton btnCloudLogin;
        DarkButton btnCloudRegister;
        Label lblCloudAuthHint;
        Panel pnlCloudLoggedIn;
        Label lblCloudAccountInfo;
        DarkButton btnCloudLogout;
        Label lblCloudSyncDetail;
        CheckBox chkCloudAutoSync;
        DarkButton btnCloudSyncNow;
        DarkButton btnCloudPush;
        DarkButton btnCloudPull;
        DarkButton btnCloudChangePass;
        DarkButton btnCloudRevokeOthers;

        DarkCard cardCloudPortable;
        Label lblPortableTitle;
        Label lblPortableDesc;
        DarkButton btnAddSecretAccount;
        DarkButton btnExportVaultFile;
        DarkButton btnImportVaultFile;
        Label lblCloudStatusLog;

        ToolTip tip;
        NotifyIcon tray;
        ToolStripMenuItem trayPresetsMenu;
        ToolStripMenuItem trayArrangeMenu;
        ToolStripMenuItem trayAfkToggle;
        ToolStripMenuItem trayNudgeNow;
        ToolStripMenuItem trayResourceToggle;
        ToolStripMenuItem trayTrimRamNow;
        ToolStripMenuItem trayCheckUpdate;
        System.Windows.Forms.Timer timer;
        System.Windows.Forms.Timer cloudAutoSyncTimer;
        System.Windows.Forms.Timer hourlySummaryTimer;

        bool suppressInitialShow;
        bool enginesStarted;
        bool loadingSettings;
        bool refreshingTagFilter;
        int currentPageIndex;
        int lastHandledBatchCount;
        bool autoArrangePending;
        List<int> autoArrangeTargetPids;
        DateTime autoArrangeDeadlineUtc;
        bool updateBusy;
        UpdateCheckResult lastUpdateResult;
        CloudSession cloudSession;
        bool cloudBusy;
        bool cloudRememberSession;
        bool reallyExit;
        bool balloonShown;
        bool syncingAfkToggle;
        bool syncingResourceToggle;
        int uiTickCount;
        int cachedRobloxCount;
        int cachedVisibleWindows;
        int monitorProbeBusy;
        volatile Dictionary<long, AccountRuntimeMetrics> latestAccountMetrics = new Dictionary<long, AccountRuntimeMetrics>();
        string lastSeenLauncherStatus;
        bool showingSelectedAccountNote;
        Icon appIcon;

        public MainForm(bool startInTrayArg)
        {
            AppSettings loadedSettings = AppSettings.Load();
            this.suppressInitialShow = startInTrayArg || loadedSettings.StartMinimizedToTray;

            Text = "RobloxMulti v1.7.0 — คุมรายบัญชี • กันเกมค้าง • แจ้งเตือน • กลุ่มบัญชี • Cloud Vault • Anti-AFK";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(780, 604);
            BackColor = DarkTheme.Bg;
            ForeColor = DarkTheme.Text;
            Font = new Font("Leelawadee UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Font;
            DoubleBuffered = true;

            Point savedLoc;
            if (loadedSettings.TryGetWindowLocation(Size, out savedLoc))
            {
                StartPosition = FormStartPosition.Manual;
                Location = savedLoc;
            }

            appIcon = CreateAppIcon();
            Icon = appIcon;

            tip = CreateDarkToolTip();

            antiAfk = new AntiAfkEngine();
            resourceSaver = new ResourceSaverEngine(antiAfk);
            launcher = new RobloxLauncherEngine();
            launcher.AlertRaised += OnLauncherAlert;
            webhookNotifier = new WebhookNotifier(WebhookConfigStore.Load());

            loadingSettings = true;
            try
            {
                BuildHeader();
                BuildSidebar();
                BuildStatusStrip();
                BuildPages();
                BuildTray();
                ApplyLoadedSettings(loadedSettings);
                LoadSavedAccounts();
                LoadSavedPresets();
                cloudSession = CloudSessionStore.Load();
                if (cloudSession != null)
                {
                    cloudRememberSession = true;
                    if (string.IsNullOrEmpty(txtCloudServer.Text) && !string.IsNullOrEmpty(cloudSession.ServerUrl))
                        txtCloudServer.Text = cloudSession.ServerUrl;
                }
                UpdateCloudUiState();
                UpdateWebhookStatusUi();
            }
            finally
            {
                loadingSettings = false;
            }

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 1000;
            timer.Tick += delegate { OnTick(); };

            cloudAutoSyncTimer = new System.Windows.Forms.Timer();
            cloudAutoSyncTimer.Interval = 3500;
            cloudAutoSyncTimer.Tick += delegate
            {
                cloudAutoSyncTimer.Stop();
                TriggerAutoCloudPushIfEnabled();
            };

            hourlySummaryTimer = new System.Windows.Forms.Timer();
            hourlySummaryTimer.Interval = 3600000;
            hourlySummaryTimer.Tick += delegate { OnHourlySummaryTick(); };
        }

        void ApplyLoadedSettings(AppSettings s)
        {
            if (s == null) return;

            // General / Startup
            bool runEnabled = StartupManager.IsEnabled();
            if (runEnabled) StartupManager.RefreshPathIfEnabled();
            s.StartWithWindows = runEnabled;
            chkStartWithWindows.Checked = runEnabled;
            chkStartMinimizedToTray.Checked = s.StartMinimizedToTray;

            // Anti-AFK
            chkAfkEnabled.Checked = s.AfkEnabled;
            trayAfkToggle.Checked = s.AfkEnabled;
            antiAfk.Enabled = s.AfkEnabled;

            int intervalIdx = AppSettings.IndexOfChoice(IntervalChoices, s.AfkIntervalMinutes, 1);
            cmbInterval.SelectedIndex = intervalIdx;
            antiAfk.IntervalMinutes = IntervalChoices[intervalIdx];

            chkIncludeMin.Checked = s.AfkIncludeMinimized;
            antiAfk.IncludeMinimized = s.AfkIncludeMinimized;

            chkKeepAwake.Checked = s.AfkPreventSleep;
            antiAfk.KeepAwake = s.AfkPreventSleep;

            // RAM
            int ramIdx = AppSettings.SafeIndex(s.RamMode, cmbRamMode.Items.Count, (int)RamMode.Cap1536MB);
            cmbRamMode.SelectedIndex = ramIdx;
            resourceSaver.RamMode = (RamMode)ramIdx;

            chkSkipFgRam.Checked = s.RamSkipForeground;
            resourceSaver.SkipForegroundRam = s.RamSkipForeground;

            // Resource Saver
            chkResourceEnabled.Checked = s.ResourceSaverEnabled;
            trayResourceToggle.Checked = s.ResourceSaverEnabled;
            resourceSaver.Enabled = s.ResourceSaverEnabled;

            int cpuIdx = AppSettings.SafeIndex(s.CpuPriority, cmbCpuPriority.Items.Count, (int)CpuPriorityPreset.BelowNormal);
            cmbCpuPriority.SelectedIndex = cpuIdx;
            resourceSaver.CpuPriority = (CpuPriorityPreset)cpuIdx;

            chkEcoQoS.Checked = s.EcoQoS;
            resourceSaver.EcoQoS = s.EcoQoS;

            int affIdx = AppSettings.SafeIndex(s.Affinity, cmbAffinity.Items.Count, 0);
            cmbAffinity.SelectedIndex = affIdx;
            resourceSaver.Affinity = (AffinityPreset)affIdx;

            int autoMinIdx = AppSettings.IndexOfChoice(AutoMinChoices, s.AutoMinimizeSeconds, 2);
            cmbAutoMin.SelectedIndex = autoMinIdx;
            resourceSaver.AutoMinimizeSeconds = AutoMinChoices[autoMinIdx];

            chkBoostFg.Checked = s.BoostActiveWindow;
            resourceSaver.BoostForegroundWindow = s.BoostActiveWindow;

            // Launcher
            rbVip.Checked = s.LaunchVipMode;
            rbNormal.Checked = !s.LaunchVipMode;
            UpdateServerModeLabels();
            if (s.LaunchVipMode)
            {
                txtServerInput.Text = s.LastVipLink ?? "";
                txtJobId.Text = s.LastVipLinkCode ?? "";
            }
            else
            {
                txtServerInput.Text = s.LastGameInput ?? "";
                txtJobId.Text = s.LastJobId ?? "";
            }

            int delayIdx = AppSettings.IndexOfChoice(StaggerChoices, s.LaunchDelaySeconds, 1);
            cmbStagger.SelectedIndex = delayIdx;
            launcher.StaggerSeconds = StaggerChoices[delayIdx];

            chkAutoRejoin.Checked = s.AutoRejoin;
            launcher.AutoRejoin = s.AutoRejoin;

            // Window Arrange
            int colIdx = AppSettings.IndexOfChoice(ArrangeColChoices, s.ArrangeColumns, 0);
            cmbArrangeCols.SelectedIndex = colIdx;
            cmbArrangeMonitor.SelectedIndex = AppSettings.SafeIndex(s.ArrangeMonitorIndex, cmbArrangeMonitor.Items.Count, 0);
            chkRenameWindows.Checked = s.RenameWindowsToAccount;
            chkAutoArrange.Checked = s.AutoArrangeAfterLaunch;

            // Freeze Detector (v1.7)
            chkFreezeDetect.Checked = s.FreezeDetectEnabled;
            freezeDetector.Enabled = s.FreezeDetectEnabled;
            int freezeIdx = AppSettings.IndexOfChoice(FreezeThresholdChoices, s.FreezeThresholdSeconds, 1);
            cmbFreezeThreshold.SelectedIndex = freezeIdx;
            cmbFreezeThreshold.Enabled = s.FreezeDetectEnabled;
            freezeDetector.HungThresholdSeconds = FreezeThresholdChoices[freezeIdx];

            // Cloud Vault
            if (txtCloudServer != null) txtCloudServer.Text = s.CloudServerUrl ?? "";
            if (chkCloudAutoSync != null) chkCloudAutoSync.Checked = s.CloudAutoSync;

            // Restore last page
            SelectPage(AppSettings.SafeIndex(s.LastPage, 6, 0));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyDarkTitleBar(this);
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            if (!loadingSettings && enginesStarted && IsHandleCreated && Visible && WindowState == FormWindowState.Normal)
            {
                AppSettings.Current.SetWindowLocation(Location);
                AppSettings.SaveSoon();
            }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (suppressInitialShow && value)
            {
                suppressInitialShow = false;
                value = false;
                if (!IsHandleCreated) CreateHandle();
                BeginInvoke(new MethodInvoker(delegate { InitializeRuntime(false); }));
            }
            base.SetVisibleCore(value);
        }

        void BuildHeader()
        {
            pnlHeader = new DoubleBufferedPanel();
            pnlHeader.Location = new Point(0, 0);
            pnlHeader.Size = new Size(780, 60);
            pnlHeader.BackColor = DarkTheme.HeaderBg;
            pnlHeader.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(DarkTheme.CardBorder, 1f))
                    pe.Graphics.DrawLine(p, 0, pnlHeader.Height - 1, pnlHeader.Width, pnlHeader.Height - 1);
            };
            Controls.Add(pnlHeader);

            picAppIcon = new PictureBox();
            picAppIcon.Location = new Point(16, 14);
            picAppIcon.Size = new Size(32, 32);
            picAppIcon.SizeMode = PictureBoxSizeMode.StretchImage;
            picAppIcon.Image = CreateHeaderBitmap();
            pnlHeader.Controls.Add(picAppIcon);

            lblTitle = new Label();
            lblTitle.Text = "RobloxMulti";
            lblTitle.Location = new Point(56, 10);
            lblTitle.Size = new Size(128, 24);
            lblTitle.Font = new Font("Leelawadee UI", 12.5f, FontStyle.Bold);
            lblTitle.ForeColor = DarkTheme.Text;
            pnlHeader.Controls.Add(lblTitle);

            lblSub = new Label();
            lblSub.Text = "v1.7.0 • Control & Alerts";
            lblSub.Location = new Point(56, 34);
            lblSub.Size = new Size(140, 18);
            lblSub.Font = new Font("Leelawadee UI", 8.2f);
            lblSub.ForeColor = DarkTheme.Muted;
            pnlHeader.Controls.Add(lblSub);

            pillStatus = new PillBadge();
            pillStatus.Location = new Point(202, 17);
            pillStatus.Size = new Size(116, 26);
            pillStatus.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            pillStatus.Text = "กำลังตรวจสอบ";
            pnlHeader.Controls.Add(pillStatus);

            pillScreens = new PillBadge();
            pillScreens.Location = new Point(324, 17);
            pillScreens.Size = new Size(94, 26);
            pillScreens.DotColor = DarkTheme.Accent;
            pillScreens.PillBg = DarkTheme.SoftNeutralBg;
            pillScreens.Font = new Font("Leelawadee UI", 9f);
            pillScreens.Text = "0 หน้าต่าง";
            pnlHeader.Controls.Add(pillScreens);

            pillRam = new PillBadge();
            pillRam.Location = new Point(424, 17);
            pillRam.Size = new Size(106, 26);
            pillRam.DotColor = DarkTheme.Warning;
            pillRam.PillBg = DarkTheme.SoftNeutralBg;
            pillRam.Font = new Font("Leelawadee UI", 9f);
            pillRam.Text = "RAM 0 MB";
            pnlHeader.Controls.Add(pillRam);

            btnKill = new DarkButton();
            btnKill.Kind = DarkButtonKind.Danger;
            btnKill.Text = "ปิด Roblox ทั้งหมด";
            btnKill.Location = new Point(544, 14);
            btnKill.Size = new Size(116, 32);
            btnKill.Font = new Font("Leelawadee UI", 8.8f, FontStyle.Bold);
            btnKill.Click += delegate { KillAllRoblox(true); };
            tip.SetToolTip(btnKill, "ปิดโปรเซส RobloxPlayerBeta.exe ทั้งหมดทันที");
            pnlHeader.Controls.Add(btnKill);

            btnHide = new DarkButton();
            btnHide.Kind = DarkButtonKind.Ghost;
            btnHide.Text = "ซ่อน";
            btnHide.Location = new Point(666, 14);
            btnHide.Size = new Size(52, 32);
            btnHide.Click += delegate { HideToTray(); };
            tip.SetToolTip(btnHide, "ซ่อนหน้าต่างไปที่ถาดระบบ (System Tray)");
            pnlHeader.Controls.Add(btnHide);

            btnExit = new DarkButton();
            btnExit.Kind = DarkButtonKind.Ghost;
            btnExit.Text = "ออก";
            btnExit.Location = new Point(724, 14);
            btnExit.Size = new Size(44, 32);
            btnExit.Click += delegate { ExitApp(); };
            tip.SetToolTip(btnExit, "ปิดโปรแกรมและคืนค่า Windows/Mutex ทั้งหมด");
            pnlHeader.Controls.Add(btnExit);
        }

        void BuildSidebar()
        {
            pnlSidebar = new DoubleBufferedPanel();
            pnlSidebar.Location = new Point(0, 60);
            pnlSidebar.Size = new Size(188, 544);
            pnlSidebar.BackColor = DarkTheme.SidebarBg;
            pnlSidebar.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(DarkTheme.CardBorder, 1f))
                    pe.Graphics.DrawLine(p, pnlSidebar.Width - 1, 0, pnlSidebar.Width - 1, pnlSidebar.Height);
            };
            Controls.Add(pnlSidebar);

            navLaunch = MakeNavButton("เปิดเกม / บัญชี", "▶", 16, 0);
            navAfk = MakeNavButton("กันหลุด AFK", "◎", 64, 1);
            navRam = MakeNavButton("ปรับแรม (RAM)", "▤", 112, 2);
            navResource = MakeNavButton("ประหยัด PC", "⚡", 160, 3);
            navWindowSettings = MakeNavButton("จัดหน้าต่าง / ตั้งค่า", "▦", 208, 4);
            navCloud = MakeNavButton("บัญชีคลาวด์ / ซิงก์", "☁", 256, 5);

            btnSidebarUpdate = new DarkButton();
            btnSidebarUpdate.Kind = DarkButtonKind.Secondary;
            btnSidebarUpdate.Text = "อัปเดตเวอร์ชัน";
            btnSidebarUpdate.Location = new Point(14, 412);
            btnSidebarUpdate.Size = new Size(160, 34);
            btnSidebarUpdate.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnSidebarUpdate.Click += delegate { OnCheckUpdateClick(); };
            tip.SetToolTip(btnSidebarUpdate, "ตรวจสอบและอัปเดต RobloxMulti เป็นเวอร์ชันล่าสุดจาก GitHub");
            pnlSidebar.Controls.Add(btnSidebarUpdate);

            lblSidebarHint = new Label();
            lblSidebarHint.Location = new Point(14, 456);
            lblSidebarHint.Size = new Size(160, 74);
            lblSidebarHint.Font = new Font("Leelawadee UI", 8.2f);
            lblSidebarHint.ForeColor = DarkTheme.Muted;
            lblSidebarHint.Text = "ภายนอก 100% ปลอดภัย\n• ไม่ inject / ไม่แก้ไฟล์เกม\n• DPAPI + E2EE AES-256\n• กด X เพื่อซ่อนถาดระบบ";
            pnlSidebar.Controls.Add(lblSidebarHint);
        }

        SidebarButton MakeNavButton(string text, string glyph, int y, int pageIndex)
        {
            SidebarButton b = new SidebarButton();
            b.Text = text;
            b.GlyphText = glyph;
            b.Location = new Point(0, y);
            b.Size = new Size(187, 42);
            b.Font = new Font("Leelawadee UI", 9.4f, FontStyle.Bold);
            b.Click += delegate { SelectPage(pageIndex); };
            pnlSidebar.Controls.Add(b);
            return b;
        }

        void BuildStatusStrip()
        {
            cardInstanceStatus = new DarkCard();
            cardInstanceStatus.Location = new Point(202, 70);
            cardInstanceStatus.Size = new Size(564, 56);
            Controls.Add(cardInstanceStatus);

            lblDetail = new Label();
            lblDetail.Location = new Point(14, 8);
            lblDetail.Size = new Size(438, 40);
            lblDetail.ForeColor = DarkTheme.Muted;
            lblDetail.Font = new Font("Leelawadee UI", 9f);
            lblDetail.Text = "กำลังตรวจสอบสิทธิ์ Multi-Instance...";
            cardInstanceStatus.Controls.Add(lblDetail);

            btnRetry = new DarkButton();
            btnRetry.Kind = DarkButtonKind.Secondary;
            btnRetry.Text = "ลองใหม่";
            btnRetry.Location = new Point(458, 12);
            btnRetry.Size = new Size(92, 32);
            btnRetry.Click += delegate { ActivateSingleton(true); UpdateUi(true); };
            tip.SetToolTip(btnRetry, "ลองจับสิทธิ์ Multi-Instance อีกครั้งหลังจากปิด Roblox เดิมแล้ว");
            cardInstanceStatus.Controls.Add(btnRetry);
        }

        void BuildPages()
        {
            pnlPages = new DoubleBufferedPanel();
            pnlPages.Location = new Point(202, 136);
            pnlPages.Size = new Size(564, 456);
            pnlPages.BackColor = DarkTheme.Bg;
            Controls.Add(pnlPages);

            pageLaunch = MakePagePanel();
            pageAfk = MakePagePanel();
            pageRam = MakePagePanel();
            pageResource = MakePagePanel();
            pageWindowSettings = MakePagePanel();
            pageCloud = MakePagePanel();

            BuildLaunchPage();
            BuildAfkPage();
            BuildRamPage();
            BuildResourcePage();
            BuildWindowSettingsPage();
            BuildCloudPage();
        }

        DoubleBufferedPanel MakePagePanel()
        {
            DoubleBufferedPanel p = new DoubleBufferedPanel();
            p.Location = new Point(0, 0);
            p.Size = new Size(564, 456);
            p.BackColor = DarkTheme.Bg;
            p.Visible = false;
            pnlPages.Controls.Add(p);
            return p;
        }

        void SelectPage(int index)
        {
            if (index < 0 || index > 5) index = 0;
            currentPageIndex = index;

            navLaunch.Selected = index == 0;
            navAfk.Selected = index == 1;
            navRam.Selected = index == 2;
            navResource.Selected = index == 3;
            navWindowSettings.Selected = index == 4;
            navCloud.Selected = index == 5;

            pageLaunch.Visible = index == 0;
            pageAfk.Visible = index == 1;
            pageRam.Visible = index == 2;
            pageResource.Visible = index == 3;
            pageWindowSettings.Visible = index == 4;
            pageCloud.Visible = index == 5;

            if (index == 4)
            {
                RefreshMonitorList(false);
                UpdateWebhookStatusUi();
            }
            if (index == 5) UpdateCloudUiState();
            if (!loadingSettings)
            {
                AppSettings.Current.LastPage = currentPageIndex;
                AppSettings.SaveSoon();
            }
        }

        void BuildLaunchPage()
        {
            cardAccounts = new DarkCard();
            cardAccounts.Location = new Point(0, 0);
            cardAccounts.Size = new Size(564, 234);
            pageLaunch.Controls.Add(cardAccounts);

            // Row 1 (y = 8..32)
            lblAccountsTitle = new Label();
            lblAccountsTitle.Text = "บัญชี Roblox (เข้ารหัส DPAPI / Cloud)";
            lblAccountsTitle.Location = new Point(14, 10);
            lblAccountsTitle.Size = new Size(274, 20);
            lblAccountsTitle.Font = new Font("Leelawadee UI", 9.6f, FontStyle.Bold);
            lblAccountsTitle.ForeColor = DarkTheme.Text;
            cardAccounts.Controls.Add(lblAccountsTitle);

            btnAccountSecrets = new DarkButton();
            btnAccountSecrets.Kind = DarkButtonKind.Secondary;
            btnAccountSecrets.Text = "รหัส/โน้ต";
            btnAccountSecrets.Font = new Font("Leelawadee UI", 8.4f, FontStyle.Bold);
            btnAccountSecrets.Location = new Point(294, 8);
            btnAccountSecrets.Size = new Size(78, 24);
            btnAccountSecrets.Click += delegate { OnEditAccountSecretsClick(); };
            tip.SetToolTip(btnAccountSecrets, "ดู/แก้ไขรหัสผ่าน อีเมล 2FA Backup และโน้ตของบัญชีที่เลือก (ดับเบิลคลิกที่ชื่อบัญชีได้)");
            cardAccounts.Controls.Add(btnAccountSecrets);

            btnSelectAll = new DarkButton();
            btnSelectAll.Kind = DarkButtonKind.Ghost;
            btnSelectAll.Text = "เลือกทั้งหมด";
            btnSelectAll.Font = new Font("Leelawadee UI", 8.4f);
            btnSelectAll.Location = new Point(378, 8);
            btnSelectAll.Size = new Size(88, 24);
            btnSelectAll.Click += delegate { SetAllAccountsChecked(true); };
            tip.SetToolTip(btnSelectAll, "ติ๊กเลือกทุกบัญชีที่แสดงอยู่ในกลุ่ม/คำค้นหาปัจจุบัน");
            cardAccounts.Controls.Add(btnSelectAll);

            btnDeselectAll = new DarkButton();
            btnDeselectAll.Kind = DarkButtonKind.Ghost;
            btnDeselectAll.Text = "ไม่เลือก";
            btnDeselectAll.Font = new Font("Leelawadee UI", 8.4f);
            btnDeselectAll.Location = new Point(472, 8);
            btnDeselectAll.Size = new Size(78, 24);
            btnDeselectAll.Click += delegate { SetAllAccountsChecked(false); };
            tip.SetToolTip(btnDeselectAll, "ยกเลิกการติ๊กทุกบัญชีที่แสดงอยู่ในกลุ่ม/คำค้นหาปัจจุบัน");
            cardAccounts.Controls.Add(btnDeselectAll);

            // Row 2 (y = 37..65)
            btnQuickSignIn = new DarkButton();
            btnQuickSignIn.Kind = DarkButtonKind.Primary;
            btnQuickSignIn.Text = "Quick Sign-In (โค้ด 6 หลัก / QR)";
            btnQuickSignIn.Location = new Point(14, 37);
            btnQuickSignIn.Size = new Size(196, 28);
            btnQuickSignIn.Font = new Font("Leelawadee UI", 8.8f, FontStyle.Bold);
            btnQuickSignIn.Click += delegate { OnQuickSignInClick(); };
            tip.SetToolTip(btnQuickSignIn, "ล็อกอินด้วยโค้ด 6 หลักหรือ QR Code จากแอป/เว็บ Roblox");
            cardAccounts.Controls.Add(btnQuickSignIn);

            btnLoginEdge = new DarkButton();
            btnLoginEdge.Kind = DarkButtonKind.Secondary;
            btnLoginEdge.Text = "ล็อกอินผ่าน Edge";
            btnLoginEdge.Location = new Point(216, 37);
            btnLoginEdge.Size = new Size(118, 28);
            btnLoginEdge.Click += delegate { OnLoginEdgeClick(); };
            tip.SetToolTip(btnLoginEdge, "เปิดหน้าต่าง Edge แยกโปรไฟล์ (รองรับรหัสผ่าน, CAPTCHA, 2FA, QR)");
            cardAccounts.Controls.Add(btnLoginEdge);

            btnImportCookie = new DarkButton();
            btnImportCookie.Kind = DarkButtonKind.Secondary;
            btnImportCookie.Text = "ใส่ Cookie";
            btnImportCookie.Location = new Point(340, 37);
            btnImportCookie.Size = new Size(88, 28);
            btnImportCookie.Click += delegate { OnImportCookieClick(); };
            cardAccounts.Controls.Add(btnImportCookie);

            btnRefreshAccounts = new DarkButton();
            btnRefreshAccounts.Kind = DarkButtonKind.Secondary;
            btnRefreshAccounts.Text = "เช็ค";
            btnRefreshAccounts.Location = new Point(434, 37);
            btnRefreshAccounts.Size = new Size(60, 28);
            btnRefreshAccounts.Click += delegate { OnValidateAllAccounts(); };
            tip.SetToolTip(btnRefreshAccounts, "ตรวจสอบว่า Cookie ของทุกบัญชียังใช้งานได้อยู่หรือไม่");
            cardAccounts.Controls.Add(btnRefreshAccounts);

            btnRemoveAccount = new DarkButton();
            btnRemoveAccount.Kind = DarkButtonKind.Danger;
            btnRemoveAccount.Text = "ลบ";
            btnRemoveAccount.Location = new Point(500, 37);
            btnRemoveAccount.Size = new Size(50, 28);
            btnRemoveAccount.Click += delegate { OnRemoveSelectedAccount(); };
            cardAccounts.Controls.Add(btnRemoveAccount);

            // Row 3: Search / Tag Group Filter / Bulk Import (y = 71..99)
            txtAccountSearch = new DarkTextBox();
            txtAccountSearch.Location = new Point(14, 71);
            txtAccountSearch.Size = new Size(236, 28);
            txtAccountSearch.PlaceholderText = "ค้นหาชื่อ / กลุ่ม / อีเมล / โน้ต...";
            txtAccountSearch.TextChanged += delegate { RefreshAccountsList(); };
            cardAccounts.Controls.Add(txtAccountSearch);

            cmbAccountTagFilter = new DarkComboBox();
            cmbAccountTagFilter.Location = new Point(256, 71);
            cmbAccountTagFilter.Size = new Size(184, 28);
            cmbAccountTagFilter.Items.Add(AccountFilterHelper.AllTagsOption);
            cmbAccountTagFilter.SelectedIndex = 0;
            cmbAccountTagFilter.SelectedIndexChanged += delegate { OnAccountTagFilterChanged(); };
            tip.SetToolTip(cmbAccountTagFilter, "กรองแสดงบัญชีตามกลุ่ม (Tag)");
            cardAccounts.Controls.Add(cmbAccountTagFilter);

            btnBulkImport = new DarkButton();
            btnBulkImport.Kind = DarkButtonKind.Secondary;
            btnBulkImport.Text = "นำเข้าชุด";
            btnBulkImport.Font = new Font("Leelawadee UI", 8.6f, FontStyle.Bold);
            btnBulkImport.Location = new Point(446, 71);
            btnBulkImport.Size = new Size(104, 28);
            btnBulkImport.Click += delegate { OnBulkImportClick(); };
            tip.SetToolTip(btnBulkImport, "นำเข้าบัญชีหลายรายการพร้อมกัน (Cookie / user:pass / user:pass:cookie)");
            cardAccounts.Controls.Add(btnBulkImport);

            // Row 4: Account List (y = 104..224, height = 120)
            lstAccounts = new DarkAccountListBox();
            lstAccounts.Location = new Point(14, 104);
            lstAccounts.Size = new Size(536, 120);
            lstAccounts.ItemCheckToggled += OnAccountRowToggled;
            lstAccounts.SelectedIndexChanged += delegate { OnAccountSelectionChanged(); };
            lstAccounts.DoubleClick += delegate { OnEditAccountSecretsClick(); };

            AccountContextCallbacks ctxCallbacks = new AccountContextCallbacks();
            ctxCallbacks.OnFocusWindow = delegate(RobloxAccount acc) { OnContextFocusAccount(acc); };
            ctxCallbacks.OnRejoinSingle = delegate(RobloxAccount acc) { OnContextRejoinAccount(acc); };
            ctxCallbacks.OnKillSingle = delegate(RobloxAccount acc) { OnContextKillAccount(acc); };
            ctxCallbacks.OnEditSecrets = delegate(RobloxAccount acc) { EditAccountSecrets(acc); };
            ctxCallbacks.OnSetTag = delegate(RobloxAccount acc, string newTag) { OnContextSetAccountTag(acc, newTag); };
            ctxCallbacks.OnValidateSingle = delegate(RobloxAccount acc) { OnContextValidateSingleAccount(acc); };
            ctxCallbacks.OnRemoveSingle = delegate(RobloxAccount acc) { RemoveSingleAccount(acc); };

            accountContextMenu = AccountContextMenuHelper.CreateMenu(
                GetSelectedAccount,
                IsAccountRunning,
                delegate { return AccountFilterHelper.GetDistinctTags(accounts); },
                ctxCallbacks);
            lstAccounts.ContextMenuStrip = accountContextMenu;
            cardAccounts.Controls.Add(lstAccounts);

            // Card 2: Launch & Presets (y = 242..456, height = 214)
            cardLaunch = new DarkCard();
            cardLaunch.Location = new Point(0, 242);
            cardLaunch.Size = new Size(564, 214);
            cardLaunch.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(DarkTheme.CardBorder, 1f))
                    pe.Graphics.DrawLine(p, 14, 42, cardLaunch.Width - 14, 42);
            };
            pageLaunch.Controls.Add(cardLaunch);

            // Preset bar (y = 9..37)
            lblPreset = new Label();
            lblPreset.Text = "Preset:";
            lblPreset.Location = new Point(14, 13);
            lblPreset.Size = new Size(46, 20);
            lblPreset.ForeColor = DarkTheme.Muted;
            cardLaunch.Controls.Add(lblPreset);

            cmbPreset = new DarkComboBox();
            cmbPreset.Location = new Point(62, 9);
            cmbPreset.Size = new Size(188, 28);
            cmbPreset.SelectedIndexChanged += delegate { OnPresetSelectionChanged(); };
            cardLaunch.Controls.Add(cmbPreset);

            btnLaunchPreset = new DarkButton();
            btnLaunchPreset.Kind = DarkButtonKind.Primary;
            btnLaunchPreset.Text = "เปิด Preset";
            btnLaunchPreset.Location = new Point(256, 9);
            btnLaunchPreset.Size = new Size(76, 28);
            btnLaunchPreset.Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold);
            btnLaunchPreset.Click += delegate { OnLaunchPresetClick(); };
            tip.SetToolTip(btnLaunchPreset, "เปิดเกมตาม Preset ที่เลือกทันทีในคลิกเดียว");
            cardLaunch.Controls.Add(btnLaunchPreset);

            btnSavePreset = new DarkButton();
            btnSavePreset.Kind = DarkButtonKind.Secondary;
            btnSavePreset.Text = "บันทึกเป็น Preset";
            btnSavePreset.Location = new Point(338, 9);
            btnSavePreset.Size = new Size(112, 28);
            btnSavePreset.Font = new Font("Leelawadee UI", 8.5f);
            btnSavePreset.Click += delegate { OnSavePresetClick(); };
            tip.SetToolTip(btnSavePreset, "บันทึกเซิฟเวอร์และบัญชีปัจจุบันเก็บไว้เป็น Preset");
            cardLaunch.Controls.Add(btnSavePreset);

            btnEditPreset = new DarkButton();
            btnEditPreset.Kind = DarkButtonKind.Secondary;
            btnEditPreset.Text = "แก้ไข";
            btnEditPreset.Location = new Point(456, 9);
            btnEditPreset.Size = new Size(46, 28);
            btnEditPreset.Font = new Font("Leelawadee UI", 8.5f);
            btnEditPreset.Click += delegate { OnEditPresetClick(); };
            tip.SetToolTip(btnEditPreset, "แก้ไขรายละเอียด Preset ที่เลือก");
            cardLaunch.Controls.Add(btnEditPreset);

            btnDeletePreset = new DarkButton();
            btnDeletePreset.Kind = DarkButtonKind.Danger;
            btnDeletePreset.Text = "ลบ";
            btnDeletePreset.Location = new Point(508, 9);
            btnDeletePreset.Size = new Size(42, 28);
            btnDeletePreset.Font = new Font("Leelawadee UI", 8.5f);
            btnDeletePreset.Click += delegate { OnDeletePresetClick(); };
            tip.SetToolTip(btnDeletePreset, "ลบ Preset ที่เลือก");
            cardLaunch.Controls.Add(btnDeletePreset);

            // Server mode row (y = 47..67)
            rbNormal = new RadioButton();
            rbNormal.Text = "เซิฟปกติ (Normal)";
            rbNormal.Location = new Point(14, 47);
            rbNormal.AutoSize = true;
            rbNormal.BackColor = DarkTheme.CardBg;
            rbNormal.ForeColor = DarkTheme.Text;
            rbNormal.Checked = true;
            rbNormal.CheckedChanged += delegate { if (rbNormal.Checked) OnServerModeChanged(false); };
            cardLaunch.Controls.Add(rbNormal);

            rbVip = new RadioButton();
            rbVip.Text = "เซิฟ VIP (Private Server)";
            rbVip.Location = new Point(174, 47);
            rbVip.AutoSize = true;
            rbVip.BackColor = DarkTheme.CardBg;
            rbVip.ForeColor = DarkTheme.Text;
            rbVip.CheckedChanged += delegate { if (rbVip.Checked) OnServerModeChanged(true); };
            cardLaunch.Controls.Add(rbVip);

            chkAutoRejoin = new CheckBox();
            chkAutoRejoin.Text = "เข้าใหม่เมื่อหลุด (Auto-Rejoin)";
            chkAutoRejoin.Location = new Point(358, 47);
            chkAutoRejoin.AutoSize = true;
            chkAutoRejoin.BackColor = DarkTheme.CardBg;
            chkAutoRejoin.ForeColor = DarkTheme.Text;
            chkAutoRejoin.Checked = true;
            chkAutoRejoin.CheckedChanged += delegate
            {
                launcher.AutoRejoin = chkAutoRejoin.Checked;
                if (!loadingSettings)
                {
                    AppSettings.Current.AutoRejoin = chkAutoRejoin.Checked;
                    AppSettings.SaveSoon();
                }
            };
            cardLaunch.Controls.Add(chkAutoRejoin);

            // Server input row (y = 71..99)
            lblServerInput = new Label();
            lblServerInput.Text = "Place ID / ลิงก์เกม:";
            lblServerInput.Location = new Point(14, 75);
            lblServerInput.Size = new Size(128, 20);
            lblServerInput.ForeColor = DarkTheme.Muted;
            cardLaunch.Controls.Add(lblServerInput);

            txtServerInput = new DarkTextBox();
            txtServerInput.Location = new Point(146, 71);
            txtServerInput.Size = new Size(404, 28);
            txtServerInput.TextChanged += delegate { OnLaunchInputsChanged(); };
            cardLaunch.Controls.Add(txtServerInput);

            // Job ID & stagger row (y = 104..132)
            lblJobId = new Label();
            lblJobId.Text = "Job ID (ไม่บังคับ):";
            lblJobId.Location = new Point(14, 108);
            lblJobId.Size = new Size(128, 20);
            lblJobId.ForeColor = DarkTheme.Muted;
            cardLaunch.Controls.Add(lblJobId);

            txtJobId = new DarkTextBox();
            txtJobId.Location = new Point(146, 104);
            txtJobId.Size = new Size(226, 28);
            txtJobId.TextChanged += delegate { OnLaunchInputsChanged(); };
            cardLaunch.Controls.Add(txtJobId);

            lblStagger = new Label();
            lblStagger.Text = "หน่วง/จอ:";
            lblStagger.Location = new Point(382, 108);
            lblStagger.AutoSize = true;
            lblStagger.ForeColor = DarkTheme.Muted;
            cardLaunch.Controls.Add(lblStagger);

            cmbStagger = new DarkComboBox();
            cmbStagger.Location = new Point(454, 104);
            cmbStagger.Size = new Size(96, 28);
            foreach (int secs in StaggerChoices) cmbStagger.Items.Add(secs + " วิ");
            cmbStagger.SelectedIndex = 1; // 7 วิ
            cmbStagger.SelectedIndexChanged += delegate
            {
                int idx = cmbStagger.SelectedIndex;
                if (idx >= 0 && idx < StaggerChoices.Length)
                {
                    launcher.StaggerSeconds = StaggerChoices[idx];
                    if (!loadingSettings)
                    {
                        AppSettings.Current.LaunchDelaySeconds = StaggerChoices[idx];
                        AppSettings.SaveSoon();
                    }
                }
            };
            cardLaunch.Controls.Add(cmbStagger);

            // Launch status (y = 136..168)
            lblLaunchStatus = new Label();
            lblLaunchStatus.Location = new Point(14, 136);
            lblLaunchStatus.Size = new Size(536, 32);
            lblLaunchStatus.ForeColor = DarkTheme.Muted;
            lblLaunchStatus.Font = new Font("Leelawadee UI", 8.8f);
            lblLaunchStatus.Text = "พร้อมเปิดเกม (คลิกขวาที่บัญชีเพื่อโฟกัส / Rejoin / ปิดเฉพาะจอ / ตั้งกลุ่ม)";
            cardLaunch.Controls.Add(lblLaunchStatus);

            // Action buttons (y = 172..206)
            btnLaunchSelected = new DarkButton();
            btnLaunchSelected.Kind = DarkButtonKind.Primary;
            btnLaunchSelected.Text = "เปิดเกมบัญชีที่เลือก";
            btnLaunchSelected.Location = new Point(14, 172);
            btnLaunchSelected.Size = new Size(374, 34);
            btnLaunchSelected.Font = new Font("Leelawadee UI", 9.8f, FontStyle.Bold);
            btnLaunchSelected.Click += delegate { OnLaunchSelectedAccounts(); };
            cardLaunch.Controls.Add(btnLaunchSelected);

            btnStopQueue = new DarkButton();
            btnStopQueue.Kind = DarkButtonKind.Secondary;
            btnStopQueue.Text = "หยุดคิว / Rejoin";
            btnStopQueue.Location = new Point(396, 172);
            btnStopQueue.Size = new Size(154, 34);
            btnStopQueue.Click += delegate
            {
                showingSelectedAccountNote = false;
                autoArrangePending = false;
                autoArrangeTargetPids = null;
                freezeDetector.ClearAll();
                launcher.StopAllSessions();
                UpdateLauncherUi();
            };
            cardLaunch.Controls.Add(btnStopQueue);
        }

        void BuildAfkPage()
        {
            cardAfkSettings = new DarkCard();
            cardAfkSettings.Location = new Point(0, 0);
            cardAfkSettings.Size = new Size(564, 168);
            pageAfk.Controls.Add(cardAfkSettings);

            lblAfkTitle = new Label();
            lblAfkTitle.Text = "กันหลุด AFK 20 นาที (Error 278)";
            lblAfkTitle.Location = new Point(14, 12);
            lblAfkTitle.Size = new Size(320, 22);
            lblAfkTitle.Font = new Font("Leelawadee UI", 10.5f, FontStyle.Bold);
            lblAfkTitle.ForeColor = DarkTheme.Text;
            cardAfkSettings.Controls.Add(lblAfkTitle);

            chkAfkEnabled = new CheckBox();
            chkAfkEnabled.Text = "เปิดกันหลุด AFK (ขยับกล้องอัตโนมัติ)";
            chkAfkEnabled.Location = new Point(14, 46);
            chkAfkEnabled.AutoSize = true;
            chkAfkEnabled.BackColor = DarkTheme.CardBg;
            chkAfkEnabled.ForeColor = DarkTheme.Text;
            chkAfkEnabled.Checked = true;
            chkAfkEnabled.CheckedChanged += delegate { SetAfkEnabled(chkAfkEnabled.Checked); };
            cardAfkSettings.Controls.Add(chkAfkEnabled);

            lblInterval = new Label();
            lblInterval.Text = "ทุกๆ:";
            lblInterval.Location = new Point(370, 48);
            lblInterval.AutoSize = true;
            lblInterval.ForeColor = DarkTheme.Muted;
            cardAfkSettings.Controls.Add(lblInterval);

            cmbInterval = new DarkComboBox();
            cmbInterval.Location = new Point(416, 43);
            cmbInterval.Size = new Size(134, 28);
            foreach (int mins in IntervalChoices) cmbInterval.Items.Add(mins + " นาที");
            cmbInterval.SelectedIndex = 1; // 14 นาที
            cmbInterval.SelectedIndexChanged += delegate
            {
                int idx = cmbInterval.SelectedIndex;
                if (idx >= 0 && idx < IntervalChoices.Length)
                {
                    antiAfk.IntervalMinutes = IntervalChoices[idx];
                    if (!loadingSettings)
                    {
                        AppSettings.Current.AfkIntervalMinutes = IntervalChoices[idx];
                        AppSettings.SaveSoon();
                    }
                }
            };
            cardAfkSettings.Controls.Add(cmbInterval);

            chkIncludeMin = new CheckBox();
            chkIncludeMin.Text = "ขยับหน้าต่างที่ย่ออยู่ด้วย (ซ่อนโปร่งใสไม่ให้กะพริบ)";
            chkIncludeMin.Location = new Point(14, 84);
            chkIncludeMin.AutoSize = true;
            chkIncludeMin.BackColor = DarkTheme.CardBg;
            chkIncludeMin.ForeColor = DarkTheme.Text;
            chkIncludeMin.Checked = true;
            chkIncludeMin.CheckedChanged += delegate
            {
                antiAfk.IncludeMinimized = chkIncludeMin.Checked;
                if (!loadingSettings)
                {
                    AppSettings.Current.AfkIncludeMinimized = chkIncludeMin.Checked;
                    AppSettings.SaveSoon();
                }
            };
            cardAfkSettings.Controls.Add(chkIncludeMin);

            chkKeepAwake = new CheckBox();
            chkKeepAwake.Text = "ป้องกันคอมพิวเตอร์หลับ (Sleep) ระหว่างเปิดอยู่";
            chkKeepAwake.Location = new Point(14, 118);
            chkKeepAwake.AutoSize = true;
            chkKeepAwake.BackColor = DarkTheme.CardBg;
            chkKeepAwake.ForeColor = DarkTheme.Text;
            chkKeepAwake.Checked = true;
            chkKeepAwake.CheckedChanged += delegate
            {
                antiAfk.KeepAwake = chkKeepAwake.Checked;
                if (!loadingSettings)
                {
                    AppSettings.Current.AfkPreventSleep = chkKeepAwake.Checked;
                    AppSettings.SaveSoon();
                }
            };
            cardAfkSettings.Controls.Add(chkKeepAwake);

            cardAfkStatus = new DarkCard();
            cardAfkStatus.Location = new Point(0, 180);
            cardAfkStatus.Size = new Size(564, 276);
            pageAfk.Controls.Add(cardAfkStatus);

            lblAfkStatusTitle = new Label();
            lblAfkStatusTitle.Text = "สถานะการทำงานของ Anti-AFK";
            lblAfkStatusTitle.Location = new Point(14, 14);
            lblAfkStatusTitle.Size = new Size(300, 22);
            lblAfkStatusTitle.Font = new Font("Leelawadee UI", 10.5f, FontStyle.Bold);
            lblAfkStatusTitle.ForeColor = DarkTheme.Text;
            cardAfkStatus.Controls.Add(lblAfkStatusTitle);

            lblAfkStatus = new Label();
            lblAfkStatus.Location = new Point(14, 44);
            lblAfkStatus.Size = new Size(536, 168);
            lblAfkStatus.ForeColor = DarkTheme.Muted;
            lblAfkStatus.Text = "กำลังเริ่ม Anti-AFK...";
            cardAfkStatus.Controls.Add(lblAfkStatus);

            btnNudgeNow = new DarkButton();
            btnNudgeNow.Kind = DarkButtonKind.Primary;
            btnNudgeNow.Text = "ขยับ Roblox ตอนนี้";
            btnNudgeNow.Location = new Point(14, 226);
            btnNudgeNow.Size = new Size(536, 36);
            btnNudgeNow.Font = new Font("Leelawadee UI", 9.8f, FontStyle.Bold);
            btnNudgeNow.Click += delegate { TriggerNudgeNow(); };
            cardAfkStatus.Controls.Add(btnNudgeNow);
        }

        void BuildRamPage()
        {
            cardRamSettings = new DarkCard();
            cardRamSettings.Location = new Point(0, 0);
            cardRamSettings.Size = new Size(564, 138);
            pageRam.Controls.Add(cardRamSettings);

            lblRamTitle = new Label();
            lblRamTitle.Text = "ปรับ & จำกัด RAM ของ Roblox (Soft Working Set)";
            lblRamTitle.Location = new Point(14, 12);
            lblRamTitle.Size = new Size(440, 22);
            lblRamTitle.Font = new Font("Leelawadee UI", 10.5f, FontStyle.Bold);
            lblRamTitle.ForeColor = DarkTheme.Text;
            cardRamSettings.Controls.Add(lblRamTitle);

            lblRamMode = new Label();
            lblRamMode.Text = "โหมดจัดการ RAM:";
            lblRamMode.Location = new Point(14, 50);
            lblRamMode.AutoSize = true;
            lblRamMode.ForeColor = DarkTheme.Muted;
            cardRamSettings.Controls.Add(lblRamMode);

            cmbRamMode = new DarkComboBox();
            cmbRamMode.Location = new Point(156, 46);
            cmbRamMode.Size = new Size(394, 28);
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
                {
                    resourceSaver.RamMode = (RamMode)cmbRamMode.SelectedIndex;
                    if (!loadingSettings)
                    {
                        AppSettings.Current.RamMode = cmbRamMode.SelectedIndex;
                        AppSettings.SaveSoon();
                    }
                }
            };
            cardRamSettings.Controls.Add(cmbRamMode);

            chkSkipFgRam = new CheckBox();
            chkSkipFgRam.Text = "ไม่ลดแรมหน้าต่างที่กำลังเล่นอยู่";
            chkSkipFgRam.Location = new Point(14, 92);
            chkSkipFgRam.AutoSize = true;
            chkSkipFgRam.BackColor = DarkTheme.CardBg;
            chkSkipFgRam.ForeColor = DarkTheme.Text;
            chkSkipFgRam.Checked = true;
            chkSkipFgRam.CheckedChanged += delegate
            {
                resourceSaver.SkipForegroundRam = chkSkipFgRam.Checked;
                if (!loadingSettings)
                {
                    AppSettings.Current.RamSkipForeground = chkSkipFgRam.Checked;
                    AppSettings.SaveSoon();
                }
            };
            cardRamSettings.Controls.Add(chkSkipFgRam);

            cardRamStatus = new DarkCard();
            cardRamStatus.Location = new Point(0, 150);
            cardRamStatus.Size = new Size(564, 306);
            pageRam.Controls.Add(cardRamStatus);

            lblRamStatusTitle = new Label();
            lblRamStatusTitle.Text = "การใช้หน่วยความจำปัจจุบัน";
            lblRamStatusTitle.Location = new Point(14, 14);
            lblRamStatusTitle.Size = new Size(320, 22);
            lblRamStatusTitle.Font = new Font("Leelawadee UI", 10.5f, FontStyle.Bold);
            lblRamStatusTitle.ForeColor = DarkTheme.Text;
            cardRamStatus.Controls.Add(lblRamStatusTitle);

            lblRamStatus = new Label();
            lblRamStatus.Location = new Point(14, 44);
            lblRamStatus.Size = new Size(536, 130);
            lblRamStatus.ForeColor = DarkTheme.Text;
            lblRamStatus.Text = "กำลังตรวจสอบ RAM...";
            cardRamStatus.Controls.Add(lblRamStatus);

            lblRamNote = new Label();
            lblRamNote.Location = new Point(14, 182);
            lblRamNote.Size = new Size(536, 56);
            lblRamNote.Font = new Font("Leelawadee UI", 8.5f);
            lblRamNote.ForeColor = DarkTheme.Muted;
            lblRamNote.Text = "หมายเหตุ: ค่าเริ่มต้นจำกัดแบบยืดหยุ่น ~1.5 GB / จอ (และพักอัตโนมัติ 10 วินาทีรอบช่วง Anti-AFK ขยับจอ) เพื่อลดโอกาสแรมเต็มโดยไม่ทำให้เซิฟ VIP ค้างหรือหลุด";
            cardRamStatus.Controls.Add(lblRamNote);

            btnTrimRamNow = new DarkButton();
            btnTrimRamNow.Kind = DarkButtonKind.Primary;
            btnTrimRamNow.Text = "ล้าง RAM ตอนนี้";
            btnTrimRamNow.Location = new Point(14, 256);
            btnTrimRamNow.Size = new Size(536, 36);
            btnTrimRamNow.Font = new Font("Leelawadee UI", 9.8f, FontStyle.Bold);
            btnTrimRamNow.Click += delegate { TriggerTrimRamNow(); };
            cardRamStatus.Controls.Add(btnTrimRamNow);
        }

        void BuildResourcePage()
        {
            cardResSettings = new DarkCard();
            cardResSettings.Location = new Point(0, 0);
            cardResSettings.Size = new Size(564, 224);
            pageResource.Controls.Add(cardResSettings);

            chkResourceEnabled = new CheckBox();
            chkResourceEnabled.Text = "เปิดโหมดประหยัดทรัพยากร (CPU / EcoQoS / ย่อหน้าต่าง)";
            chkResourceEnabled.Location = new Point(14, 14);
            chkResourceEnabled.AutoSize = true;
            chkResourceEnabled.BackColor = DarkTheme.CardBg;
            chkResourceEnabled.ForeColor = DarkTheme.Text;
            chkResourceEnabled.Font = new Font("Leelawadee UI", 10f, FontStyle.Bold);
            chkResourceEnabled.Checked = true;
            chkResourceEnabled.CheckedChanged += delegate { SetResourceEnabled(chkResourceEnabled.Checked); };
            cardResSettings.Controls.Add(chkResourceEnabled);

            lblCpuPriority = new Label();
            lblCpuPriority.Text = "ระดับความสำคัญ CPU:";
            lblCpuPriority.Location = new Point(14, 50);
            lblCpuPriority.AutoSize = true;
            lblCpuPriority.ForeColor = DarkTheme.Muted;
            cardResSettings.Controls.Add(lblCpuPriority);

            cmbCpuPriority = new DarkComboBox();
            cmbCpuPriority.Location = new Point(196, 46);
            cmbCpuPriority.Size = new Size(354, 28);
            cmbCpuPriority.Items.Add("ปกติ (Normal)");
            cmbCpuPriority.Items.Add("ต่ำกว่าปกติ (Below Normal)");
            cmbCpuPriority.Items.Add("ประหยัดสุด (Idle)");
            cmbCpuPriority.SelectedIndex = (int)CpuPriorityPreset.BelowNormal;
            cmbCpuPriority.SelectedIndexChanged += delegate
            {
                if (cmbCpuPriority.SelectedIndex >= 0)
                {
                    resourceSaver.CpuPriority = (CpuPriorityPreset)cmbCpuPriority.SelectedIndex;
                    if (!loadingSettings)
                    {
                        AppSettings.Current.CpuPriority = cmbCpuPriority.SelectedIndex;
                        AppSettings.SaveSoon();
                    }
                }
            };
            cardResSettings.Controls.Add(cmbCpuPriority);

            chkEcoQoS = new CheckBox();
            chkEcoQoS.Text = "โหมดประหยัดไฟ CPU (EcoQoS / Efficiency Mode)";
            chkEcoQoS.Location = new Point(14, 84);
            chkEcoQoS.AutoSize = true;
            chkEcoQoS.BackColor = DarkTheme.CardBg;
            chkEcoQoS.ForeColor = DarkTheme.Text;
            chkEcoQoS.Checked = true;
            chkEcoQoS.CheckedChanged += delegate
            {
                resourceSaver.EcoQoS = chkEcoQoS.Checked;
                if (!loadingSettings)
                {
                    AppSettings.Current.EcoQoS = chkEcoQoS.Checked;
                    AppSettings.SaveSoon();
                }
            };
            cardResSettings.Controls.Add(chkEcoQoS);

            lblAffinity = new Label();
            lblAffinity.Text = "จำกัด Core CPU:";
            lblAffinity.Location = new Point(14, 118);
            lblAffinity.AutoSize = true;
            lblAffinity.ForeColor = DarkTheme.Muted;
            cardResSettings.Controls.Add(lblAffinity);

            cmbAffinity = new DarkComboBox();
            cmbAffinity.Location = new Point(196, 114);
            cmbAffinity.Size = new Size(354, 28);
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
                {
                    resourceSaver.Affinity = (AffinityPreset)cmbAffinity.SelectedIndex;
                    if (!loadingSettings)
                    {
                        AppSettings.Current.Affinity = cmbAffinity.SelectedIndex;
                        AppSettings.SaveSoon();
                    }
                }
            };
            cardResSettings.Controls.Add(cmbAffinity);

            lblAutoMin = new Label();
            lblAutoMin.Text = "ย่อหน้าต่างที่ไม่ได้ใช้งาน:";
            lblAutoMin.Location = new Point(14, 152);
            lblAutoMin.AutoSize = true;
            lblAutoMin.ForeColor = DarkTheme.Muted;
            cardResSettings.Controls.Add(lblAutoMin);

            cmbAutoMin = new DarkComboBox();
            cmbAutoMin.Location = new Point(196, 148);
            cmbAutoMin.Size = new Size(150, 28);
            cmbAutoMin.Items.Add("ปิด");
            cmbAutoMin.Items.Add("15 วิ");
            cmbAutoMin.Items.Add("30 วิ");
            cmbAutoMin.Items.Add("60 วิ");
            cmbAutoMin.SelectedIndex = 2; // 30 วิ
            cmbAutoMin.SelectedIndexChanged += delegate
            {
                int idx = cmbAutoMin.SelectedIndex;
                if (idx >= 0 && idx < AutoMinChoices.Length)
                {
                    resourceSaver.AutoMinimizeSeconds = AutoMinChoices[idx];
                    if (!loadingSettings)
                    {
                        AppSettings.Current.AutoMinimizeSeconds = AutoMinChoices[idx];
                        AppSettings.SaveSoon();
                    }
                }
            };
            cardResSettings.Controls.Add(cmbAutoMin);

            chkBoostFg = new CheckBox();
            chkBoostFg.Text = "คืนพลังเต็มเมื่อคลิกเข้าจอที่เล่นอยู่ (Active Window Boost)";
            chkBoostFg.Location = new Point(14, 186);
            chkBoostFg.AutoSize = true;
            chkBoostFg.BackColor = DarkTheme.CardBg;
            chkBoostFg.ForeColor = DarkTheme.Text;
            chkBoostFg.Checked = true;
            chkBoostFg.CheckedChanged += delegate
            {
                resourceSaver.BoostForegroundWindow = chkBoostFg.Checked;
                if (!loadingSettings)
                {
                    AppSettings.Current.BoostActiveWindow = chkBoostFg.Checked;
                    AppSettings.SaveSoon();
                }
            };
            cardResSettings.Controls.Add(chkBoostFg);

            cardResStatus = new DarkCard();
            cardResStatus.Location = new Point(0, 236);
            cardResStatus.Size = new Size(564, 220);
            pageResource.Controls.Add(cardResStatus);

            lblResStatusTitle = new Label();
            lblResStatusTitle.Text = "สถานะประหยัดทรัพยากร & ตั้งค่าเกม";
            lblResStatusTitle.Location = new Point(14, 12);
            lblResStatusTitle.Size = new Size(340, 22);
            lblResStatusTitle.Font = new Font("Leelawadee UI", 10.5f, FontStyle.Bold);
            lblResStatusTitle.ForeColor = DarkTheme.Text;
            cardResStatus.Controls.Add(lblResStatusTitle);

            lblResourceStatus = new Label();
            lblResourceStatus.Location = new Point(14, 42);
            lblResourceStatus.Size = new Size(536, 116);
            lblResourceStatus.ForeColor = DarkTheme.Muted;
            lblResourceStatus.Text = "กำลังเริ่มโหมดประหยัดทรัพยากร...";
            cardResStatus.Controls.Add(lblResourceStatus);

            btnEconomyXml = new DarkButton();
            btnEconomyXml.Kind = DarkButtonKind.Secondary;
            btnEconomyXml.Text = "ตั้งค่าประหยัดใน Roblox (30 FPS / กราฟิก 1)";
            btnEconomyXml.Location = new Point(14, 170);
            btnEconomyXml.Size = new Size(536, 36);
            btnEconomyXml.Click += delegate { ApplyEconomyXml(); };
            cardResStatus.Controls.Add(btnEconomyXml);
        }

        void BuildWindowSettingsPage()
        {
            // Card 1: Window Arrange (y = 0..204)
            cardWindows = new DarkCard();
            cardWindows.Location = new Point(0, 0);
            cardWindows.Size = new Size(564, 204);
            pageWindowSettings.Controls.Add(cardWindows);

            lblWindowsTitle = new Label();
            lblWindowsTitle.Text = "จัดเรียงหน้าต่าง Roblox & ตั้งชื่อตามบัญชี";
            lblWindowsTitle.Location = new Point(14, 10);
            lblWindowsTitle.Size = new Size(440, 20);
            lblWindowsTitle.Font = new Font("Leelawadee UI", 10f, FontStyle.Bold);
            lblWindowsTitle.ForeColor = DarkTheme.Text;
            cardWindows.Controls.Add(lblWindowsTitle);

            lblArrangeCols = new Label();
            lblArrangeCols.Text = "คอลัมน์:";
            lblArrangeCols.Location = new Point(14, 42);
            lblArrangeCols.AutoSize = true;
            lblArrangeCols.ForeColor = DarkTheme.Muted;
            cardWindows.Controls.Add(lblArrangeCols);

            cmbArrangeCols = new DarkComboBox();
            cmbArrangeCols.Location = new Point(74, 38);
            cmbArrangeCols.Size = new Size(156, 28);
            cmbArrangeCols.Items.Add("อัตโนมัติ (Auto)");
            cmbArrangeCols.Items.Add("2 คอลัมน์");
            cmbArrangeCols.Items.Add("3 คอลัมน์");
            cmbArrangeCols.Items.Add("4 คอลัมน์");
            cmbArrangeCols.SelectedIndex = 0;
            cmbArrangeCols.SelectedIndexChanged += delegate
            {
                if (!loadingSettings && cmbArrangeCols.SelectedIndex >= 0 && cmbArrangeCols.SelectedIndex < ArrangeColChoices.Length)
                {
                    AppSettings.Current.ArrangeColumns = ArrangeColChoices[cmbArrangeCols.SelectedIndex];
                    AppSettings.SaveSoon();
                }
            };
            cardWindows.Controls.Add(cmbArrangeCols);

            lblArrangeMonitor = new Label();
            lblArrangeMonitor.Text = "จอภาพ:";
            lblArrangeMonitor.Location = new Point(246, 42);
            lblArrangeMonitor.AutoSize = true;
            lblArrangeMonitor.ForeColor = DarkTheme.Muted;
            cardWindows.Controls.Add(lblArrangeMonitor);

            cmbArrangeMonitor = new DarkComboBox();
            cmbArrangeMonitor.Location = new Point(300, 38);
            cmbArrangeMonitor.Size = new Size(250, 28);
            RefreshMonitorList(true);
            cmbArrangeMonitor.SelectedIndexChanged += delegate
            {
                if (!loadingSettings && cmbArrangeMonitor.SelectedIndex >= 0)
                {
                    AppSettings.Current.ArrangeMonitorIndex = cmbArrangeMonitor.SelectedIndex;
                    AppSettings.SaveSoon();
                }
            };
            cardWindows.Controls.Add(cmbArrangeMonitor);

            chkRenameWindows = new CheckBox();
            chkRenameWindows.Text = "ตั้งชื่อหน้าต่างตามบัญชี (เช่น Roblox — DisplayName (@user))";
            chkRenameWindows.Location = new Point(14, 74);
            chkRenameWindows.AutoSize = true;
            chkRenameWindows.BackColor = DarkTheme.CardBg;
            chkRenameWindows.ForeColor = DarkTheme.Text;
            chkRenameWindows.Checked = true;
            chkRenameWindows.CheckedChanged += delegate
            {
                if (loadingSettings) return;
                AppSettings.Current.RenameWindowsToAccount = chkRenameWindows.Checked;
                AppSettings.SaveSoon();
                if (chkRenameWindows.Checked)
                {
                    ApplyWindowTitlesIfEnabled();
                }
                else if (launcher != null)
                {
                    Dictionary<int, LaunchedAccountInfo> snap = launcher.GetPidAccountSnapshot();
                    if (snap != null && snap.Count > 0)
                        WindowArranger.RestoreDefaultTitles(snap.Keys);
                }
            };
            cardWindows.Controls.Add(chkRenameWindows);

            chkAutoArrange = new CheckBox();
            chkAutoArrange.Text = "จัดเรียงอัตโนมัติหลังเปิดครบ (เมื่อคิวเปิดเกมเสร็จสิ้น)";
            chkAutoArrange.Location = new Point(14, 100);
            chkAutoArrange.AutoSize = true;
            chkAutoArrange.BackColor = DarkTheme.CardBg;
            chkAutoArrange.ForeColor = DarkTheme.Text;
            chkAutoArrange.Checked = false;
            chkAutoArrange.CheckedChanged += delegate
            {
                if (loadingSettings) return;
                AppSettings.Current.AutoArrangeAfterLaunch = chkAutoArrange.Checked;
                AppSettings.SaveSoon();
                if (!chkAutoArrange.Checked) autoArrangePending = false;
            };
            cardWindows.Controls.Add(chkAutoArrange);

            btnArrangeGrid = new DarkButton();
            btnArrangeGrid.Kind = DarkButtonKind.Primary;
            btnArrangeGrid.Text = "จัดเรียงหน้าต่าง (Grid)";
            btnArrangeGrid.Location = new Point(14, 128);
            btnArrangeGrid.Size = new Size(244, 32);
            btnArrangeGrid.Font = new Font("Leelawadee UI", 9.4f, FontStyle.Bold);
            btnArrangeGrid.Click += delegate { OnArrangeGridClick(); };
            tip.SetToolTip(btnArrangeGrid, "จัดเรียงหน้าต่าง Roblox ทุกหน้าต่างเป็นตารางบนจอภาพที่เลือก (ไม่แย่งโฟกัส)");
            cardWindows.Controls.Add(btnArrangeGrid);

            btnArrangeCascade = new DarkButton();
            btnArrangeCascade.Kind = DarkButtonKind.Secondary;
            btnArrangeCascade.Text = "เรียงซ้อน (Cascade)";
            btnArrangeCascade.Location = new Point(266, 128);
            btnArrangeCascade.Size = new Size(140, 32);
            btnArrangeCascade.Click += delegate { OnArrangeCascadeClick(); };
            cardWindows.Controls.Add(btnArrangeCascade);

            btnRestoreAll = new DarkButton();
            btnRestoreAll.Kind = DarkButtonKind.Secondary;
            btnRestoreAll.Text = "กู้คืนทั้งหมด";
            btnRestoreAll.Location = new Point(414, 128);
            btnRestoreAll.Size = new Size(136, 32);
            btnRestoreAll.Click += delegate { OnRestoreAllWindowsClick(); };
            cardWindows.Controls.Add(btnRestoreAll);

            lblWindowsStatus = new Label();
            lblWindowsStatus.Location = new Point(14, 166);
            lblWindowsStatus.Size = new Size(536, 30);
            lblWindowsStatus.Font = new Font("Leelawadee UI", 8.5f);
            lblWindowsStatus.ForeColor = DarkTheme.Muted;
            lblWindowsStatus.Text = "พร้อมจัดเรียงหน้าต่าง Roblox — สามารถเรียกใช้งานได้จากปุ่มด้านบนหรือเมนูคลิกขวาในถาดระบบ";
            cardWindows.Controls.Add(lblWindowsStatus);

            // Card 2: App Settings, Freeze Detector, Webhooks & Updater (y = 212..456, height = 244)
            cardAppSettings = new DarkCard();
            cardAppSettings.Location = new Point(0, 212);
            cardAppSettings.Size = new Size(564, 244);
            pageWindowSettings.Controls.Add(cardAppSettings);

            lblAppSettingsTitle = new Label();
            lblAppSettingsTitle.Text = "ตั้งค่าโปรแกรม, กันเกมค้าง, แจ้งเตือน & อัปเดต";
            lblAppSettingsTitle.Location = new Point(14, 10);
            lblAppSettingsTitle.Size = new Size(480, 20);
            lblAppSettingsTitle.Font = new Font("Leelawadee UI", 10f, FontStyle.Bold);
            lblAppSettingsTitle.ForeColor = DarkTheme.Text;
            cardAppSettings.Controls.Add(lblAppSettingsTitle);

            chkStartWithWindows = new CheckBox();
            chkStartWithWindows.Text = "เปิดพร้อม Windows (รันอัตโนมัติแบบซ่อนในถาดระบบ)";
            chkStartWithWindows.Location = new Point(14, 36);
            chkStartWithWindows.AutoSize = true;
            chkStartWithWindows.BackColor = DarkTheme.CardBg;
            chkStartWithWindows.ForeColor = DarkTheme.Text;
            chkStartWithWindows.Checked = false;
            chkStartWithWindows.CheckedChanged += delegate
            {
                if (loadingSettings) return;
                bool want = chkStartWithWindows.Checked;
                if (!StartupManager.SetEnabled(want))
                {
                    bool prev = loadingSettings;
                    loadingSettings = true;
                    try { chkStartWithWindows.Checked = !want; }
                    finally { loadingSettings = prev; }
                    ShowMessage(StartupManager.LastError ?? "ตั้งค่าเปิดพร้อม Windows ไม่สำเร็จ",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                AppSettings.Current.StartWithWindows = want;
                AppSettings.SaveSoon();
            };
            cardAppSettings.Controls.Add(chkStartWithWindows);

            chkStartMinimizedToTray = new CheckBox();
            chkStartMinimizedToTray.Text = "เริ่มแบบซ่อนในถาดระบบ (Start Minimized to Tray)";
            chkStartMinimizedToTray.Location = new Point(14, 60);
            chkStartMinimizedToTray.AutoSize = true;
            chkStartMinimizedToTray.BackColor = DarkTheme.CardBg;
            chkStartMinimizedToTray.ForeColor = DarkTheme.Text;
            chkStartMinimizedToTray.Checked = false;
            chkStartMinimizedToTray.CheckedChanged += delegate
            {
                if (loadingSettings) return;
                AppSettings.Current.StartMinimizedToTray = chkStartMinimizedToTray.Checked;
                AppSettings.SaveSoon();
            };
            cardAppSettings.Controls.Add(chkStartMinimizedToTray);

            // Freeze Detector row (y = 85..113)
            chkFreezeDetect = new CheckBox();
            chkFreezeDetect.Text = "ตรวจจับเกมค้าง (Not Responding) แล้วเข้าใหม่";
            chkFreezeDetect.Location = new Point(14, 88);
            chkFreezeDetect.AutoSize = false;
            chkFreezeDetect.Size = new Size(358, 22);
            chkFreezeDetect.BackColor = DarkTheme.CardBg;
            chkFreezeDetect.ForeColor = DarkTheme.Text;
            chkFreezeDetect.Checked = true;
            chkFreezeDetect.CheckedChanged += delegate
            {
                bool en = chkFreezeDetect.Checked;
                freezeDetector.Enabled = en;
                if (cmbFreezeThreshold != null) cmbFreezeThreshold.Enabled = en;
                if (!loadingSettings)
                {
                    AppSettings.Current.FreezeDetectEnabled = en;
                    AppSettings.SaveSoon();
                }
            };
            tip.SetToolTip(chkFreezeDetect, "หากหน้าต่าง Roblox ที่เปิดจากโปรแกรมค้างต่อเนื่องเกินเวลาที่กำหนด จะปิดและ Rejoin ให้เฉพาะจอนั้นอัตโนมัติ");
            cardAppSettings.Controls.Add(chkFreezeDetect);

            lblFreezeThreshold = new Label();
            lblFreezeThreshold.Text = "ค้างเกิน:";
            lblFreezeThreshold.Location = new Point(380, 90);
            lblFreezeThreshold.Size = new Size(56, 20);
            lblFreezeThreshold.ForeColor = DarkTheme.Muted;
            cardAppSettings.Controls.Add(lblFreezeThreshold);

            cmbFreezeThreshold = new DarkComboBox();
            cmbFreezeThreshold.Location = new Point(442, 85);
            cmbFreezeThreshold.Size = new Size(108, 28);
            for (int i = 0; i < FreezeThresholdChoices.Length; i++)
                cmbFreezeThreshold.Items.Add(FreezeThresholdChoices[i] + " วิ");
            cmbFreezeThreshold.SelectedIndex = 1; // 45 วิ
            cmbFreezeThreshold.SelectedIndexChanged += delegate
            {
                int idx = cmbFreezeThreshold.SelectedIndex;
                if (idx >= 0 && idx < FreezeThresholdChoices.Length)
                {
                    int secs = FreezeThresholdChoices[idx];
                    freezeDetector.HungThresholdSeconds = secs;
                    if (!loadingSettings)
                    {
                        AppSettings.Current.FreezeThresholdSeconds = secs;
                        AppSettings.SaveSoon();
                    }
                }
            };
            tip.SetToolTip(cmbFreezeThreshold, "ระยะเวลาที่หน้าต่างค้างต่อเนื่องก่อนสั่งรีสตาร์ท (ช่วยหลีกเลี่ยงการเข้าใจผิดตอนโหลดแมพ)");
            cardAppSettings.Controls.Add(cmbFreezeThreshold);

            // Webhook Alerts row (y = 120..154)
            btnWebhookSettings = new DarkButton();
            btnWebhookSettings.Kind = DarkButtonKind.Secondary;
            btnWebhookSettings.Text = "แจ้งเตือน Discord / Telegram";
            btnWebhookSettings.Location = new Point(14, 121);
            btnWebhookSettings.Size = new Size(206, 32);
            btnWebhookSettings.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnWebhookSettings.Click += delegate { OnWebhookSettingsClick(); };
            tip.SetToolTip(btnWebhookSettings, "ตั้งค่าแจ้งเตือนเข้า Discord / Telegram เมื่อหลุด เกมค้าง เข้าใหม่ Cookie หมดอายุ หรือสรุปรายชั่วโมง (เข้ารหัส DPAPI)");
            cardAppSettings.Controls.Add(btnWebhookSettings);

            lblWebhookStatus = new Label();
            lblWebhookStatus.Location = new Point(230, 120);
            lblWebhookStatus.Size = new Size(320, 34);
            lblWebhookStatus.Font = new Font("Leelawadee UI", 8.4f);
            lblWebhookStatus.ForeColor = DarkTheme.Muted;
            lblWebhookStatus.Text = "ปิดการแจ้งเตือน (ยังไม่ได้ตั้งค่า)\nกดปุ่มเพื่อตั้งค่า Discord / Telegram Webhook";
            cardAppSettings.Controls.Add(lblWebhookStatus);

            // Auto-updater row (y = 160..194)
            btnCheckUpdate = new DarkButton();
            btnCheckUpdate.Kind = DarkButtonKind.Secondary;
            btnCheckUpdate.Text = "อัปเดตเป็นเวอร์ชันล่าสุด";
            btnCheckUpdate.Location = new Point(14, 161);
            btnCheckUpdate.Size = new Size(206, 32);
            btnCheckUpdate.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnCheckUpdate.Click += delegate { OnCheckUpdateClick(); };
            tip.SetToolTip(btnCheckUpdate, "เช็กเวอร์ชันล่าสุดจาก GitHub และอัปเดตโปรแกรม (หรือโฟลเดอร์โปรเจกต์) อัตโนมัติ");
            cardAppSettings.Controls.Add(btnCheckUpdate);

            lblUpdateStatus = new Label();
            lblUpdateStatus.Location = new Point(230, 160);
            lblUpdateStatus.Size = new Size(320, 34);
            lblUpdateStatus.Font = new Font("Leelawadee UI", 8.4f);
            lblUpdateStatus.ForeColor = DarkTheme.Muted;
            lblUpdateStatus.Text = "เวอร์ชันปัจจุบัน: " + AppUpdater.FormatVersion(AppUpdater.GetCurrentVersion()) + "\nกดปุ่มเพื่อตรวจสอบและอัปเดตจาก GitHub";
            cardAppSettings.Controls.Add(lblUpdateStatus);

            // Footer note (y = 200..236)
            lblSettingsNote = new Label();
            lblSettingsNote.Location = new Point(14, 200);
            lblSettingsNote.Size = new Size(536, 36);
            lblSettingsNote.Font = new Font("Leelawadee UI", 8.2f);
            lblSettingsNote.ForeColor = DarkTheme.Muted;
            lblSettingsNote.Text = "ตั้งค่าบันทึกอัตโนมัติใน settings.json (ไม่เก็บ Cookie/Webhook) • Webhook เข้ารหัส DPAPI แยกใน webhooks.dat\n" +
                                   "• รองรับอาร์กิวเมนต์ --tray • เมื่อกดอัปเดต ข้อมูลบัญชี / Preset / Webhook เดิมจะไม่หาย";
            cardAppSettings.Controls.Add(lblSettingsNote);
        }

        void BuildCloudPage()
        {
            cardCloudAuth = new DarkCard();
            cardCloudAuth.Location = new Point(0, 0);
            cardCloudAuth.Size = new Size(564, 242);
            pageCloud.Controls.Add(cardCloudAuth);

            lblCloudTitle = new Label();
            lblCloudTitle.Text = "บัญชีคลาวด์ & ซิงก์ข้ามเครื่อง (Zero-Knowledge E2EE)";
            lblCloudTitle.Location = new Point(14, 10);
            lblCloudTitle.Size = new Size(460, 22);
            lblCloudTitle.Font = new Font("Leelawadee UI", 10.5f, FontStyle.Bold);
            lblCloudTitle.ForeColor = DarkTheme.Text;
            cardCloudAuth.Controls.Add(lblCloudTitle);

            lblCloudServer = new Label();
            lblCloudServer.Text = "URL เซิร์ฟเวอร์:";
            lblCloudServer.Location = new Point(14, 44);
            lblCloudServer.Size = new Size(112, 20);
            lblCloudServer.ForeColor = DarkTheme.Muted;
            cardCloudAuth.Controls.Add(lblCloudServer);

            txtCloudServer = new DarkTextBox();
            txtCloudServer.Location = new Point(128, 40);
            txtCloudServer.Size = new Size(338, 28);
            txtCloudServer.TextChanged += delegate
            {
                if (!loadingSettings)
                {
                    AppSettings.Current.CloudServerUrl = (txtCloudServer.Text ?? "").Trim().TrimEnd('/');
                    AppSettings.SaveSoon();
                }
            };
            tip.SetToolTip(txtCloudServer, "ใส่ URL ของ Cloudflare Worker เช่น https://robloxmulti-vault.xxxx.workers.dev");
            cardCloudAuth.Controls.Add(txtCloudServer);

            btnOpenWebVault = new DarkButton();
            btnOpenWebVault.Kind = DarkButtonKind.Secondary;
            btnOpenWebVault.Text = "เปิดเว็บ";
            btnOpenWebVault.Location = new Point(472, 40);
            btnOpenWebVault.Size = new Size(78, 28);
            btnOpenWebVault.Click += delegate { OnOpenWebVaultClick(); };
            tip.SetToolTip(btnOpenWebVault, "เปิดหน้า Web Vault ในเบราว์เซอร์เพื่อดู/จัดการบัญชีและรหัสผ่านจากทุกที่");
            cardCloudAuth.Controls.Add(btnOpenWebVault);

            // Logged-out panel
            pnlCloudLoggedOut = new Panel();
            pnlCloudLoggedOut.Location = new Point(14, 76);
            pnlCloudLoggedOut.Size = new Size(536, 156);
            pnlCloudLoggedOut.BackColor = DarkTheme.CardBg;
            cardCloudAuth.Controls.Add(pnlCloudLoggedOut);

            lblCloudUser = new Label();
            lblCloudUser.Text = "ชื่อผู้ใช้:";
            lblCloudUser.Location = new Point(0, 6);
            lblCloudUser.Size = new Size(112, 20);
            lblCloudUser.ForeColor = DarkTheme.Muted;
            pnlCloudLoggedOut.Controls.Add(lblCloudUser);

            txtCloudUser = new DarkTextBox();
            txtCloudUser.Location = new Point(114, 2);
            txtCloudUser.Size = new Size(196, 28);
            pnlCloudLoggedOut.Controls.Add(txtCloudUser);

            lblCloudPass = new Label();
            lblCloudPass.Text = "รหัสผ่านหลัก:";
            lblCloudPass.Location = new Point(0, 40);
            lblCloudPass.Size = new Size(112, 20);
            lblCloudPass.ForeColor = DarkTheme.Muted;
            pnlCloudLoggedOut.Controls.Add(lblCloudPass);

            txtCloudPass = new DarkTextBox();
            txtCloudPass.Location = new Point(114, 36);
            txtCloudPass.Size = new Size(196, 28);
            txtCloudPass.UseSystemPasswordChar = true;
            pnlCloudLoggedOut.Controls.Add(txtCloudPass);

            chkCloudRemember = new CheckBox();
            chkCloudRemember.Text = "จำเซสชันบนเครื่องนี้";
            chkCloudRemember.Location = new Point(320, 6);
            chkCloudRemember.AutoSize = true;
            chkCloudRemember.BackColor = DarkTheme.CardBg;
            chkCloudRemember.ForeColor = DarkTheme.Text;
            chkCloudRemember.Checked = true;
            pnlCloudLoggedOut.Controls.Add(chkCloudRemember);

            lblCloudE2eeHint = new Label();
            lblCloudE2eeHint.Location = new Point(320, 32);
            lblCloudE2eeHint.Size = new Size(216, 40);
            lblCloudE2eeHint.Font = new Font("Leelawadee UI", 8.2f);
            lblCloudE2eeHint.ForeColor = DarkTheme.Muted;
            lblCloudE2eeHint.Text = "เข้ารหัส AES-256 บนเครื่องก่อนส่ง\nเซิร์ฟเวอร์ไม่เห็นรหัส/Cookie ของคุณ";
            pnlCloudLoggedOut.Controls.Add(lblCloudE2eeHint);

            btnCloudLogin = new DarkButton();
            btnCloudLogin.Kind = DarkButtonKind.Primary;
            btnCloudLogin.Text = "เข้าสู่ระบบ & ดึงข้อมูล";
            btnCloudLogin.Location = new Point(0, 78);
            btnCloudLogin.Size = new Size(184, 34);
            btnCloudLogin.Font = new Font("Leelawadee UI", 9.2f, FontStyle.Bold);
            btnCloudLogin.Click += delegate { OnCloudAuthClick(false); };
            pnlCloudLoggedOut.Controls.Add(btnCloudLogin);

            btnCloudRegister = new DarkButton();
            btnCloudRegister.Kind = DarkButtonKind.Secondary;
            btnCloudRegister.Text = "สมัครบัญชีใหม่";
            btnCloudRegister.Location = new Point(192, 78);
            btnCloudRegister.Size = new Size(172, 34);
            btnCloudRegister.Click += delegate { OnCloudAuthClick(true); };
            pnlCloudLoggedOut.Controls.Add(btnCloudRegister);

            lblCloudAuthHint = new Label();
            lblCloudAuthHint.Location = new Point(0, 120);
            lblCloudAuthHint.Size = new Size(536, 34);
            lblCloudAuthHint.Font = new Font("Leelawadee UI", 8.3f);
            lblCloudAuthHint.ForeColor = DarkTheme.Muted;
            lblCloudAuthHint.Text = "ใช้บัญชีเดียวกันได้ทั้งบนโปรแกรม Windows และหน้า Web Vault (วิธีตั้ง Cloudflare ฟรีอยู่ใน cloud\\README.md)";
            pnlCloudLoggedOut.Controls.Add(lblCloudAuthHint);

            // Logged-in panel
            pnlCloudLoggedIn = new Panel();
            pnlCloudLoggedIn.Location = new Point(14, 76);
            pnlCloudLoggedIn.Size = new Size(536, 156);
            pnlCloudLoggedIn.BackColor = DarkTheme.CardBg;
            pnlCloudLoggedIn.Visible = false;
            cardCloudAuth.Controls.Add(pnlCloudLoggedIn);

            lblCloudAccountInfo = new Label();
            lblCloudAccountInfo.Location = new Point(0, 4);
            lblCloudAccountInfo.Size = new Size(414, 22);
            lblCloudAccountInfo.Font = new Font("Leelawadee UI", 10f, FontStyle.Bold);
            lblCloudAccountInfo.ForeColor = DarkTheme.Success;
            pnlCloudLoggedIn.Controls.Add(lblCloudAccountInfo);

            btnCloudLogout = new DarkButton();
            btnCloudLogout.Kind = DarkButtonKind.Danger;
            btnCloudLogout.Text = "ออกจากระบบ";
            btnCloudLogout.Location = new Point(424, 0);
            btnCloudLogout.Size = new Size(112, 28);
            btnCloudLogout.Click += delegate { OnCloudLogoutClick(); };
            pnlCloudLoggedIn.Controls.Add(btnCloudLogout);

            lblCloudSyncDetail = new Label();
            lblCloudSyncDetail.Location = new Point(0, 28);
            lblCloudSyncDetail.Size = new Size(536, 20);
            lblCloudSyncDetail.Font = new Font("Leelawadee UI", 8.6f);
            lblCloudSyncDetail.ForeColor = DarkTheme.Muted;
            pnlCloudLoggedIn.Controls.Add(lblCloudSyncDetail);

            chkCloudAutoSync = new CheckBox();
            chkCloudAutoSync.Text = "ซิงก์อัตโนมัติเมื่อมีการเพิ่ม/แก้ไขบัญชี รหัสผ่าน เกมโปรด หรือตั้งค่า";
            chkCloudAutoSync.Location = new Point(0, 54);
            chkCloudAutoSync.AutoSize = true;
            chkCloudAutoSync.BackColor = DarkTheme.CardBg;
            chkCloudAutoSync.ForeColor = DarkTheme.Text;
            chkCloudAutoSync.Checked = true;
            chkCloudAutoSync.CheckedChanged += delegate
            {
                if (!loadingSettings)
                {
                    AppSettings.Current.CloudAutoSync = chkCloudAutoSync.Checked;
                    AppSettings.SaveSoon();
                }
            };
            pnlCloudLoggedIn.Controls.Add(chkCloudAutoSync);

            btnCloudSyncNow = new DarkButton();
            btnCloudSyncNow.Kind = DarkButtonKind.Primary;
            btnCloudSyncNow.Text = "ซิงก์คลาวด์ตอนนี้";
            btnCloudSyncNow.Location = new Point(0, 84);
            btnCloudSyncNow.Size = new Size(166, 34);
            btnCloudSyncNow.Font = new Font("Leelawadee UI", 9.2f, FontStyle.Bold);
            btnCloudSyncNow.Click += delegate { OnCloudSmartSyncClick(); };
            pnlCloudLoggedIn.Controls.Add(btnCloudSyncNow);

            btnCloudPush = new DarkButton();
            btnCloudPush.Kind = DarkButtonKind.Secondary;
            btnCloudPush.Text = "อัปโหลดขึ้นคลาวด์ (Push)";
            btnCloudPush.Location = new Point(174, 84);
            btnCloudPush.Size = new Size(176, 34);
            btnCloudPush.Click += delegate { OnCloudPushClick(false); };
            pnlCloudLoggedIn.Controls.Add(btnCloudPush);

            btnCloudPull = new DarkButton();
            btnCloudPull.Kind = DarkButtonKind.Secondary;
            btnCloudPull.Text = "ดึงจากคลาวด์ (Pull)";
            btnCloudPull.Location = new Point(358, 84);
            btnCloudPull.Size = new Size(178, 34);
            btnCloudPull.Click += delegate { OnCloudPullClick(false); };
            pnlCloudLoggedIn.Controls.Add(btnCloudPull);

            btnCloudChangePass = new DarkButton();
            btnCloudChangePass.Kind = DarkButtonKind.Ghost;
            btnCloudChangePass.Text = "เปลี่ยนรหัสผ่านหลัก";
            btnCloudChangePass.Location = new Point(0, 124);
            btnCloudChangePass.Size = new Size(172, 28);
            btnCloudChangePass.Click += delegate { OnCloudChangePasswordClick(); };
            pnlCloudLoggedIn.Controls.Add(btnCloudChangePass);

            btnCloudRevokeOthers = new DarkButton();
            btnCloudRevokeOthers.Kind = DarkButtonKind.Ghost;
            btnCloudRevokeOthers.Text = "ออกจากระบบทุกเครื่องอื่น";
            btnCloudRevokeOthers.Location = new Point(180, 124);
            btnCloudRevokeOthers.Size = new Size(192, 28);
            btnCloudRevokeOthers.Click += delegate { OnCloudRevokeOthersClick(); };
            pnlCloudLoggedIn.Controls.Add(btnCloudRevokeOthers);

            // Card 2: Portable .rmvault & Secrets
            cardCloudPortable = new DarkCard();
            cardCloudPortable.Location = new Point(0, 252);
            cardCloudPortable.Size = new Size(564, 204);
            pageCloud.Controls.Add(cardCloudPortable);

            lblPortableTitle = new Label();
            lblPortableTitle.Text = "คลังรหัสผ่าน & ไฟล์สำรองแบบพกพา (.rmvault)";
            lblPortableTitle.Location = new Point(14, 12);
            lblPortableTitle.Size = new Size(460, 22);
            lblPortableTitle.Font = new Font("Leelawadee UI", 10.5f, FontStyle.Bold);
            lblPortableTitle.ForeColor = DarkTheme.Text;
            cardCloudPortable.Controls.Add(lblPortableTitle);

            lblPortableDesc = new Label();
            lblPortableDesc.Location = new Point(14, 38);
            lblPortableDesc.Size = new Size(536, 36);
            lblPortableDesc.Font = new Font("Leelawadee UI", 8.6f);
            lblPortableDesc.ForeColor = DarkTheme.Muted;
            lblPortableDesc.Text = "เก็บทุกบัญชี Roblox, Cookie, รหัสผ่าน, 2FA, โน้ต, เกมโปรด และตั้งค่า เป็นไฟล์เดียวที่เข้ารหัส AES-256\n" +
                                   "พกไปเปิดในเครื่องอื่นหรือหน้า Web Vault ได้ทันที (ใช้งานได้แม้ยังไม่ได้ตั้งเซิร์ฟเวอร์คลาวด์)";
            cardCloudPortable.Controls.Add(lblPortableDesc);

            btnAddSecretAccount = new DarkButton();
            btnAddSecretAccount.Kind = DarkButtonKind.Primary;
            btnAddSecretAccount.Text = "+ เพิ่มบัญชี / รหัสผ่าน";
            btnAddSecretAccount.Location = new Point(14, 84);
            btnAddSecretAccount.Size = new Size(176, 34);
            btnAddSecretAccount.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnAddSecretAccount.Click += delegate { OnAddSecretAccountClick(); };
            cardCloudPortable.Controls.Add(btnAddSecretAccount);

            btnExportVaultFile = new DarkButton();
            btnExportVaultFile.Kind = DarkButtonKind.Secondary;
            btnExportVaultFile.Text = "ส่งออกไฟล์ .rmvault";
            btnExportVaultFile.Location = new Point(198, 84);
            btnExportVaultFile.Size = new Size(172, 34);
            btnExportVaultFile.Click += delegate { OnExportPortableVaultClick(); };
            cardCloudPortable.Controls.Add(btnExportVaultFile);

            btnImportVaultFile = new DarkButton();
            btnImportVaultFile.Kind = DarkButtonKind.Secondary;
            btnImportVaultFile.Text = "นำเข้าไฟล์ .rmvault";
            btnImportVaultFile.Location = new Point(378, 84);
            btnImportVaultFile.Size = new Size(172, 34);
            btnImportVaultFile.Click += delegate { OnImportPortableVaultClick(); };
            cardCloudPortable.Controls.Add(btnImportVaultFile);

            lblCloudStatusLog = new Label();
            lblCloudStatusLog.Location = new Point(14, 128);
            lblCloudStatusLog.Size = new Size(536, 64);
            lblCloudStatusLog.Font = new Font("Leelawadee UI", 8.7f);
            lblCloudStatusLog.ForeColor = DarkTheme.Muted;
            lblCloudStatusLog.Text = "พร้อมใช้งาน — คุณสามารถล็อกอินบัญชีคลาวด์เพื่อซิงก์ทุกเครื่อง หรือส่งออกไฟล์ .rmvault พกพาได้ทันที";
            cardCloudPortable.Controls.Add(lblCloudStatusLog);
        }

        // ---------------------------- Account Secrets & Cloud Vault Logic ----------------------------

        void OnEditAccountSecretsClick()
        {
            RobloxAccount selected = GetSelectedAccount();
            if (selected == null)
            {
                if (accounts.Count == 0)
                {
                    OnAddSecretAccountClick();
                    return;
                }
                ShowMessage("กรุณาคลิกเลือกบัญชีที่ต้องการดู/แก้ไขรหัสผ่านและโน้ตก่อน",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            EditAccountSecrets(selected);
        }

        void EditAccountSecrets(RobloxAccount current)
        {
            if (current == null) return;
            int realIdx = FindAccountIndex(current);
            if (realIdx < 0 || realIdx >= accounts.Count) return;

            using (AccountSecretsDialog dlg = new AccountSecretsDialog(accounts[realIdx]))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.ResultAccount == null) return;
                accounts[realIdx] = dlg.ResultAccount;
                string err;
                accountStore.Save(accounts, out err);
                RefreshTagFilterOptions(null);
                RefreshAccountsList();
                UpdateCloudUiState();
                ScheduleCloudAutoSync();
                showingSelectedAccountNote = true;
                lblLaunchStatus.Text = "บันทึกรหัสผ่าน/โน้ตของ " + dlg.ResultAccount.DisplayLabel() + " แล้ว";
                lblLaunchStatus.ForeColor = DarkTheme.Success;
            }
        }

        void OnAddSecretAccountClick()
        {
            using (AccountSecretsDialog dlg = new AccountSecretsDialog(null))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.ResultAccount == null) return;
                RobloxAccount added = dlg.ResultAccount;
                AccountStore.UpsertAccount(accounts, added);
                string err;
                accountStore.Save(accounts, out err);
                RefreshTagFilterOptions(null);
                RefreshAccountsList();
                UpdateCloudUiState();
                ScheduleCloudAutoSync();
                SetCloudStatus("เพิ่มบัญชี " + added.DisplayLabel() + " เข้าคลังข้อมูลแล้ว", DarkTheme.Success);
            }
        }

        void SetCloudStatus(string text, Color color)
        {
            if (lblCloudStatusLog == null) return;
            lblCloudStatusLog.ForeColor = color;
            lblCloudStatusLog.Text = text ?? "";
        }

        void UpdateCloudUiState()
        {
            if (pnlCloudLoggedIn == null || pnlCloudLoggedOut == null) return;
            bool loggedIn = cloudSession != null && cloudSession.IsValid();
            pnlCloudLoggedIn.Visible = loggedIn;
            pnlCloudLoggedOut.Visible = !loggedIn;

            if (loggedIn)
            {
                lblCloudAccountInfo.Text = "เข้าสู่ระบบแล้ว: " + cloudSession.Username + " (Rev #" + cloudSession.LastRevision + ")";
                string syncTime = string.IsNullOrEmpty(cloudSession.LastSyncUtc) ? "ยังไม่เคยซิงก์" : cloudSession.LastSyncUtc;
                lblCloudSyncDetail.Text = "ข้อมูลบนเครื่อง: " + accounts.Count + " บัญชี • " + presetStore.Count + " Preset • ซิงก์ล่าสุด: " + syncTime;
            }

            bool canAct = !cloudBusy;
            if (btnCloudLogin != null) btnCloudLogin.Enabled = canAct;
            if (btnCloudRegister != null) btnCloudRegister.Enabled = canAct;
            if (btnCloudSyncNow != null) btnCloudSyncNow.Enabled = canAct && loggedIn;
            if (btnCloudPush != null) btnCloudPush.Enabled = canAct && loggedIn;
            if (btnCloudPull != null) btnCloudPull.Enabled = canAct && loggedIn;
            if (btnCloudLogout != null) btnCloudLogout.Enabled = canAct && loggedIn;
            if (btnCloudChangePass != null) btnCloudChangePass.Enabled = canAct && loggedIn;
            if (btnCloudRevokeOthers != null) btnCloudRevokeOthers.Enabled = canAct && loggedIn;
            if (txtCloudServer != null) txtCloudServer.Enabled = canAct && !loggedIn;
        }

        void ScheduleCloudAutoSync()
        {
            if (loadingSettings || !enginesStarted) return;
            if (cloudSession == null || !cloudSession.IsValid()) return;
            if (!AppSettings.Current.CloudAutoSync) return;
            if (cloudAutoSyncTimer != null)
            {
                cloudAutoSyncTimer.Stop();
                cloudAutoSyncTimer.Start();
            }
        }

        void TriggerAutoCloudPushIfEnabled()
        {
            if (cloudBusy || cloudSession == null || !cloudSession.IsValid()) return;
            if (!AppSettings.Current.CloudAutoSync) return;
            OnCloudPushClick(true);
        }

        void StartStartupCloudCheck()
        {
            if (cloudSession == null || !cloudSession.IsValid() || !AppSettings.Current.CloudAutoSync) return;
            CloudSession snapSession = cloudSession;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Thread.Sleep(1800);
                    VaultPayload pulled;
                    int rev;
                    string updatedAt;
                    bool exists, unauth;
                    string err;
                    if (!CloudVaultClient.PullVault(snapSession, out pulled, out rev, out updatedAt, out exists, out unauth, out err))
                        return;
                    if (!exists || rev <= snapSession.LastRevision) return;

                    SafeUiInvoke(delegate
                    {
                        if (IsDisposed || cloudBusy || cloudSession == null) return;
                        ApplyCloudVaultPayload(pulled, true);
                        cloudSession.LastRevision = rev;
                        cloudSession.LastSyncUtc = updatedAt;
                        if (cloudRememberSession) CloudSessionStore.Save(cloudSession);
                        UpdateCloudUiState();
                        SetCloudStatus("ซิงก์ข้อมูลล่าสุดจากคลาวด์อัตโนมัติแล้ว (Rev #" + rev + ")", DarkTheme.Success);
                    });
                }
                catch { }
            });
        }

        void OnOpenWebVaultClick()
        {
            string raw = (txtCloudServer.Text ?? "").Trim();
            if (string.IsNullOrEmpty(raw) && cloudSession != null) raw = cloudSession.ServerUrl;
            string err;
            string url = CloudVaultClient.NormalizeServerUrl(raw, out err);
            if (url == null)
            {
                ShowMessage(err ?? "กรุณากรอก URL เซิร์ฟเวอร์ Cloud Vault ก่อน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try { Process.Start(url); }
            catch (Exception ex)
            {
                ShowMessage("เปิดเบราว์เซอร์ไม่สำเร็จ: " + ex.Message, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void OnCloudAuthClick(bool isRegister)
        {
            if (cloudBusy) return;
            string serverUrl = (txtCloudServer.Text ?? "").Trim();
            string username = (txtCloudUser.Text ?? "").Trim();
            string password = txtCloudPass.Text ?? "";
            bool remember = chkCloudRemember.Checked;

            string checkErr;
            if (CloudVaultClient.NormalizeServerUrl(serverUrl, out checkErr) == null)
            {
                ShowMessage(checkErr, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!CloudVaultClient.ValidateCredentialsInput(username, password, out checkErr))
            {
                ShowMessage(checkErr, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (isRegister)
            {
                DialogResult warn = ShowMessage(
                    "สำคัญมาก (Zero-Knowledge E2EE):\n" +
                    "รหัสผ่านหลักของคุณจะถูกใช้เข้ารหัสข้อมูลทั้งหมดบนเครื่องก่อนส่งขึ้นคลาวด์\n" +
                    "เซิร์ฟเวอร์ไม่มีรหัสผ่านของคุณ — หากลืมรหัสผ่านหลักจะไม่สามารถกู้คืนข้อมูลได้\n\n" +
                    "ยืนยันการสร้างบัญชี \"" + username + "\" ใช่หรือไม่?",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (warn != DialogResult.Yes) return;
            }

            cloudBusy = true;
            UpdateCloudUiState();
            SetCloudStatus(isRegister ? "กำลังสร้างกุญแจเข้ารหัสและสมัครบัญชี..." : "กำลังตรวจสอบรหัสผ่านและเชื่อมต่อคลาวด์...", DarkTheme.Text);

            ThreadPool.QueueUserWorkItem(delegate
            {
                CloudSession sess;
                int cloudRev = 0;
                string err;
                bool ok = isRegister
                    ? CloudVaultClient.Register(serverUrl, username, password, out sess, out err)
                    : CloudVaultClient.Login(serverUrl, username, password, out sess, out cloudRev, out err);

                SafeUiInvoke(delegate
                {
                    cloudBusy = false;
                    if (!ok || sess == null)
                    {
                        UpdateCloudUiState();
                        SetCloudStatus(err ?? "เข้าสู่ระบบไม่สำเร็จ", DarkTheme.Danger);
                        ShowMessage(err ?? "เข้าสู่ระบบไม่สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    txtCloudPass.Text = "";
                    cloudSession = sess;
                    cloudRememberSession = remember;
                    AppSettings.Current.CloudServerUrl = sess.ServerUrl;
                    AppSettings.SaveSoon();
                    if (remember) CloudSessionStore.Save(sess);
                    else CloudSessionStore.Clear();

                    UpdateCloudUiState();
                    if (isRegister)
                    {
                        SetCloudStatus("สร้างบัญชี " + sess.Username + " สำเร็จ! กำลังสำรองข้อมูลเครื่องนี้ขึ้นคลาวด์...", DarkTheme.Success);
                        if (accounts.Count > 0 || presetStore.Count > 0)
                            OnCloudPushClick(true);
                    }
                    else if (cloudRev > 0)
                    {
                        SetCloudStatus("เข้าสู่ระบบสำเร็จ! กำลังดึงข้อมูลจากคลาวด์ (Rev #" + cloudRev + ")...", DarkTheme.Accent);
                        OnCloudPullClick(false);
                    }
                    else
                    {
                        SetCloudStatus("เข้าสู่ระบบสำเร็จ (บัญชีนี้ยังไม่มีข้อมูลบนคลาวด์ — กด \"อัปโหลดขึ้นคลาวด์\" เพื่อเริ่มสำรอง)", DarkTheme.Success);
                    }
                });
            });
        }

        void OnCloudLogoutClick()
        {
            if (cloudBusy || cloudSession == null) return;
            CloudSession old = cloudSession;
            cloudSession = null;
            cloudRememberSession = false;
            if (cloudAutoSyncTimer != null) cloudAutoSyncTimer.Stop();
            CloudSessionStore.Clear();
            UpdateCloudUiState();
            SetCloudStatus("ออกจากระบบบัญชีคลาวด์แล้ว (ข้อมูลที่โหลดมาแล้วบนเครื่องยังคงอยู่)", DarkTheme.Muted);

            ThreadPool.QueueUserWorkItem(delegate { CloudVaultClient.Logout(old); });
        }

        void OnCloudSmartSyncClick()
        {
            if (cloudBusy || cloudSession == null || !cloudSession.IsValid()) return;
            CloudSession sess = cloudSession;
            VaultPayload localSnapshot = VaultPayload.FromLocalState(accounts, presetStore.GetAll(), AppSettings.Current);

            cloudBusy = true;
            UpdateCloudUiState();
            SetCloudStatus("กำลังซิงก์ข้อมูลสองทางกับคลาวด์ (เข้ารหัส E2EE)...", DarkTheme.Text);

            ThreadPool.QueueUserWorkItem(delegate
            {
                VaultPayload cloudPayload;
                int cloudRev;
                string cloudUpdated;
                bool exists, unauth;
                string pullErr;
                if (!CloudVaultClient.PullVault(sess, out cloudPayload, out cloudRev, out cloudUpdated, out exists, out unauth, out pullErr))
                {
                    SafeUiInvoke(delegate
                    {
                        cloudBusy = false;
                        if (unauth) HandleCloudUnauthorized();
                        UpdateCloudUiState();
                        SetCloudStatus(pullErr ?? "ซิงก์ไม่สำเร็จ", DarkTheme.Danger);
                        ShowMessage(pullErr ?? "ซิงก์ไม่สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                    return;
                }

                VaultPayload merged = new VaultPayload();
                if (exists && cloudPayload != null)
                {
                    merged.Accounts = VaultPayload.MergeAccounts(localSnapshot.Accounts, cloudPayload.Accounts);
                    merged.Presets = VaultPayload.MergePresets(localSnapshot.Presets, cloudPayload.Presets);
                    merged.Settings = localSnapshot.Settings ?? cloudPayload.Settings;
                }
                else
                {
                    merged = localSnapshot;
                }

                int newRev;
                string pushedAt;
                bool conflict, pushUnauth;
                int conflictRev;
                string pushErr;
                bool pushOk = CloudVaultClient.PushVault(sess, merged, cloudRev, false, out newRev, out pushedAt, out conflict, out conflictRev, out pushUnauth, out pushErr);

                SafeUiInvoke(delegate
                {
                    cloudBusy = false;
                    if (!pushOk)
                    {
                        if (pushUnauth) HandleCloudUnauthorized();
                        UpdateCloudUiState();
                        SetCloudStatus(pushErr ?? "อัปโหลดหลังรวมข้อมูลไม่สำเร็จ", DarkTheme.Danger);
                        ShowMessage(pushErr ?? "อัปโหลดหลังรวมข้อมูลไม่สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    ApplyCloudVaultPayload(merged, false);
                    sess.LastRevision = newRev;
                    sess.LastSyncUtc = pushedAt;
                    if (cloudRememberSession) CloudSessionStore.Save(sess);
                    UpdateCloudUiState();
                    SetCloudStatus("ซิงก์สำเร็จ! รวมข้อมูลทั้งสองฝั่งแล้ว (" + accounts.Count + " บัญชี, " + presetStore.Count + " Preset, Rev #" + newRev + ")", DarkTheme.Success);
                });
            });
        }

        void OnCloudPushClick(bool silent)
        {
            if (cloudBusy || cloudSession == null || !cloudSession.IsValid()) return;
            CloudSession sess = cloudSession;
            VaultPayload snapshot = VaultPayload.FromLocalState(accounts, presetStore.GetAll(), AppSettings.Current);
            int expectedRev = sess.LastRevision;

            cloudBusy = true;
            UpdateCloudUiState();
            if (!silent) SetCloudStatus("กำลังเข้ารหัสและอัปโหลดข้อมูลขึ้นคลาวด์...", DarkTheme.Text);

            ThreadPool.QueueUserWorkItem(delegate
            {
                int newRev;
                string updatedAt;
                bool conflict, unauth;
                int conflictRev;
                string err;
                bool ok = CloudVaultClient.PushVault(sess, snapshot, expectedRev, false, out newRev, out updatedAt, out conflict, out conflictRev, out unauth, out err);

                SafeUiInvoke(delegate
                {
                    cloudBusy = false;
                    if (ok)
                    {
                        sess.LastRevision = newRev;
                        sess.LastSyncUtc = updatedAt;
                        if (cloudRememberSession) CloudSessionStore.Save(sess);
                        UpdateCloudUiState();
                        SetCloudStatus("อัปโหลดขึ้นคลาวด์เรียบร้อย (Rev #" + newRev + " • " + accounts.Count + " บัญชี)", DarkTheme.Success);
                        return;
                    }

                    if (unauth) HandleCloudUnauthorized();
                    UpdateCloudUiState();

                    if (conflict && !silent)
                    {
                        DialogResult r = ShowMessage(
                            "ข้อมูลบนคลาวด์ถูกแก้ไขจากเครื่องอื่นแล้ว (Cloud Rev #" + conflictRev + " / เครื่องนี้ Rev #" + expectedRev + ")\n\n" +
                            "• กด Yes = รวมข้อมูลทั้งสองฝั่งแล้วซิงก์ใหม่ (แนะนำ — ข้อมูลไม่หาย)\n" +
                            "• กด No = เขียนทับคลาวด์ด้วยข้อมูลเครื่องนี้\n" +
                            "• กด Cancel = ยกเลิก",
                            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
                        if (r == DialogResult.Yes)
                        {
                            OnCloudSmartSyncClick();
                        }
                        else if (r == DialogResult.No)
                        {
                            ForcePushCloudVault(snapshot);
                        }
                        return;
                    }

                    SetCloudStatus(err ?? "อัปโหลดขึ้นคลาวด์ไม่สำเร็จ", DarkTheme.Warning);
                    if (!silent)
                        ShowMessage(err ?? "อัปโหลดขึ้นคลาวด์ไม่สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
            });
        }

        void ForcePushCloudVault(VaultPayload snapshot)
        {
            if (cloudBusy || cloudSession == null || !cloudSession.IsValid()) return;
            CloudSession sess = cloudSession;
            cloudBusy = true;
            UpdateCloudUiState();
            SetCloudStatus("กำลังเขียนทับข้อมูลบนคลาวด์...", DarkTheme.Text);

            ThreadPool.QueueUserWorkItem(delegate
            {
                int newRev;
                string updatedAt;
                bool conflict, unauth;
                int conflictRev;
                string err;
                bool ok = CloudVaultClient.PushVault(sess, snapshot, sess.LastRevision, true, out newRev, out updatedAt, out conflict, out conflictRev, out unauth, out err);

                SafeUiInvoke(delegate
                {
                    cloudBusy = false;
                    if (ok)
                    {
                        sess.LastRevision = newRev;
                        sess.LastSyncUtc = updatedAt;
                        if (cloudRememberSession) CloudSessionStore.Save(sess);
                        UpdateCloudUiState();
                        SetCloudStatus("เขียนทับข้อมูลบนคลาวด์เรียบร้อย (Rev #" + newRev + ")", DarkTheme.Success);
                    }
                    else
                    {
                        if (unauth) HandleCloudUnauthorized();
                        UpdateCloudUiState();
                        SetCloudStatus(err ?? "เขียนทับไม่สำเร็จ", DarkTheme.Danger);
                        ShowMessage(err ?? "เขียนทับไม่สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                });
            });
        }

        void OnCloudPullClick(bool silent)
        {
            if (cloudBusy || cloudSession == null || !cloudSession.IsValid()) return;
            CloudSession sess = cloudSession;
            cloudBusy = true;
            UpdateCloudUiState();
            if (!silent) SetCloudStatus("กำลังดึงและถอดรหัสข้อมูลจากคลาวด์...", DarkTheme.Text);

            ThreadPool.QueueUserWorkItem(delegate
            {
                VaultPayload pulled;
                int rev;
                string updatedAt;
                bool exists, unauth;
                string err;
                bool ok = CloudVaultClient.PullVault(sess, out pulled, out rev, out updatedAt, out exists, out unauth, out err);

                SafeUiInvoke(delegate
                {
                    cloudBusy = false;
                    if (!ok)
                    {
                        if (unauth) HandleCloudUnauthorized();
                        UpdateCloudUiState();
                        SetCloudStatus(err ?? "ดึงข้อมูลจากคลาวด์ไม่สำเร็จ", DarkTheme.Danger);
                        if (!silent) ShowMessage(err ?? "ดึงข้อมูลจากคลาวด์ไม่สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    if (!exists || pulled == null)
                    {
                        UpdateCloudUiState();
                        SetCloudStatus("ยังไม่มีข้อมูลเก็บไว้บนคลาวด์ — กด \"อัปโหลดขึ้นคลาวด์\" เพื่อเริ่มบันทึก", DarkTheme.Muted);
                        return;
                    }

                    bool merge = false;
                    if (!silent && (accounts.Count > 0 || presetStore.Count > 0))
                    {
                        DialogResult r = ShowMessage(
                            "พบข้อมูลบนคลาวด์: " + pulled.Accounts.Count + " บัญชี, " + pulled.Presets.Count + " Preset (Rev #" + rev + ")\n\n" +
                            "• กด Yes = รวมกับข้อมูลในเครื่องนี้ (Merge — ไม่ลบบัญชีเดิมในเครื่อง)\n" +
                            "• กด No = แทนที่ข้อมูลในเครื่องนี้ด้วยข้อมูลจากคลาวด์ทั้งหมด\n" +
                            "• กด Cancel = ยกเลิก",
                            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                        if (r == DialogResult.Cancel)
                        {
                            UpdateCloudUiState();
                            return;
                        }
                        merge = (r == DialogResult.Yes);
                    }

                    ApplyCloudVaultPayload(pulled, merge);
                    sess.LastRevision = rev;
                    sess.LastSyncUtc = updatedAt;
                    if (cloudRememberSession) CloudSessionStore.Save(sess);
                    UpdateCloudUiState();
                    SetCloudStatus("ดึงข้อมูลจากคลาวด์สำเร็จ! (" + accounts.Count + " บัญชี, " + presetStore.Count + " Preset, Rev #" + rev + ")", DarkTheme.Success);
                });
            });
        }

        void ApplyCloudVaultPayload(VaultPayload payload, bool mergeWithLocal)
        {
            if (payload == null) return;

            if (mergeWithLocal)
            {
                accounts = VaultPayload.MergeAccounts(accounts, payload.Accounts);
            }
            else
            {
                accounts = new List<RobloxAccount>(payload.Accounts ?? new List<RobloxAccount>());
            }
            string accErr;
            accountStore.Save(accounts, out accErr);

            List<GamePreset> targetPresets = mergeWithLocal
                ? VaultPayload.MergePresets(presetStore.GetAll(), payload.Presets)
                : (payload.Presets ?? new List<GamePreset>());
            string preErr;
            presetStore.ReplaceAll(targetPresets, out preErr);

            if (payload.Settings != null && payload.Settings.Count > 0)
            {
                bool prevLoading = loadingSettings;
                loadingSettings = true;
                try
                {
                    AppSettings.Current.ApplyFromCloudDictionary(payload.Settings);
                    ApplyLoadedSettings(AppSettings.Current);
                }
                finally
                {
                    loadingSettings = prevLoading;
                }
                AppSettings.Save();
            }

            RefreshTagFilterOptions(AppSettings.Current.LastAccountTagFilter);
            RefreshAccountsList();
            RefreshPresetsUi(null);
            UpdateLauncherUi();
        }

        void HandleCloudUnauthorized()
        {
            cloudSession = null;
            cloudRememberSession = false;
            CloudSessionStore.Clear();
            if (cloudAutoSyncTimer != null) cloudAutoSyncTimer.Stop();
        }

        void OnCloudChangePasswordClick()
        {
            if (cloudBusy || cloudSession == null || !cloudSession.IsValid()) return;
            using (CloudChangePasswordDialog dlg = new CloudChangePasswordDialog())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                CloudSession sess = cloudSession;
                VaultPayload snapshot = VaultPayload.FromLocalState(accounts, presetStore.GetAll(), AppSettings.Current);
                string curPw = dlg.CurrentPassword;
                string newPw = dlg.NewPassword;

                cloudBusy = true;
                UpdateCloudUiState();
                SetCloudStatus("กำลังเข้ารหัส Vault ใหม่ด้วยรหัสผ่านหลักใหม่...", DarkTheme.Text);

                ThreadPool.QueueUserWorkItem(delegate
                {
                    string err;
                    bool ok = CloudVaultClient.ChangeMasterPassword(sess, curPw, newPw, snapshot, out err);
                    SafeUiInvoke(delegate
                    {
                        cloudBusy = false;
                        if (ok)
                        {
                            if (cloudRememberSession) CloudSessionStore.Save(sess);
                            UpdateCloudUiState();
                            SetCloudStatus("เปลี่ยนรหัสผ่านหลักเรียบร้อย และออกจากระบบอุปกรณ์อื่นทั้งหมดแล้ว", DarkTheme.Success);
                            ShowMessage("เปลี่ยนรหัสผ่านหลักและเข้ารหัส Vault ใหม่เรียบร้อยแล้ว", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        else
                        {
                            UpdateCloudUiState();
                            SetCloudStatus(err ?? "เปลี่ยนรหัสผ่านหลักไม่สำเร็จ", DarkTheme.Danger);
                            ShowMessage(err ?? "เปลี่ยนรหัสผ่านหลักไม่สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    });
                });
            }
        }

        void OnCloudRevokeOthersClick()
        {
            if (cloudBusy || cloudSession == null || !cloudSession.IsValid()) return;
            if (ShowMessage("ต้องการออกจากระบบบนคอมพิวเตอร์และเบราว์เซอร์เครื่องอื่นทั้งหมดใช่หรือไม่?",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            CloudSession sess = cloudSession;
            cloudBusy = true;
            UpdateCloudUiState();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                bool ok = CloudVaultClient.RevokeOtherSessions(sess, out err);
                SafeUiInvoke(delegate
                {
                    cloudBusy = false;
                    UpdateCloudUiState();
                    SetCloudStatus(ok ? "ออกจากระบบอุปกรณ์อื่นทั้งหมดแล้ว" : (err ?? "ดำเนินการไม่สำเร็จ"),
                        ok ? DarkTheme.Success : DarkTheme.Warning);
                });
            });
        }

        void OnExportPortableVaultClick()
        {
            using (VaultPasswordPromptDialog pwDlg = new VaultPasswordPromptDialog(
                "ตั้งรหัสผ่านไฟล์สำรอง .rmvault",
                "กรอกรหัสผ่านสำหรับเข้ารหัสไฟล์ .rmvault (อย่างน้อย 8 ตัวอักษร):",
                true))
            {
                if (pwDlg.ShowDialog(this) != DialogResult.OK) return;

                using (SaveFileDialog sfd = new SaveFileDialog())
                {
                    sfd.Title = "บันทึกไฟล์ RobloxMulti Vault (.rmvault)";
                    sfd.Filter = "RobloxMulti Encrypted Vault (*.rmvault)|*.rmvault|JSON Files (*.json)|*.json";
                    sfd.FileName = "robloxmulti-vault-" + DateTime.Now.ToString("yyyyMMdd") + ".rmvault";
                    if (sfd.ShowDialog(this) != DialogResult.OK) return;

                    try
                    {
                        VaultPayload payload = VaultPayload.FromLocalState(accounts, presetStore.GetAll(), AppSettings.Current);
                        string bundleJson = VaultCrypto.ExportPortableBundle(payload, pwDlg.Password, VaultCrypto.DefaultKdfIterations);
                        File.WriteAllText(sfd.FileName, bundleJson, new UTF8Encoding(false));
                        SetCloudStatus("ส่งออกไฟล์เข้ารหัส .rmvault สำเร็จ: " + Path.GetFileName(sfd.FileName), DarkTheme.Success);
                        ShowMessage("ส่งออกไฟล์สำรองเข้ารหัส AES-256 เรียบร้อยแล้ว!\nนำไปเปิดใน RobloxMulti เครื่องอื่นหรือหน้า Web Vault ได้ทันที",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        SetCloudStatus("ส่งออกไฟล์ไม่สำเร็จ: " + ex.Message, DarkTheme.Danger);
                        ShowMessage("ส่งออกไฟล์ไม่สำเร็จ: " + ex.Message, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
        }

        void OnImportPortableVaultClick()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "เลือกไฟล์ RobloxMulti Vault (.rmvault)";
                ofd.Filter = "RobloxMulti Encrypted Vault (*.rmvault;*.json)|*.rmvault;*.json|All Files (*.*)|*.*";
                if (ofd.ShowDialog(this) != DialogResult.OK) return;

                using (VaultPasswordPromptDialog pwDlg = new VaultPasswordPromptDialog(
                    "ปลดล็อกไฟล์ .rmvault",
                    "กรอกรหัสผ่านหลักของไฟล์ .rmvault นี้เพื่อถอดรหัส:",
                    false))
                {
                    if (pwDlg.ShowDialog(this) != DialogResult.OK) return;

                    try
                    {
                        string text = File.ReadAllText(ofd.FileName, Encoding.UTF8);
                        VaultPayload imported = VaultCrypto.ImportPortableBundle(text, pwDlg.Password);
                        bool merge = false;
                        if (accounts.Count > 0 || presetStore.Count > 0)
                        {
                            DialogResult r = ShowMessage(
                                "ถอดรหัสสำเร็จ! พบ " + imported.Accounts.Count + " บัญชี, " + imported.Presets.Count + " Preset\n\n" +
                                "• กด Yes = รวมกับข้อมูลในเครื่องนี้ (Merge)\n" +
                                "• กด No = แทนที่ข้อมูลในเครื่องนี้ทั้งหมด\n" +
                                "• กด Cancel = ยกเลิก",
                                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                            if (r == DialogResult.Cancel) return;
                            merge = (r == DialogResult.Yes);
                        }

                        ApplyCloudVaultPayload(imported, merge);
                        UpdateCloudUiState();
                        ScheduleCloudAutoSync();
                        SetCloudStatus("นำเข้าไฟล์ .rmvault สำเร็จ (" + accounts.Count + " บัญชี, " + presetStore.Count + " Preset)", DarkTheme.Success);
                    }
                    catch (Exception ex)
                    {
                        SetCloudStatus("นำเข้าไฟล์ไม่สำเร็จ: " + ex.Message, DarkTheme.Danger);
                        ShowMessage("นำเข้าไฟล์ไม่สำเร็จ: " + ex.Message, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
        }

        void RefreshMonitorList(bool resetSelection)
        {
            if (cmbArrangeMonitor == null) return;
            bool prevLoading = loadingSettings;
            loadingSettings = true;
            try
            {
                int prevIndex = resetSelection ? 0 : cmbArrangeMonitor.SelectedIndex;
                List<MonitorInfo> monitors = WindowArranger.GetMonitors();
                cmbArrangeMonitor.Items.Clear();
                if (monitors == null || monitors.Count == 0)
                {
                    cmbArrangeMonitor.Items.Add("จอหลัก (Primary)");
                }
                else
                {
                    for (int i = 0; i < monitors.Count; i++)
                    {
                        cmbArrangeMonitor.Items.Add(monitors[i]);
                    }
                }
                if (prevIndex < 0 || prevIndex >= cmbArrangeMonitor.Items.Count) prevIndex = 0;
                if (cmbArrangeMonitor.Items.Count > 0) cmbArrangeMonitor.SelectedIndex = prevIndex;
            }
            finally
            {
                loadingSettings = prevLoading;
            }
        }

        void BuildTray()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new DarkToolStripRenderer();
            menu.ShowImageMargin = true;
            menu.BackColor = DarkTheme.CardBg;
            menu.ForeColor = DarkTheme.Text;

            menu.Items.Add("แสดงหน้าต่าง (Show)", null, delegate { ShowFromTray(); });
            menu.Items.Add(new ToolStripSeparator());

            trayPresetsMenu = new ToolStripMenuItem("เปิด Preset");
            ToolStripMenuItem emptyPreset = new ToolStripMenuItem("(ยังไม่มี Preset)");
            emptyPreset.Enabled = false;
            trayPresetsMenu.DropDownItems.Add(emptyPreset);
            menu.Items.Add(trayPresetsMenu);

            trayArrangeMenu = new ToolStripMenuItem("จัดเรียงหน้าต่าง");
            trayArrangeMenu.DropDownItems.Add("จัดเรียงแบบตาราง (Grid)", null, delegate { OnArrangeGridClick(); });
            trayArrangeMenu.DropDownItems.Add("เรียงซ้อน (Cascade)", null, delegate { OnArrangeCascadeClick(); });
            trayArrangeMenu.DropDownItems.Add(new ToolStripSeparator());
            trayArrangeMenu.DropDownItems.Add("กู้คืนหน้าต่างทั้งหมด", null, delegate { OnRestoreAllWindowsClick(); });
            trayArrangeMenu.DropDownItems.Add("ย่อหน้าต่างทั้งหมด", null, delegate { OnMinimizeAllWindowsClick(); });
            menu.Items.Add(trayArrangeMenu);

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
            trayCheckUpdate = new ToolStripMenuItem("อัปเดตเป็นเวอร์ชันล่าสุด");
            trayCheckUpdate.Click += delegate
            {
                if (IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke(new MethodInvoker(delegate { OnCheckUpdateClick(); }));
                }
                else
                {
                    OnCheckUpdateClick();
                }
            };
            menu.Items.Add(trayCheckUpdate);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("ออก (Exit)", null, delegate { ExitApp(); });

            tray = new NotifyIcon();
            tray.Icon = appIcon;
            tray.Text = "RobloxMulti";
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.DoubleClick += delegate { ShowFromTray(); };
        }

        DialogResult ShowMessage(string text, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            if (Visible && IsHandleCreated && !IsDisposed)
                return MessageBox.Show(this, text, "RobloxMulti", buttons, icon);
            return MessageBox.Show(text, "RobloxMulti", buttons, icon);
        }

        // ---------------------------- Game Presets ----------------------------
        void LoadSavedPresets()
        {
            string err;
            presetStore.Load(out err);
            RefreshPresetsUi(null);
        }

        void RefreshPresetsUi(string selectPresetId)
        {
            if (cmbPreset == null) return;
            List<GamePreset> list = presetStore.GetAll();
            bool prevLoading = loadingSettings;
            loadingSettings = true;
            try
            {
                string keepId = selectPresetId;
                if (string.IsNullOrEmpty(keepId))
                {
                    GamePreset cur = cmbPreset.SelectedItem as GamePreset;
                    if (cur != null) keepId = cur.Id;
                }

                cmbPreset.Items.Clear();
                if (list.Count == 0)
                {
                    cmbPreset.Items.Add("(ยังไม่มี Preset)");
                    cmbPreset.SelectedIndex = 0;
                    cmbPreset.Enabled = false;
                    btnLaunchPreset.Enabled = false;
                    btnEditPreset.Enabled = false;
                    btnDeletePreset.Enabled = false;
                }
                else
                {
                    int targetIdx = 0;
                    for (int i = 0; i < list.Count; i++)
                    {
                        cmbPreset.Items.Add(list[i]);
                        if (!string.IsNullOrEmpty(keepId) &&
                            string.Equals(list[i].Id, keepId, StringComparison.OrdinalIgnoreCase))
                        {
                            targetIdx = i;
                        }
                    }
                    cmbPreset.Enabled = true;
                    cmbPreset.SelectedIndex = targetIdx;
                    btnLaunchPreset.Enabled = true;
                    btnEditPreset.Enabled = true;
                    btnDeletePreset.Enabled = true;
                }
            }
            finally
            {
                loadingSettings = prevLoading;
            }

            UpdatePresetComboTooltip();
            if (trayPresetsMenu != null)
            {
                GamePresetMenuHelper.PopulateSubMenu(trayPresetsMenu, presetStore, OnTrayPresetClicked);
            }
        }

        void OnTrayPresetClicked(GamePreset preset)
        {
            if (preset == null || IsDisposed) return;
            if (IsHandleCreated)
            {
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        if (!IsDisposed) LaunchPreset(preset);
                    }));
                    return;
                }
                catch { }
            }
            LaunchPreset(preset);
        }

        GamePreset GetSelectedPreset()
        {
            if (cmbPreset == null) return null;
            return cmbPreset.SelectedItem as GamePreset;
        }

        void UpdatePresetComboTooltip()
        {
            if (tip == null || cmbPreset == null) return;
            GamePreset p = GetSelectedPreset();
            if (p == null)
            {
                tip.SetToolTip(cmbPreset, "ยังไม่มี Preset ที่บันทึกไว้ — กด \"บันทึกเป็น Preset\" เพื่อสร้างใหม่");
                return;
            }
            string mode = p.IsVip ? "เซิฟ VIP" : "เซิฟปกติ";
            string accInfo = (p.AccountIds != null && p.AccountIds.Count > 0)
                ? (p.AccountIds.Count + " บัญชี")
                : "ใช้บัญชีที่ติ๊กไว้ปัจจุบัน";
            tip.SetToolTip(cmbPreset, p.DisplayLabel() + " • " + mode + " • " + accInfo);
        }

        List<KeyValuePair<long, string>> BuildPresetAccountChoices()
        {
            List<KeyValuePair<long, string>> list = new List<KeyValuePair<long, string>>();
            for (int i = 0; i < accounts.Count; i++)
            {
                RobloxAccount a = accounts[i];
                if (a != null && a.UserId > 0)
                    list.Add(new KeyValuePair<long, string>(a.UserId, a.DisplayLabel()));
            }
            return list;
        }

        void OnPresetSelectionChanged()
        {
            UpdatePresetComboTooltip();
        }

        void OnLaunchPresetClick()
        {
            GamePreset p = GetSelectedPreset();
            if (p == null)
            {
                ShowMessage("ยังไม่มี Preset ที่เลือก", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            LaunchPreset(p);
        }

        void LaunchPreset(GamePreset preset)
        {
            if (preset == null) return;

            LaunchTargetSpec spec;
            string parseErr;
            if (!GamePresetHelper.TryBuildLaunchTarget(preset, out spec, out parseErr))
            {
                ShowMessage(parseErr, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            List<RobloxAccount> selected;
            int missing;
            string accErr;
            if (!GamePresetHelper.ResolveTargetAccounts(preset, accounts, out selected, out missing, out accErr))
            {
                ShowMessage(accErr, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!IsActive)
            {
                DialogResult r = ShowMessage(
                    "สถานะ Multi-Instance ยังไม่พร้อม (Failed) — หากมี Roblox เดิมหรือโหมด TrayMode ค้างอยู่ อาจเปิดได้เพียงจอเดียว\n\n" +
                    "แนะนำให้กด \"ปิด Roblox ทั้งหมด\" ก่อน ต้องการดำเนินการเปิดต่อหรือไม่?",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r != DialogResult.Yes) return;
            }

            // Sync Page 1 inputs with the launched preset and persist
            bool prevLoading = loadingSettings;
            loadingSettings = true;
            try
            {
                rbVip.Checked = preset.IsVip;
                rbNormal.Checked = !preset.IsVip;
                UpdateServerModeLabels();
                txtServerInput.Text = preset.GameInput ?? "";
                txtJobId.Text = preset.JobId ?? "";
            }
            finally
            {
                loadingSettings = prevLoading;
            }

            AppSettings s = AppSettings.Current;
            s.LaunchVipMode = preset.IsVip;
            if (preset.IsVip)
            {
                s.LastVipLink = preset.GameInput ?? "";
                s.LastVipLinkCode = preset.JobId ?? "";
            }
            else
            {
                s.LastGameInput = preset.GameInput ?? "";
                s.LastJobId = preset.JobId ?? "";
            }
            AppSettings.SaveSoon();

            string markErr;
            presetStore.MarkUsed(preset.Id, out markErr);
            RefreshPresetsUi(preset.Id);

            showingSelectedAccountNote = false;
            launcher.EnqueueLaunch(selected, spec);
            UpdateLauncherUi();

            if (missing > 0)
            {
                showingSelectedAccountNote = true;
                lblLaunchStatus.ForeColor = DarkTheme.Warning;
                lblLaunchStatus.Text = "เปิด Preset \"" + preset.Name + "\" (" + selected.Count +
                    " บัญชี • ข้าม " + missing + " บัญชีที่ถูกลบไปแล้ว)";
            }

            if (!Visible && tray != null)
            {
                try
                {
                    tray.ShowBalloonTip(2500, "RobloxMulti — เปิด Preset",
                        preset.DisplayLabel() + " (" + selected.Count + " บัญชี)", ToolTipIcon.Info);
                }
                catch { }
            }
        }

        void OnSavePresetClick()
        {
            GamePreset draft = new GamePreset();
            draft.ServerMode = rbVip.Checked ? PresetServerMode.Vip : PresetServerMode.Normal;
            draft.GameInput = (txtServerInput.Text ?? "").Trim();
            draft.JobId = (txtJobId.Text ?? "").Trim();
            draft.AccountIds = GetCheckedAccountIds();

            using (PresetEditorDialog dlg = new PresetEditorDialog(BuildPresetAccountChoices(), draft, false))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Result != null)
                {
                    string err;
                    if (!presetStore.Add(dlg.Result, out err))
                    {
                        ShowMessage(err ?? "บันทึก Preset ไม่สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    RefreshPresetsUi(dlg.Result.Id);
                    UpdateCloudUiState();
                    ScheduleCloudAutoSync();
                    showingSelectedAccountNote = true;
                    lblLaunchStatus.ForeColor = DarkTheme.Success;
                    lblLaunchStatus.Text = "บันทึก Preset \"" + dlg.Result.DisplayLabel() + "\" แล้ว";
                }
            }
        }

        void OnEditPresetClick()
        {
            GamePreset current = GetSelectedPreset();
            if (current == null)
            {
                ShowMessage("กรุณาเลือก Preset ที่ต้องการแก้ไขก่อน", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (PresetEditorDialog dlg = new PresetEditorDialog(BuildPresetAccountChoices(), current, true))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Result != null)
                {
                    string err;
                    if (!presetStore.Update(dlg.Result, out err))
                    {
                        ShowMessage(err ?? "อัปเดต Preset ไม่สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    RefreshPresetsUi(dlg.Result.Id);
                    UpdateCloudUiState();
                    ScheduleCloudAutoSync();
                    showingSelectedAccountNote = true;
                    lblLaunchStatus.ForeColor = DarkTheme.Success;
                    lblLaunchStatus.Text = "อัปเดต Preset \"" + dlg.Result.DisplayLabel() + "\" แล้ว";
                }
            }
        }

        void OnDeletePresetClick()
        {
            GamePreset current = GetSelectedPreset();
            if (current == null)
            {
                ShowMessage("กรุณาเลือก Preset ที่ต้องการลบก่อน", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult r = ShowMessage(
                "ต้องการลบ Preset \"" + current.DisplayLabel() + "\" หรือไม่?",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;

            string err;
            if (!presetStore.Delete(current.Id, out err))
            {
                ShowMessage(err ?? "ลบ Preset ไม่สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            RefreshPresetsUi(null);
            UpdateCloudUiState();
            ScheduleCloudAutoSync();
            showingSelectedAccountNote = true;
            lblLaunchStatus.ForeColor = DarkTheme.Muted;
            lblLaunchStatus.Text = "ลบ Preset \"" + current.DisplayLabel() + "\" แล้ว";
        }

        // ---------------------------- Window Arranger ----------------------------
        int GetSelectedArrangeColumns()
        {
            if (cmbArrangeCols == null) return 0;
            int idx = cmbArrangeCols.SelectedIndex;
            if (idx >= 0 && idx < ArrangeColChoices.Length) return ArrangeColChoices[idx];
            return 0;
        }

        int GetSelectedMonitorIndex()
        {
            if (cmbArrangeMonitor == null || cmbArrangeMonitor.SelectedIndex < 0) return 0;
            return cmbArrangeMonitor.SelectedIndex;
        }

        List<long> GetAccountOrderUserIds()
        {
            List<long> ids = new List<long>();
            for (int i = 0; i < accounts.Count; i++)
            {
                if (accounts[i] != null && accounts[i].UserId > 0)
                    ids.Add(accounts[i].UserId);
            }
            return ids;
        }

        void OnArrangeGridClick()
        {
            int cols = GetSelectedArrangeColumns();
            int monIdx = GetSelectedMonitorIndex();
            List<int> order = launcher != null ? launcher.GetOrderedPids(GetAccountOrderUserIds()) : null;
            int count = WindowArranger.ArrangeGrid(cols, monIdx, order);
            ApplyWindowTitlesIfEnabled();

            if (lblWindowsStatus != null)
            {
                if (count > 0)
                {
                    lblWindowsStatus.ForeColor = DarkTheme.Success;
                    lblWindowsStatus.Text = "จัดเรียงหน้าต่างแบบตาราง (Grid) แล้ว " + count + " หน้าต่าง (" +
                        (cols <= 0 ? "Auto" : (cols + " คอลัมน์")) + " • จอ " + (monIdx + 1) + ")";
                }
                else
                {
                    lblWindowsStatus.ForeColor = DarkTheme.Muted;
                    lblWindowsStatus.Text = "ไม่พบหน้าต่าง Roblox ที่เปิดอยู่สำหรับจัดเรียง";
                }
            }
        }

        void OnArrangeCascadeClick()
        {
            int monIdx = GetSelectedMonitorIndex();
            List<int> order = launcher != null ? launcher.GetOrderedPids(GetAccountOrderUserIds()) : null;
            int count = WindowArranger.ArrangeCascade(monIdx, order);
            ApplyWindowTitlesIfEnabled();

            if (lblWindowsStatus != null)
            {
                if (count > 0)
                {
                    lblWindowsStatus.ForeColor = DarkTheme.Success;
                    lblWindowsStatus.Text = "จัดเรียงหน้าต่างแบบซ้อน (Cascade) แล้ว " + count + " หน้าต่าง (จอ " + (monIdx + 1) + ")";
                }
                else
                {
                    lblWindowsStatus.ForeColor = DarkTheme.Muted;
                    lblWindowsStatus.Text = "ไม่พบหน้าต่าง Roblox ที่เปิดอยู่สำหรับจัดเรียง";
                }
            }
        }

        void OnRestoreAllWindowsClick()
        {
            int count = WindowArranger.RestoreAll();
            ApplyWindowTitlesIfEnabled();
            if (lblWindowsStatus != null)
            {
                lblWindowsStatus.ForeColor = count > 0 ? DarkTheme.Success : DarkTheme.Muted;
                lblWindowsStatus.Text = count > 0
                    ? "กู้คืนหน้าต่าง Roblox ที่ย่ออยู่แล้ว " + count + " หน้าต่าง"
                    : "ไม่มีหน้าต่าง Roblox ที่ย่ออยู่";
            }
        }

        void OnMinimizeAllWindowsClick()
        {
            int count = WindowArranger.MinimizeAll();
            if (lblWindowsStatus != null)
            {
                lblWindowsStatus.ForeColor = count > 0 ? DarkTheme.Text : DarkTheme.Muted;
                lblWindowsStatus.Text = count > 0
                    ? "ย่อหน้าต่าง Roblox แล้ว " + count + " หน้าต่าง"
                    : "ไม่พบหน้าต่าง Roblox ที่เปิดอยู่";
            }
        }

        void ApplyWindowTitlesIfEnabled()
        {
            if (launcher == null || chkRenameWindows == null || !chkRenameWindows.Checked) return;
            Dictionary<int, string> map = launcher.GetPidTitleSnapshot();
            if (map != null && map.Count > 0)
                WindowArranger.ApplyTitles(map);
        }

        void CheckPendingAutoArrange()
        {
            if (launcher == null) return;
            int batch = launcher.CompletedBatchCount;
            if (batch != lastHandledBatchCount)
            {
                lastHandledBatchCount = batch;
                if (chkAutoArrange != null && chkAutoArrange.Checked)
                {
                    List<int> pids = launcher.GetActiveSessionPids();
                    if (pids != null && pids.Count > 0)
                    {
                        autoArrangePending = true;
                        autoArrangeTargetPids = pids;
                        autoArrangeDeadlineUtc = DateTime.UtcNow.AddSeconds(12);
                    }
                }
            }

            if (!autoArrangePending) return;

            bool ready = false;
            if (autoArrangeTargetPids == null || autoArrangeTargetPids.Count == 0)
            {
                ready = true;
            }
            else
            {
                int visibleTarget = WindowArranger.CountWindowsForPids(autoArrangeTargetPids);
                if (visibleTarget >= autoArrangeTargetPids.Count || DateTime.UtcNow >= autoArrangeDeadlineUtc)
                    ready = true;
            }

            if (ready)
            {
                autoArrangePending = false;
                autoArrangeTargetPids = null;
                int cols = GetSelectedArrangeColumns();
                int monIdx = GetSelectedMonitorIndex();
                List<int> order = launcher.GetOrderedPids(GetAccountOrderUserIds());
                int arranged = WindowArranger.ArrangeGrid(cols, monIdx, order);
                ApplyWindowTitlesIfEnabled();
                if (arranged > 0 && lblWindowsStatus != null)
                {
                    lblWindowsStatus.ForeColor = DarkTheme.Success;
                    lblWindowsStatus.Text = "จัดเรียงอัตโนมัติหลังเปิดครบแล้ว " + arranged + " หน้าต่าง (" +
                        (cols <= 0 ? "Auto" : (cols + " คอลัมน์")) + " • จอ " + (monIdx + 1) + ")";
                }
            }
        }

        static ToolTip CreateDarkToolTip()
        {
            ToolTip tt = new ToolTip();
            tt.OwnerDraw = true;
            tt.BackColor = DarkTheme.CardBg;
            tt.ForeColor = DarkTheme.Text;
            tt.Draw += delegate(object s, DrawToolTipEventArgs e)
            {
                using (SolidBrush bg = new SolidBrush(DarkTheme.CardBg))
                using (Pen border = new Pen(DarkTheme.CardBorder))
                {
                    e.Graphics.FillRectangle(bg, e.Bounds);
                    e.Graphics.DrawRectangle(border, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                }
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, e.Font, e.Bounds, DarkTheme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
            };
            return tt;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            InitializeRuntime(true);
        }

        void InitializeRuntime(bool interactive)
        {
            if (enginesStarted) return;
            enginesStarted = true;

            if (interactive)
            {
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
            }

            ActivateSingleton(false);
            antiAfk.Start();
            resourceSaver.Start();
            launcher.Start();
            UpdateUi(true);
            timer.Start();
            if (hourlySummaryTimer != null) hourlySummaryTimer.Start();
            StartSilentUpdateCheck();
            StartStartupCloudCheck();
        }

        void SafeUiInvoke(MethodInvoker action)
        {
            if (action == null || IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch { }
        }

        void StartSilentUpdateCheck()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Thread.Sleep(2500);
                    UpdateCheckResult res = AppUpdater.CheckForUpdate();
                    SafeUiInvoke(delegate
                    {
                        if (updateBusy || IsDisposed) return;
                        if (res != null && res.Success)
                        {
                            lastUpdateResult = res;
                            ApplyUpdateResultToUi(res);
                        }
                    });
                }
                catch { }
            });
        }

        void ApplyUpdateResultToUi(UpdateCheckResult res)
        {
            if (res == null || !res.Success) return;
            string curVer = AppUpdater.FormatVersion(res.CurrentVersion);
            string latVer = AppUpdater.FormatVersion(res.LatestVersion);

            if (res.HasUpdate)
            {
                if (btnSidebarUpdate != null)
                {
                    btnSidebarUpdate.Kind = DarkButtonKind.Primary;
                    btnSidebarUpdate.Text = "อัปเดต " + latVer + "!";
                    btnSidebarUpdate.Invalidate();
                }
                if (btnCheckUpdate != null)
                {
                    btnCheckUpdate.Kind = DarkButtonKind.Primary;
                    btnCheckUpdate.Text = "อัปเดตเป็น " + latVer;
                    btnCheckUpdate.Invalidate();
                }
                if (lblUpdateStatus != null)
                {
                    lblUpdateStatus.ForeColor = DarkTheme.Accent;
                    lblUpdateStatus.Text = "พบเวอร์ชันใหม่ " + latVer + " (ปัจจุบัน " + curVer + ")\nแหล่งข้อมูล: " + res.SourceKind + " • กดปุ่มเพื่ออัปเดตทันที";
                }
                if (trayCheckUpdate != null)
                {
                    trayCheckUpdate.Text = "อัปเดตเป็น " + latVer + " (เวอร์ชันใหม่!)";
                }
            }
            else
            {
                if (btnSidebarUpdate != null)
                {
                    btnSidebarUpdate.Kind = DarkButtonKind.Secondary;
                    btnSidebarUpdate.Text = "อัปเดตเวอร์ชัน";
                    btnSidebarUpdate.Invalidate();
                }
                if (btnCheckUpdate != null)
                {
                    btnCheckUpdate.Kind = DarkButtonKind.Secondary;
                    btnCheckUpdate.Text = "อัปเดตเป็นเวอร์ชันล่าสุด";
                    btnCheckUpdate.Invalidate();
                }
                if (lblUpdateStatus != null)
                {
                    lblUpdateStatus.ForeColor = DarkTheme.Success;
                    lblUpdateStatus.Text = "เป็นเวอร์ชันล่าสุดแล้ว (" + curVer + ")\n" + res.SourceKind + ": " + res.TagOrCommit;
                }
                if (trayCheckUpdate != null)
                {
                    trayCheckUpdate.Text = "อัปเดตเป็นเวอร์ชันล่าสุด";
                }
            }
        }

        void SetUpdateUiBusy(bool busy, string statusText)
        {
            updateBusy = busy;
            if (btnSidebarUpdate != null)
            {
                btnSidebarUpdate.Enabled = !busy;
                if (busy) btnSidebarUpdate.Text = "กำลังอัปเดต...";
            }
            if (btnCheckUpdate != null)
            {
                btnCheckUpdate.Enabled = !busy;
                if (busy) btnCheckUpdate.Text = "กำลังดำเนินการ...";
            }
            if (trayCheckUpdate != null)
            {
                trayCheckUpdate.Enabled = !busy;
            }
            if (lblUpdateStatus != null && !string.IsNullOrEmpty(statusText))
            {
                lblUpdateStatus.ForeColor = DarkTheme.Text;
                lblUpdateStatus.Text = statusText;
            }
        }

        void OnCheckUpdateClick()
        {
            if (updateBusy) return;
            SetUpdateUiBusy(true, "กำลังตรวจสอบเวอร์ชันล่าสุดจาก GitHub...");

            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateCheckResult res = AppUpdater.CheckForUpdate();
                SafeUiInvoke(delegate { HandleInteractiveUpdateCheck(res); });
            });
        }

        void HandleInteractiveUpdateCheck(UpdateCheckResult res)
        {
            SetUpdateUiBusy(false, null);

            if (res == null || !res.Success)
            {
                if (lastUpdateResult != null && lastUpdateResult.Success)
                    ApplyUpdateResultToUi(lastUpdateResult);
                else
                {
                    if (btnSidebarUpdate != null) btnSidebarUpdate.Text = "อัปเดตเวอร์ชัน";
                    if (btnCheckUpdate != null) btnCheckUpdate.Text = "อัปเดตเป็นเวอร์ชันล่าสุด";
                    if (lblUpdateStatus != null)
                    {
                        lblUpdateStatus.ForeColor = DarkTheme.Warning;
                        lblUpdateStatus.Text = "ตรวจสอบอัปเดตไม่สำเร็จ\nลองเช็กการเชื่อมต่ออินเทอร์เน็ตแล้วลองใหม่";
                    }
                }

                string errMsg = (res != null && !string.IsNullOrEmpty(res.Error))
                    ? res.Error
                    : "ไม่สามารถตรวจสอบเวอร์ชันล่าสุดจาก GitHub ได้";
                DialogResult openRepo = ShowMessage(
                    errMsg + "\n\nต้องการเปิดหน้า GitHub ของ RobloxMulti ในเบราว์เซอร์หรือไม่?",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (openRepo == DialogResult.Yes)
                {
                    try { Process.Start(AppUpdater.RepoWebUrl); } catch { }
                }
                return;
            }

            lastUpdateResult = res;
            ApplyUpdateResultToUi(res);

            string curVer = AppUpdater.FormatVersion(res.CurrentVersion);
            string latVer = AppUpdater.FormatVersion(res.LatestVersion);
            string targetDesc = AppUpdater.GetInstallTargetDescription();
            string summaryLine = string.IsNullOrEmpty(res.Summary) ? "" : ("\nรายละเอียด: " + res.Summary);
            int runningRoblox = CountRoblox();
            string robloxNote = runningRoblox > 0
                ? ("\n\nหมายเหตุ: มี Roblox เปิดอยู่ " + runningRoblox + " โปรเซส (โปรแกรมจะไม่ปิดเกม แต่จะปิดและเปิด RobloxMulti ใหม่ชั่วคราว)")
                : "";

            if (res.HasUpdate)
            {
                DialogResult confirm = ShowMessage(
                    "พบ RobloxMulti เวอร์ชันใหม่!\n\n" +
                    "• เวอร์ชันปัจจุบัน: " + curVer + "\n" +
                    "• เวอร์ชันล่าสุด: " + latVer + " (" + res.SourceKind + " — " + res.TagOrCommit + ")" +
                    summaryLine + "\n" +
                    "• ตำแหน่งที่จะอัปเดต: " + targetDesc + "\n\n" +
                    "บัญชี, การตั้งค่า และ Preset เดิมในเครื่องจะไม่สูญหาย\n" +
                    "ต้องการดาวน์โหลดและอัปเดตตอนนี้เลยหรือไม่?" + robloxNote,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (confirm == DialogResult.Yes)
                {
                    BeginApplyUpdate(res);
                }
            }
            else
            {
                string msg =
                    "คุณใช้ RobloxMulti เวอร์ชันล่าสุดอยู่แล้ว (" + curVer + ")\n" +
                    "• ล่าสุดบน GitHub: " + latVer + " (" + res.SourceKind + " — " + res.TagOrCommit + ")" +
                    summaryLine + "\n" +
                    "• ตำแหน่งติดตั้ง: " + targetDesc + "\n\n" +
                    "ต้องการดาวน์โหลดไฟล์ล่าสุดจาก GitHub มาซิงก์ทับใหม่อีกครั้งหรือไม่?" + robloxNote;

                DialogResult forceSync;
                if (Visible && IsHandleCreated && !IsDisposed)
                    forceSync = MessageBox.Show(this, msg, "RobloxMulti — อัปเดตเวอร์ชัน", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                else
                    forceSync = MessageBox.Show(msg, "RobloxMulti — อัปเดตเวอร์ชัน", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);

                if (forceSync == DialogResult.Yes)
                {
                    BeginApplyUpdate(res);
                }
            }
        }

        void BeginApplyUpdate(UpdateCheckResult info)
        {
            if (info == null || updateBusy) return;
            SetUpdateUiBusy(true, "กำลังดาวน์โหลดอัปเดตจาก GitHub...\nกรุณารอสักครู่ โปรแกรมจะเปิดใหม่ให้อัตโนมัติ");

            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                bool ok = AppUpdater.DownloadAndLaunchUpdater(
                    info,
                    delegate(string progressText)
                    {
                        SafeUiInvoke(delegate
                        {
                            if (lblUpdateStatus != null)
                            {
                                lblUpdateStatus.ForeColor = DarkTheme.Text;
                                lblUpdateStatus.Text = progressText + "\nกรุณาอย่าปิดโปรแกรมระหว่างดาวน์โหลด";
                            }
                        });
                    },
                    out err);

                SafeUiInvoke(delegate
                {
                    if (ok)
                    {
                        if (lblUpdateStatus != null)
                        {
                            lblUpdateStatus.ForeColor = DarkTheme.Success;
                            lblUpdateStatus.Text = "ดาวน์โหลดเรียบร้อย กำลังปิดและเปิดเวอร์ชันใหม่...";
                        }
                        ExitApp();
                    }
                    else
                    {
                        SetUpdateUiBusy(false, null);
                        if (lastUpdateResult != null && lastUpdateResult.Success)
                            ApplyUpdateResultToUi(lastUpdateResult);
                        else
                        {
                            if (btnSidebarUpdate != null) btnSidebarUpdate.Text = "อัปเดตเวอร์ชัน";
                            if (btnCheckUpdate != null) btnCheckUpdate.Text = "อัปเดตเป็นเวอร์ชันล่าสุด";
                        }
                        if (lblUpdateStatus != null)
                        {
                            lblUpdateStatus.ForeColor = DarkTheme.Warning;
                            lblUpdateStatus.Text = "อัปเดตไม่สำเร็จ — ลองใหม่อีกครั้งหรือดาวน์โหลดจาก GitHub";
                        }
                        ShowMessage(err ?? "อัปเดตไม่สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                });
            });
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
            CheckPendingAutoArrange();
            UpdateUi((uiTickCount % 2) == 0);
        }

        void UpdateUi(bool refreshCount)
        {
            if (refreshCount)
            {
                cachedRobloxCount = CountRoblox();
                cachedVisibleWindows = cachedRobloxCount > 0 ? AntiAfkEngine.FindRobloxWindows().Count : 0;
                if (cachedRobloxCount > 0)
                {
                    ApplyWindowTitlesIfEnabled();
                    ScheduleMonitorProbe();
                }
                else
                {
                    if (launcher != null) launcher.PrunePidMap(new int[0]);
                    freezeDetector.ClearAll();
                    if (latestAccountMetrics.Count > 0)
                        latestAccountMetrics = new Dictionary<long, AccountRuntimeMetrics>();
                }
            }
            int count = cachedRobloxCount;
            int visible = cachedVisibleWindows;
            bool active = IsActive;

            if (active)
            {
                pillStatus.Text = "Active";
                pillStatus.DotColor = DarkTheme.Success;
                pillStatus.PillBg = DarkTheme.SoftSuccessBg;
                pillStatus.PillFg = DarkTheme.Success;

                lblDetail.ForeColor = DarkTheme.Muted;
                lblDetail.Text = "พร้อมเปิดหลายหน้าต่าง — ใช้ Quick Sign-In, Edge Login, เว็บ หรือแอป Roblox ได้เลย\n" +
                                 "ห้ามปิดโปรแกรมนี้ระหว่างเล่น (กด \"ซ่อน\" หรือ X เพื่อพับไว้ถาดระบบ)";
            }
            else
            {
                pillStatus.Text = "Failed";
                pillStatus.DotColor = DarkTheme.Danger;
                pillStatus.PillBg = DarkTheme.SoftDangerBg;
                pillStatus.PillFg = DarkTheme.Danger;

                lblDetail.ForeColor = Color.FromArgb(254, 202, 202);
                if (count > 0 && visible == 0)
                {
                    lblDetail.Text = "พบ Roblox ทำงานเบื้องหลังแบบไร้หน้าต่าง (TrayMode) " + count + " โปรเซส\n" +
                                     "ยังถือสิทธิ์ ROBLOX_singletonEvent อยู่ — กด \"ปิด Roblox ทั้งหมด\" แล้วกด \"ลองใหม่\"";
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
                    lblDetail.Text = why + "\nกรุณาปิด Roblox ทั้งหมด แล้วกด \"ลองใหม่\"";
                }
            }

            int headless = Math.Max(0, count - visible);
            pillScreens.Text = headless > 0 && visible == 0
                ? count + " เบื้องหลัง"
                : count + " หน้าต่าง";
            btnRetry.Enabled = !active;

            UpdateAccountRowBadges();
            UpdateLauncherUi();
            UpdateAfkUi();
            UpdateResourceUi();
            if (refreshCount && currentPageIndex == 4) UpdateWebhookStatusUi();
            UpdateTrayTooltip(active, count);
        }

        // ---------------------------- Freeze Detector, Metrics & Webhooks (v1.7) ----------------------------
        void ScheduleMonitorProbe()
        {
            RobloxLauncherEngine eng = launcher;
            if (eng == null || IsDisposed) return;
            if (Interlocked.CompareExchange(ref monitorProbeBusy, 1, 0) != 0) return;

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (IsDisposed || launcher == null) return;
                    DateTime nowUtc = DateTime.UtcNow;

                    if (freezeDetector.Enabled)
                    {
                        List<KeyValuePair<int, IntPtr>> targets = InstanceWindowController.GetLauncherPidHwnds(eng);
                        List<int> frozenPids = freezeDetector.CheckForFrozenPids(targets, nowUtc);
                        if (frozenPids != null)
                        {
                            for (int i = 0; i < frozenPids.Count; i++)
                            {
                                string accLabel;
                                eng.HandleFrozenPid(frozenPids[i], out accLabel);
                            }
                        }
                    }

                    Dictionary<long, AccountRuntimeMetrics> snap = eng.GetAllAccountMetricsSnapshot(freezeDetector);
                    latestAccountMetrics = snap ?? new Dictionary<long, AccountRuntimeMetrics>();

                    SafeUiInvoke(delegate
                    {
                        if (!IsDisposed) UpdateAccountRowBadges();
                    });
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref monitorProbeBusy, 0);
                }
            });
        }

        void OnLauncherAlert(LauncherAlert alert)
        {
            WebhookNotifier wn = webhookNotifier;
            if (alert == null || wn == null) return;
            try
            {
                WebhookConfig cfg = wn.GetConfigSnapshot();
                if (cfg == null || !cfg.Enabled || !cfg.IsConfigured()) return;

                string label = !string.IsNullOrEmpty(alert.AccountLabel)
                    ? alert.AccountLabel
                    : ("ID " + alert.UserId);
                string detail = alert.Detail ?? "";
                if (alert.ErrorCode > 0 && detail.IndexOf(alert.ErrorCode.ToString(), StringComparison.Ordinal) < 0)
                {
                    detail = string.IsNullOrEmpty(detail)
                        ? ("Error Code: " + alert.ErrorCode)
                        : (detail + " (Error " + alert.ErrorCode + ")");
                }

                bool shouldSend = false;
                AlertSeverity sev = AlertSeverity.Info;
                string title = "";
                string dedupeKey = "";

                switch (alert.Kind)
                {
                    case LauncherAlertKind.Disconnected:
                        shouldSend = cfg.NotifyDisconnect;
                        sev = AlertSeverity.Warning;
                        title = "บัญชีหลุดจากเกม: " + label;
                        dedupeKey = "disconnect:" + alert.UserId + ":" + alert.ErrorCode;
                        break;
                    case LauncherAlertKind.RejoinSucceeded:
                        shouldSend = cfg.NotifyRejoin;
                        sev = AlertSeverity.Success;
                        title = "เข้าเกมใหม่สำเร็จ (Auto-Rejoin): " + label;
                        dedupeKey = "rejoin-ok:" + alert.UserId;
                        break;
                    case LauncherAlertKind.RejoinFailed:
                        shouldSend = cfg.NotifyRejoin;
                        sev = AlertSeverity.Error;
                        title = "เข้าเกมใหม่ไม่สำเร็จ: " + label;
                        dedupeKey = "rejoin-fail:" + alert.UserId;
                        break;
                    case LauncherAlertKind.FrozenRestarted:
                        shouldSend = cfg.NotifyFreeze;
                        sev = AlertSeverity.Warning;
                        title = "ตรวจพบเกมค้าง & รีสตาร์ทอัตโนมัติ: " + label;
                        dedupeKey = "freeze:" + alert.UserId;
                        break;
                    case LauncherAlertKind.CookieExpired:
                        shouldSend = cfg.NotifyCookieExpired;
                        sev = AlertSeverity.Error;
                        title = "Cookie หมดอายุ / ต้องยืนยันใหม่: " + label;
                        dedupeKey = "cookie:" + alert.UserId;
                        break;
                    case LauncherAlertKind.StoppedNoPermission:
                        shouldSend = cfg.NotifyDisconnect;
                        sev = AlertSeverity.Error;
                        title = "หยุด Auto-Rejoin: " + label;
                        dedupeKey = "stopped:" + alert.UserId + ":" + alert.ErrorCode;
                        break;
                }

                if (!shouldSend) return;
                wn.NotifyEvent(dedupeKey, sev, title, detail, "RobloxMulti v1.7.0");

                SafeUiInvoke(delegate
                {
                    if (!IsDisposed && currentPageIndex == 4) UpdateWebhookStatusUi();
                });
            }
            catch { }
        }

        void OnHourlySummaryTick()
        {
            WebhookNotifier wn = webhookNotifier;
            if (wn == null || IsDisposed) return;
            try
            {
                WebhookConfig cfg = wn.GetConfigSnapshot();
                if (cfg == null || !cfg.Enabled || !cfg.HourlySummary || !cfg.IsConfigured()) return;

                double totalRamMb = 0;
                int activeWins = cachedRobloxCount;
                if (resourceSaver != null && resourceSaver.Snapshot != null)
                {
                    totalRamMb = resourceSaver.Snapshot.TotalWorkingSetBytes / (1024.0 * 1024.0);
                    if (resourceSaver.Snapshot.ProcessCount > 0)
                        activeWins = resourceSaver.Snapshot.ProcessCount;
                }

                wn.NotifyHourlySummary(
                    activeWins,
                    totalRamMb,
                    accounts != null ? accounts.Count : 0,
                    antiAfk != null && antiAfk.Enabled,
                    resourceSaver != null && resourceSaver.Enabled);
            }
            catch { }
        }

        void OnWebhookSettingsClick()
        {
            if (webhookNotifier == null) return;
            using (WebhookSettingsDialog dlg = new WebhookSettingsDialog(webhookNotifier.GetConfigSnapshot(), webhookNotifier))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.ResultConfig == null) return;
                string saveErr;
                if (!WebhookConfigStore.Save(dlg.ResultConfig, out saveErr))
                {
                    ShowMessage(saveErr ?? "บันทึกการตั้งค่าแจ้งเตือน Webhook ไม่สำเร็จ",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                webhookNotifier.UpdateConfig(dlg.ResultConfig);
                UpdateWebhookStatusUi();
            }
        }

        void UpdateWebhookStatusUi()
        {
            if (lblWebhookStatus == null || webhookNotifier == null) return;
            WebhookConfig cfg = webhookNotifier.GetConfigSnapshot();
            string last = webhookNotifier.LastStatus;
            if (cfg == null || !cfg.Enabled)
            {
                lblWebhookStatus.ForeColor = DarkTheme.Muted;
                string channels = (cfg != null && cfg.IsConfigured())
                    ? ("ตั้งค่าไว้แล้ว: " + cfg.GetConfiguredChannelsSummary())
                    : "ยังไม่ได้ตั้งค่า";
                lblWebhookStatus.Text = "ปิดการแจ้งเตือน (" + channels + ")\nกดปุ่มเพื่อตั้งค่า Discord / Telegram Webhook";
            }
            else if (!cfg.IsConfigured())
            {
                lblWebhookStatus.ForeColor = DarkTheme.Warning;
                lblWebhookStatus.Text = "เปิดอยู่แต่ยังไม่ได้ใส่ Webhook URL / Bot Token\nกดปุ่มเพื่อตั้งค่าช่องทางแจ้งเตือน";
            }
            else
            {
                lblWebhookStatus.ForeColor = DarkTheme.Success;
                string line2 = !string.IsNullOrEmpty(last)
                    ? last
                    : (cfg.HourlySummary ? "พร้อมส่งแจ้งเตือน + สรุปรายชั่วโมง" : "พร้อมส่งแจ้งเตือนแบบเรียลไทม์");
                lblWebhookStatus.Text = "เปิดใช้งาน: " + cfg.GetConfiguredChannelsSummary() + "\n" + line2;
            }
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

        void OnServerModeChanged(bool isVip)
        {
            UpdateServerModeLabels();
            if (loadingSettings) return;

            AppSettings s = AppSettings.Current;
            s.LaunchVipMode = isVip;
            bool prevLoading = loadingSettings;
            loadingSettings = true;
            try
            {
                if (isVip)
                {
                    txtServerInput.Text = s.LastVipLink ?? "";
                    txtJobId.Text = s.LastVipLinkCode ?? "";
                }
                else
                {
                    txtServerInput.Text = s.LastGameInput ?? "";
                    txtJobId.Text = s.LastJobId ?? "";
                }
            }
            finally
            {
                loadingSettings = prevLoading;
            }
            AppSettings.SaveSoon();
        }

        void OnLaunchInputsChanged()
        {
            if (loadingSettings) return;
            AppSettings s = AppSettings.Current;
            if (rbVip.Checked)
            {
                s.LastVipLink = txtServerInput.Text ?? "";
                s.LastVipLinkCode = txtJobId.Text ?? "";
            }
            else
            {
                s.LastGameInput = txtServerInput.Text ?? "";
                s.LastJobId = txtJobId.Text ?? "";
            }
            AppSettings.SaveSoon();
        }

        List<long> GetCheckedAccountIds()
        {
            List<long> ids = new List<long>();
            for (int i = 0; i < accounts.Count; i++)
            {
                RobloxAccount a = accounts[i];
                if (a != null && a.Checked && a.UserId > 0)
                    ids.Add(a.UserId);
            }
            return ids;
        }

        void SaveSelectedAccountIds()
        {
            if (loadingSettings) return;
            AppSettings.Current.SetSelectedAccountIds(GetCheckedAccountIds());
            AppSettings.SaveSoon();
        }

        RobloxAccount GetSelectedAccount()
        {
            if (lstAccounts == null) return null;
            AccountRowItem row = lstAccounts.SelectedItem as AccountRowItem;
            return row != null ? row.Account : null;
        }

        int FindAccountIndex(RobloxAccount target)
        {
            if (target == null) return -1;
            for (int i = 0; i < accounts.Count; i++)
            {
                if (object.ReferenceEquals(accounts[i], target)) return i;
            }
            for (int i = 0; i < accounts.Count; i++)
            {
                RobloxAccount a = accounts[i];
                if (a == null) continue;
                if (target.UserId > 0 && a.UserId == target.UserId) return i;
                if (target.UserId <= 0 && a.UserId <= 0 &&
                    !string.IsNullOrEmpty(target.Username) &&
                    string.Equals(a.Username, target.Username, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        string GetCurrentSearchText()
        {
            return txtAccountSearch != null ? (txtAccountSearch.Text ?? "") : "";
        }

        string GetCurrentTagFilterOption()
        {
            if (cmbAccountTagFilter == null || cmbAccountTagFilter.SelectedItem == null)
                return AccountFilterHelper.AllTagsOption;
            string s = Convert.ToString(cmbAccountTagFilter.SelectedItem);
            return string.IsNullOrEmpty(s) ? AccountFilterHelper.AllTagsOption : s;
        }

        void RefreshTagFilterOptions(string desiredOption)
        {
            if (cmbAccountTagFilter == null) return;
            string target = desiredOption;
            if (target == null) target = GetCurrentTagFilterOption();
            if (string.IsNullOrEmpty(target)) target = AccountFilterHelper.AllTagsOption;

            List<string> opts = AccountFilterHelper.GetTagOptions(accounts);
            refreshingTagFilter = true;
            try
            {
                cmbAccountTagFilter.Items.Clear();
                int selIdx = 0;
                for (int i = 0; i < opts.Count; i++)
                {
                    cmbAccountTagFilter.Items.Add(opts[i]);
                    if (string.Equals(opts[i], target, StringComparison.OrdinalIgnoreCase))
                        selIdx = i;
                }
                if (cmbAccountTagFilter.Items.Count > 0)
                    cmbAccountTagFilter.SelectedIndex = selIdx;
            }
            finally
            {
                refreshingTagFilter = false;
            }
        }

        void OnAccountTagFilterChanged()
        {
            if (refreshingTagFilter) return;
            RefreshAccountsList();
            if (!loadingSettings)
            {
                string opt = GetCurrentTagFilterOption();
                AppSettings.Current.LastAccountTagFilter =
                    string.Equals(opt, AccountFilterHelper.AllTagsOption, StringComparison.Ordinal) ? "" : opt;
                AppSettings.SaveSoon();
            }
        }

        void LoadSavedAccounts()
        {
            string err;
            accounts = accountStore.Load(out err);
            AppSettings s = AppSettings.Current;
            if (s.HasSelectedAccountIds && s.SelectedAccountIds != null)
            {
                for (int i = 0; i < accounts.Count; i++)
                {
                    accounts[i].Checked = s.SelectedAccountIds.Contains(accounts[i].UserId);
                }
            }
            RefreshTagFilterOptions(s.LastAccountTagFilter);
            RefreshAccountsList();
            if (!string.IsNullOrEmpty(err))
                lblLaunchStatus.Text = err;
            else if (accounts.Count > 0)
                lblLaunchStatus.Text = "โหลดบัญชีที่บันทึกไว้ " + accounts.Count + " บัญชี (คลิกขวาที่แถวบัญชีเพื่อคุมรายจอ)";
        }

        void PopulateAccountRowDisplay(AccountRowItem row, Dictionary<long, AccountRuntimeMetrics> metricsSnap)
        {
            if (row == null || row.Account == null) return;
            string txt;
            int kind;
            string meta = "";

            if (!row.Account.HasCookie())
            {
                txt = "เฉพาะรหัสผ่าน";
                kind = 2;
            }
            else if (launcher != null)
            {
                launcher.GetAccountBadge(row.Account.UserId, out txt, out kind);
                AccountRuntimeMetrics m;
                if (metricsSnap != null && row.Account.UserId > 0 &&
                    metricsSnap.TryGetValue(row.Account.UserId, out m) && m != null && m.IsRunning)
                {
                    string ramStr = m.RamMB > 0.5 ? (Math.Round(m.RamMB).ToString("N0") + " MB") : "";
                    string upStr = AccountRuntimeMetrics.FormatUptime(m.Uptime);
                    meta = !string.IsNullOrEmpty(ramStr) ? (ramStr + " • " + upStr) : upStr;

                    if (m.IsHung && m.HungSeconds >= 5)
                    {
                        txt = "ค้าง " + m.HungSeconds + " วิ";
                        kind = m.HungSeconds >= Math.Max(10, freezeDetector.HungThresholdSeconds / 2) ? 3 : 2;
                    }
                }
            }
            else
            {
                txt = "พร้อมเปิด";
                kind = 0;
            }

            row.BadgeText = txt;
            row.BadgeKind = kind;
            row.MetaText = meta;
        }

        void RefreshAccountsList()
        {
            RobloxAccount prevSelected = GetSelectedAccount();
            string search = GetCurrentSearchText();
            string tagOpt = GetCurrentTagFilterOption();
            List<RobloxAccount> visibleAccounts = AccountFilterHelper.Filter(accounts, search, tagOpt);
            Dictionary<long, AccountRuntimeMetrics> metricsSnap = latestAccountMetrics;

            lstAccounts.BeginUpdate();
            try
            {
                lstAccounts.Items.Clear();
                int restoreIndex = -1;
                for (int i = 0; i < visibleAccounts.Count; i++)
                {
                    RobloxAccount acc = visibleAccounts[i];
                    AccountRowItem row = new AccountRowItem();
                    row.Account = acc;
                    PopulateAccountRowDisplay(row, metricsSnap);
                    lstAccounts.Items.Add(row);

                    if (prevSelected != null && restoreIndex < 0)
                    {
                        if (object.ReferenceEquals(acc, prevSelected) ||
                            (prevSelected.UserId > 0 && acc.UserId == prevSelected.UserId) ||
                            (prevSelected.UserId <= 0 && acc.UserId <= 0 &&
                             !string.IsNullOrEmpty(prevSelected.Username) &&
                             string.Equals(acc.Username, prevSelected.Username, StringComparison.OrdinalIgnoreCase)))
                        {
                            restoreIndex = i;
                        }
                    }
                }
                if (restoreIndex >= 0 && restoreIndex < lstAccounts.Items.Count)
                    lstAccounts.SelectedIndex = restoreIndex;
            }
            finally
            {
                lstAccounts.EndUpdate();
            }

            if (lblAccountsTitle != null)
            {
                bool filtered = !string.IsNullOrEmpty((search ?? "").Trim()) ||
                                (!string.IsNullOrEmpty(tagOpt) &&
                                 !string.Equals(tagOpt, AccountFilterHelper.AllTagsOption, StringComparison.Ordinal));
                if (accounts.Count == 0)
                    lblAccountsTitle.Text = "บัญชี Roblox (เข้ารหัส DPAPI / Cloud)";
                else if (filtered)
                    lblAccountsTitle.Text = "บัญชี Roblox (แสดง " + visibleAccounts.Count + "/" + accounts.Count + ")";
                else
                    lblAccountsTitle.Text = "บัญชี Roblox (" + accounts.Count + " บัญชี • คลิกขวาคุมจอ)";
            }
        }

        void UpdateAccountRowBadges()
        {
            if (launcher == null || lstAccounts == null || lstAccounts.Items.Count == 0) return;
            Dictionary<long, AccountRuntimeMetrics> metricsSnap = latestAccountMetrics;
            bool changed = false;
            for (int i = 0; i < lstAccounts.Items.Count; i++)
            {
                AccountRowItem row = lstAccounts.Items[i] as AccountRowItem;
                if (row == null || row.Account == null) continue;
                string prevTxt = row.BadgeText;
                int prevKind = row.BadgeKind;
                string prevMeta = row.MetaText;

                PopulateAccountRowDisplay(row, metricsSnap);

                if (row.BadgeText != prevTxt || row.BadgeKind != prevKind || row.MetaText != prevMeta)
                    changed = true;
            }
            if (changed) lstAccounts.Invalidate();
        }

        void OnAccountRowToggled(int index)
        {
            if (lstAccounts == null || index < 0 || index >= lstAccounts.Items.Count) return;
            AccountRowItem row = lstAccounts.Items[index] as AccountRowItem;
            if (row == null || row.Account == null) return;
            row.Account.Checked = !row.Account.Checked;
            string err;
            accountStore.Save(accounts, out err);
            SaveSelectedAccountIds();
            lstAccounts.Invalidate();
        }

        void SetAllAccountsChecked(bool value)
        {
            if (accounts.Count == 0) return;
            int matched = AccountFilterHelper.SetCheckedByFilter(
                accounts, GetCurrentSearchText(), GetCurrentTagFilterOption(), value);
            if (matched == 0) return;
            string err;
            accountStore.Save(accounts, out err);
            SaveSelectedAccountIds();
            lstAccounts.Invalidate();
        }

        void OnBulkImportClick()
        {
            string initTag = GetCurrentTagFilterOption();
            if (string.Equals(initTag, AccountFilterHelper.AllTagsOption, StringComparison.Ordinal) ||
                string.Equals(initTag, AccountFilterHelper.UntaggedOption, StringComparison.Ordinal))
            {
                initTag = "";
            }

            using (BulkImportDialog dlg = new BulkImportDialog(initTag))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Result == null) return;
                BulkImportResult res = dlg.Result;
                if (res.AddedAccounts != null && res.AddedAccounts.Count > 0)
                {
                    for (int i = 0; i < res.AddedAccounts.Count; i++)
                    {
                        AccountStore.UpsertAccount(accounts, res.AddedAccounts[i]);
                    }
                    string saveErr;
                    accountStore.Save(accounts, out saveErr);
                    SaveSelectedAccountIds();
                    RefreshTagFilterOptions(null);
                    RefreshAccountsList();
                    UpdateCloudUiState();
                    ScheduleCloudAutoSync();
                }

                showingSelectedAccountNote = true;
                lblLaunchStatus.ForeColor = (res.AddedAccounts != null && res.AddedAccounts.Count > 0)
                    ? DarkTheme.Success : DarkTheme.Muted;
                lblLaunchStatus.Text = res.FormatSummary();
            }
        }

        bool IsAccountRunning(RobloxAccount acc)
        {
            if (acc == null || acc.UserId <= 0 || launcher == null) return false;
            int pid;
            DateTime lt;
            LaunchTargetSpec spec;
            return launcher.TryGetAccountRuntime(acc.UserId, out pid, out lt, out spec) && pid > 0;
        }

        void OnContextFocusAccount(RobloxAccount acc)
        {
            if (acc == null || acc.UserId <= 0 || launcher == null) return;
            int pid;
            DateTime lt;
            LaunchTargetSpec spec;
            if (!launcher.TryGetAccountRuntime(acc.UserId, out pid, out lt, out spec) || pid <= 0)
            {
                showingSelectedAccountNote = true;
                lblLaunchStatus.ForeColor = DarkTheme.Warning;
                lblLaunchStatus.Text = "ไม่พบหน้าต่างที่กำลังเปิดอยู่ของ " + acc.DisplayLabel();
                return;
            }
            bool ok = InstanceWindowController.FocusPid(pid);
            showingSelectedAccountNote = true;
            lblLaunchStatus.ForeColor = ok ? DarkTheme.Success : DarkTheme.Warning;
            lblLaunchStatus.Text = ok
                ? ("โฟกัสหน้าต่างของ " + acc.DisplayLabel() + " (PID " + pid + ") แล้ว")
                : ("ไม่พบหน้าต่างที่แสดงผลของ " + acc.DisplayLabel() + " (PID " + pid + ")");
        }

        void OnContextKillAccount(RobloxAccount acc)
        {
            RobloxLauncherEngine eng = launcher;
            if (acc == null || acc.UserId <= 0 || eng == null) return;
            long userId = acc.UserId;
            string label = acc.DisplayLabel();
            showingSelectedAccountNote = true;
            lblLaunchStatus.ForeColor = DarkTheme.Muted;
            lblLaunchStatus.Text = "กำลังปิดเฉพาะหน้าต่างของ " + label + "...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                bool ok = eng.KillAccountSession(userId, out msg);
                SafeUiInvoke(delegate
                {
                    if (IsDisposed) return;
                    showingSelectedAccountNote = true;
                    lblLaunchStatus.ForeColor = ok ? DarkTheme.Success : DarkTheme.Warning;
                    lblLaunchStatus.Text = !string.IsNullOrEmpty(msg)
                        ? msg
                        : (ok ? ("ปิดหน้าต่างของ " + label + " แล้ว") : ("ปิดหน้าต่างของ " + label + " ไม่สำเร็จ"));
                    UpdateUi(true);
                });
            });
        }

        void OnContextRejoinAccount(RobloxAccount acc)
        {
            RobloxLauncherEngine eng = launcher;
            if (acc == null || eng == null) return;
            if (!acc.HasCookie())
            {
                ShowMessage("บัญชี \"" + acc.DisplayLabel() + "\" ยังไม่มี Cookie ไม่สามารถเปิด/Rejoin ได้",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            LaunchTargetSpec fallbackSpec = null;
            string rawServer = (txtServerInput.Text ?? "").Trim();
            if (!string.IsNullOrEmpty(rawServer))
            {
                string parseErr;
                RobloxServerResolver.ParseTargetInput(rbVip.Checked, rawServer, txtJobId.Text, out fallbackSpec, out parseErr);
            }

            string label = acc.DisplayLabel();
            showingSelectedAccountNote = true;
            lblLaunchStatus.ForeColor = DarkTheme.Accent;
            lblLaunchStatus.Text = "กำลัง Rejoin เฉพาะบัญชี " + label + "...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                bool ok = eng.RejoinAccountNow(acc.UserId, acc, fallbackSpec, out msg);
                SafeUiInvoke(delegate
                {
                    if (IsDisposed) return;
                    showingSelectedAccountNote = true;
                    lblLaunchStatus.ForeColor = ok ? DarkTheme.Success : DarkTheme.Danger;
                    lblLaunchStatus.Text = !string.IsNullOrEmpty(msg)
                        ? msg
                        : (ok ? ("เข้าคิว Rejoin " + label + " แล้ว") : ("Rejoin " + label + " ไม่สำเร็จ"));
                    if (!ok && !string.IsNullOrEmpty(msg))
                        ShowMessage(msg, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    UpdateUi(true);
                });
            });
        }

        void OnContextSetAccountTag(RobloxAccount acc, string newTag)
        {
            if (acc == null) return;
            string cleanTag = (newTag ?? "").Trim();
            acc.Tag = cleanTag;
            string err;
            accountStore.Save(accounts, out err);
            RefreshTagFilterOptions(null);
            RefreshAccountsList();
            UpdateCloudUiState();
            ScheduleCloudAutoSync();
            showingSelectedAccountNote = true;
            lblLaunchStatus.ForeColor = DarkTheme.Success;
            lblLaunchStatus.Text = string.IsNullOrEmpty(cleanTag)
                ? ("ล้างกลุ่มของ " + acc.DisplayLabel() + " แล้ว")
                : ("ตั้งกลุ่ม [" + cleanTag + "] ให้ " + acc.DisplayLabel() + " แล้ว");
        }

        void OnContextValidateSingleAccount(RobloxAccount acc)
        {
            if (acc == null || !acc.HasCookie())
            {
                ShowMessage("บัญชีนี้ยังไม่มี Cookie ให้ตรวจสอบ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string label = acc.DisplayLabel();
            showingSelectedAccountNote = true;
            lblLaunchStatus.ForeColor = DarkTheme.Muted;
            lblLaunchStatus.Text = "กำลังตรวจสอบ Cookie ของ " + label + "...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                RobloxAccount fresh;
                string err;
                bool ok = RobloxHttp.ValidateCookie(acc.Cookie, out fresh, out err);
                SafeUiInvoke(delegate
                {
                    if (IsDisposed) return;
                    if (ok && fresh != null)
                    {
                        acc.UserId = fresh.UserId;
                        acc.Username = fresh.Username;
                        acc.DisplayName = fresh.DisplayName;
                        acc.LastValidatedUtcTicks = fresh.LastValidatedUtcTicks;
                        string saveErr;
                        accountStore.Save(accounts, out saveErr);
                        RefreshAccountsList();
                        showingSelectedAccountNote = true;
                        lblLaunchStatus.ForeColor = DarkTheme.Success;
                        lblLaunchStatus.Text = "Cookie ของ " + acc.DisplayLabel() + " ใช้งานได้ปกติ";
                    }
                    else
                    {
                        showingSelectedAccountNote = true;
                        lblLaunchStatus.ForeColor = DarkTheme.Danger;
                        lblLaunchStatus.Text = label + ": " + (err ?? "Cookie หมดอายุหรือไม่ถูกต้อง");
                        bool isExpired = !string.IsNullOrEmpty(err) &&
                                         (err.IndexOf("401", StringComparison.Ordinal) >= 0 ||
                                          err.IndexOf("หมดอายุ", StringComparison.Ordinal) >= 0);
                        if (isExpired && webhookNotifier != null)
                        {
                            WebhookConfig cfg = webhookNotifier.GetConfigSnapshot();
                            if (cfg != null && cfg.Enabled && cfg.NotifyCookieExpired && cfg.IsConfigured())
                            {
                                webhookNotifier.NotifyEvent(
                                    "cookie-check:" + acc.UserId,
                                    AlertSeverity.Warning,
                                    "Cookie หมดอายุ: " + label,
                                    err ?? "กรุณาล็อกอินบัญชีนี้ใหม่เพื่ออัปเดต Cookie",
                                    "RobloxMulti v1.7.0");
                            }
                        }
                    }
                });
            });
        }

        void OnQuickSignInClick()
        {
            using (Form dlg = new Form())
            using (ManualResetEvent cancelEv = new ManualResetEvent(false))
            {
                dlg.Text = "Quick Sign-In (โค้ด 6 หลัก / QR)";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(420, 410);
                dlg.BackColor = DarkTheme.Bg;
                dlg.ForeColor = DarkTheme.Text;
                dlg.Font = Font;
                dlg.HandleCreated += delegate { DarkTheme.ApplyDarkTitleBar(dlg); };

                DarkCard codeCard = new DarkCard();
                codeCard.Location = new Point(16, 14);
                codeCard.Size = new Size(388, 92);
                dlg.Controls.Add(codeCard);

                Label lblCode = new Label();
                lblCode.Location = new Point(14, 14);
                lblCode.Size = new Size(256, 62);
                lblCode.Font = new Font("Consolas", 26f, FontStyle.Bold);
                lblCode.ForeColor = DarkTheme.Text;
                lblCode.TextAlign = ContentAlignment.MiddleCenter;
                lblCode.Text = "......";
                codeCard.Controls.Add(lblCode);

                DarkButton btnCopy = new DarkButton();
                btnCopy.Kind = DarkButtonKind.Secondary;
                btnCopy.Text = "คัดลอกโค้ด";
                btnCopy.Location = new Point(278, 28);
                btnCopy.Size = new Size(96, 34);
                btnCopy.Enabled = false;
                codeCard.Controls.Add(btnCopy);

                DarkCard qrWrap = new DarkCard();
                qrWrap.FillColor = Color.White;
                qrWrap.BorderColor = DarkTheme.CardBorder;
                qrWrap.Location = new Point(130, 116);
                qrWrap.Size = new Size(160, 160);
                dlg.Controls.Add(qrWrap);

                PictureBox picQr = new PictureBox();
                picQr.Location = new Point(8, 8);
                picQr.Size = new Size(144, 144);
                picQr.SizeMode = PictureBoxSizeMode.Zoom;
                picQr.BackColor = Color.White;
                qrWrap.Controls.Add(picQr);

                Label lblGuide = new Label();
                lblGuide.Location = new Point(16, 284);
                lblGuide.Size = new Size(388, 38);
                lblGuide.ForeColor = DarkTheme.Muted;
                lblGuide.Font = new Font("Leelawadee UI", 8.8f);
                lblGuide.TextAlign = ContentAlignment.MiddleCenter;
                lblGuide.Text = "เปิดแอปหรือเว็บ Roblox → เมนู Quick Sign-In\nสแกน QR Code หรือกรอกโค้ด 6 หลักด้านบนแล้วยืนยัน";
                dlg.Controls.Add(lblGuide);

                Label lblState = new Label();
                lblState.Location = new Point(16, 326);
                lblState.Size = new Size(388, 24);
                lblState.ForeColor = DarkTheme.Accent;
                lblState.TextAlign = ContentAlignment.MiddleCenter;
                lblState.Text = "กำลังขอโค้ดจาก Roblox...";
                dlg.Controls.Add(lblState);

                DarkButton btnCancel = new DarkButton();
                btnCancel.Kind = DarkButtonKind.Secondary;
                btnCancel.Text = "ยกเลิก";
                btnCancel.Location = new Point(150, 360);
                btnCancel.Size = new Size(120, 34);
                dlg.Controls.Add(btnCancel);

                string activeCode = null;
                string activePrivateKey = null;
                bool userCancelled = false;
                bool programmaticClose = false;
                RobloxAccount captured = null;
                string fatalErr = null;
                bool fallbackToEdge = false;

                btnCopy.Click += delegate
                {
                    if (!string.IsNullOrEmpty(activeCode))
                    {
                        try { Clipboard.SetText(activeCode); lblState.Text = "คัดลอกโค้ด " + activeCode + " แล้ว"; }
                        catch { }
                    }
                };

                btnCancel.Click += delegate
                {
                    userCancelled = true;
                    cancelEv.Set();
                    dlg.DialogResult = DialogResult.Cancel;
                    dlg.Close();
                };

                dlg.FormClosing += delegate
                {
                    if (!programmaticClose) userCancelled = true;
                    cancelEv.Set();
                };

                dlg.Shown += delegate
                {
                    Thread t = new Thread(delegate()
                    {
                        QuickSignInInfo info;
                        string createErr;
                        if (!QuickSignInSession.Create(out info, out createErr))
                        {
                            fatalErr = createErr;
                            CloseModalSafe(dlg, false, ref programmaticClose);
                            return;
                        }

                        activeCode = info.Code;
                        activePrivateKey = info.PrivateKey;

                        InvokeOnDialog(dlg, delegate
                        {
                            lblCode.Text = info.Code;
                            btnCopy.Enabled = true;
                            if (info.QrPngBytes != null && info.QrPngBytes.Length > 0)
                            {
                                try
                                {
                                    using (MemoryStream ms = new MemoryStream(info.QrPngBytes))
                                    {
                                        picQr.Image = Image.FromStream(ms);
                                    }
                                }
                                catch { }
                            }
                        });

                        while (!cancelEv.WaitOne(1800))
                        {
                            TimeSpan left = info.ExpirationUtc - DateTime.UtcNow;
                            if (left <= TimeSpan.Zero)
                            {
                                fatalErr = "โค้ด Quick Sign-In หมดอายุแล้ว กรุณาลองใหม่อีกครั้ง";
                                CloseModalSafe(dlg, false, ref programmaticClose);
                                return;
                            }

                            QuickSignInStatus st;
                            string pollErr;
                            if (!QuickSignInSession.PollStatus(info.Code, info.PrivateKey, out st, out pollErr))
                            {
                                InvokeOnDialog(dlg, delegate
                                {
                                    lblState.ForeColor = DarkTheme.Warning;
                                    lblState.Text = pollErr;
                                });
                                continue;
                            }

                            string rem = ((int)left.TotalMinutes) + ":" + left.Seconds.ToString("00");
                            if (string.Equals(st.Status, "Validated", StringComparison.OrdinalIgnoreCase))
                            {
                                InvokeOnDialog(dlg, delegate
                                {
                                    lblState.ForeColor = DarkTheme.Success;
                                    lblState.Text = "ยืนยันสำเร็จ กำลังเข้าสู่ระบบ...";
                                });

                                RobloxAccount acc;
                                bool chal;
                                string redeemErr;
                                if (QuickSignInSession.Redeem(info.Code, info.PrivateKey, out acc, out chal, out redeemErr))
                                {
                                    captured = acc;
                                    CloseModalSafe(dlg, true, ref programmaticClose);
                                    return;
                                }
                                fallbackToEdge = chal;
                                fatalErr = redeemErr;
                                CloseModalSafe(dlg, false, ref programmaticClose);
                                return;
                            }
                            if (string.Equals(st.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
                            {
                                fatalErr = "คำขอ Quick Sign-In ถูกยกเลิกจากฝั่ง Roblox";
                                CloseModalSafe(dlg, false, ref programmaticClose);
                                return;
                            }

                            string statusLine = string.Equals(st.Status, "UserLinked", StringComparison.OrdinalIgnoreCase)
                                ? "ยืนยันบนอุปกรณ์แล้ว (" + (st.AccountName ?? "...") + ") — รอกดยืนยันขั้นสุดท้าย • " + rem
                                : "รอสแกน QR หรือกรอกโค้ด • เหลือเวลา " + rem;
                            InvokeOnDialog(dlg, delegate
                            {
                                lblState.ForeColor = string.Equals(st.Status, "UserLinked", StringComparison.OrdinalIgnoreCase)
                                    ? DarkTheme.Success : DarkTheme.Accent;
                                lblState.Text = statusLine;
                            });
                        }
                    });
                    t.IsBackground = true;
                    t.Start();
                };

                DialogResult res = dlg.ShowDialog(this);
                if (picQr.Image != null)
                {
                    Image old = picQr.Image;
                    picQr.Image = null;
                    old.Dispose();
                }

                if (res == DialogResult.OK && captured != null)
                {
                    AccountStore.UpsertAccount(accounts, captured);
                    string saveErr;
                    accountStore.Save(accounts, out saveErr);
                    SaveSelectedAccountIds();
                    RefreshTagFilterOptions(null);
                    RefreshAccountsList();
                    UpdateCloudUiState();
                    ScheduleCloudAutoSync();
                    lblLaunchStatus.Text = "เพิ่มบัญชีแล้ว (Quick Sign-In): " + captured.DisplayLabel() +
                        (saveErr != null ? " (" + saveErr + ")" : "");
                    return;
                }

                if (userCancelled && !string.IsNullOrEmpty(activeCode) && !string.IsNullOrEmpty(activePrivateKey))
                {
                    Thread cancelThread = new Thread(delegate() { QuickSignInSession.Cancel(activeCode, activePrivateKey); });
                    cancelThread.IsBackground = true;
                    cancelThread.Start();
                    lblLaunchStatus.Text = "ยกเลิก Quick Sign-In แล้ว";
                    return;
                }

                if (!userCancelled && !string.IsNullOrEmpty(fatalErr))
                {
                    if (fallbackToEdge)
                    {
                        DialogResult edgeChoice = MessageBox.Show(this,
                            fatalErr + "\n\nต้องการเปิดหน้าต่าง \"ล็อกอินผ่าน Edge\" ตอนนี้เลยหรือไม่?",
                            "RobloxMulti", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                        if (edgeChoice == DialogResult.Yes) OnLoginEdgeClick();
                    }
                    else
                    {
                        MessageBox.Show(this, fatalErr, "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
        }

        static void InvokeOnDialog(Form dlg, MethodInvoker action)
        {
            try
            {
                if (dlg != null && dlg.IsHandleCreated && !dlg.IsDisposed)
                    dlg.BeginInvoke(action);
            }
            catch { }
        }

        static void CloseModalSafe(Form dlg, bool ok, ref bool programmaticClose)
        {
            programmaticClose = true;
            try
            {
                if (dlg != null && dlg.IsHandleCreated && !dlg.IsDisposed)
                {
                    dlg.BeginInvoke(new MethodInvoker(delegate
                    {
                        dlg.DialogResult = ok ? DialogResult.OK : DialogResult.Cancel;
                        dlg.Close();
                    }));
                }
            }
            catch { }
        }

        void OnLoginEdgeClick()
        {
            string edge = EdgeLoginSession.FindEdgeExecutable();
            if (string.IsNullOrEmpty(edge))
            {
                MessageBox.Show(this,
                    "ไม่พบ Microsoft Edge (msedge.exe) บนเครื่องนี้\nกรุณาใช้ปุ่ม \"Quick Sign-In\" หรือ \"ใส่ Cookie\" แทน",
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
                waitDlg.ClientSize = new Size(410, 146);
                waitDlg.BackColor = DarkTheme.Bg;
                waitDlg.ForeColor = DarkTheme.Text;
                waitDlg.Font = Font;
                waitDlg.HandleCreated += delegate { DarkTheme.ApplyDarkTitleBar(waitDlg); };

                Label lbl = new Label();
                lbl.Location = new Point(16, 16);
                lbl.Size = new Size(378, 66);
                lbl.ForeColor = DarkTheme.Text;
                lbl.Text = "กำลังเปิดหน้าต่าง Edge สำหรับล็อกอิน Roblox...\n(รองรับรหัสผ่าน, Quick Sign-In ในเว็บ, CAPTCHA, 2FA)";
                waitDlg.Controls.Add(lbl);

                DarkButton btnCancel = new DarkButton();
                btnCancel.Kind = DarkButtonKind.Secondary;
                btnCancel.Text = "ยกเลิก";
                btnCancel.Location = new Point(150, 96);
                btnCancel.Size = new Size(110, 34);
                waitDlg.Controls.Add(btnCancel);

                RobloxAccount captured = null;
                string loginErr = null;
                bool userCancelled = false;
                bool programmaticClose = false;

                btnCancel.Click += delegate
                {
                    userCancelled = true;
                    cancelEv.Set();
                    waitDlg.DialogResult = DialogResult.Cancel;
                    waitDlg.Close();
                };

                waitDlg.FormClosing += delegate
                {
                    if (!programmaticClose) userCancelled = true;
                    cancelEv.Set();
                };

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
                                InvokeOnDialog(waitDlg, delegate { lbl.Text = msg; });
                            },
                            out acc,
                            out err);
                        captured = acc;
                        loginErr = err;
                        CloseModalSafe(waitDlg, ok, ref programmaticClose);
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
                    SaveSelectedAccountIds();
                    RefreshTagFilterOptions(null);
                    RefreshAccountsList();
                    UpdateCloudUiState();
                    ScheduleCloudAutoSync();
                    lblLaunchStatus.Text = "เพิ่มบัญชีแล้ว (Edge): " + captured.DisplayLabel() +
                        (saveErr != null ? " (" + saveErr + ")" : "");
                }
                else if (!userCancelled && !string.IsNullOrEmpty(loginErr))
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
                dlg.ClientSize = new Size(450, 192);
                dlg.BackColor = DarkTheme.Bg;
                dlg.ForeColor = DarkTheme.Text;
                dlg.Font = Font;
                dlg.HandleCreated += delegate { DarkTheme.ApplyDarkTitleBar(dlg); };

                Label lbl = new Label();
                lbl.Location = new Point(16, 14);
                lbl.Size = new Size(418, 40);
                lbl.ForeColor = DarkTheme.Text;
                lbl.Text = "วางค่า Cookie (.ROBLOSECURITY) ด้านล่าง (จะถูกเข้ารหัส DPAPI เก็บไว้ในเครื่องนี้เท่านั้น):";
                dlg.Controls.Add(lbl);

                DarkTextBox txt = new DarkTextBox();
                txt.Location = new Point(16, 58);
                txt.Size = new Size(418, 28);
                txt.UseSystemPasswordChar = true;
                dlg.Controls.Add(txt);

                CheckBox chkShow = new CheckBox();
                chkShow.Text = "แสดงตัวอักษร Cookie";
                chkShow.Location = new Point(16, 94);
                chkShow.AutoSize = true;
                chkShow.BackColor = DarkTheme.Bg;
                chkShow.ForeColor = DarkTheme.Muted;
                chkShow.CheckedChanged += delegate { txt.UseSystemPasswordChar = !chkShow.Checked; };
                dlg.Controls.Add(chkShow);

                Label lblNote = new Label();
                lblNote.Location = new Point(16, 120);
                lblNote.Size = new Size(216, 22);
                lblNote.ForeColor = DarkTheme.Accent;
                lblNote.Text = "";
                dlg.Controls.Add(lblNote);

                DarkButton btnOk = new DarkButton();
                btnOk.Kind = DarkButtonKind.Primary;
                btnOk.Text = "ตรวจสอบและบันทึก";
                btnOk.Location = new Point(236, 144);
                btnOk.Size = new Size(124, 34);
                dlg.Controls.Add(btnOk);

                DarkButton btnCancel = new DarkButton();
                btnCancel.Kind = DarkButtonKind.Secondary;
                btnCancel.Text = "ยกเลิก";
                btnCancel.Location = new Point(366, 144);
                btnCancel.Size = new Size(68, 34);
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
                        InvokeOnDialog(dlg, delegate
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
                        });
                    });
                    t.IsBackground = true;
                    t.Start();
                };

                if (dlg.ShowDialog(this) == DialogResult.OK && validated != null)
                {
                    AccountStore.UpsertAccount(accounts, validated);
                    string saveErr;
                    accountStore.Save(accounts, out saveErr);
                    SaveSelectedAccountIds();
                    RefreshTagFilterOptions(null);
                    RefreshAccountsList();
                    UpdateCloudUiState();
                    ScheduleCloudAutoSync();
                    lblLaunchStatus.Text = "เพิ่มบัญชีแล้ว: " + validated.DisplayLabel() +
                        (saveErr != null ? " (" + saveErr + ")" : "");
                }
            }
        }

        void OnRemoveSelectedAccount()
        {
            RobloxAccount target = GetSelectedAccount();
            if (target == null)
            {
                MessageBox.Show(this, "กรุณาคลิกเลือกแถวบัญชีที่ต้องการลบก่อน", "RobloxMulti",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            RemoveSingleAccount(target);
        }

        void RemoveSingleAccount(RobloxAccount target)
        {
            if (target == null) return;
            int realIdx = FindAccountIndex(target);
            if (realIdx < 0 || realIdx >= accounts.Count) return;

            RobloxAccount actual = accounts[realIdx];
            DialogResult r = MessageBox.Show(this,
                "ต้องการลบบัญชี \"" + actual.DisplayLabel() + "\" ออกจากรายการหรือไม่?",
                "RobloxMulti", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;

            accounts.RemoveAt(realIdx);
            string err;
            accountStore.Save(accounts, out err);
            SaveSelectedAccountIds();
            RefreshTagFilterOptions(null);
            RefreshAccountsList();
            UpdateCloudUiState();
            ScheduleCloudAutoSync();
            showingSelectedAccountNote = true;
            lblLaunchStatus.ForeColor = DarkTheme.Muted;
            lblLaunchStatus.Text = "ลบบัญชี " + actual.DisplayLabel() + " แล้ว";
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
                int noCookieCount = 0;
                List<string> expired = new List<string>();
                List<string> definitelyExpired = new List<string>();
                foreach (RobloxAccount a in copy)
                {
                    if (!a.HasCookie())
                    {
                        noCookieCount++;
                        continue;
                    }
                    RobloxAccount fresh;
                    string err;
                    if (RobloxHttp.ValidateCookie(a.Cookie, out fresh, out err))
                    {
                        a.UserId = fresh.UserId;
                        a.Username = fresh.Username;
                        a.DisplayName = fresh.DisplayName;
                        a.LastValidatedUtcTicks = fresh.LastValidatedUtcTicks;
                        okCount++;
                    }
                    else
                    {
                        string lbl = a.DisplayLabel();
                        expired.Add(lbl);
                        if (!string.IsNullOrEmpty(err) &&
                            (err.IndexOf("401", StringComparison.Ordinal) >= 0 ||
                             err.IndexOf("หมดอายุ", StringComparison.Ordinal) >= 0))
                        {
                            definitelyExpired.Add(lbl);
                        }
                    }
                }
                WebhookNotifier wn = webhookNotifier;
                if (definitelyExpired.Count > 0 && wn != null)
                {
                    try
                    {
                        WebhookConfig cfg = wn.GetConfigSnapshot();
                        if (cfg != null && cfg.Enabled && cfg.NotifyCookieExpired && cfg.IsConfigured())
                        {
                            wn.NotifyEvent(
                                "cookie-expired-batch",
                                AlertSeverity.Warning,
                                "พบ Cookie หมดอายุ " + definitelyExpired.Count + " บัญชี",
                                "บัญชีที่ต้องล็อกอินใหม่: " + string.Join(", ", definitelyExpired.ToArray()),
                                "RobloxMulti v1.7.0");
                        }
                    }
                    catch { }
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
                            int checkedCount = copy.Count - noCookieCount;
                            string extra = noCookieCount > 0 ? (" • เฉพาะรหัสผ่าน " + noCookieCount) : "";
                            showingSelectedAccountNote = true;
                            lblLaunchStatus.ForeColor = expired.Count == 0 ? DarkTheme.Success : DarkTheme.Warning;
                            lblLaunchStatus.Text = expired.Count == 0
                                ? ("บัญชีที่มี Cookie ใช้งานได้ปกติ (" + okCount + "/" + checkedCount + ")" + extra)
                                : ("ใช้งานได้ " + okCount + "/" + checkedCount + extra + " • หมดอายุ: " + string.Join(", ", expired.ToArray()));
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
            int skippedNoCookie = 0;
            foreach (RobloxAccount acc in accounts)
            {
                if (acc == null || !acc.Checked) continue;
                if (!acc.HasCookie())
                {
                    skippedNoCookie++;
                    continue;
                }
                selected.Add(acc);
            }
            if (selected.Count == 0)
            {
                string msg = skippedNoCookie > 0
                    ? "บัญชีที่ติ๊กไว้ยังไม่มี Cookie (มีเฉพาะรหัสผ่านในคลัง)\nกดปุ่ม \"รหัส/โน้ต\" เพื่อคัดลอกรหัสผ่าน แล้วล็อกอินผ่าน Edge หรือ Quick Sign-In ก่อนเปิดเกมครับ"
                    : "กรุณาติ๊กเลือกบัญชีอย่างน้อย 1 บัญชี";
                MessageBox.Show(this, msg, "RobloxMulti",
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

            showingSelectedAccountNote = false;
            launcher.EnqueueLaunch(selected, spec);
            UpdateLauncherUi();
        }

        void OnAccountSelectionChanged()
        {
            if (launcher == null) return;
            RobloxAccount acc = GetSelectedAccount();
            if (acc == null) return;

            Dictionary<long, AccountRuntimeMetrics> metricsSnap = latestAccountMetrics;
            AccountRuntimeMetrics m = null;
            if (metricsSnap != null && acc.UserId > 0)
                metricsSnap.TryGetValue(acc.UserId, out m);

            string note = launcher.GetAccountNote(acc.UserId);
            if (m != null && m.IsRunning)
            {
                showingSelectedAccountNote = true;
                string summary = m.FormatBadgeSummary();
                string line = acc.DisplayLabel() + ": " + summary;
                if (!string.IsNullOrEmpty(note) && note.IndexOf("PID " + m.Pid, StringComparison.Ordinal) < 0)
                    line = line + " — " + note;
                lblLaunchStatus.Text = line;
                lblLaunchStatus.ForeColor = (m.IsHung && m.HungSeconds >= 5) ? DarkTheme.Warning : DarkTheme.Accent;
                return;
            }

            if (!string.IsNullOrEmpty(note))
            {
                showingSelectedAccountNote = true;
                string line = acc.DisplayLabel() + ": " + note;
                lblLaunchStatus.Text = line;
                lblLaunchStatus.ForeColor = IsLauncherErrorText(line) ? DarkTheme.Danger : DarkTheme.Accent;
            }
        }

        static bool IsLauncherErrorText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf("ไม่สำเร็จ") >= 0 || text.IndexOf("หมดอายุ") >= 0 ||
                   text.IndexOf("Challenge") >= 0 || text.IndexOf("หยุด") >= 0 ||
                   text.IndexOf("ไม่มีสิทธิ์") >= 0 || text.IndexOf("ถูกจำกัด") >= 0;
        }

        void UpdateLauncherUi()
        {
            if (launcher == null) return;
            string st = launcher.Status;
            if (!string.Equals(st, lastSeenLauncherStatus, StringComparison.Ordinal))
            {
                lastSeenLauncherStatus = st;
                showingSelectedAccountNote = false;
            }
            if (showingSelectedAccountNote) return;
            lblLaunchStatus.Text = st;
            lblLaunchStatus.ForeColor = IsLauncherErrorText(st) ? DarkTheme.Danger : DarkTheme.Muted;
        }

        // ---------------------------- Tray, Resource & AFK UI ----------------------------
        void UpdateTrayTooltip(bool active, int count)
        {
            string tipText = "RobloxMulti - " + (active ? "Active" : "Failed") +
                             " | AFK:" + (antiAfk != null && antiAfk.Enabled ? "ON" : "OFF") +
                             " | SAV:" + (resourceSaver != null && resourceSaver.Enabled ? "ON" : "OFF") +
                             " | " + count;
            if (tipText.Length > 63) tipText = tipText.Substring(0, 63);
            tray.Text = tipText;
        }

        void UpdateResourceUi()
        {
            if (resourceSaver == null) return;
            ResourceSnapshot snap = resourceSaver.Snapshot;
            if (snap == null) return;

            double wsMb = snap.TotalWorkingSetBytes / (1024.0 * 1024.0);
            pillRam.Text = "RAM " + wsMb.ToString("N0") + " MB";
            pillRam.DotColor = snap.ProcessCount > 0 ? DarkTheme.Accent : DarkTheme.Muted;

            lblRamStatus.Text = snap.RamStatus;
            lblRamStatus.ForeColor = snap.RamStatus.IndexOf("ล้มเหลว") >= 0 || snap.RamStatus.IndexOf("ข้อผิดพลาด") >= 0
                ? DarkTheme.Danger : DarkTheme.Text;

            lblResourceStatus.Text = snap.ResourceStatus;
            if (snap.ResourceStatus.IndexOf("Admin") >= 0 || snap.ResourceStatus.IndexOf("ข้อผิดพลาด") >= 0)
                lblResourceStatus.ForeColor = DarkTheme.Danger;
            else if (resourceSaver.Enabled)
                lblResourceStatus.ForeColor = DarkTheme.Text;
            else
                lblResourceStatus.ForeColor = DarkTheme.Muted;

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
                lblResourceStatus.ForeColor = value ? DarkTheme.Text : DarkTheme.Muted;
                UpdateTrayTooltip(IsActive, cachedRobloxCount);
                if (!loadingSettings)
                {
                    AppSettings.Current.ResourceSaverEnabled = value;
                    AppSettings.SaveSoon();
                }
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
            lblRamStatus.ForeColor = DarkTheme.Accent;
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
                lblAfkStatus.ForeColor = DarkTheme.Danger;
            }
            else if (antiAfk.Enabled)
            {
                lblAfkStatus.ForeColor = DarkTheme.Text;
            }
            else
            {
                lblAfkStatus.ForeColor = DarkTheme.Muted;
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
                lblAfkStatus.ForeColor = value ? DarkTheme.Text : DarkTheme.Muted;
                UpdateTrayTooltip(IsActive, cachedRobloxCount);
                if (!loadingSettings)
                {
                    AppSettings.Current.AfkEnabled = value;
                    AppSettings.SaveSoon();
                }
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
            lblAfkStatus.ForeColor = DarkTheme.Accent;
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
                    ShowMessage("ไม่มี Roblox เปิดอยู่", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (confirm)
            {
                DialogResult r = ShowMessage(
                    "ต้องการปิด Roblox ทั้งหมด " + ps.Length + " โปรเซสหรือไม่?",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes)
                {
                    foreach (Process p in ps) p.Dispose();
                    return;
                }
            }

            autoArrangePending = false;
            autoArrangeTargetPids = null;
            freezeDetector.ClearAll();
            latestAccountMetrics = new Dictionary<long, AccountRuntimeMetrics>();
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
                ShowMessage("ปิดไม่สำเร็จ " + failed + " โปรเซส (ลองเปิดโปรแกรมแบบ Run as administrator)",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            if (!IsActive) ActivateSingleton(false);
            UpdateUi(true);
        }

        void HideToTray()
        {
            if (Visible && WindowState == FormWindowState.Normal)
                AppSettings.Current.SetWindowLocation(Location);
            AppSettings.Flush();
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
            if (Visible && WindowState == FormWindowState.Normal)
                AppSettings.Current.SetWindowLocation(Location);
            AppSettings.Save();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            if (cloudAutoSyncTimer != null)
            {
                cloudAutoSyncTimer.Stop();
                cloudAutoSyncTimer.Dispose();
                cloudAutoSyncTimer = null;
            }
            if (hourlySummaryTimer != null)
            {
                hourlySummaryTimer.Stop();
                hourlySummaryTimer.Dispose();
                hourlySummaryTimer = null;
            }
            AppSettings.Shutdown();
            if (launcher != null)
            {
                launcher.AlertRaised -= OnLauncherAlert;
                launcher.Dispose();
                launcher = null;
            }
            if (webhookNotifier != null)
            {
                webhookNotifier.Dispose();
                webhookNotifier = null;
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
            if (accountContextMenu != null)
            {
                if (lstAccounts != null) lstAccounts.ContextMenuStrip = null;
                accountContextMenu.Dispose();
                accountContextMenu = null;
            }
            ReleaseAll();
            if (tip != null) { tip.Dispose(); tip = null; }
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

        static Bitmap CreateHeaderBitmap()
        {
            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (System.Drawing.Drawing2D.GraphicsPath bg = DarkTheme.CreateRoundRect(new Rectangle(1, 1, 30, 30), 7))
                using (SolidBrush br = new SolidBrush(Color.FromArgb(30, 41, 64)))
                using (Pen pen = new Pen(DarkTheme.Accent, 1.4f))
                {
                    g.FillPath(br, bg);
                    g.DrawPath(pen, bg);
                }
                using (SolidBrush back = new SolidBrush(DarkTheme.Muted))
                using (SolidBrush front = new SolidBrush(DarkTheme.Accent))
                {
                    g.FillRectangle(back, 7, 7, 11, 11);
                    g.FillRectangle(front, 14, 14, 11, 11);
                }
            }
            return bmp;
        }

        static Icon CreateAppIcon()
        {
            try
            {
                using (Bitmap bmp = CreateHeaderBitmap())
                {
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
