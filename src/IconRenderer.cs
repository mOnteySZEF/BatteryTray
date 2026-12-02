using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace BatteryTray
{
    /// <summary>
    /// Draws the tray icons: a small device glyph on top (mouse / headset) in the battery colour,
    /// and the percentage below it.
    /// </summary>
    internal static class IconRenderer
    {
        static readonly FontFamily Family;
        static readonly FontStyle Style;

        static IconRenderer()
        {
            string[] names =
            {
                "Bahnschrift SemiBold SemiConden", "Bahnschrift SemiBold Condensed", "Bahnschrift SemiBold",
                "Segoe UI Semibold", "Segoe UI", "Arial",
            };
            Family = FontFamily.GenericSansSerif;
            using (var fonts = new InstalledFontCollection())
            {
                foreach (var n in names)
                {
                    foreach (var f in fonts.Families)
                    {
                        if (string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase))
                        {
                            Family = new FontFamily(f.Name);
                            goto found;
                        }
                    }
                }
            }
            found:
            Style = Family.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;
            if (Family.Name.StartsWith("Arial") || Family.Name == "Segoe UI") Style = FontStyle.Bold;
        }

        public static Color Accent(int? level, bool charging, bool light)
        {
            if (!level.HasValue) return light ? Color.FromArgb(110, 110, 110) : Color.FromArgb(160, 160, 160);
            if (charging) return light ? Color.FromArgb(29, 112, 230) : Color.FromArgb(77, 171, 255);
            if (level.Value <= 15) return light ? Color.FromArgb(214, 40, 40) : Color.FromArgb(255, 82, 72);
            if (level.Value <= 35) return light ? Color.FromArgb(206, 120, 0) : Color.FromArgb(255, 186, 40);
            return light ? Color.FromArgb(22, 150, 70) : Color.FromArgb(56, 214, 120);
        }

        public static Bitmap Draw(DeviceKind kind, int? level, bool charging, bool stale, bool light, int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality; // integer coordinates = pixel edges
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.Clear(Color.Transparent);

                float s = size / 16f;
                Color fg = light ? Color.FromArgb(24, 24, 24) : Color.FromArgb(246, 246, 246);
                Color acc = Accent(level, charging, light);

                int glyphH = R(7 * s);
                switch (kind)
                {
                    case DeviceKind.Mouse: DrawMouse(g, acc, size, glyphH, s); break;
                    case DeviceKind.Headset: DrawHeadset(g, acc, size, glyphH, s); break;
                    case DeviceKind.Keyboard: DrawPixels(g, acc, size, glyphH, KeyboardPx); break;
                    case DeviceKind.Gamepad: DrawPixels(g, acc, size, glyphH, GamepadPx); break;
                    default: DrawPixels(g, acc, size, glyphH, BatteryPx); break;
                }

                int top = glyphH + Math.Max(1, R(0.75f * s));
                var textBox = new RectangleF(0, top, size, size - top);
                string text = level.HasValue ? level.Value.ToString() : "–";
                Color tc = level.HasValue && level.Value <= 15 && !charging ? acc : fg;
                using (var b = new SolidBrush(tc)) DrawFitted(g, text, textBox, b);
            }
            return stale ? Fade(bmp, 0.47f) : bmp;
        }

        /// <summary>Mouse seen from above (outline): body, the split between the buttons and the button edge.</summary>
        static void DrawMouse(Graphics g, Color c, int size, int h, float s)
        {
            int pw = Math.Max(1, R(0.85f * s));
            int w = R(h * 0.78f);
            if (((w - pw) & 1) != 0) w++; // so the centre line sits exactly on a pixel column
            int x = (size - w + 1) / 2;
            float half = pw / 2f;
            float x0 = x + half, x1 = x + w - half, y0 = half, y1 = h - half;
            float r = h < 8 ? 1f : (w - pw) * 0.45f; // at 16 px a tighter corner keeps the button holes open
            float by = Math.Max(2, R(h * 0.4f)) + half; // bottom edge of the buttons
            float cx = x + w / 2f;
            using (var pen = new Pen(c, pw))
            {
                using (var path = RoundedRect(x0, y0, x1 - x0, y1 - y0, r, r)) g.DrawPath(pen, path);
                g.DrawLine(pen, cx, y0, cx, by);
                g.DrawLine(pen, x0, by, x1, by);
            }
        }

        /// <summary>Headset: headband arc with two ear cups.</summary>
        static void DrawHeadset(Graphics g, Color c, int size, int h, float s)
        {
            int cw = Math.Max(3, R(h * 0.42f));
            int ch = Math.Max(3, R(h * 0.6f));
            int span = R(h * 1.75f);
            if (((size - span) & 1) != 0) span++;
            int x0 = (size - span) / 2;
            int cupTop = h - ch;

            using (var b = new SolidBrush(c))
            {
                float r = cw * 0.4f;
                using (var p = RoundedRect(x0, cupTop, cw, ch, r, r)) g.FillPath(b, p);
                using (var p = RoundedRect(x0 + span - cw, cupTop, cw, ch, r, r)) g.FillPath(b, p);
            }

            float pw = Math.Max(1.3f, 1.25f * s);
            float ax0 = x0 + cw / 2f, ax1 = x0 + span - cw / 2f;
            float ay = pw / 2f;
            float cy = cupTop + ch * 0.4f;
            using (var p = new Pen(c, pw))
                g.DrawArc(p, new RectangleF(ax0, ay, ax1 - ax0, 2 * (cy - ay)), 180, 180);
        }

        // 13 x 7 pixel-art glyphs (drawn 1:1 at 16 px, scaled with whole-pixel edges above that)
        static readonly string[] KeyboardPx =
        {
            ".###########.",
            "#...........#",
            "#.#.#.#.#.#.#",
            "#...........#",
            "#...#####...#",
            "#...........#",
            ".###########.",
        };

        static readonly string[] GamepadPx =
        {
            ".###########.",
            "###.#####.###",
            "##...###.#.##",
            "###.#####.###",
            "#############",
            "####.....####",
            ".##.......##.",
        };

        static readonly string[] BatteryPx =
        {
            "###########..",
            "#.........#..",
            "#.#####...###",
            "#.#####...###",
            "#.#####...###",
            "#.........#..",
            "###########..",
        };

        static void DrawPixels(Graphics g, Color c, int size, int h, string[] px)
        {
            int rows = px.Length, cols = px[0].Length;
            float u = h / (float)rows;
            float x0 = (size - cols * u) / 2f;
            var mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (var b = new SolidBrush(c))
            {
                for (int y = 0; y < rows; y++)
                {
                    for (int x = 0; x < cols; x++)
                    {
                        if (px[y][x] != '#') continue;
                        int l = R(x0 + x * u), r = R(x0 + (x + 1) * u);
                        int t = R(y * u), bt = R((y + 1) * u);
                        g.FillRectangle(b, l, t, Math.Max(1, r - l), Math.Max(1, bt - t));
                    }
                }
            }
            g.SmoothingMode = mode;
        }

        static GraphicsPath RoundedRect(float x, float y, float w, float h, float rTop, float rBottom)
        {
            rTop = Math.Min(rTop, Math.Min(w, h) / 2f);
            rBottom = Math.Min(rBottom, Math.Min(w, h) / 2f);
            var p = new GraphicsPath();
            if (rTop > 0.01f)
            {
                p.AddArc(x, y, 2 * rTop, 2 * rTop, 180, 90);
                p.AddArc(x + w - 2 * rTop, y, 2 * rTop, 2 * rTop, 270, 90);
            }
            else
            {
                p.AddLine(x, y, x + w, y);
            }
            if (rBottom > 0.01f)
            {
                p.AddArc(x + w - 2 * rBottom, y + h - 2 * rBottom, 2 * rBottom, 2 * rBottom, 0, 90);
                p.AddArc(x, y + h - 2 * rBottom, 2 * rBottom, 2 * rBottom, 90, 90);
            }
            else
            {
                p.AddLine(x + w, y + h, x, y + h);
            }
            p.CloseFigure();
            return p;
        }

        /// <summary>Returns a semi-transparent copy (used for readings that are out of date).</summary>
        static Bitmap Fade(Bitmap src, float opacity)
        {
            var dst = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            using (src)
            using (var g = Graphics.FromImage(dst))
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
                g.Clear(Color.Transparent);
                g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            return dst;
        }

        static int R(float v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);

        /// <summary>Scales the text to fill the box: same digit height for every value unless width-limited.</summary>
        static void DrawFitted(Graphics g, string text, RectangleF box, Brush brush)
        {
            using (var path = new GraphicsPath())
            using (var refPath = new GraphicsPath())
            {
                var fmt = StringFormat.GenericTypographic;
                path.AddString(text, Family, (int)Style, 100f, PointF.Empty, fmt);
                refPath.AddString("0", Family, (int)Style, 100f, PointF.Empty, fmt);
                var b = path.GetBounds();
                var rb = refPath.GetBounds();
                if (b.Width <= 0 || rb.Height <= 0) return;

                float scale = Math.Min(box.Height / rb.Height, box.Width / b.Width);
                float cx = box.X + box.Width / 2f;
                float cy = box.Y + box.Height / 2f;
                // snap the top of the digits to a whole pixel for crisper edges
                float digitTop = cy - rb.Height * scale / 2f;
                cy += (float)Math.Round(digitTop) - digitTop;

                using (var m = new Matrix())
                {
                    m.Translate(cx, cy);
                    m.Scale(scale, scale);
                    m.Translate(-(b.X + b.Width / 2f), -(rb.Y + rb.Height / 2f));
                    path.Transform(m);
                }
                g.FillPath(brush, path);
            }
        }
    }
}
