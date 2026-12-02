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
        static readonly int WM_TASKBARCREATED = RegisterWindowMessage("TaskbarCreated");
        public event Action DevicesChanged;
        /// <summary>Explorer (re)created the taskbar, e.g. after a crash or restart.</summary>
        public event Action TaskbarCreated;

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int RegisterWindowMessage(string name);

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
            else if (m.Msg == WM_TASKBARCREATED && WM_TASKBARCREATED != 0) TaskbarCreated?.Invoke();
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

        /// <summary>True once when the battery drops to 15% (again after it was charged above 20%).</summary>
        public bool NeedsLowWarning()
        {
            if (Stale || !Level.HasValue) return false;
            if (Charging || Full || Level.Value > 20)
            {
                lowWarned = false;
                return false;
            }
            if (Level.Value <= 15 && !lowWarned)
            {
                lowWarned = true;
                return true;
            }
            return false;
        }

        public WidgetItem ToWidgetItem() => new WidgetItem
        {
            Id = Id, Kind = Kind, Level = Level, Charging = Charging && !Stale, Stale = Stale,
            Tooltip = (string.IsNullOrEmpty(Name) ? Label : Label + ": " + Name) + "\n" + StateText(),
        };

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
        readonly System.Windows.Forms.Timer widgetWatch = new System.Windows.Forms.Timer { Interval = 2000 };
        TaskbarWidget widget;
        DateTime placeholderUntil;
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
            form.TaskbarCreated += () => { Log.Write("Taskbar re-created"); DropWidget(); UpdateIcons(); };
            // re-attach the widget if Explorer restarted without us noticing; also ends a temporary placeholder
            widgetWatch.Tick += (s, e) =>
            {
                bool broken = Settings.UseWidget && order.Count > 0 && (widget == null || !widget.Healthy);
                if (broken || (placeholderUntil != default && DateTime.Now > placeholderUntil)) UpdateIcons();
            };
            widgetWatch.Start();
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
                    bool allOk = rs.All(r => r.Status == DevStatus.Ok) && !poller.WantsFastPoll;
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

        // Widget order follows the usual desk layout: headset, mouse, keyboard, controller, other.
        static int WidgetOrder(DeviceKind k) =>
            k == DeviceKind.Headset ? 0 : k == DeviceKind.Mouse ? 1 : k == DeviceKind.Keyboard ? 2 : k == DeviceKind.Gamepad ? 3 : 4;

        void UpdateIcons()
        {
            if (quitting) return;
            var shown = order.Where(s => !Settings.IsHidden(s.Id)).ToList();
            bool useWidget = Settings.UseWidget && EnsureWidget();
            if (!useWidget) DropWidget();

            // Tray icons are created in creation order so their positions stay stable.
            foreach (var slot in order)
            {
                slot.SetVisible(!useWidget && shown.Contains(slot), menu, RefreshNow);
                slot.Render();
            }
            if (useWidget)
                widget.SetItems(shown.OrderBy(s => WidgetOrder(s.Kind)).ThenBy(s => s.Name).Select(s => s.ToWidgetItem()).ToList());

            foreach (var slot in shown.Where(s => s.NeedsLowWarning()))
                Notify(slot, L.LowTitle, L.LowText(slot.Title, slot.Level ?? 0));

            bool anyVisible = useWidget ? shown.Count > 0 : order.Any(s => s.Icon != null);
            if (placeholderUntil != default && DateTime.Now > placeholderUntil) placeholderUntil = default;
            placeholder.Text = "BatteryTray – " + (order.Count > 0 ? L.MenuShow : polledOnce ? L.NoDevices : L.Searching);
            if (placeholder.Text.Length > 63) placeholder.Text = placeholder.Text.Substring(0, 63);
            placeholder.Visible = !anyVisible || placeholderUntil != default;
        }

        bool EnsureWidget()
        {
            if (widget != null && widget.Healthy) return true;
            DropWidget();
            if (!TaskbarWidget.Available()) return false;
            try
            {
                var w = new TaskbarWidget();
                w.MenuRequested += ShowMenuAt;
                if (!w.Attach())
                {
                    w.Dispose();
                    return false;
                }
                widget = w;
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Taskbar widget failed, using tray icons: " + ex.Message);
                return false;
            }
        }

        void DropWidget()
        {
            if (widget == null) return;
            try { widget.Dispose(); } catch { }
            widget = null;
        }

        /// <summary>Balloon notification. In widget mode there is no device icon, so the app icon shows up briefly.</summary>
        void Notify(DeviceSlot slot, string title, string text)
        {
            var icon = slot.Icon;
            if (icon == null)
            {
                placeholderUntil = DateTime.Now.AddSeconds(15);
                placeholder.Visible = true;
                icon = placeholder;
            }
            icon.ShowBalloonTip(8000, title, text, ToolTipIcon.Warning);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr h);

        void ShowMenuAt(Point p)
        {
            SetForegroundWindow(form.Handle); // so the menu closes when clicking elsewhere
            var screen = Screen.FromPoint(p).Bounds;
            menu.Show(p, p.Y > screen.Top + screen.Height / 2 ? ToolStripDropDownDirection.AboveLeft : ToolStripDropDownDirection.BelowLeft);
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
            var style = new ToolStripMenuItem(L.MenuStyle);
            style.DropDownItems.Add(new ToolStripMenuItem(L.StyleWidget, null, (s, e) => { Settings.UseWidget = true; UpdateIcons(); }) { Checked = Settings.UseWidget });
            style.DropDownItems.Add(new ToolStripMenuItem(L.StyleTray, null, (s, e) => { Settings.UseWidget = false; UpdateIcons(); }) { Checked = !Settings.UseWidget });
            menu.Items.Add(style);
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
                form.BeginInvoke(new Action(UpdateIcons));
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
            widgetWatch.Stop();
            DropWidget();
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
                widgetWatch.Dispose();
                menu.Dispose();
                form.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
