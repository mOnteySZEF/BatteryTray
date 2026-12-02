using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BatteryTray
{
    /// <summary>Invisible top-level window: UI-thread dispatcher + WM_DEVICECHANGE listener.</summary>
    internal sealed class HiddenForm : Form
    {
        const int WM_DEVICECHANGE = 0x0219;
        public event Action DevicesChanged;

        public HiddenForm()
        {
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Size = new Size(1, 1);
            Text = "BatteryTray";
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DEVICECHANGE) DevicesChanged?.Invoke();
            base.WndProc(ref m);
        }
    }

    /// <summary>State and tray icon of one device.</summary>
    internal sealed class DeviceSlot : IDisposable
    {
        public readonly string Id;
        public DeviceKind Kind;
        public NotifyIcon Icon; // null while hidden by the user

        public int? Level;
        public bool Charging, Full, Approx, Stale = true;
        public DateTime LastOk, LastSeen;
        public string Name;
        public DevStatus Status = DevStatus.Offline;
        public string Message;
        bool lowWarned;
        IntPtr hIcon;
        string iconKey;

        public DeviceSlot(string id) { Id = id; }

        public string Label => L.Kind(Kind);
        public string Title => string.IsNullOrEmpty(Name) ? Label : Name;

        public void Apply(Reading r)
        {
            var prevStatus = Status;
            var prevLevel = Level;
            Status = r.Status;
            Message = r.Message;
            Kind = r.Kind;
            LastSeen = DateTime.Now;
            if (!string.IsNullOrWhiteSpace(r.Name)) Name = r.Name.Trim();
            if (r.Status == DevStatus.Ok)
            {
                Level = r.Level;
                Charging = r.Charging;
                Full = r.Full;
                Approx = r.Approximate;
                Stale = false;
                LastOk = DateTime.Now;
            }
            else
            {
                MakeStale();
            }
            if (prevStatus != Status || (Status == DevStatus.Ok && prevLevel != Level))
                Log.Write(r.ToString());
        }

        /// <summary>No provider reported the device this round (receiver unplugged etc.).</summary>
        public void Missing()
        {
            if (Status != DevStatus.Offline || Message != L.NotConnected) Log.Write($"{Id} '{Name}': not reported");
            Status = DevStatus.Offline;
            Message = L.NotConnected;
            MakeStale();
        }

        void MakeStale()
        {
            Stale = true;
            Charging = false;
            Full = false;
            if (Level.HasValue && (DateTime.Now - LastOk).TotalHours > 12) Level = null;
        }

        string Reason()
        {
            if (!string.IsNullOrEmpty(Message)) return Message;
            return Status == DevStatus.Error ? L.ReadError : L.Asleep;
        }

        string StateText()
        {
            string pct = Level.HasValue ? (Approx ? "≈" : "") + Level + "%" : "";
            if (!Stale && Level.HasValue)
                return pct + (Charging ? " – " + L.Charging : Full ? " – " + L.Full : "");
            if (Level.HasValue)
                return $"{pct} {L.At} {LastOk:HH:mm}, {Reason()}";
            return Reason();
        }

        public string Tooltip()
        {
            string head = string.IsNullOrEmpty(Name) ? Label : Label + ": " + Name;
            if (head.Length > 40) head = head.Substring(0, 39) + "…";
            string t = head + "\n" + StateText();
            return t.Length <= 63 ? t : t.Substring(0, 63);
        }

        public string MenuText() => (string.IsNullOrEmpty(Name) ? Label : $"{Label} ({Name})") + ":  " + StateText();

        /// <summary>Creates or removes the tray icon.</summary>
        public void SetVisible(bool visible, ContextMenuStrip menu, Action onDoubleClick)
        {
            if (visible && Icon == null)
            {
                Icon = new NotifyIcon { ContextMenuStrip = menu, Text = Label };
                Icon.DoubleClick += (s, e) => onDoubleClick();
                iconKey = null;
                Render();
                Icon.Visible = true;
            }
            else if (!visible && Icon != null)
            {
                DisposeIcon();
            }
        }

        public void Render()
        {
            if (Icon == null) return;
            bool light = Theme.TaskbarIsLight();
            int size = SystemInformation.SmallIconSize.Width;
            string key = $"{Kind}|{Level}|{Charging}|{Stale}|{light}|{size}";
            if (key != iconKey)
            {
                using (var bmp = IconRenderer.Draw(Kind, Level, Charging, Stale, light, size))
                {
                    IntPtr h = bmp.GetHicon();
                    Icon.Icon = System.Drawing.Icon.FromHandle(h);
                    if (hIcon != IntPtr.Zero) Native.DestroyIcon(hIcon);
                    hIcon = h;
                    iconKey = key;
                }
            }
            Icon.Text = Tooltip();
        }

        public void CheckLowBattery()
        {
            if (Stale || !Level.HasValue) return;
            if (Charging || Full || Level.Value > 20)
            {
                lowWarned = false;
                return;
            }
            if (Level.Value <= 15 && !lowWarned)
            {
                lowWarned = true;
                Icon?.ShowBalloonTip(8000, L.LowTitle, L.LowText(Title, Level.Value), ToolTipIcon.Warning);
            }
        }

        void DisposeIcon()
        {
            if (Icon != null)
            {
                Icon.Visible = false;
                Icon.Dispose();
                Icon = null;
            }
            if (hIcon != IntPtr.Zero) Native.DestroyIcon(hIcon);
            hIcon = IntPtr.Zero;
            iconKey = null;
        }

        public void Dispose() => DisposeIcon();
    }

    internal sealed class TrayApp : ApplicationContext
    {
        const int PollOkMs = 30_000;
        const int PollRetryMs = 10_000;
        const int RescanMs = 60_000;
        const int ForgetAfterMinutes = 30;

        readonly HiddenForm form = new HiddenForm();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly NotifyIcon placeholder;
        readonly Dictionary<string, DeviceSlot> slots = new Dictionary<string, DeviceSlot>();
        readonly List<DeviceSlot> order = new List<DeviceSlot>();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly System.Windows.Forms.Timer debounce = new System.Windows.Forms.Timer { Interval = 2000 };
        readonly System.Windows.Forms.Timer promoteTimer = new System.Windows.Forms.Timer { Interval = 4000 };
        int promoteRuns;
        bool polledOnce;
        volatile bool quitting;
        volatile bool rescan = true;

        public TrayApp()
        {
            var _ = form.Handle; // create the window so BeginInvoke works
            menu.Opening += (s, e) => BuildMenu();

            placeholder = new NotifyIcon
            {
                ContextMenuStrip = menu,
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath),
                Text = "BatteryTray – " + L.Searching,
                Visible = true,
            };
            placeholder.DoubleClick += (s, e) => RefreshNow();

            form.DevicesChanged += () => { debounce.Stop(); debounce.Start(); };
            debounce.Tick += (s, e) => { debounce.Stop(); debounce.Interval = 2000; rescan = true; wake.Set(); };
            SystemEvents.UserPreferenceChanged += OnDisplayChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;

            Autostart.ApplyOnStartup();

            promoteTimer.Tick += (s, e) =>
            {
                TrayPromoter.Run();
                if (++promoteRuns >= 3) promoteTimer.Stop();
                else promoteTimer.Interval = 15000;
            };
            promoteTimer.Start();

            Log.Write("Start " + Application.ExecutablePath);
            new Thread(Worker) { IsBackground = true, Name = "BatteryPoll" }.Start();
        }

        void Worker()
        {
            using (var poller = new Poller())
            {
                var sinceScan = Stopwatch.StartNew();
                while (!quitting)
                {
                    bool scan = rescan || sinceScan.ElapsedMilliseconds > RescanMs;
                    rescan = false;
                    if (scan) sinceScan.Restart();
                    List<Reading> rs;
                    try { rs = poller.Poll(scan); }
                    catch (Exception ex) { Log.Write("Poll failed: " + ex); rs = new List<Reading>(); }
                    if (quitting) break;
                    try { form.BeginInvoke(new Action(() => OnResults(rs))); } catch { }
                    bool allOk = rs.All(r => r.Status == DevStatus.Ok);
                    wake.WaitOne(allOk ? PollOkMs : PollRetryMs);
                }
            }
        }

        void OnResults(List<Reading> readings)
        {
            if (quitting) return;
            polledOnce = true;
            bool added = false;
            var seen = new HashSet<string>();
            // Windows puts newer tray icons to the left: create the mouse last so it ends up first.
            foreach (var r in readings.OrderByDescending(r => (int)r.Kind).ThenByDescending(r => r.Name))
            {
                seen.Add(r.Id);
                if (!slots.TryGetValue(r.Id, out var slot))
                {
                    if (r.Status != DevStatus.Ok) continue; // a device gets an icon once it has been read successfully
                    slot = new DeviceSlot(r.Id);
                    slots[r.Id] = slot;
                    order.Add(slot);
                    added = true;
                    Log.Write("New device: " + r);
                }
                slot.Apply(r);
            }
            foreach (var slot in order.ToList())
            {
                if (seen.Contains(slot.Id)) continue;
                slot.Missing();
                if ((DateTime.Now - slot.LastSeen).TotalMinutes > ForgetAfterMinutes)
                {
                    Log.Write($"Forgetting {slot.Id} '{slot.Name}'");
                    slot.Dispose();
                    slots.Remove(slot.Id);
                    order.Remove(slot);
                }
            }
            UpdateIcons();
            if (added)
            {
                promoteRuns = 0;
                promoteTimer.Interval = 4000;
                promoteTimer.Start();
            }
        }

        void UpdateIcons()
        {
            // Create in creation order so icon positions stay stable.
            foreach (var slot in order)
            {
                slot.SetVisible(!Settings.IsHidden(slot.Id), menu, RefreshNow);
                slot.Render();
                slot.CheckLowBattery();
            }
            bool any = order.Any(s => s.Icon != null);
            placeholder.Text = "BatteryTray – " + (order.Count > 0 ? L.MenuShow : polledOnce ? L.NoDevices : L.Searching);
            if (placeholder.Text.Length > 63) placeholder.Text = placeholder.Text.Substring(0, 63);
            placeholder.Visible = !any;
        }

        void BuildMenu()
        {
            menu.Items.Clear();
            var sorted = order.OrderBy(s => (int)s.Kind).ThenBy(s => s.Name).ToList();
            if (sorted.Count == 0)
                menu.Items.Add(new ToolStripMenuItem(polledOnce ? L.NoDevices : L.Searching) { Enabled = false });
            foreach (var slot in sorted)
                menu.Items.Add(new ToolStripMenuItem(slot.MenuText(), null, (s, e) => RefreshNow()));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem(L.MenuRefresh, null, (s, e) => RefreshNow()));
            if (sorted.Count > 0)
            {
                var show = new ToolStripMenuItem(L.MenuShow);
                foreach (var slot in sorted)
                {
                    var item = new ToolStripMenuItem(slot.Title) { Checked = !Settings.IsHidden(slot.Id), CheckOnClick = false };
                    var target = slot;
                    item.Click += (s, e) =>
                    {
                        Settings.SetHidden(target.Id, !Settings.IsHidden(target.Id));
                        UpdateIcons();
                    };
                    show.DropDownItems.Add(item);
                }
                menu.Items.Add(show);
            }
            menu.Items.Add(new ToolStripMenuItem(L.MenuAutostart, null, (s, e) => Autostart.Set(!Autostart.IsEnabled)) { Checked = Autostart.IsEnabled });
            menu.Items.Add(new ToolStripMenuItem(L.MenuLog, null, (s, e) => OpenLogFolder()));
            menu.Items.Add(new ToolStripMenuItem(L.MenuAbout, null, (s, e) => OpenUrl(Program.ProjectUrl)));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem(L.MenuExit, null, (s, e) => Quit()));
        }

        void OnDisplayChanged(object sender, EventArgs e)
        {
            try
            {
                form.BeginInvoke(new Action(() =>
                {
                    if (quitting) return;
                    foreach (var slot in order) slot.Render();
                }));
            }
            catch { }
        }

        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Resume) return;
            try { form.BeginInvoke(new Action(() => { debounce.Stop(); debounce.Interval = 5000; debounce.Start(); })); } catch { }
        }

        void RefreshNow() => wake.Set();

        static void OpenLogFolder()
        {
            try
            {
                System.IO.Directory.CreateDirectory(Log.Dir);
                Process.Start("explorer.exe", "\"" + Log.Dir + "\"");
            }
            catch { }
        }

        static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        void Quit()
        {
            quitting = true;
            wake.Set();
            SystemEvents.UserPreferenceChanged -= OnDisplayChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            foreach (var slot in order) slot.Dispose();
            placeholder.Visible = false;
            placeholder.Dispose();
            Log.Write("Exit");
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                debounce.Dispose();
                promoteTimer.Dispose();
                menu.Dispose();
                form.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
