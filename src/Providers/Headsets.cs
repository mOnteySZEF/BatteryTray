using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace BatteryTray
{
    // ------------------------------------------------------------------------------------------
    // Wireless headsets with vendor-specific HID protocols (SteelSeries, HyperX, Corsair,
    // Logitech/Astro non-HID++, and a few others). Protocol facts follow HeadsetControl
    // (https://github.com/Sapd/HeadsetControl); the code here is an independent implementation.
    //
    // Byte indexes in the parsers use hidapi's convention, which HeadsetControl uses too:
    // for devices without numbered reports the leading 0x00 that Windows returns is removed.
    // ------------------------------------------------------------------------------------------

    internal sealed class HeadsetProvider : IProvider
    {
        public const string SourceName = "Headset";

        public string Name => "Headsets";
        public IEnumerable<ushort> Vids => Defs.Select(d => d.Vid).Distinct();

        /// <summary>One request/response conversation with an open HID collection.</summary>
        internal sealed class Session
        {
            public HidStream S;
            public PollContext Ctx;
            public HidInfo Info;
            public string Id, Name;
            public DeviceKind Kind = DeviceKind.Headset;

            public ushort Pid => Info.Pid;

            public void Send(params byte[] req)
            {
                Ctx.T("    > " + Hid.Hex(req));
                if (!S.Write(req, 1000)) throw new IOException("HID write failed");
            }

            /// <summary>Next input report accepted by the filter (report-id byte 0x00 removed), or null on timeout.</summary>
            public byte[] Receive(Func<byte[], bool> accept, int timeoutMs = 1000)
            {
                var sw = Stopwatch.StartNew();
                while (true)
                {
                    int left = timeoutMs - (int)sw.ElapsedMilliseconds;
                    if (left <= 0) return null;
                    var raw = S.Read(left);
                    if (raw == null) return null;
                    Ctx.T("    < " + Hid.Hex(raw.Length > 32 ? raw.Take(32).ToArray() : raw));
                    var r = raw.Length > 1 && raw[0] == 0 ? raw.Skip(1).ToArray() : raw;
                    if (accept == null || accept(r)) return r;
                }
            }

            public byte[] Ask(byte[] req, Func<byte[], bool> accept, int timeoutMs = 1000, int delayMs = 0)
            {
                S.Flush();
                Send(req);
                if (delayMs > 0) Thread.Sleep(delayMs);
                return Receive(accept, timeoutMs);
            }

            /// <summary>Reads and discards whatever is queued.</summary>
            public void Drain()
            {
                for (int i = 0; i < 32 && S.Read(5) != null; i++) { }
            }

            public Reading Ok(int level, bool charging = false, bool full = false, bool approx = false)
            {
                var r = Reading.Ok(SourceName, Id, Name, Kind, level, charging, full);
                r.Approximate = approx;
                r.ContainerId = Info.ContainerId;
                return r;
            }

            public Reading Off(string msg = null) => Reading.Offline(SourceName, Id, Name, Kind, msg);
            public Reading Err() => Reading.Error(SourceName, Id, Name, Kind, L.ReadError);
        }

        internal sealed class Def
        {
            public ushort Vid;
            public Dictionary<ushort, string> Pids;
            public ushort UsagePage, Usage;   // 0 = choose by interface
            public int Interface = -1;        // -1 = any
            public bool FeatureOnly;          // talks through feature reports, needs no output report
            public Func<Session, Reading> Read;
        }

        static Dictionary<ushort, string> P(params object[] pidName)
        {
            var d = new Dictionary<ushort, string>();
            for (int i = 0; i + 1 < pidName.Length; i += 2) d[Convert.ToUInt16(pidName[i])] = (string)pidName[i + 1];
            return d;
        }

        static int Map(int x, int inMin, int inMax, int outMin, int outMax) =>
            Util.Clamp((x - inMin) * (outMax - outMin) / (inMax - inMin) + outMin, Math.Min(outMin, outMax), Math.Max(outMin, outMax));

        static readonly List<Def> Defs = BuildDefs();

        static List<Def> BuildDefs()
        {
            var defs = new List<Def>();

            // ---------------- SteelSeries (0x1038) ----------------
            const ushort SS = 0x1038;
            byte[] novaReq = { 0x00, 0xB0 };
            bool NovaEcho(byte[] r) => r.Length >= 5 && r[0] == 0xB0;

            var nova7Discrete = new HashSet<ushort> { 0x2202, 0x2206, 0x223A, 0x227A, 0x22A4, 0x220A };
            defs.Add(new Def
            {
                Vid = SS, UsagePage = 0xFFC0, Usage = 0x0001,
                Pids = P(0x2202, "Arctis Nova 7", 0x22A1, "Arctis Nova 7", 0x227E, "Arctis Nova 7 Gen 2", 0x2206, "Arctis Nova 7X",
                         0x2258, "Arctis Nova 7X", 0x229E, "Arctis Nova 7X", 0x22AD, "Arctis Nova 7X", 0x223A, "Arctis Nova 7 Diablo IV",
                         0x22A9, "Arctis Nova 7 Diablo IV", 0x227A, "Arctis Nova 7 WoW Edition", 0x22A4, "Arctis Nova 7X",
                         0x22A5, "Arctis Nova 7X", 0x220A, "Arctis Nova 7P", 0x22A7, "Arctis Nova 7P", 0x2298, "Arctis Nova 7P"),
                Read = s =>
                {
                    var r = s.Ask(novaReq, NovaEcho, 1200);
                    if (r == null) return s.Err();
                    if (r[3] == 0x00) return s.Off();
                    bool discrete = nova7Discrete.Contains(s.Pid);
                    return s.Ok(discrete ? r[2] * 25 : r[2], charging: r[3] == 0x01 || r[3] == 0x02, approx: discrete);
                },
            });
            defs.Add(new Def
            {
                Vid = SS, UsagePage = 0xFFC0, Usage = 0x0001,
                Pids = P(0x2232, "Arctis Nova 5", 0x2253, "Arctis Nova 5X", 0x2269, "Arctis Nova 3P Wireless", 0x226D, "Arctis Nova 3X Wireless"),
                Read = s =>
                {
                    var r = s.Ask(novaReq, NovaEcho, 1200);
                    if (r == null) return s.Err();
                    if (r[1] == 0x02) return s.Off();
                    return s.Ok(r[3], charging: r[4] == 0x01);
                },
            });
            defs.Add(new Def
            {
                Vid = SS, UsagePage = 0xFFC0, Usage = 0x0001,
                Pids = P(0x220E, "Arctis 7+", 0x2212, "Arctis 7P+", 0x2216, "Arctis 7X+", 0x2236, "Arctis 7+ Destiny"),
                Read = s =>
                {
                    var r = s.Ask(novaReq, x => x.Length >= 4 && x[0] == 0xB0, 1200);
                    if (r == null) return s.Err();
                    if (r[1] == 0x01) return s.Off();
                    return s.Ok(Map(r[2], 0, 4, 0, 100), charging: r[3] == 0x01, approx: true);
                },
            });
            defs.Add(new Def
            {
                Vid = SS, UsagePage = 0xFFC0, Usage = 0x0001,
                Pids = P(0x230A, "Arctis GameBuds"),
                Read = s =>
                {
                    var r = s.Ask(novaReq, x => x.Length >= 7 && x[0] == 0xB0, 1200);
                    if (r == null) return s.Err();
                    var levels = new List<int>();
                    if (r[3] == 0x03) levels.Add(r[5]);
                    if (r[4] == 0x03) levels.Add(r[6]);
                    if (levels.Count == 0) return s.Off();
                    return s.Ok(Math.Min(100, levels.Min()));
                },
            });
            defs.Add(new Def
            {
                Vid = SS, UsagePage = 0xFFC0, Usage = 0x0001,
                Pids = P(0x2290, "Arctis Nova Pro Omni"),
                Read = s =>
                {
                    var r = s.Ask(new byte[] { 0x01, 0xB0 }, x => x.Length >= 16 && x[0] == 0x01 && x[1] == 0xB0, 1200);
                    if (r == null || r[6] > 100) return s.Err();
                    if (r[15] == 0x01) return s.Off();
                    return s.Ok(r[6], charging: r[15] == 0x02);
                },
            });
            defs.Add(new Def
            {
                Vid = SS, Interface = 4,
                Pids = P(0x12E0, "Arctis Nova Pro Wireless", 0x12E5, "Arctis Nova Pro Wireless X"),
                Read = s =>
                {
                    var r = s.Ask(new byte[] { 0x06, 0xB0 }, x => x.Length >= 16 && x[1] == 0xB0, 1200);
                    if (r == null) return s.Err();
                    if (r[15] == 0x01) return s.Off();
                    return s.Ok(Map(r[6], 0, 8, 0, 100), charging: r[15] == 0x02, approx: true);
                },
            });
            defs.Add(new Def
            {
                Vid = SS, UsagePage = 0xFF43, Usage = 0x0202,
                Pids = P(0x12B3, "Arctis 1 Wireless", 0x12B6, "Arctis 1 Wireless Xbox", 0x12D7, "Arctis 7X", 0x12D5, "Arctis 7P"),
                Read = s =>
                {
                    var r = s.Ask(new byte[] { 0x06, 0x12 }, x => x.Length >= 4 && x[0] == 0x06, 1200);
                    if (r == null) return s.Err();
                    if (r[2] == 0x01) return s.Off();
                    return s.Ok(r[3]);
                },
            });
            defs.Add(new Def
            {
                Vid = SS, UsagePage = 0xFF43, Usage = 0x0202,
                Pids = P(0x1260, "Arctis 7", 0x12AD, "Arctis 7", 0x1252, "Arctis Pro", 0x1280, "Arctis Pro GameDAC"),
                Read = s =>
                {
                    var r = s.Ask(new byte[] { 0x06, 0x18 }, x => x.Length >= 3 && x[0] == 0x06, 1200);
                    return r == null ? s.Err() : s.Ok(r[2]);
                },
            });
            defs.Add(new Def
            {
                Vid = SS, Interface = 0,
                Pids = P(0x12C2, "Arctis 9", 0x12C4, "Arctis 9"),
                Read = s =>
                {
                    var r = s.Ask(new byte[] { 0x00, 0x20 }, x => x.Length >= 5, 1200);
                    if (r == null) return s.Err();
                    if (r[4] == 0xFF) return s.Off();
                    return s.Ok(Map(r[3], 0x64, 0x9A, 0, 100), charging: r[4] == 0x01);
                },
            });

            // ---------------- HyperX (Kingston 0x0951, HP 0x03F0) ----------------
            defs.Add(new Def
            {
                Vid = 0x0951,
                Pids = P(0x16C4, "HyperX Cloud Flight", 0x1723, "HyperX Cloud Flight"),
                Read = s =>
                {
                    var req = new byte[20];
                    req[0] = 0x21; req[1] = 0xFF; req[2] = 0x05;
                    var r = s.Ask(req, x => x.Length >= 5 && ((x[3] << 8) | x[4]) is int v && v > 2500 && v < 5000, 2000);
                    if (r == null) return s.Err();
                    int mv = (r[3] << 8) | r[4];
                    double pct = mv <= 3648 ? 0.00125 * mv
                        : mv > 3975 ? 100
                        : 0.00000002547505 * Math.Pow(mv, 4) - 0.0003900299 * Math.Pow(mv, 3) + 2.238321 * mv * mv - 5706.256 * mv + 5452299.0;
                    return s.Ok((int)Math.Round(pct), charging: mv > 0x100B);
                },
            });
            defs.Add(new Def
            {
                Vid = 0x03F0,
                Pids = P(0x098D, "HyperX Cloud Alpha Wireless"),
                Read = s =>
                {
                    byte[] Cmd(byte c) { var q = new byte[31]; q[0] = 0x21; q[1] = 0xBB; q[2] = c; return q; }
                    Func<byte[], bool> Echo(byte c) => x => x.Length >= 4 && (x[1] != 0xBB || x[2] == c);
                    var conn = s.Ask(Cmd(0x03), Echo(0x03), 2000);
                    if (conn == null) return s.Err();
                    if (conn[3] == 0x01) return s.Off();
                    var chg = s.Ask(Cmd(0x0C), Echo(0x0C), 2000);
                    var lvl = s.Ask(Cmd(0x0B), Echo(0x0B), 2000);
                    if (lvl == null) return s.Err();
                    return s.Ok(lvl[3], charging: chg != null && chg[3] == 0x01);
                },
            });
            defs.Add(new Def
            {
                Vid = 0x03F0, UsagePage = 0xFF90, Usage = 0x0303,
                Pids = P(0x0696, "HyperX Cloud II Wireless", 0x018B, "HyperX Cloud II Wireless"),
                Read = s =>
                {
                    byte[] Q(byte c) => s.Ask(new byte[] { 0x06, 0xFF, 0xBB, c }, x => x.Length >= 8 && x[0] == 0x06 && x[1] == 0xFF && x[2] == 0xBB && x[3] == c, 1000, 100);
                    var lvl = Q(0x02);
                    if (lvl == null) return s.Off();
                    var chg = Q(0x03);
                    return s.Ok(lvl[7], charging: chg != null && chg[4] == 0x01);
                },
            });
            defs.Add(new Def
            {
                Vid = 0x0951,
                Pids = P(0x1718, "HyperX Cloud II Wireless"),
                Read = s =>
                {
                    byte[] Q(byte c)
                    {
                        s.S.GetInputReport(0x06, 64);
                        var q = new byte[62];
                        new byte[] { 0x06, 0x00, 0x02, 0x00, 0x9A, 0x00, 0x00, 0x68, 0x4A, 0x8E, 0x0A, 0x00, 0x00, 0x00, 0xBB, c }.CopyTo(q, 0);
                        return s.Ask(q, x => x.Length >= 8 && x[0] == 0x0B && x[2] == 0xBB && x[3] == c, 1000, 100);
                    }
                    var lvl = Q(0x02);
                    if (lvl == null) return s.Off();
                    var chg = Q(0x03);
                    return s.Ok(lvl[7], charging: chg != null && chg[4] == 0x01);
                },
            });
            defs.Add(new Def
            {
                Vid = 0x03F0, UsagePage = 0xFF13, Usage = 0xFF00,
                Pids = P(0x08BE, "HyperX Cloud Alpha 2 Wireless"),
                Read = s =>
                {
                    var conn = s.Ask(new byte[] { 0x52, 0x01 }, x => x.Length >= 3 && x[0] == 0x53 && x[1] == 0x01, 1000);
                    if (conn == null) return s.Err();
                    if (conn[2] == 0x00) return s.Off();
                    var b = s.Ask(new byte[] { 0x50, 0x02 }, x => x.Length >= 4 && x[0] == 0x51 && x[1] == 0x02, 1000);
                    if (b == null || b[2] > 100) return s.Err();
                    return s.Ok(b[2], charging: b[3] == 0x01);
                },
            });

            // ---------------- Corsair (0x1B1C) ----------------
            defs.Add(new Def
            {
                Vid = 0x1B1C, UsagePage = 0xFFC5, Usage = 0x0001,
                Pids = P(0x1B1C, "Corsair VOID", 0x1B27, "Corsair VOID PRO", 0x0A14, "Corsair VOID", 0x0A16, "Corsair VOID", 0x0A17, "Corsair VOID",
                         0x0A1D, "Corsair VOID", 0x0A1A, "Corsair VOID", 0x1B2A, "Corsair VOID PRO Wireless", 0x1B23, "Corsair VOID",
                         0x1B29, "Corsair VOID", 0x0A55, "Corsair VOID", 0x0A51, "Corsair VOID", 0x0A52, "Corsair VOID", 0x0A38, "Corsair headset",
                         0x0A4F, "Corsair headset", 0x0A2B, "Corsair VOID", 0x0A75, "Corsair VOID", 0x0A56, "Corsair VOID"),
                Read = s =>
                {
                    var r = s.Ask(new byte[] { 0xC9, 0x64 }, x => x.Length >= 5 && x[0] == 0x64, 1000);
                    if (r == null) return s.Err();
                    switch (r[4])
                    {
                        case 0: return s.Off();
                        case 1: case 2: return s.Ok(r[2] & 0x7F);
                        case 4: case 5: return s.Ok(r[2] & 0x7F, charging: true);
                        default: return s.Err();
                    }
                },
            });
            defs.Add(new Def
            {
                Vid = 0x1B1C, Interface = 4,
                Pids = P(0x2A08, "Corsair VOID Wireless V2", 0x2A02, "Corsair Virtuoso MAX Wireless", 0x0A97, "Corsair HS80 MAX Wireless"),
                Read = s =>
                {
                    s.S.Flush();
                    s.Send(0x00, 0x02, 0x08, 0x02, 0x13);
                    s.Send(0x00, 0x02, 0x08, 0x02, 0x12);
                    s.Drain();
                    s.Send(0x00, 0x02, 0x09, 0x02, 0x12);
                    if (s.Receive(null, 1000) == null) return s.Off();
                    for (int attempt = 0; attempt < 4; attempt++)
                    {
                        s.Drain();
                        s.Send(0x00, 0x02, 0x09, 0x02, 0x0F);
                        var r = s.Receive(x => x.Length >= 6, 1000);
                        if (r == null) return s.Off();
                        int v = r[4] | (r[5] << 8);
                        if (v > 0 && v <= 1000) return s.Ok(v / 10);
                    }
                    return s.Err();
                },
            });
            defs.Add(new Def
            {
                Vid = 0x1B1C, UsagePage = 0xFF42, Usage = 0x0001,
                Pids = P(0x0A64, "Corsair Virtuoso XT", 0x0A62, "Corsair Virtuoso XT", 0x0A3E, "Corsair Virtuoso SE", 0x0A3D, "Corsair Virtuoso SE"),
                Read = s =>
                {
                    int? Get(byte target, byte prop, int timeout)
                    {
                        s.Drain();
                        var q = new byte[64];
                        q[0] = 0x02; q[1] = target; q[2] = 0x02; q[3] = prop;
                        s.Send(q);
                        var r = s.Receive(x => x.Length >= 8 && x[0] == 0x01 && x[1] == (target == 0x08 ? 0x00 : 0x01) && x[2] == 0x02, timeout);
                        if (r == null || r[3] != 0x00) return null;
                        return r[4] | (r[5] << 8) | (r[6] << 16) | (r[7] << 24);
                    }
                    byte t = s.Pid == 0x0A62 ? (byte)0x08 : (byte)0x09;
                    int? lvl = Get(t, 0x0F, 300);
                    if (lvl == null) { t = t == 0x08 ? (byte)0x09 : (byte)0x08; lvl = Get(t, 0x0F, 300); }
                    if (lvl == null || lvl.Value > 1000) return s.Off();
                    int? chg = Get(t, 0x10, 300);
                    return s.Ok(lvl.Value / 10, charging: chg == 1);
                },
            });

            // ---------------- Logitech / Astro (not HID++) ----------------
            defs.Add(new Def
            {
                Vid = 0x046D, UsagePage = 0xFFA0, Usage = 0x0001,
                Pids = P(0x0AF7, "PRO X 2 LIGHTSPEED", 0x0B45, "PRO X 3 LIGHTSPEED", 0x0B18, "G522 LIGHTSPEED", 0x0B35, "ASTRO A20 X", 0x0B2E, "ASTRO A20 X"),
                Read = Centurion.Read,
            });
            defs.Add(new Def
            {
                Vid = 0x046D, UsagePage = 0xFF32, Usage = 0x0074,
                Pids = P(0x0B1C, "ASTRO A50"),
                Read = s =>
                {
                    var q = new byte[64];
                    new byte[] { 0x02, 0x0C, 0x03, 0x00, 0x06, 0x0C }.CopyTo(q, 0);
                    var r = s.Ask(q, x => x.Length >= 9 && x[0] == 0x02 && x[1] == 0x0C && x[4] == 0x06 && x[2] > 3, 1500);
                    return r == null ? s.Err() : s.Ok(r[6], charging: r[8] != 0);
                },
            });
            defs.Add(new Def
            {
                Vid = 0x9886, UsagePage = 0xFF32, Usage = 0x0074,
                Pids = P(0x002C, "ASTRO A50 Gen 4"),
                Read = s =>
                {
                    byte[] Q(byte cmd)
                    {
                        var q = new byte[64];
                        q[0] = 0x02; q[1] = cmd;
                        return s.Ask(q, x => x.Length >= 4 && x[0] == 0x02, 1000);
                    }
                    var link = Q(0x54);
                    if (link == null) return s.Err();
                    if ((link[3] & 0x02) == 0) return s.Off();
                    var b = Q(0x7C);
                    if (b == null || b[1] != 0x02) return s.Err();
                    return s.Ok(b[3] & 0x7F, charging: (b[3] & 0x80) != 0);
                },
            });

            // ---------------- Others ----------------
            defs.Add(new Def
            {
                Vid = 0x3142, UsagePage = 0xFF90, Usage = 0x0001,
                Pids = P(0x00C3, "FIFINE HT6"),
                Read = s =>
                {
                    var r = s.Ask(new byte[] { 0x55, 0x65, 0x01, 0x00 }, x => x.Length >= 4 && x[0] == 0x55 && (x[1] == 0x65 || x[1] == 0x0A || x[3] == 0x1A), 1000);
                    if (r == null) return s.Err();
                    if (r[1] == 0x0A || r[3] == 0x1A) return s.Off();
                    return s.Ok(r[2], charging: r[3] == 0x03);
                },
            });
            defs.Add(new Def
            {
                Vid = 0x3837, UsagePage = 0xFF90, Usage = 0x0001,
                Pids = P(0x6045, "MCHOSE X9"),
                Read = s =>
                {
                    var r = s.Ask(new byte[] { 0x55, 0x65, 0x01 }, x => x.Length >= 4 && x[0] == 0x55 && x[1] == 0x65 && x[3] == 0x02, 1500);
                    return r == null ? s.Err() : s.Ok(r[2]);
                },
            });
            defs.Add(new Def
            {
                Vid = 0x17EF, UsagePage = 0xFF07, Usage = 0x0222, FeatureOnly = true,
                Pids = P(0xA07D, "Lenovo Wireless VoIP Headset"),
                Read = s =>
                {
                    s.S.Flush();
                    var q = new byte[61];
                    q[0] = 0x24; q[1] = 0x01;
                    if (!s.S.SetFeature(q)) return s.Err();
                    var r = s.Receive(x => x.Length >= 8 && x[0] == 0x27 && x[1] == 0x01, 1000);
                    if (r == null) return s.Err();
                    if (r[2] != 0) return s.Off();
                    return s.Ok(r[7]);
                },
            });
            return defs;
        }

        public void Poll(PollContext ctx)
        {
            foreach (var def in Defs)
            {
                foreach (var g in ctx.Hid.Where(h => h.Vid == def.Vid && def.Pids.ContainsKey(h.Pid)).GroupBy(h => h.Pid))
                {
                    var info = Pick(def, g.ToList());
                    if (info == null) continue;
                    string name = !string.IsNullOrWhiteSpace(info.Product) && info.Product.Length > 3 ? info.Product : def.Pids[g.Key];
                    var s = new Session { Ctx = ctx, Info = info, Id = $"hs:{def.Vid:X4}:{g.Key:X4}", Name = name };
                    ctx.T($"  {name} via {info.Path}");
                    try
                    {
                        using (s.S = HidStream.Open(info))
                            ctx.Add(def.Read(s));
                    }
                    catch (Exception ex)
                    {
                        ctx.T($"  {name}: {ex.Message}");
                        ctx.Add(s.Err());
                    }
                }
            }
        }

        static HidInfo Pick(Def def, List<HidInfo> cands)
        {
            bool CanTalk(HidInfo h) => def.FeatureOnly ? h.FeatLen > 0 : h.OutLen > 0;
            if (def.UsagePage != 0)
                return cands.FirstOrDefault(h => h.UsagePage == def.UsagePage && h.Usage == def.Usage && CanTalk(h));
            var byIface = def.Interface >= 0 ? cands.Where(h => h.Interface == def.Interface || h.Interface < 0) : cands;
            return byIface.Where(CanTalk).OrderByDescending(h => h.UsagePage >= 0xFF00).FirstOrDefault();
        }

        public void Dispose() { }

        /// <summary>Logitech "Centurion" protocol (PRO X 2 / X 3 LIGHTSPEED, G522, ASTRO A20 X): the dongle
        /// relays feature requests to the headset through a bridge feature.</summary>
        static class Centurion
        {
            const byte Sw = 0x01;

            public static Reading Read(Session s)
            {
                byte[] prefix = s.Pid == 0x0AF7 ? new byte[] { 0x51 } : new byte[] { 0x50, 0x23 };
                int h = prefix.Length;

                byte[] Frame(byte[] payload)
                {
                    var f = new byte[64];
                    prefix.CopyTo(f, 0);
                    f[h] = (byte)(payload.Length + 1);
                    f[h + 1] = 0;
                    payload.CopyTo(f, h + 2);
                    return f;
                }

                bool PrefixOk(byte[] r) => r.Length > h + 2 && r.Take(h).SequenceEqual(prefix);
                byte[] PayloadOf(byte[] r) => r.Skip(h + 2).ToArray();

                // Direct request to a feature of the dongle (or of the headset in USB mode).
                byte[] Direct(byte feat, byte fn, params byte[] args)
                {
                    s.S.Flush();
                    s.Send(Frame(new[] { feat, (byte)((fn & 0xF0) | Sw) }.Concat(args).ToArray()));
                    for (int i = 0; i < 8; i++)
                    {
                        var r = s.Receive(PrefixOk, 1000);
                        if (r == null) return null;
                        var p = PayloadOf(r);
                        if (p.Length >= 2 && p[0] == feat && p[1] == ((fn & 0xF0) | Sw)) return p.Skip(2).ToArray();
                    }
                    return null;
                }

                // Request forwarded to the headset through the bridge feature.
                byte[] Bridged(byte bridge, byte subFeat, byte fn, params byte[] args)
                {
                    var sub = new[] { (byte)0x00, subFeat, (byte)((fn & 0xF0) | Sw) }.Concat(args).ToArray();
                    var payload = new[] { bridge, (byte)0x11, (byte)((sub.Length >> 8) & 0x0F), (byte)(sub.Length & 0xFF) }.Concat(sub).ToArray();
                    s.S.Flush();
                    s.Send(Frame(payload));
                    var sw = Stopwatch.StartNew();
                    while (sw.ElapsedMilliseconds < 1500)
                    {
                        var r = s.Receive(PrefixOk, 1500 - (int)sw.ElapsedMilliseconds);
                        if (r == null) return null;
                        var p = PayloadOf(r);
                        if (p.Length < 7 || p[0] != bridge) continue;
                        if ((p[1] >> 4) != 0x1) continue;
                        if ((p[1] & 0x0F) == 0x1) continue; // ack, the answer follows
                        if (p[4] != 0x00) continue;
                        if (p[5] == 0xFF) return null;      // rejected (headset off)
                        if (p[5] != subFeat) continue;
                        return p.Skip(7).ToArray();
                    }
                    return null;
                }

                if (s.Pid == 0x0B2E) // A20 X on USB: no bridge
                {
                    var idx = Direct(0x00, 0x00, 0x01, 0x04);
                    if (idx == null || idx[0] == 0) return s.Err();
                    var d = Direct(idx[0], 0x00);
                    return d == null ? s.Err() : s.Ok(d[0], charging: d[2] == 1 || d[2] == 2);
                }

                var b = Direct(0x00, 0x00, 0x00, 0x03);
                if (b == null || b[0] == 0) return s.Err();
                byte bridgeIdx = b[0];
                var fi = Bridged(bridgeIdx, 0x00, 0x00, 0x01, 0x04);
                if (fi == null || fi[0] == 0) return s.Off();
                var data = Bridged(bridgeIdx, fi[0], 0x00);
                if (data == null || data.Length < 3) return s.Off();
                return s.Ok(data[0], charging: data[2] == 1 || data[2] == 2);
            }
        }
    }
}
