using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace BatteryTray
{
    // ------------------------------------------------------------------------------------------
    // Razer wireless mice and keyboards: 90-byte feature report protocol (as in OpenRazer).
    // Battery: class 0x07 id 0x80, charging: class 0x07 id 0x84, value in arguments[1].
    // ------------------------------------------------------------------------------------------

    internal sealed class RazerProvider : IProvider
    {
        public const string SourceName = "Razer";
        const ushort Vid = 0x1532;

        public string Name => "Razer";
        public IEnumerable<ushort> Vids => new[] { Vid };

        sealed class Model
        {
            public string Name;
            public DeviceKind Kind;
            public byte TidBattery, TidCharging; // TidCharging 0 = cannot report charging (AA battery)
            public int WaitMs;
            public int Interface;
        }

        // Transaction id, wait after SetFeature and USB interface per product id (OpenRazer driver tables).
        static readonly Dictionary<ushort, Model> Models = BuildModels();

        static Dictionary<ushort, Model> BuildModels()
        {
            var m = new Dictionary<ushort, Model>();
            void Mouse(string name, byte tid, bool charging, int waitUs, int iface, params ushort[] pids)
            {
                foreach (var p in pids)
                    m[p] = new Model
                    {
                        Name = "Razer " + name, Kind = DeviceKind.Mouse, TidBattery = tid, TidCharging = charging ? tid : (byte)0,
                        WaitMs = (waitUs + 999) / 1000, Interface = iface,
                    };
            }
            void Keyboard(string name, byte tid, int waitUs, int iface, params ushort[] pids)
            {
                foreach (var p in pids)
                    m[p] = new Model { Name = "Razer " + name, Kind = DeviceKind.Keyboard, TidBattery = tid, TidCharging = tid, WaitMs = (waitUs + 999) / 1000, Interface = iface };
            }
            const int W = 600, N = 31000, V = 59900, A = 400000;

            Mouse("Naga Epic", 0xFF, true, W, 0, 0x001F);
            Mouse("Mamba 2012", 0xFF, true, W, 0, 0x0024, 0x0025);
            Mouse("Ouroboros", 0xFF, true, W, 0, 0x0032);
            Mouse("Naga Epic Chroma", 0xFF, true, W, 0, 0x003E, 0x003F);
            Mouse("Mamba Chroma", 0xFF, true, W, 0, 0x0044, 0x0045);
            Mouse("Viper Ultimate", 0xFF, true, V, 0, 0x007A, 0x007B);
            Mouse("Basilisk X HyperSpeed", 0xFF, false, N, 0, 0x0083);

            Mouse("Lancehead", 0x3F, true, W, 0, 0x0059, 0x005A);
            Mouse("Mamba Wireless", 0x3F, true, N, 0, 0x0072, 0x0073);
            Mouse("DeathAdder V2 Pro", 0x3F, true, V, 0, 0x007C, 0x007D);

            Mouse("Lancehead Wireless", 0x1F, true, N, 0, 0x006F, 0x0070);
            Mouse("Atheris", 0x1F, false, A, 0, 0x0062);
            Mouse("Pro Click", 0x1F, true, N, 0, 0x0077, 0x0080);
            Mouse("Basilisk Ultimate", 0x1F, true, N, 0, 0x0086, 0x0088);
            Mouse("Naga Pro", 0x1F, true, W, 0, 0x008F);
            Mouse("Naga Pro", 0x1F, true, N, 0, 0x0090);
            Mouse("Orochi V2", 0x1F, false, A, 0, 0x0094, 0x0095, 0x00E0);
            Mouse("Pro Click Mini", 0x1F, true, N, 0, 0x009A);
            Mouse("DeathAdder V2 X HyperSpeed", 0x1F, false, N, 0, 0x009C);
            Mouse("Viper Mini SE", 0x1F, true, V, 0, 0x009E, 0x009F);
            Mouse("Viper V2 Pro", 0x1F, true, N, 0, 0x00A5, 0x00A6);
            Mouse("Naga V2 Pro", 0x1F, true, N, 0, 0x00A7, 0x00A8);
            Mouse("Basilisk V3 Pro", 0x1F, true, N, 0, 0x00AA, 0x00AB);
            Mouse("Cobra Pro", 0x1F, true, N, 0, 0x00AF, 0x00B0);
            Mouse("HyperPolling Wireless Dongle", 0x1F, true, V, 0, 0x00B3);
            Mouse("Naga V2 HyperSpeed", 0x1F, false, N, 0, 0x00B4);
            Mouse("DeathAdder V3 Pro", 0x1F, true, N, 0, 0x00B6, 0x00B7, 0x00C2, 0x00C3);
            Mouse("Viper V3 HyperSpeed", 0x1F, false, V, 0, 0x00B8);
            Mouse("Basilisk V3 X HyperSpeed", 0x1F, false, N, 0, 0x00B9);
            Mouse("DeathAdder V4 Pro", 0x1F, true, N, 0, 0x00BE, 0x00BF);
            Mouse("Viper V3 Pro", 0x1F, true, N, 0, 0x00C0);
            Mouse("Viper V3 Pro", 0x1F, true, V, 0, 0x00C1);
            Mouse("Viper V3 Pro SE", 0x1F, true, N, 0, 0x00DE);
            Mouse("Viper V3 Pro SE", 0x1F, true, V, 0, 0x00DF);
            Mouse("DeathAdder V3 HyperSpeed", 0x1F, true, N, 0, 0x00C4, 0x00C5);
            Mouse("Pro Click V2 Vertical Edition", 0x1F, true, N, 0, 0x00C7, 0x00C8);
            Mouse("Pro Click V2", 0x1F, true, N, 0, 0x00D0, 0x00D1);
            Mouse("Basilisk V3 Pro 35K", 0x1F, true, N, 0, 0x00CC, 0x00CD);
            Mouse("Basilisk V3 Pro 35K Phantom Green", 0x1F, true, N, 0, 0x00D6, 0x00D7);
            Mouse("Basilisk Mobile", 0x1F, false, N, 0, 0x00D3, 0x00D4);
            Mouse("Cobra HyperSpeed", 0x1F, true, N, 0, 0x00DA, 0x00DB);
            Mouse("Viper V4 Pro", 0x1F, true, V, 3, 0x00E5, 0x00E6);
            // Not yet in OpenRazer master (community reports):
            Mouse("Basilisk V4 Pro", 0x1F, true, V, 3, 0x00E2, 0x00E3);
            Mouse("Naga V3 Pro", 0x1F, true, N, 0, 0x00E7);
            Mouse("Naga V3 Pro", 0x1F, true, 99900, 3, 0x00E8);

            Keyboard("BlackWidow V3 Mini HyperSpeed", 0x1F, 600, 3, 0x0258);
            Keyboard("BlackWidow V3 Mini HyperSpeed", 0x9F, 4900, 3, 0x0271);
            Keyboard("BlackWidow V4 Mini HyperSpeed", 0x1F, 600, 3, 0x02B9);
            Keyboard("BlackWidow V4 Mini HyperSpeed", 0x9F, 4900, 3, 0x02BA);
            Keyboard("Joro", 0x1F, 600, 3, 0x02CD);
            Keyboard("DeathStalker V2 Pro", 0x1F, 600, 3, 0x0292);
            Keyboard("DeathStalker V2 Pro", 0x9F, 4900, 2, 0x0290);
            Keyboard("DeathStalker V2 Pro TKL", 0x1F, 600, 3, 0x0298);
            Keyboard("DeathStalker V2 Pro TKL", 0x9F, 4900, 2, 0x0296);
            Keyboard("BlackWidow V4 TKL HyperSpeed", 0x1F, 600, 3, 0x02D7);
            Keyboard("BlackWidow V4 TKL HyperSpeed", 0x9F, 4900, 2, 0x02D5);
            Keyboard("BlackWidow V4 Low Profile TKL HyperSpeed", 0x1F, 600, 3, 0x02D4);
            Keyboard("BlackWidow V4 Low Profile TKL HyperSpeed", 0x9F, 4900, 2, 0x02D2);
            Keyboard("BlackWidow V3 Pro", 0x3F, 600, 2, 0x025A);
            Keyboard("BlackWidow V3 Pro", 0x9F, 4900, 2, 0x025C);
            return m;
        }

        sealed class Dev : IDisposable
        {
            public ushort Pid;
            public Model Model;
            public List<HidInfo> Candidates;
            public HidInfo Working;
            public SafeFileHandle Handle;
            public Guid Container;
            public void Dispose() { Handle?.Dispose(); Handle = null; }
        }

        readonly List<Dev> devs = new List<Dev>();

        public void Poll(PollContext ctx)
        {
            if (ctx.HidChanged) Rebuild(ctx);
            foreach (var d in devs)
            {
                string id = "razer:" + d.Model.Name;
                try
                {
                    var level = Query(ctx, d, d.Model.TidBattery, 0x80, out int status);
                    if (level == null)
                    {
                        ctx.Add(status == 0x04 || status == -1
                            ? Reading.Offline(SourceName, id, d.Model.Name, d.Model.Kind)
                            : Reading.Error(SourceName, id, d.Model.Name, d.Model.Kind, L.ReadError));
                        continue;
                    }
                    bool charging = false;
                    if (d.Model.TidCharging != 0)
                        charging = (Query(ctx, d, d.Model.TidCharging, 0x84, out _) ?? 0) != 0;
                    var r = Reading.Ok(SourceName, id, d.Model.Name, d.Model.Kind, (int)Math.Round(level.Value * 100 / 255.0), charging);
                    r.ContainerId = d.Container;
                    ctx.Add(r);
                }
                catch (Exception ex)
                {
                    ctx.T($"  {d.Model.Name}: {ex.Message}");
                    d.Dispose();
                    ctx.Add(Reading.Error(SourceName, id, d.Model.Name, d.Model.Kind, L.ReadError));
                }
            }
        }

        void Rebuild(PollContext ctx)
        {
            foreach (var d in devs) d.Dispose();
            devs.Clear();
            foreach (var g in ctx.Hid.Where(h => h.Vid == Vid && Models.ContainsKey(h.Pid)).GroupBy(h => h.Pid))
            {
                var model = Models[g.Key];
                var cands = g.Where(h => h.Interface == model.Interface || h.Interface < 0)
                             .OrderByDescending(h => h.FeatLen >= 91)
                             .ThenByDescending(h => h.UsagePage == 0x0001 && h.Usage == 0x0002)
                             .ToList();
                if (cands.Count == 0) continue;
                ctx.T($"  {model.Name} PID={g.Key:X4}: {cands.Count} candidate collection(s)");
                devs.Add(new Dev { Pid = g.Key, Model = model, Candidates = cands, Container = cands[0].ContainerId });
            }
        }

        /// <summary>Sends one command, returns arguments[1] of the reply, or null (status = Razer status code, -1 = no usable reply).</summary>
        static int? Query(PollContext ctx, Dev d, byte tid, byte cmdId, out int status)
        {
            status = -1;
            var list = d.Working != null ? new List<HidInfo> { d.Working } : d.Candidates;
            foreach (var info in list)
            {
                if (d.Working == null || d.Handle == null)
                {
                    d.Dispose();
                    try { d.Handle = Hid.OpenForFeatures(info.Path); }
                    catch (Exception ex) { ctx.T("    open failed: " + ex.Message); continue; }
                }
                var req = new byte[91];
                req[2] = tid;        // [1] status, [2] transaction id
                req[6] = 0x02;       // data size
                req[7] = 0x07;       // command class: power
                req[8] = cmdId;      // 0x80 battery, 0x84 charging
                byte crc = 0;
                for (int i = 3; i < 89; i++) crc ^= req[i];
                req[89] = crc;
                ctx.T("    > " + Hid.Hex(req.Take(12).ToArray()) + " …");
                if (!Native.HidD_SetFeature(d.Handle, req, req.Length))
                {
                    ctx.T("    SetFeature failed on " + info.Path);
                    if (d.Working == null) { d.Dispose(); continue; }
                    d.Working = null;
                    d.Dispose();
                    return null;
                }
                d.Working = info;
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    Thread.Sleep(attempt == 0 ? d.Model.WaitMs : 20);
                    var resp = new byte[91];
                    if (!Native.HidD_GetFeature(d.Handle, resp, resp.Length)) { ctx.T("    GetFeature failed"); return null; }
                    ctx.T("    < " + Hid.Hex(resp.Take(12).ToArray()) + " …");
                    status = resp[1];
                    if (status == 0x01) continue; // busy: wait a bit more
                    if (status != 0x02) return null;
                    if (resp[7] != 0x07 || resp[8] != cmdId) continue;
                    byte rc = 0;
                    for (int i = 3; i < 89; i++) rc ^= resp[i];
                    if (rc != resp[89]) { ctx.T("    bad CRC"); continue; }
                    return resp[10]; // arguments[1]
                }
                return null;
            }
            return null;
        }

        public void Dispose()
        {
            foreach (var d in devs) d.Dispose();
            devs.Clear();
        }
    }
}
