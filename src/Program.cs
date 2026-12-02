using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace BatteryTray
{
    internal static class Program
    {
        public const string ProjectUrl = "https://github.com/mOnteySZEF/BatteryTray";

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Contains("--diag", StringComparer.OrdinalIgnoreCase))
                return RunDiagnostics();
            int pi = Array.FindIndex(args, a => string.Equals(a, "--preview", StringComparison.OrdinalIgnoreCase));
            if (pi >= 0 && pi + 1 < args.Length)
                return RenderPreview(args[pi + 1]);

            using (var mutex = new Mutex(true, @"Local\BatteryTray-SingleInstance-5b1f", out bool created))
            {
                if (!created) return 0; // already running
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += (s, e) => Log.Write("UI exception: " + e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Unhandled: " + e.ExceptionObject);
                Application.Run(new TrayApp());
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        /// <summary>BatteryTray.exe --diag : writes a full HID/protocol trace to %LOCALAPPDATA%\BatteryTray\diag.txt</summary>
        static int RunDiagnostics()
        {
            var sb = new StringBuilder();
            void T(string s) => sb.AppendLine(s);
            var ver = typeof(Program).Assembly.GetName().Version;
            T($"BatteryTray {ver} diag {DateTime.Now:yyyy-MM-dd HH:mm:ss}, 64-bit={Environment.Is64BitProcess}, OS={Environment.OSVersion}");
            try
            {
                using (var p = new Poller())
                {
                    T("##### POLL 1");
                    foreach (var r in p.Poll(true, T)) T("RESULT " + r);
                    T("");
                    T("##### POLL 2 (cached discovery)");
                    foreach (var r in p.Poll(false, T)) T("RESULT " + r);
                }
            }
            catch (Exception ex)
            {
                T("EXCEPTION: " + ex);
            }
            Directory.CreateDirectory(Log.Dir);
            File.WriteAllText(Path.Combine(Log.Dir, "diag.txt"), sb.ToString(), Encoding.UTF8);
            return 0;
        }

        /// <summary>BatteryTray.exe --preview out.png : renders a sheet of sample icons (magnified) for design checks.</summary>
        static int RenderPreview(string outPath)
        {
            int[] sizes = { 16, 20, 24 };
            var states = new (int? level, bool charging, bool stale)[]
            {
                (100, false, false), (87, false, false), (42, false, false), (12, false, false),
                (64, true, false), (55, false, true), (null, false, true),
            };
            var kinds = (DeviceKind[])Enum.GetValues(typeof(DeviceKind));
            const int pad = 10, mag = 96; // every icon is shown magnified to ~96 px plus at real size
            int cellW = mag + 24 + 24 + pad, rowH = mag + pad;
            int width = pad + states.Length * cellW;
            int height = pad + 2 * kinds.Length * sizes.Length * rowH;
            using (var sheet = new Bitmap(width, height))
            using (var g = Graphics.FromImage(sheet))
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                int row = 0;
                foreach (bool light in new[] { false, true })
                {
                    using (var bg = new SolidBrush(light ? Color.FromArgb(238, 238, 238) : Color.FromArgb(32, 32, 32)))
                        g.FillRectangle(bg, 0, pad / 2 + row * rowH, width, kinds.Length * sizes.Length * rowH);
                    foreach (int size in sizes)
                    {
                        foreach (var kind in kinds)
                        {
                            int y = pad + row * rowH;
                            for (int i = 0; i < states.Length; i++)
                            {
                                var st = states[i];
                                int x = pad + i * cellW;
                                int z = mag / size;
                                using (var ic = IconRenderer.Draw(kind, st.level, st.charging, st.stale, light, size))
                                    g.DrawImage(ic, new Rectangle(x, y, size * z, size * z));
                                // real size, mouse + headset side by side like in the taskbar
                                using (var a = IconRenderer.Draw(DeviceKind.Mouse, st.level, st.charging, st.stale, light, size))
                                using (var b = IconRenderer.Draw(DeviceKind.Headset, st.level, st.charging, st.stale, light, size))
                                {
                                    g.DrawImage(a, new Rectangle(x + mag + 6, y, size, size));
                                    g.DrawImage(b, new Rectangle(x + mag + 6 + size + 4, y, size, size));
                                }
                            }
                            row++;
                        }
                    }
                }
                sheet.Save(outPath, ImageFormat.Png);
            }
            return 0;
        }
    }
}
