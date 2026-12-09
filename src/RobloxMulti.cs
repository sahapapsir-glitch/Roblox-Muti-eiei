// RobloxMulti - เปิด Roblox หลายหน้าต่างพร้อมกัน (Roblox multi-instance)
// C# 5 compatible (builds with .NET Framework csc.exe v4.0.30319)
using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("RobloxMulti")]
[assembly: System.Reflection.AssemblyProduct("RobloxMulti")]
[assembly: System.Reflection.AssemblyVersion("1.2.0.0")]

namespace RobloxMulti
{
    static class Program
    {
        const string SelfMutexName = "Local\\RobloxMulti_Tool_SingleInstance_8F3A2C";

        [STAThread]
        static void Main()
        {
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

        AntiAfkEngine antiAfk;
        ResourceSaverEngine resourceSaver;

        Label lblStatus;
        Label lblDetail;
        Label lblCount;
        Button btnKill;
        Button btnRetry;

        TabControl tabs;
        TabPage tabAfk;
        TabPage tabRam;
        TabPage tabResource;

        // Tab 1: Anti-AFK
        CheckBox chkAfkEnabled;
        Label lblInterval;
        ComboBox cmbInterval;
        CheckBox chkIncludeMin;
        CheckBox chkKeepAwake;
        Label lblAfkStatus;
        Button btnNudgeNow;

        // Tab 2: RAM Control
        Label lblRamMode;
        ComboBox cmbRamMode;
        CheckBox chkSkipFgRam;
        Label lblRamStatus;
        Label lblRamNote;
        Button btnTrimRamNow;

        // Tab 3: PC Resource Saver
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
        int uiTickCount;
        int cachedRobloxCount;
        Icon appIcon;

        public MainForm()
        {
            Text = "RobloxMulti - หลายหน้าต่าง + กันหลุด AFK + ปรับ RAM";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(480, 522);
            Font = new Font("Leelawadee UI", 10f);
            AutoScaleMode = AutoScaleMode.Font;
            appIcon = CreateAppIcon();
            Icon = appIcon;

            antiAfk = new AntiAfkEngine();
            resourceSaver = new ResourceSaverEngine(antiAfk);

            lblStatus = new Label();
            lblStatus.Location = new Point(16, 12);
            lblStatus.Size = new Size(448, 28);
            lblStatus.Font = new Font("Leelawadee UI", 13f, FontStyle.Bold);
            Controls.Add(lblStatus);

            lblDetail = new Label();
            lblDetail.Location = new Point(16, 42);
            lblDetail.Size = new Size(448, 48);
            Controls.Add(lblDetail);

            lblCount = new Label();
            lblCount.Location = new Point(16, 94);
            lblCount.Size = new Size(448, 24);
            lblCount.Font = new Font("Leelawadee UI", 11f);
            Controls.Add(lblCount);

            btnKill = new Button();
            btnKill.Text = "ปิด Roblox ทั้งหมด";
            btnKill.Location = new Point(16, 122);
            btnKill.Size = new Size(218, 32);
            btnKill.Click += delegate { KillAllRoblox(true); };
            Controls.Add(btnKill);

            btnRetry = new Button();
            btnRetry.Text = "ลองเปิดใช้งานอีกครั้ง";
            btnRetry.Location = new Point(246, 122);
            btnRetry.Size = new Size(218, 32);
            btnRetry.Click += delegate { ActivateSingleton(true); UpdateUi(true); };
            Controls.Add(btnRetry);

            tabs = new TabControl();
            tabs.Location = new Point(16, 164);
            tabs.Size = new Size(448, 298);
            Controls.Add(tabs);

            tabAfk = new TabPage("กันหลุด AFK");
            tabAfk.UseVisualStyleBackColor = true;
            tabRam = new TabPage("ปรับแรม (RAM)");
            tabRam.UseVisualStyleBackColor = true;
            tabResource = new TabPage("ประหยัดทรัพยากร");
            tabResource.UseVisualStyleBackColor = true;
            tabs.TabPages.Add(tabAfk);
            tabs.TabPages.Add(tabRam);
            tabs.TabPages.Add(tabResource);

            BuildAfkTab();
            BuildRamTab();
            BuildResourceTab();

            btnHide = new Button();
            btnHide.Text = "ซ่อนไปที่ถาดระบบ";
            btnHide.Location = new Point(16, 474);
            btnHide.Size = new Size(218, 34);
            btnHide.Click += delegate { HideToTray(); };
            Controls.Add(btnHide);

            btnExit = new Button();
            btnExit.Text = "ออก";
            btnExit.Location = new Point(246, 474);
            btnExit.Size = new Size(218, 34);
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
            lblInterval.Location = new Point(282, 16);
            lblInterval.AutoSize = true;
            tabAfk.Controls.Add(lblInterval);

            cmbInterval = new ComboBox();
            cmbInterval.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbInterval.Location = new Point(324, 12);
            cmbInterval.Size = new Size(100, 26);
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
            chkIncludeMin.Location = new Point(12, 46);
            chkIncludeMin.AutoSize = true;
            chkIncludeMin.Checked = true;
            chkIncludeMin.CheckedChanged += delegate { antiAfk.IncludeMinimized = chkIncludeMin.Checked; };
            tabAfk.Controls.Add(chkIncludeMin);

            chkKeepAwake = new CheckBox();
            chkKeepAwake.Text = "ป้องกันคอมพิวเตอร์หลับ (Sleep) ระหว่างเปิดอยู่";
            chkKeepAwake.Location = new Point(12, 74);
            chkKeepAwake.AutoSize = true;
            chkKeepAwake.Checked = true;
            chkKeepAwake.CheckedChanged += delegate { antiAfk.KeepAwake = chkKeepAwake.Checked; };
            tabAfk.Controls.Add(chkKeepAwake);

            lblAfkStatus = new Label();
            lblAfkStatus.Location = new Point(12, 108);
            lblAfkStatus.Size = new Size(416, 104);
            lblAfkStatus.ForeColor = Color.DarkSlateGray;
            lblAfkStatus.Text = "กำลังเริ่ม Anti-AFK...";
            tabAfk.Controls.Add(lblAfkStatus);

            btnNudgeNow = new Button();
            btnNudgeNow.Text = "ขยับ Roblox ตอนนี้";
            btnNudgeNow.Location = new Point(12, 224);
            btnNudgeNow.Size = new Size(416, 34);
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
            cmbRamMode.Size = new Size(282, 26);
            cmbRamMode.Items.Add("ไม่จำกัด (ปกติ)");
            cmbRamMode.Items.Add("Auto Trim (ลด RAM พื้นหลังทุก ~30 วิ)");
            cmbRamMode.Items.Add("จำกัด ~512 MB / จอ");
            cmbRamMode.Items.Add("จำกัด ~1 GB / จอ");
            cmbRamMode.Items.Add("จำกัด ~1.5 GB / จอ");
            cmbRamMode.Items.Add("จำกัด ~2 GB / จอ");
            cmbRamMode.SelectedIndex = (int)RamMode.AutoTrim;
            cmbRamMode.SelectedIndexChanged += delegate
            {
                if (cmbRamMode.SelectedIndex >= 0)
                    resourceSaver.RamMode = (RamMode)cmbRamMode.SelectedIndex;
            };
            tabRam.Controls.Add(cmbRamMode);

            chkSkipFgRam = new CheckBox();
            chkSkipFgRam.Text = "ไม่ลดแรมหน้าต่างที่กำลังเล่นอยู่";
            chkSkipFgRam.Location = new Point(12, 48);
            chkSkipFgRam.AutoSize = true;
            chkSkipFgRam.Checked = true;
            chkSkipFgRam.CheckedChanged += delegate { resourceSaver.SkipForegroundRam = chkSkipFgRam.Checked; };
            tabRam.Controls.Add(chkSkipFgRam);

            lblRamStatus = new Label();
            lblRamStatus.Location = new Point(12, 80);
            lblRamStatus.Size = new Size(416, 92);
            lblRamStatus.ForeColor = Color.DarkSlateGray;
            lblRamStatus.Text = "กำลังตรวจสอบ RAM...";
            tabRam.Controls.Add(lblRamStatus);

            lblRamNote = new Label();
            lblRamNote.Location = new Point(12, 176);
            lblRamNote.Size = new Size(416, 38);
            lblRamNote.Font = new Font("Leelawadee UI", 8.5f);
            lblRamNote.ForeColor = Color.DimGray;
            lblRamNote.Text = "หมายเหตุ: ลด RAM จริง (Working Set) แบบยืดหยุ่นเพื่อลดโอกาสแรมเต็ม ไม่แก้หน่วยความจำเกม (Commit จะคงเดิมเพื่อไม่ให้เกมเด้ง/ค้าง)";
            tabRam.Controls.Add(lblRamNote);

            btnTrimRamNow = new Button();
            btnTrimRamNow.Text = "ล้าง RAM ตอนนี้";
            btnTrimRamNow.Location = new Point(12, 224);
            btnTrimRamNow.Size = new Size(416, 34);
            btnTrimRamNow.Click += delegate { TriggerTrimRamNow(); };
            tabRam.Controls.Add(btnTrimRamNow);
        }

        void BuildResourceTab()
        {
            chkResourceEnabled = new CheckBox();
            chkResourceEnabled.Text = "เปิดโหมดประหยัดทรัพยากร (Resource Saver)";
            chkResourceEnabled.Location = new Point(12, 8);
            chkResourceEnabled.AutoSize = true;
            chkResourceEnabled.Checked = true;
            chkResourceEnabled.CheckedChanged += delegate { SetResourceEnabled(chkResourceEnabled.Checked); };
            tabResource.Controls.Add(chkResourceEnabled);

            lblCpuPriority = new Label();
            lblCpuPriority.Text = "ระดับความสำคัญ CPU:";
            lblCpuPriority.Location = new Point(12, 36);
            lblCpuPriority.AutoSize = true;
            tabResource.Controls.Add(lblCpuPriority);

            cmbCpuPriority = new ComboBox();
            cmbCpuPriority.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbCpuPriority.Location = new Point(172, 32);
            cmbCpuPriority.Size = new Size(256, 26);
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
            chkEcoQoS.Location = new Point(12, 62);
            chkEcoQoS.AutoSize = true;
            chkEcoQoS.Checked = true;
            chkEcoQoS.CheckedChanged += delegate { resourceSaver.EcoQoS = chkEcoQoS.Checked; };
            tabResource.Controls.Add(chkEcoQoS);

            lblAffinity = new Label();
            lblAffinity.Text = "จำกัด Core CPU:";
            lblAffinity.Location = new Point(12, 90);
            lblAffinity.AutoSize = true;
            tabResource.Controls.Add(lblAffinity);

            cmbAffinity = new ComboBox();
            cmbAffinity.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbAffinity.Location = new Point(172, 86);
            cmbAffinity.Size = new Size(256, 26);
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
            lblAutoMin.Location = new Point(12, 118);
            lblAutoMin.AutoSize = true;
            tabResource.Controls.Add(lblAutoMin);

            cmbAutoMin = new ComboBox();
            cmbAutoMin.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbAutoMin.Location = new Point(172, 114);
            cmbAutoMin.Size = new Size(120, 26);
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
            chkBoostFg.Location = new Point(12, 144);
            chkBoostFg.AutoSize = true;
            chkBoostFg.Checked = true;
            chkBoostFg.CheckedChanged += delegate { resourceSaver.BoostForegroundWindow = chkBoostFg.Checked; };
            tabResource.Controls.Add(chkBoostFg);

            lblResourceStatus = new Label();
            lblResourceStatus.Location = new Point(12, 172);
            lblResourceStatus.Size = new Size(416, 48);
            lblResourceStatus.ForeColor = Color.DarkSlateGray;
            lblResourceStatus.Text = "กำลังเริ่มโหมดประหยัดทรัพยากร...";
            tabResource.Controls.Add(lblResourceStatus);

            btnEconomyXml = new Button();
            btnEconomyXml.Text = "ตั้งค่าประหยัดใน Roblox (30 FPS / กราฟิก 1)";
            btnEconomyXml.Location = new Point(12, 226);
            btnEconomyXml.Size = new Size(416, 32);
            btnEconomyXml.Click += delegate { ApplyEconomyXml(); };
            tabResource.Controls.Add(btnEconomyXml);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            int running = CountRoblox();
            if (running > 0)
            {
                DialogResult r = MessageBox.Show(this,
                    "ตรวจพบ Roblox กำลังเปิดอยู่ " + running + " หน้าต่าง\n" +
                    "ต้องปิด Roblox ที่เปิดอยู่ก่อน โปรแกรมจึงจะทำงานได้\n\n" +
                    "ต้องการปิด Roblox ทั้งหมดตอนนี้เลยหรือไม่?\n\n" +
                    "Roblox is already running. It must be closed first. Close all Roblox windows now?",
                    "RobloxMulti", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r == DialogResult.Yes)
                {
                    KillAllRoblox(false);
                }
            }

            ActivateSingleton(false);
            antiAfk.Start();
            resourceSaver.Start();
            UpdateUi(true);
            timer.Start();
        }

        // Create and hold the Roblox singleton objects.
        void ActivateSingleton(bool userRequested)
        {
            // --- Mutex ---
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

            // --- "Event" name (newer clients) — occupied with a Mutex on purpose ---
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
                    // Name exists as an Event => a Roblox client that started earlier still owns it.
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
                // Previous owner (an old Roblox) died: we now own it.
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
            // Retry whatever is still missing (each piece independently) on the UI thread.
            if (!IsActive) ActivateSingleton(false);
            UpdateUi((uiTickCount % 2) == 0);
        }

        void UpdateUi(bool refreshCount)
        {
            if (refreshCount) cachedRobloxCount = CountRoblox();
            int count = cachedRobloxCount;
            bool active = IsActive;

            if (active)
            {
                lblStatus.Text = "● สถานะ: ทำงานอยู่ (Active)";
                lblStatus.ForeColor = Color.ForestGreen;
                lblDetail.Text = "เปิดเกม Roblox ได้หลายหน้าต่างแล้ว (จากเว็บหรือแอป)\n" +
                                 "ห้ามปิดโปรแกรมนี้ระหว่างเล่น — ซ่อนไว้ที่ถาดระบบได้";
            }
            else
            {
                lblStatus.Text = "● สถานะ: ไม่สำเร็จ (Failed)";
                lblStatus.ForeColor = Color.Firebrick;
                string why;
                if (mutexError != null)
                    why = "สร้าง ROBLOX_singletonMutex ไม่ได้: " + mutexError;
                else if (eventError != null && (robloxMutex == null || mutexOwned))
                    why = eventError;
                else
                    why = "Roblox ที่เปิดอยู่ก่อนหน้ายังถือสิทธิ์อยู่";
                lblDetail.Text = why + "\nกรุณาปิด Roblox ทั้งหมด (โปรแกรมจะเปิดใช้งานเองอัตโนมัติ)";
            }

            lblCount.Text = "Roblox ที่กำลังเปิดอยู่: " + count + " หน้าต่าง";
            btnRetry.Enabled = !active;

            UpdateAfkUi();
            UpdateResourceUi();
            UpdateTrayTooltip(active, count);
        }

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
                    "ต้องการปิด Roblox ทั้งหมด " + ps.Length + " หน้าต่างหรือไม่?",
                    "RobloxMulti", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes)
                {
                    foreach (Process p in ps) p.Dispose();
                    return;
                }
            }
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
                MessageBox.Show(this, "ปิดไม่สำเร็จ " + failed + " หน้าต่าง (ลองเปิดโปรแกรมแบบ Run as administrator)",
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
