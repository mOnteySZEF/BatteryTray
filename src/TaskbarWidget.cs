using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BatteryTray
{
    /// <summary>What the widget shows for one device.</summary>
    internal sealed class WidgetItem
    {
        public string Id;
        public DeviceKind Kind;
        public int? Level;
        public bool Charging, Stale;
        public string Tooltip;
    }

    /// <summary>Draws the taskbar widget: line icon + percentage per device, thin separators in between.</summary>
    internal static class WidgetRenderer
    {
        static readonly FontFamily Family = PickFont();

        static FontFamily PickFont()
        {
            using (var fonts = new InstalledFontCollection())
            {
                foreach (var n in new[] { "Segoe UI Variable Text", "Segoe UI" })
                    foreach (var f in fonts.Families)
                        if (string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase)) return new FontFamily(f.Name);
            }
            return FontFamily.GenericSansSerif;
        }

        public sealed class Layout
        {
            public Size Size;
            public readonly List<RectangleF> ItemRects = new List<RectangleF>();
        }

        /// <param name="hitBackground">Fill the background with an invisible alpha so the whole widget takes mouse clicks.</param>
        public static Bitmap Render(IReadOnlyList<WidgetItem> items, float scale, bool light, int height, bool hitBackground, out Layout layout)
        {
            layout = new Layout();
            Color fg = light ? Color.FromArgb(26, 26, 26) : Color.FromArgb(255, 255, 255);
            Color low = light ? Color.FromArgb(196, 43, 28) : Color.FromArgb(255, 105, 97);
            float icon = 20 * IconScale * scale, gapIconText = 5.5f * scale, boltW = 8 * scale, gapBolt = 3 * scale;
            float sepPad = 11 * scale, edgePad = 6 * scale;

            using (var font = new Font(Family, 12.5f * scale, FontStyle.Regular, GraphicsUnit.Point))
            using (var measureBmp = new Bitmap(1, 1))
            using (var mg = Graphics.FromImage(measureBmp))
            {
                mg.PageUnit = GraphicsUnit.Pixel;
                var fmt = StringFormat.GenericTypographic;
                var texts = items.Select(i => i.Level.HasValue ? i.Level.Value.ToString() : "–").ToList();
                var widths = texts.Select(t => (float)Math.Ceiling(mg.MeasureString(t, font, 1000, fmt).Width)).ToList();
                // every number gets at least the width of "00" so the layout does not jump between 9% and 10%
                float minText = (float)Math.Ceiling(mg.MeasureString("00", font, 1000, fmt).Width);

                float x = edgePad;
                var itemX = new List<float>();
                for (int i = 0; i < items.Count; i++)
                {
                    if (i > 0) x += 2 * sepPad + 1;
                    itemX.Add(x);
                    float w = icon + gapIconText + Math.Max(widths[i], minText) + (items[i].Charging ? gapBolt + boltW : 0);
                    layout.ItemRects.Add(new RectangleF(x - (i > 0 ? sepPad : edgePad), 0, w + (i > 0 ? sepPad : edgePad) + sepPad, height));
                    x += w;
                }
                x += edgePad;
                int width = Math.Max(1, (int)Math.Ceiling(x));
                layout.Size = new Size(width, height);

                var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(hitBackground ? Color.FromArgb(1, 0, 0, 0) : Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    float cy = height / 2f;
                    for (int i = 0; i < items.Count; i++)
                    {
                        var it = items[i];
                        int alpha = it.Stale ? 110 : 255;
                        bool isLow = it.Level.HasValue && it.Level.Value <= 15 && !it.Charging && !it.Stale;
                        var c = Color.FromArgb(alpha, fg);
                        var tc = Color.FromArgb(alpha, isLow ? low : fg);

                        if (i > 0)
                        {
                            float sx = itemX[i] - sepPad - 0.5f;
                            using (var p = new Pen(Color.FromArgb(light ? 70 : 90, fg), 1f))
                                g.DrawLine(p, (float)Math.Round(sx) + 0.5f, cy - 10 * scale, (float)Math.Round(sx) + 0.5f, cy + 10 * scale);
                        }

                        float ix = itemX[i];
                        DrawIcon(g, it.Kind, ix, cy - icon / 2f, scale * IconScale, isLow ? tc : c);

                        float tx = ix + icon + gapIconText;
                        var size = g.MeasureString(texts[i], font, 1000, fmt);
                        using (var b = new SolidBrush(tc))
                            g.DrawString(texts[i], font, b, (float)Math.Round(tx), (float)Math.Round(cy - size.Height / 2f), fmt);

                        if (it.Charging)
                            DrawBolt(g, tx + Math.Max(widths[i], minText) + gapBolt, cy - 6 * scale, scale, c);
                    }
                }
                return bmp;
            }
        }

        /// <summary>Icons are designed on a 20 x 20 grid and drawn at 87.5% (17.5 px at 100% scaling).</summary>
        const float IconScale = 0.875f;

        /// <summary>Outline icons on a 20 x 20 design grid; strokes stay ~1.45 px whatever the icon scale.</summary>
        static void DrawIcon(Graphics g, DeviceKind kind, float x, float y, float s, Color c)
        {
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(s, s);
            using (var pen = new Pen(c, 1.45f / IconScale) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var brush = new SolidBrush(c))
            {
                switch (kind)
                {
                    case DeviceKind.Headset:
                        g.DrawArc(pen, 3.5f, 4f, 13f, 13f, 180, 180);
                        using (var p = Rounded(2.25f, 10.5f, 4.25f, 7f, 1.6f)) g.DrawPath(pen, p);
                        using (var p = Rounded(13.5f, 10.5f, 4.25f, 7f, 1.6f)) g.DrawPath(pen, p);
                        break;
                    case DeviceKind.Mouse:
                        using (var p = Rounded(5f, 1.75f, 10f, 16.5f, 5f)) g.DrawPath(pen, p);
                        g.DrawLine(pen, 10f, 1.75f, 10f, 7.25f);
                        break;
                    case DeviceKind.Keyboard:
                        using (var p = Rounded(1.25f, 4.25f, 17.5f, 11.5f, 2.25f)) g.DrawPath(pen, p);
                        foreach (float ky in new[] { 7.6f, 10.4f })
                            foreach (float kx in new[] { 4.6f, 7.8f, 11f, 14.2f })
                                g.FillRectangle(brush, kx - 0.85f, ky - 0.85f, 1.7f, 1.7f);
                        g.FillRectangle(brush, 15.6f, 9.55f, 1.7f, 1.7f);
                        g.DrawLine(pen, 6.5f, 13.1f, 13.5f, 13.1f);
                        break;
                    case DeviceKind.Gamepad:
                        using (var p = Rounded(1.25f, 5f, 17.5f, 10.5f, 5.25f)) g.DrawPath(pen, p);
                        g.DrawLine(pen, 4.4f, 10.25f, 8.2f, 10.25f);
                        g.DrawLine(pen, 6.3f, 8.35f, 6.3f, 12.15f);
                        g.FillEllipse(brush, 12.2f, 9.9f, 2f, 2f);
                        g.FillEllipse(brush, 14.6f, 7.9f, 2f, 2f);
                        break;
                    default:
                        using (var p = Rounded(1.5f, 5.75f, 15f, 8.5f, 2f)) g.DrawPath(pen, p);
                        g.FillRectangle(brush, 17.1f, 8.25f, 1.6f, 3.5f);
                        break;
                }
            }
            g.Restore(state);
        }

        static void DrawBolt(Graphics g, float x, float y, float s, Color c)
        {
            var pts = new[]
            {
                new PointF(5.4f, 0f), new PointF(0.6f, 7f), new PointF(3.7f, 7f),
                new PointF(2.6f, 12f), new PointF(7.4f, 4.8f), new PointF(4.3f, 4.8f),
            };
            using (var b = new SolidBrush(c))
                g.FillPolygon(b, pts.Select(p => new PointF(x + p.X * s, y + p.Y * s)).ToArray());
        }

        static GraphicsPath Rounded(float x, float y, float w, float h, float r)
        {
            r = Math.Min(r, Math.Min(w, h) / 2f);
            var p = new GraphicsPath();
            float d = 2 * r;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    /// <summary>
    /// Borderless per-pixel-alpha window embedded in the taskbar (child of Shell_TrayWnd), placed just left of
    /// the notification area. As a child of the taskbar it moves, hides and auto-hides together with it.
    /// </summary>
    internal sealed class TaskbarWidget : Form
    {
        const int WS_CHILD = 0x40000000, WS_POPUP = unchecked((int)0x80000000), WS_CLIPSIBLINGS = 0x04000000;
        const int WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        const int GWL_STYLE = -16;
        const int WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
        const int WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_LBUTTONDBLCLK = 0x203;
        const int WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205, WM_RBUTTONDBLCLK = 0x206;
        const int WM_MOUSEMOVE = 0x200, WM_MOUSELEAVE = 0x2A3;
        const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_NOMOVE = 0x2, SWP_NOSIZE = 0x1;
        const uint GW_CHILD = 5;

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)] struct TRACKMOUSEEVENT { public int cbSize; public uint dwFlags; public IntPtr hwnd; public uint dwHoverTime; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int idx, int v);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hgt, bool repaint);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr hdcDst, IntPtr pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int key, ref BLENDFUNCTION blend, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT e);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        public event Action<Point> MenuRequested;

        IntPtr taskbar, rebar;
        RECT rebarOriginal;
        bool rebarShrunk;
        List<WidgetItem> items = new List<WidgetItem>();
        WidgetRenderer.Layout layout;
        string renderedKey;
        Rectangle placed;
        readonly ToolTip tip = new ToolTip { InitialDelay = 400, ReshowDelay = 100, AutoPopDelay = 10000, ShowAlways = true };
        int tipItem = -1;
        bool tracking;
        readonly Timer layoutTimer = new Timer { Interval = 1000 };
        static readonly bool IsWin11 = Environment.OSVersion.Version.Build >= 22000;

        public TaskbarWidget()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "BatteryTray widget";
            layoutTimer.Tick += (s, e) => Relayout(false);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style = WS_POPUP;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation => true;

        /// <summary>A horizontal taskbar with a notification area exists.</summary>
        public static bool Available()
        {
            var tb = FindWindow("Shell_TrayWnd", null);
            if (tb == IntPtr.Zero || FindWindowEx(tb, IntPtr.Zero, "TrayNotifyWnd", null) == IntPtr.Zero) return false;
            GetWindowRect(tb, out var r);
            return r.R - r.L > r.B - r.T;
        }

        public bool Attach()
        {
            taskbar = FindWindow("Shell_TrayWnd", null);
            if (taskbar == IntPtr.Zero) return false;
            var h = Handle; // create the window
            SetParent(h, taskbar);
            SetWindowLong(h, GWL_STYLE, (GetWindowLong(h, GWL_STYLE) & ~WS_POPUP) | WS_CHILD | WS_CLIPSIBLINGS);
            rebar = IsWin11 ? IntPtr.Zero : FindWindowEx(taskbar, IntPtr.Zero, "ReBarWindow32", null);
            layoutTimer.Start();
            Log.Write("Taskbar widget attached");
            return true;
        }

        /// <summary>False when Explorer restarted or the taskbar disappeared: create a new widget.</summary>
        public bool Healthy => taskbar != IntPtr.Zero && IsWindow(taskbar) && IsHandleCreated
                               && GetParent(Handle) == taskbar && FindWindow("Shell_TrayWnd", null) == taskbar;

        public void SetItems(List<WidgetItem> newItems)
        {
            items = newItems;
            Relayout(true);
        }

        void Relayout(bool contentChanged)
        {
            if (!IsHandleCreated || taskbar == IntPtr.Zero || !IsWindow(taskbar)) return;
            if (items.Count == 0)
            {
                if (IsWindowVisible(Handle)) { SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x80 /* SWP_HIDEWINDOW */ | SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE); RestoreRebar(); }
                renderedKey = null;
                return;
            }

            GetClientRect(taskbar, out var tbClient);
            int height = tbClient.B - tbClient.T;
            float scale;
            using (var g = CreateGraphics()) scale = g.DpiX / 96f;
            bool light = Theme.TaskbarIsLight();
            string key = string.Join(";", items.Select(i => $"{i.Kind}{i.Level}{i.Charging}{i.Stale}")) + $"|{light}|{height}|{scale}";

            if (contentChanged || key != renderedKey)
            {
                using (var bmp = WidgetRenderer.Render(items, scale, light, height, true, out layout))
                    Push(bmp);
                renderedKey = key;
            }

            // to the left of the notification area (tray icons + clock)
            var notify = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            if (notify == IntPtr.Zero) return;
            GetWindowRect(notify, out var nr);
            var pt = new POINT { X = nr.L, Y = nr.T };
            ScreenToClient(taskbar, ref pt);
            int w = layout.Size.Width;
            var target = new Rectangle(pt.X - w - (int)(4 * scale), 0, w, height);
            bool onTop = GetWindow(taskbar, GW_CHILD) == Handle;
            if (target != placed || !IsWindowVisible(Handle) || !onTop)
            {
                SetWindowPos(Handle, IntPtr.Zero /* HWND_TOP */, target.X, target.Y, target.Width, target.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
                placed = target;
            }
            ShrinkRebar(target.X);
        }

        /// <summary>Windows 10: make the task-button area end before the widget so they don't overlap.</summary>
        void ShrinkRebar(int widgetLeft)
        {
            if (rebar == IntPtr.Zero || !IsWindow(rebar)) return;
            GetWindowRect(rebar, out var rr);
            var tl = new POINT { X = rr.L, Y = rr.T };
            ScreenToClient(taskbar, ref tl);
            int right = tl.X + (rr.R - rr.L);
            if (right <= widgetLeft - 2) return;
            if (!rebarShrunk) { rebarOriginal = new RECT { L = tl.X, T = tl.Y, R = right, B = tl.Y + (rr.B - rr.T) }; rebarShrunk = true; }
            MoveWindow(rebar, tl.X, tl.Y, Math.Max(0, widgetLeft - 2 - tl.X), rr.B - rr.T, true);
        }

        void RestoreRebar()
        {
            if (!rebarShrunk || rebar == IntPtr.Zero || !IsWindow(rebar)) return;
            MoveWindow(rebar, rebarOriginal.L, rebarOriginal.T, rebarOriginal.R - rebarOriginal.L, rebarOriginal.B - rebarOriginal.T, true);
            rebarShrunk = false;
        }

        void Push(Bitmap bmp)
        {
            IntPtr screen = GetDC(IntPtr.Zero);
            IntPtr mem = CreateCompatibleDC(screen);
            IntPtr hbmp = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old = SelectObject(mem, hbmp);
            try
            {
                var size = new SIZE { W = bmp.Width, H = bmp.Height };
                var src = new POINT();
                var blend = new BLENDFUNCTION { Op = 0, Flags = 0, Alpha = 255, Format = 1 /* AC_SRC_ALPHA */ };
                // size first, so UpdateLayeredWindow and the window rect agree
                SetWindowPos(Handle, IntPtr.Zero, 0, 0, bmp.Width, bmp.Height, SWP_NOACTIVATE | SWP_NOMOVE | 0x4 /* SWP_NOZORDER */);
                UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, mem, ref src, 0, ref blend, 2 /* ULW_ALPHA */);
            }
            finally
            {
                SelectObject(mem, old);
                DeleteObject(hbmp);
                DeleteDC(mem);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }

        int ItemAt(Point p)
        {
            if (layout == null) return -1;
            for (int i = 0; i < layout.ItemRects.Count; i++)
                if (layout.ItemRects[i].Contains(p)) return i;
            return -1;
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_MOUSEACTIVATE:
                    m.Result = (IntPtr)MA_NOACTIVATE;
                    return;
                case WM_MOUSEMOVE:
                {
                    if (!tracking)
                    {
                        var tme = new TRACKMOUSEEVENT { cbSize = Marshal.SizeOf(typeof(TRACKMOUSEEVENT)), dwFlags = 2 /* TME_LEAVE */, hwnd = Handle };
                        tracking = TrackMouseEvent(ref tme);
                    }
                    var p = new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF));
                    int i = ItemAt(p);
                    if (i != tipItem)
                    {
                        tipItem = i;
                        tip.SetToolTip(this, i >= 0 && i < items.Count ? items[i].Tooltip : null);
                    }
                    break;
                }
                case WM_MOUSELEAVE:
                    tracking = false;
                    tipItem = -1;
                    tip.SetToolTip(this, null);
                    break;
                case WM_LBUTTONDOWN:
                case WM_RBUTTONDOWN:
                case WM_LBUTTONDBLCLK:
                case WM_RBUTTONDBLCLK:
                    // Not passed to WinForms: it would capture the mouse, and a window holding the
                    // capture steals every click from the menu we are about to open.
                    return;
                case WM_LBUTTONUP:
                case WM_RBUTTONUP:
                    ReleaseCapture();
                    tip.SetToolTip(this, null);
                    tipItem = -1;
                    var at = Cursor.Position;
                    BeginInvoke(new Action(() => MenuRequested?.Invoke(at))); // after this message is done
                    return;
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                layoutTimer.Dispose();
                tip.Dispose();
                try { RestoreRebar(); } catch { }
            }
            base.Dispose(disposing);
        }
    }
}
