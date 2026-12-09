// RobloxMulti - Windows 11 Dark Dashboard (Multi-Instance, Quick Sign-In/Edge Login, VIP/Normal Launcher, Auto-Rejoin, Anti-AFK, RAM & PC Resource Saver)
// C# 5 compatible (builds with .NET Framework csc.exe v4.0.30319). Zero NuGet, zero CS1690 public primitive fields.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("RobloxMulti")]
[assembly: System.Reflection.AssemblyProduct("RobloxMulti")]
[assembly: System.Reflection.AssemblyVersion("1.4.0.0")]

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
        Label lblSidebarHint;

        DarkCard cardInstanceStatus;
        Label lblDetail;
        DarkButton btnRetry;

        DoubleBufferedPanel pnlPages;
        DoubleBufferedPanel pageLaunch;
        DoubleBufferedPanel pageAfk;
        DoubleBufferedPanel pageRam;
        DoubleBufferedPanel pageResource;

        // Page 1: Accounts & Launcher
        DarkCard cardAccounts;
        Label lblAccountsTitle;
        DarkButton btnSelectAll;
        DarkButton btnDeselectAll;
        DarkButton btnQuickSignIn;
        DarkButton btnLoginEdge;
        DarkButton btnImportCookie;
        DarkButton btnRefreshAccounts;
        DarkButton btnRemoveAccount;
        DarkAccountListBox lstAccounts;

        DarkCard cardLaunch;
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

        ToolTip tip;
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
        int uiTickCount;
        int cachedRobloxCount;
        int cachedVisibleWindows;
        string lastSeenLauncherStatus;
        bool showingSelectedAccountNote;
        Icon appIcon;

        public MainForm()
        {
            Text = "RobloxMulti v1.4 — หลายหน้าต่าง • Quick Sign-In • Anti-AFK • ปรับ RAM";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(760, 560);
            BackColor = DarkTheme.Bg;
            ForeColor = DarkTheme.Text;
            Font = new Font("Leelawadee UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Font;
            DoubleBuffered = true;

            appIcon = CreateAppIcon();
            Icon = appIcon;

            tip = CreateDarkToolTip();

            antiAfk = new AntiAfkEngine();
            resourceSaver = new ResourceSaverEngine(antiAfk);
            launcher = new RobloxLauncherEngine();

            BuildHeader();
            BuildSidebar();
            BuildStatusStrip();
            BuildPages();
            BuildTray();

            SelectPage(0);
            LoadSavedAccounts();

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 1000;
            timer.Tick += delegate { OnTick(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyDarkTitleBar(this);
        }

        void BuildHeader()
        {
            pnlHeader = new DoubleBufferedPanel();
            pnlHeader.Location = new Point(0, 0);
            pnlHeader.Size = new Size(760, 60);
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
            lblTitle.Size = new Size(124, 24);
            lblTitle.Font = new Font("Leelawadee UI", 12.5f, FontStyle.Bold);
            lblTitle.ForeColor = DarkTheme.Text;
            pnlHeader.Controls.Add(lblTitle);

            lblSub = new Label();
            lblSub.Text = "v1.4 • Win11 Dashboard";
            lblSub.Location = new Point(56, 34);
            lblSub.Size = new Size(130, 18);
            lblSub.Font = new Font("Leelawadee UI", 8.2f);
            lblSub.ForeColor = DarkTheme.Muted;
            pnlHeader.Controls.Add(lblSub);

            pillStatus = new PillBadge();
            pillStatus.Location = new Point(192, 17);
            pillStatus.Size = new Size(116, 26);
            pillStatus.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            pillStatus.Text = "กำลังตรวจสอบ";
            pnlHeader.Controls.Add(pillStatus);

            pillScreens = new PillBadge();
            pillScreens.Location = new Point(314, 17);
            pillScreens.Size = new Size(94, 26);
            pillScreens.DotColor = DarkTheme.Accent;
            pillScreens.PillBg = DarkTheme.SoftNeutralBg;
            pillScreens.Font = new Font("Leelawadee UI", 9f);
            pillScreens.Text = "0 หน้าต่าง";
            pnlHeader.Controls.Add(pillScreens);

            pillRam = new PillBadge();
            pillRam.Location = new Point(414, 17);
            pillRam.Size = new Size(104, 26);
            pillRam.DotColor = DarkTheme.Warning;
            pillRam.PillBg = DarkTheme.SoftNeutralBg;
            pillRam.Font = new Font("Leelawadee UI", 9f);
            pillRam.Text = "RAM 0 MB";
            pnlHeader.Controls.Add(pillRam);

            btnKill = new DarkButton();
            btnKill.Kind = DarkButtonKind.Danger;
            btnKill.Text = "ปิด Roblox ทั้งหมด";
            btnKill.Location = new Point(526, 14);
            btnKill.Size = new Size(114, 32);
            btnKill.Font = new Font("Leelawadee UI", 8.8f, FontStyle.Bold);
            btnKill.Click += delegate { KillAllRoblox(true); };
            tip.SetToolTip(btnKill, "ปิดโปรเซส RobloxPlayerBeta.exe ทั้งหมดทันที");
            pnlHeader.Controls.Add(btnKill);

            btnHide = new DarkButton();
            btnHide.Kind = DarkButtonKind.Ghost;
            btnHide.Text = "ซ่อน";
            btnHide.Location = new Point(646, 14);
            btnHide.Size = new Size(52, 32);
            btnHide.Click += delegate { HideToTray(); };
            tip.SetToolTip(btnHide, "ซ่อนหน้าต่างไปที่ถาดระบบ (System Tray)");
            pnlHeader.Controls.Add(btnHide);

            btnExit = new DarkButton();
            btnExit.Kind = DarkButtonKind.Ghost;
            btnExit.Text = "ออก";
            btnExit.Location = new Point(704, 14);
            btnExit.Size = new Size(44, 32);
            btnExit.Click += delegate { ExitApp(); };
            tip.SetToolTip(btnExit, "ปิดโปรแกรมและคืนค่า Windows/Mutex ทั้งหมด");
            pnlHeader.Controls.Add(btnExit);
        }

        void BuildSidebar()
        {
            pnlSidebar = new DoubleBufferedPanel();
            pnlSidebar.Location = new Point(0, 60);
            pnlSidebar.Size = new Size(176, 500);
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

            lblSidebarHint = new Label();
            lblSidebarHint.Location = new Point(14, 412);
            lblSidebarHint.Size = new Size(148, 74);
            lblSidebarHint.Font = new Font("Leelawadee UI", 8.2f);
            lblSidebarHint.ForeColor = DarkTheme.Muted;
            lblSidebarHint.Text = "ภายนอก 100% ปลอดภัย\n• ไม่ inject / ไม่แก้ไฟล์เกม\n• DPAPI เข้ารหัสในเครื่อง\n• กด X เพื่อซ่อนถาดระบบ";
            pnlSidebar.Controls.Add(lblSidebarHint);
        }

        SidebarButton MakeNavButton(string text, string glyph, int y, int pageIndex)
        {
            SidebarButton b = new SidebarButton();
            b.Text = text;
            b.GlyphText = glyph;
            b.Location = new Point(0, y);
            b.Size = new Size(175, 42);
            b.Font = new Font("Leelawadee UI", 9.8f, FontStyle.Bold);
            b.Click += delegate { SelectPage(pageIndex); };
            pnlSidebar.Controls.Add(b);
            return b;
        }

        void BuildStatusStrip()
        {
            cardInstanceStatus = new DarkCard();
            cardInstanceStatus.Location = new Point(190, 70);
            cardInstanceStatus.Size = new Size(554, 56);
            Controls.Add(cardInstanceStatus);

            lblDetail = new Label();
            lblDetail.Location = new Point(14, 8);
            lblDetail.Size = new Size(428, 40);
            lblDetail.ForeColor = DarkTheme.Muted;
            lblDetail.Font = new Font("Leelawadee UI", 9f);
            lblDetail.Text = "กำลังตรวจสอบสิทธิ์ Multi-Instance...";
            cardInstanceStatus.Controls.Add(lblDetail);

            btnRetry = new DarkButton();
            btnRetry.Kind = DarkButtonKind.Secondary;
            btnRetry.Text = "ลองใหม่";
            btnRetry.Location = new Point(448, 12);
            btnRetry.Size = new Size(92, 32);
            btnRetry.Click += delegate { ActivateSingleton(true); UpdateUi(true); };
            tip.SetToolTip(btnRetry, "ลองจับสิทธิ์ Multi-Instance อีกครั้งหลังจากปิด Roblox เดิมแล้ว");
            cardInstanceStatus.Controls.Add(btnRetry);
        }

        void BuildPages()
        {
            pnlPages = new DoubleBufferedPanel();
            pnlPages.Location = new Point(190, 136);
            pnlPages.Size = new Size(554, 412);
            pnlPages.BackColor = DarkTheme.Bg;
            Controls.Add(pnlPages);

            pageLaunch = MakePagePanel();
            pageAfk = MakePagePanel();
            pageRam = MakePagePanel();
            pageResource = MakePagePanel();

            BuildLaunchPage();
            BuildAfkPage();
            BuildRamPage();
            BuildResourcePage();
        }

        DoubleBufferedPanel MakePagePanel()
        {
            DoubleBufferedPanel p = new DoubleBufferedPanel();
            p.Location = new Point(0, 0);
            p.Size = new Size(554, 412);
            p.BackColor = DarkTheme.Bg;
            p.Visible = false;
            pnlPages.Controls.Add(p);
            return p;
        }

        void SelectPage(int index)
        {
            navLaunch.Selected = index == 0;
            navAfk.Selected = index == 1;
            navRam.Selected = index == 2;
            navResource.Selected = index == 3;

            pageLaunch.Visible = index == 0;
            pageAfk.Visible = index == 1;
            pageRam.Visible = index == 2;
            pageResource.Visible = index == 3;
        }

        void BuildLaunchPage()
        {
            cardAccounts = new DarkCard();
            cardAccounts.Location = new Point(0, 0);
            cardAccounts.Size = new Size(554, 214);
            pageLaunch.Controls.Add(cardAccounts);

            lblAccountsTitle = new Label();
            lblAccountsTitle.Text = "บัญชี Roblox (เข้ารหัส DPAPI บนเครื่อง)";
            lblAccountsTitle.Location = new Point(14, 11);
            lblAccountsTitle.Size = new Size(270, 22);
            lblAccountsTitle.Font = new Font("Leelawadee UI", 10f, FontStyle.Bold);
            lblAccountsTitle.ForeColor = DarkTheme.Text;
            cardAccounts.Controls.Add(lblAccountsTitle);

            btnSelectAll = new DarkButton();
            btnSelectAll.Kind = DarkButtonKind.Ghost;
            btnSelectAll.Text = "เลือกทั้งหมด";
            btnSelectAll.Font = new Font("Leelawadee UI", 8.5f);
            btnSelectAll.Location = new Point(368, 9);
            btnSelectAll.Size = new Size(88, 25);
            btnSelectAll.Click += delegate { SetAllAccountsChecked(true); };
            cardAccounts.Controls.Add(btnSelectAll);

            btnDeselectAll = new DarkButton();
            btnDeselectAll.Kind = DarkButtonKind.Ghost;
            btnDeselectAll.Text = "ไม่เลือก";
            btnDeselectAll.Font = new Font("Leelawadee UI", 8.5f);
            btnDeselectAll.Location = new Point(462, 9);
            btnDeselectAll.Size = new Size(78, 25);
            btnDeselectAll.Click += delegate { SetAllAccountsChecked(false); };
            cardAccounts.Controls.Add(btnDeselectAll);

            btnQuickSignIn = new DarkButton();
            btnQuickSignIn.Kind = DarkButtonKind.Primary;
            btnQuickSignIn.Text = "Quick Sign-In (โค้ด 6 หลัก / QR)";
            btnQuickSignIn.Location = new Point(14, 40);
            btnQuickSignIn.Size = new Size(192, 30);
            btnQuickSignIn.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnQuickSignIn.Click += delegate { OnQuickSignInClick(); };
            tip.SetToolTip(btnQuickSignIn, "ล็อกอินด้วยโค้ด 6 หลักหรือ QR Code จากแอป/เว็บ Roblox");
            cardAccounts.Controls.Add(btnQuickSignIn);

            btnLoginEdge = new DarkButton();
            btnLoginEdge.Kind = DarkButtonKind.Secondary;
            btnLoginEdge.Text = "ล็อกอินผ่าน Edge";
            btnLoginEdge.Location = new Point(212, 40);
            btnLoginEdge.Size = new Size(116, 30);
            btnLoginEdge.Click += delegate { OnLoginEdgeClick(); };
            tip.SetToolTip(btnLoginEdge, "เปิดหน้าต่าง Edge แยกโปรไฟล์ (รองรับรหัสผ่าน, CAPTCHA, 2FA, QR)");
            cardAccounts.Controls.Add(btnLoginEdge);

            btnImportCookie = new DarkButton();
            btnImportCookie.Kind = DarkButtonKind.Secondary;
            btnImportCookie.Text = "ใส่ Cookie";
            btnImportCookie.Location = new Point(334, 40);
            btnImportCookie.Size = new Size(88, 30);
            btnImportCookie.Click += delegate { OnImportCookieClick(); };
            cardAccounts.Controls.Add(btnImportCookie);

            btnRefreshAccounts = new DarkButton();
            btnRefreshAccounts.Kind = DarkButtonKind.Secondary;
            btnRefreshAccounts.Text = "เช็ค";
            btnRefreshAccounts.Location = new Point(428, 40);
            btnRefreshAccounts.Size = new Size(58, 30);
            btnRefreshAccounts.Click += delegate { OnValidateAllAccounts(); };
            tip.SetToolTip(btnRefreshAccounts, "ตรวจสอบว่า Cookie ของทุกบัญชียังใช้งานได้อยู่หรือไม่");
            cardAccounts.Controls.Add(btnRefreshAccounts);

            btnRemoveAccount = new DarkButton();
            btnRemoveAccount.Kind = DarkButtonKind.Danger;
            btnRemoveAccount.Text = "ลบ";
            btnRemoveAccount.Location = new Point(492, 40);
            btnRemoveAccount.Size = new Size(48, 30);
            btnRemoveAccount.Click += delegate { OnRemoveSelectedAccount(); };
            cardAccounts.Controls.Add(btnRemoveAccount);

            lstAccounts = new DarkAccountListBox();
            lstAccounts.Location = new Point(14, 78);
            lstAccounts.Size = new Size(526, 124);
            lstAccounts.ItemCheckToggled += OnAccountRowToggled;
            lstAccounts.SelectedIndexChanged += delegate { OnAccountSelectionChanged(); };
            cardAccounts.Controls.Add(lstAccounts);

            cardLaunch = new DarkCard();
            cardLaunch.Location = new Point(0, 224);
            cardLaunch.Size = new Size(554, 188);
            pageLaunch.Controls.Add(cardLaunch);

            rbNormal = new RadioButton();
            rbNormal.Text = "เซิฟปกติ (Normal)";
            rbNormal.Location = new Point(14, 12);
            rbNormal.AutoSize = true;
            rbNormal.BackColor = DarkTheme.CardBg;
            rbNormal.ForeColor = DarkTheme.Text;
            rbNormal.Checked = true;
            rbNormal.CheckedChanged += delegate { UpdateServerModeLabels(); };
            cardLaunch.Controls.Add(rbNormal);

            rbVip = new RadioButton();
            rbVip.Text = "เซิฟ VIP (Private Server)";
            rbVip.Location = new Point(172, 12);
            rbVip.AutoSize = true;
            rbVip.BackColor = DarkTheme.CardBg;
            rbVip.ForeColor = DarkTheme.Text;
            rbVip.CheckedChanged += delegate { UpdateServerModeLabels(); };
            cardLaunch.Controls.Add(rbVip);

            chkAutoRejoin = new CheckBox();
            chkAutoRejoin.Text = "เข้าใหม่เมื่อหลุด (Auto-Rejoin)";
            chkAutoRejoin.Location = new Point(356, 12);
            chkAutoRejoin.AutoSize = true;
            chkAutoRejoin.BackColor = DarkTheme.CardBg;
            chkAutoRejoin.ForeColor = DarkTheme.Text;
            chkAutoRejoin.Checked = true;
            chkAutoRejoin.CheckedChanged += delegate { launcher.AutoRejoin = chkAutoRejoin.Checked; };
            cardLaunch.Controls.Add(chkAutoRejoin);

            lblServerInput = new Label();
            lblServerInput.Text = "Place ID / ลิงก์เกม:";
            lblServerInput.Location = new Point(14, 44);
            lblServerInput.Size = new Size(128, 22);
            lblServerInput.ForeColor = DarkTheme.Muted;
            cardLaunch.Controls.Add(lblServerInput);

            txtServerInput = new DarkTextBox();
            txtServerInput.Location = new Point(146, 40);
            txtServerInput.Size = new Size(394, 28);
            cardLaunch.Controls.Add(txtServerInput);

            lblJobId = new Label();
            lblJobId.Text = "Job ID (ไม่บังคับ):";
            lblJobId.Location = new Point(14, 78);
            lblJobId.Size = new Size(128, 22);
            lblJobId.ForeColor = DarkTheme.Muted;
            cardLaunch.Controls.Add(lblJobId);

            txtJobId = new DarkTextBox();
            txtJobId.Location = new Point(146, 74);
            txtJobId.Size = new Size(216, 28);
            cardLaunch.Controls.Add(txtJobId);

            lblStagger = new Label();
            lblStagger.Text = "หน่วง/จอ:";
            lblStagger.Location = new Point(372, 78);
            lblStagger.AutoSize = true;
            lblStagger.ForeColor = DarkTheme.Muted;
            cardLaunch.Controls.Add(lblStagger);

            cmbStagger = new DarkComboBox();
            cmbStagger.Location = new Point(444, 74);
            cmbStagger.Size = new Size(96, 28);
            foreach (int secs in StaggerChoices) cmbStagger.Items.Add(secs + " วิ");
            cmbStagger.SelectedIndex = 1; // 7 วิ
            cmbStagger.SelectedIndexChanged += delegate
            {
                int idx = cmbStagger.SelectedIndex;
                if (idx >= 0 && idx < StaggerChoices.Length)
                    launcher.StaggerSeconds = StaggerChoices[idx];
            };
            cardLaunch.Controls.Add(cmbStagger);

            lblLaunchStatus = new Label();
            lblLaunchStatus.Location = new Point(14, 108);
            lblLaunchStatus.Size = new Size(526, 34);
            lblLaunchStatus.ForeColor = DarkTheme.Muted;
            lblLaunchStatus.Font = new Font("Leelawadee UI", 9f);
            lblLaunchStatus.Text = "พร้อมเปิดเกม (กด \"Quick Sign-In\" หรือ \"ล็อกอินผ่าน Edge\" เพื่อเพิ่มบัญชี)";
            cardLaunch.Controls.Add(lblLaunchStatus);

            btnLaunchSelected = new DarkButton();
            btnLaunchSelected.Kind = DarkButtonKind.Primary;
            btnLaunchSelected.Text = "เปิดเกมบัญชีที่เลือก";
            btnLaunchSelected.Location = new Point(14, 146);
            btnLaunchSelected.Size = new Size(364, 34);
            btnLaunchSelected.Font = new Font("Leelawadee UI", 9.8f, FontStyle.Bold);
            btnLaunchSelected.Click += delegate { OnLaunchSelectedAccounts(); };
            cardLaunch.Controls.Add(btnLaunchSelected);

            btnStopQueue = new DarkButton();
            btnStopQueue.Kind = DarkButtonKind.Secondary;
            btnStopQueue.Text = "หยุดคิว / Rejoin";
            btnStopQueue.Location = new Point(386, 146);
            btnStopQueue.Size = new Size(154, 34);
            btnStopQueue.Click += delegate
            {
                showingSelectedAccountNote = false;
                launcher.StopAllSessions();
                UpdateLauncherUi();
            };
            cardLaunch.Controls.Add(btnStopQueue);
        }

        void BuildAfkPage()
        {
            cardAfkSettings = new DarkCard();
            cardAfkSettings.Location = new Point(0, 0);
            cardAfkSettings.Size = new Size(554, 168);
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
            lblInterval.Location = new Point(360, 48);
            lblInterval.AutoSize = true;
            lblInterval.ForeColor = DarkTheme.Muted;
            cardAfkSettings.Controls.Add(lblInterval);

            cmbInterval = new DarkComboBox();
            cmbInterval.Location = new Point(406, 43);
            cmbInterval.Size = new Size(134, 28);
            foreach (int mins in IntervalChoices) cmbInterval.Items.Add(mins + " นาที");
            cmbInterval.SelectedIndex = 1; // 14 นาที
            cmbInterval.SelectedIndexChanged += delegate
            {
                int idx = cmbInterval.SelectedIndex;
                if (idx >= 0 && idx < IntervalChoices.Length)
                    antiAfk.IntervalMinutes = IntervalChoices[idx];
            };
            cardAfkSettings.Controls.Add(cmbInterval);

            chkIncludeMin = new CheckBox();
            chkIncludeMin.Text = "ขยับหน้าต่างที่ย่ออยู่ด้วย (ซ่อนโปร่งใสไม่ให้กะพริบ)";
            chkIncludeMin.Location = new Point(14, 84);
            chkIncludeMin.AutoSize = true;
            chkIncludeMin.BackColor = DarkTheme.CardBg;
            chkIncludeMin.ForeColor = DarkTheme.Text;
            chkIncludeMin.Checked = true;
            chkIncludeMin.CheckedChanged += delegate { antiAfk.IncludeMinimized = chkIncludeMin.Checked; };
            cardAfkSettings.Controls.Add(chkIncludeMin);

            chkKeepAwake = new CheckBox();
            chkKeepAwake.Text = "ป้องกันคอมพิวเตอร์หลับ (Sleep) ระหว่างเปิดอยู่";
            chkKeepAwake.Location = new Point(14, 118);
            chkKeepAwake.AutoSize = true;
            chkKeepAwake.BackColor = DarkTheme.CardBg;
            chkKeepAwake.ForeColor = DarkTheme.Text;
            chkKeepAwake.Checked = true;
            chkKeepAwake.CheckedChanged += delegate { antiAfk.KeepAwake = chkKeepAwake.Checked; };
            cardAfkSettings.Controls.Add(chkKeepAwake);

            cardAfkStatus = new DarkCard();
            cardAfkStatus.Location = new Point(0, 180);
            cardAfkStatus.Size = new Size(554, 232);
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
            lblAfkStatus.Size = new Size(526, 124);
            lblAfkStatus.ForeColor = DarkTheme.Muted;
            lblAfkStatus.Text = "กำลังเริ่ม Anti-AFK...";
            cardAfkStatus.Controls.Add(lblAfkStatus);

            btnNudgeNow = new DarkButton();
            btnNudgeNow.Kind = DarkButtonKind.Primary;
            btnNudgeNow.Text = "ขยับ Roblox ตอนนี้";
            btnNudgeNow.Location = new Point(14, 182);
            btnNudgeNow.Size = new Size(526, 36);
            btnNudgeNow.Font = new Font("Leelawadee UI", 9.8f, FontStyle.Bold);
            btnNudgeNow.Click += delegate { TriggerNudgeNow(); };
            cardAfkStatus.Controls.Add(btnNudgeNow);
        }

        void BuildRamPage()
        {
            cardRamSettings = new DarkCard();
            cardRamSettings.Location = new Point(0, 0);
            cardRamSettings.Size = new Size(554, 138);
            pageRam.Controls.Add(cardRamSettings);

            lblRamTitle = new Label();
            lblRamTitle.Text = "ปรับ & จำกัด RAM ของ Roblox (Soft Working Set)";
            lblRamTitle.Location = new Point(14, 12);
            lblRamTitle.Size = new Size(420, 22);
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
            cmbRamMode.Size = new Size(384, 28);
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
            cardRamSettings.Controls.Add(cmbRamMode);

            chkSkipFgRam = new CheckBox();
            chkSkipFgRam.Text = "ไม่ลดแรมหน้าต่างที่กำลังเล่นอยู่";
            chkSkipFgRam.Location = new Point(14, 92);
            chkSkipFgRam.AutoSize = true;
            chkSkipFgRam.BackColor = DarkTheme.CardBg;
            chkSkipFgRam.ForeColor = DarkTheme.Text;
            chkSkipFgRam.Checked = true;
            chkSkipFgRam.CheckedChanged += delegate { resourceSaver.SkipForegroundRam = chkSkipFgRam.Checked; };
            cardRamSettings.Controls.Add(chkSkipFgRam);

            cardRamStatus = new DarkCard();
            cardRamStatus.Location = new Point(0, 150);
            cardRamStatus.Size = new Size(554, 262);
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
            lblRamStatus.Size = new Size(526, 98);
            lblRamStatus.ForeColor = DarkTheme.Text;
            lblRamStatus.Text = "กำลังตรวจสอบ RAM...";
            cardRamStatus.Controls.Add(lblRamStatus);

            lblRamNote = new Label();
            lblRamNote.Location = new Point(14, 150);
            lblRamNote.Size = new Size(526, 48);
            lblRamNote.Font = new Font("Leelawadee UI", 8.5f);
            lblRamNote.ForeColor = DarkTheme.Muted;
            lblRamNote.Text = "หมายเหตุ: ค่าเริ่มต้นจำกัดแบบยืดหยุ่น ~1.5 GB / จอ (และพักอัตโนมัติ 10 วินาทีรอบช่วง Anti-AFK ขยับจอ) เพื่อลดโอกาสแรมเต็มโดยไม่ทำให้เซิฟ VIP ค้างหรือหลุด";
            cardRamStatus.Controls.Add(lblRamNote);

            btnTrimRamNow = new DarkButton();
            btnTrimRamNow.Kind = DarkButtonKind.Primary;
            btnTrimRamNow.Text = "ล้าง RAM ตอนนี้";
            btnTrimRamNow.Location = new Point(14, 212);
            btnTrimRamNow.Size = new Size(526, 36);
            btnTrimRamNow.Font = new Font("Leelawadee UI", 9.8f, FontStyle.Bold);
            btnTrimRamNow.Click += delegate { TriggerTrimRamNow(); };
            cardRamStatus.Controls.Add(btnTrimRamNow);
        }

        void BuildResourcePage()
        {
            cardResSettings = new DarkCard();
            cardResSettings.Location = new Point(0, 0);
            cardResSettings.Size = new Size(554, 224);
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
            cmbCpuPriority.Size = new Size(344, 28);
            cmbCpuPriority.Items.Add("ปกติ (Normal)");
            cmbCpuPriority.Items.Add("ต่ำกว่าปกติ (Below Normal)");
            cmbCpuPriority.Items.Add("ประหยัดสุด (Idle)");
            cmbCpuPriority.SelectedIndex = (int)CpuPriorityPreset.BelowNormal;
            cmbCpuPriority.SelectedIndexChanged += delegate
            {
                if (cmbCpuPriority.SelectedIndex >= 0)
                    resourceSaver.CpuPriority = (CpuPriorityPreset)cmbCpuPriority.SelectedIndex;
            };
            cardResSettings.Controls.Add(cmbCpuPriority);

            chkEcoQoS = new CheckBox();
            chkEcoQoS.Text = "โหมดประหยัดไฟ CPU (EcoQoS / Efficiency Mode)";
            chkEcoQoS.Location = new Point(14, 84);
            chkEcoQoS.AutoSize = true;
            chkEcoQoS.BackColor = DarkTheme.CardBg;
            chkEcoQoS.ForeColor = DarkTheme.Text;
            chkEcoQoS.Checked = true;
            chkEcoQoS.CheckedChanged += delegate { resourceSaver.EcoQoS = chkEcoQoS.Checked; };
            cardResSettings.Controls.Add(chkEcoQoS);

            lblAffinity = new Label();
            lblAffinity.Text = "จำกัด Core CPU:";
            lblAffinity.Location = new Point(14, 118);
            lblAffinity.AutoSize = true;
            lblAffinity.ForeColor = DarkTheme.Muted;
            cardResSettings.Controls.Add(lblAffinity);

            cmbAffinity = new DarkComboBox();
            cmbAffinity.Location = new Point(196, 114);
            cmbAffinity.Size = new Size(344, 28);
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
                    resourceSaver.AutoMinimizeSeconds = AutoMinChoices[idx];
            };
            cardResSettings.Controls.Add(cmbAutoMin);

            chkBoostFg = new CheckBox();
            chkBoostFg.Text = "คืนพลังเต็มเมื่อคลิกเข้าจอที่เล่นอยู่ (Active Window Boost)";
            chkBoostFg.Location = new Point(14, 186);
            chkBoostFg.AutoSize = true;
            chkBoostFg.BackColor = DarkTheme.CardBg;
            chkBoostFg.ForeColor = DarkTheme.Text;
            chkBoostFg.Checked = true;
            chkBoostFg.CheckedChanged += delegate { resourceSaver.BoostForegroundWindow = chkBoostFg.Checked; };
            cardResSettings.Controls.Add(chkBoostFg);

            cardResStatus = new DarkCard();
            cardResStatus.Location = new Point(0, 236);
            cardResStatus.Size = new Size(554, 176);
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
            lblResourceStatus.Size = new Size(526, 72);
            lblResourceStatus.ForeColor = DarkTheme.Muted;
            lblResourceStatus.Text = "กำลังเริ่มโหมดประหยัดทรัพยากร...";
            cardResStatus.Controls.Add(lblResourceStatus);

            btnEconomyXml = new DarkButton();
            btnEconomyXml.Kind = DarkButtonKind.Secondary;
            btnEconomyXml.Text = "ตั้งค่าประหยัดใน Roblox (30 FPS / กราฟิก 1)";
            btnEconomyXml.Location = new Point(14, 124);
            btnEconomyXml.Size = new Size(526, 36);
            btnEconomyXml.Click += delegate { ApplyEconomyXml(); };
            cardResStatus.Controls.Add(btnEconomyXml);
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
            int prevSel = lstAccounts.SelectedIndex;
            lstAccounts.BeginUpdate();
            try
            {
                lstAccounts.Items.Clear();
                foreach (RobloxAccount acc in accounts)
                {
                    AccountRowItem row = new AccountRowItem();
                    row.Account = acc;
                    if (launcher != null)
                        launcher.GetAccountBadge(acc.UserId, out row.BadgeText, out row.BadgeKind);
                    else
                    {
                        row.BadgeText = "พร้อมเปิด";
                        row.BadgeKind = 0;
                    }
                    lstAccounts.Items.Add(row);
                }
                if (prevSel >= 0 && prevSel < lstAccounts.Items.Count)
                    lstAccounts.SelectedIndex = prevSel;
            }
            finally
            {
                lstAccounts.EndUpdate();
            }
        }

        void UpdateAccountRowBadges()
        {
            if (launcher == null || lstAccounts.Items.Count != accounts.Count) return;
            bool changed = false;
            for (int i = 0; i < lstAccounts.Items.Count; i++)
            {
                AccountRowItem row = lstAccounts.Items[i] as AccountRowItem;
                if (row == null || row.Account == null) continue;
                string txt;
                int kind;
                launcher.GetAccountBadge(row.Account.UserId, out txt, out kind);
                if (row.BadgeText != txt || row.BadgeKind != kind)
                {
                    row.BadgeText = txt;
                    row.BadgeKind = kind;
                    changed = true;
                }
            }
            if (changed) lstAccounts.Invalidate();
        }

        void OnAccountRowToggled(int index)
        {
            if (index < 0 || index >= accounts.Count) return;
            accounts[index].Checked = !accounts[index].Checked;
            string err;
            accountStore.Save(accounts, out err);
            lstAccounts.Invalidate();
        }

        void SetAllAccountsChecked(bool value)
        {
            if (accounts.Count == 0) return;
            foreach (RobloxAccount acc in accounts) acc.Checked = value;
            string err;
            accountStore.Save(accounts, out err);
            lstAccounts.Invalidate();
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
                    RefreshAccountsList();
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
                    RefreshAccountsList();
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
            foreach (RobloxAccount acc in accounts)
            {
                if (acc != null && acc.Checked) selected.Add(acc);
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

            showingSelectedAccountNote = false;
            launcher.EnqueueLaunch(selected, spec);
            UpdateLauncherUi();
        }

        void OnAccountSelectionChanged()
        {
            if (launcher == null) return;
            int idx = lstAccounts.SelectedIndex;
            if (idx < 0 || idx >= accounts.Count) return;
            RobloxAccount acc = accounts[idx];
            string note = launcher.GetAccountNote(acc.UserId);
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
