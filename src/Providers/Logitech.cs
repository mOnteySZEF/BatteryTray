using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;

namespace BatteryTray
{
    // ------------------------------------------------------------------------------------------
    // Logitech HID++ 2.0: mice, keyboards and headsets on Unifying / Lightspeed / Bolt receivers,
    // on a USB cable, or over Bluetooth. Features are discovered, so no per-model tables are needed.
    // ------------------------------------------------------------------------------------------

    internal sealed class HidppException : Exception
    {
        public readonly int Code;
        public readonly bool V1;
        public readonly bool IsTimeout;
        public readonly bool IsIo;

        public HidppException(string msg, int code = 0, bool v1 = false, bool timeout = false, bool io = false) : base(msg)
        {
            Code = code; V1 = v1; IsTimeout = timeout; IsIo = io;
        }

        /// <summary>Device paired but not reachable right now (sleeping / switched off).</summary>
        public bool Unreachable => IsTimeout || (V1 && (Code == 0x09 || Code == 0x04));
    }

    internal sealed class HidppChannel : IDisposable
    {
        const byte SwId = 0x0B;
        readonly HidStream longStream, shortStream;
        readonly Action<string> trace;
        public readonly HidInfo Info;

        HidppChannel(HidInfo info, HidStream l, HidStream s, Action<string> trace)
        {
            Info = info; longStream = l; shortStream = s; this.trace = trace;
        }

        public static HidppChannel Open(HidInfo longInfo, HidInfo shortInfo, Action<string> trace)
        {
            var l = HidStream.Open(longInfo);
            HidStream s = null;
            if (shortInfo != null)
            {
                try { s = HidStream.Open(shortInfo); } catch { s = null; }
            }
            return new HidppChannel(longInfo, l, s, trace);
        }

        /// <summary>Sends a long HID++ 2.0 request and returns the 16 parameter bytes of the reply.</summary>
        public byte[] Request(byte dev, byte feat, byte func, byte[] args = null, int timeoutMs = 800)
        {
            var req = new byte[20];
            req[0] = 0x11;
            req[1] = dev;
            req[2] = feat;
            req[3] = (byte)((func << 4) | SwId);
            if (args != null) Array.Copy(args, 0, req, 4, Math.Min(args.Length, 16));

            longStream.Flush();
            shortStream?.Flush();
            trace?.Invoke("    > " + Hid.Hex(req));
            if (!longStream.Write(req, 1000)) throw new HidppException("HID write failed", io: true);

            var active = new List<HidStream> { longStream };
            if (shortStream != null) active.Add(shortStream);
            var sw = Stopwatch.StartNew();
            try
            {
                while (active.Count > 0)
                {
                    int remaining = timeoutMs - (int)sw.ElapsedMilliseconds;
                    if (remaining <= 0) break;
                    var handles = new WaitHandle[active.Count];
                    for (int i = 0; i < active.Count; i++)
                    {
                        active[i].BeginRead();
                        handles[i] = active[i].ReadEvent;
                    }
                    int idx = WaitHandle.WaitAny(handles, remaining);
                    if (idx == WaitHandle.WaitTimeout) break;
                    var stream = active[idx];
                    var d = stream.EndRead();
                    if (d == null)
                    {
                        if (stream == longStream) throw new HidppException("HID read failed", io: true);
                        active.RemoveAt(idx);
                        continue;
                    }
                    trace?.Invoke("    < " + Hid.Hex(d));
                    if (d.Length < 7 || d[1] != dev) continue;
                    if ((d[0] == 0x11 || d[0] == 0x10) && d[2] == feat && d[3] == req[3])
                    {
                        var p = new byte[16];
                        Array.Copy(d, 4, p, 0, Math.Min(16, d.Length - 4));
                        return p;
                    }
                    if (d[0] == 0x11 && d[2] == 0xFF && d[3] == feat && d[4] == req[3])
                        throw new HidppException($"HID++ 2.0 error 0x{d[5]:X2}", d[5]);
                    if (d[0] == 0x10 && d[2] == 0x8F && d[3] == feat && d[4] == req[3])
                        throw new HidppException($"HID++ 1.0 error 0x{d[5]:X2}", d[5], v1: true);
                }
            }
            finally
            {
                longStream.CancelRead();
                shortStream?.CancelRead();
            }
            throw new HidppException("no reply (timeout)", timeout: true);
        }

        public void Dispose()
        {
            longStream.Dispose();
            shortStream?.Dispose();
        }
    }

    internal sealed class LogitechProvider : IProvider
    {
        public const string SourceName = "Logitech";
        const ushort Vid = 0x046D;
        const ushort F_DEVICE_INFO = 0x0003;
        const ushort F_DEVICE_NAME = 0x0005;
        const ushort F_BATTERY_STATUS = 0x1000;
        const ushort F_BATTERY_VOLTAGE = 0x1001;
        const ushort F_UNIFIED_BATTERY = 0x1004;
        const ushort F_ADC_MEASUREMENT = 0x1F20; // headsets (G533/G733/G935/PRO X ...)
        static readonly ushort[] BatteryFeatures = { F_UNIFIED_BATTERY, F_BATTERY_STATUS, F_BATTERY_VOLTAGE, F_ADC_MEASUREMENT };

        public string Name => "Logitech HID++";
        public IEnumerable<ushort> Vids => new[] { Vid };

        sealed class Dev
        {
            public byte Index;
            public string Id, Name;
            public DeviceKind Kind;
            public byte BattIdx;
            public ushort BattFeat;
            public int UnifiedCaps = -1;
        }

        sealed class Slot
        {
            public byte Index;
            public DateTime Next;
        }

        sealed class Channel : IDisposable
        {
            public HidppChannel Ch;
            public HidInfo Info;
            public bool Broken;
            public readonly List<Dev> Devs = new List<Dev>();
            public readonly List<Slot> Pending = new List<Slot>();
            public void Dispose() => Ch?.Dispose();
        }

        readonly List<Channel> channels = new List<Channel>();
        bool needRebuild = true;

        static bool IsLong(HidInfo h) => h.InLen >= 20 && h.OutLen >= 20 &&
            ((h.UsagePage == 0xFF00 && h.Usage == 0x0002) || (h.UsagePage == 0xFF43 && h.Usage == 0x0202)
             // some headsets (G535) put the 20-byte HID++ report into another collection
             || (h.InLen == 20 && h.OutLen == 20 && (h.UsagePage == 0x000C || h.UsagePage >= 0xFF00)));

        static bool IsShort(HidInfo h) => h.InLen >= 7 && h.InLen < 20 &&
            ((h.UsagePage == 0xFF00 && h.Usage == 0x0001) || (h.UsagePage == 0xFF43 && h.Usage == 0x0201));

        public void Poll(PollContext ctx)
        {
            if (needRebuild || ctx.HidChanged || channels.Any(c => c.Broken)) Rebuild(ctx);
            foreach (var c in channels)
            {
                foreach (var s in c.Pending.ToList())
                {
                    if (c.Broken) break;
                    if (DateTime.UtcNow >= s.Next) TryDiscover(ctx, c, s);
                }
                foreach (var d in c.Devs)
                {
                    if (c.Broken) break;
                    var r = ReadDevice(ctx, c, d);
                    if (d.Index == 0xFF) r.ContainerId = c.Info.ContainerId; // direct (cable / Bluetooth) device
                    ctx.Add(r);
                }
            }
        }

        void Rebuild(PollContext ctx)
        {
            Close();
            needRebuild = false;
            var all = ctx.Hid.Where(h => h.Vid == Vid).ToList();
            foreach (var li in all.Where(IsLong))
            {
                var si = all.FirstOrDefault(d => IsShort(d) && d.InterfaceKey == li.InterfaceKey);
                ctx.T($"  HID++ channel: {li.Product} PID={li.Pid:X4} long={li.Path} short={(si != null ? "yes" : "-")}");
                HidppChannel ch;
                try { ch = HidppChannel.Open(li, si, ctx.Trace); }
                catch (Exception ex) { ctx.T("  open failed: " + ex.Message); continue; }
                var c = new Channel { Ch = ch, Info = li };
                channels.Add(c);

                // 0xFF answers on a device connected directly (cable / Bluetooth); a receiver answers
                // it with a HID++ 1.0 error and has its devices on indexes 1..6.
                var direct = new Slot { Index = 0xFF };
                bool receiver = (li.Product ?? "").IndexOf("receiver", StringComparison.OrdinalIgnoreCase) >= 0;
                try
                {
                    ch.Request(0xFF, 0x00, 1, new byte[] { 0, 0, 0x5A }, 500); // root ping
                    if (!TryDiscover(ctx, c, direct) && !c.Pending.Contains(direct)) c.Pending.Add(direct);
                }
                catch (HidppException ex)
                {
                    ctx.T("    0xFF: " + ex.Message);
                    if (ex.IsIo) { c.Broken = true; continue; }
                    if (ex.V1) receiver = true;
                    else if (!receiver) { direct.Next = DateTime.UtcNow.AddSeconds(60); c.Pending.Add(direct); }
                }
                if (receiver)
                    for (byte i = 1; i <= 6; i++) c.Pending.Add(new Slot { Index = i });
            }
        }

        /// <summary>Looks for a battery feature on one device index. Returns true when the device was added.</summary>
        bool TryDiscover(PollContext ctx, Channel c, Slot slot)
        {
            byte idx = slot.Index;
            ctx.T($"  probe index 0x{idx:X2}");
            try
            {
                byte bi = 0;
                ushort bf = 0;
                foreach (var f in BatteryFeatures)
                {
                    var p = c.Ch.Request(idx, 0x00, 0, new[] { (byte)(f >> 8), (byte)f }, 500);
                    ctx.T($"    feature 0x{f:X4} -> index {p[0]}");
                    if (p[0] != 0) { bi = p[0]; bf = f; break; }
                }
                if (bi == 0)
                {
                    slot.Next = DateTime.UtcNow.AddMinutes(10); // a device without a battery
                    if (!c.Pending.Contains(slot)) c.Pending.Add(slot);
                    return false;
                }

                var d = new Dev { Index = idx, BattIdx = bi, BattFeat = bf };
                byte nameIdx = FeatureIndex(c, idx, F_DEVICE_NAME);
                d.Name = (nameIdx != 0 ? TryGetName(ctx, c, idx, nameIdx) : null)
                         ?? (string.IsNullOrWhiteSpace(c.Info.Product) || idx != 0xFF ? "Logitech" : c.Info.Product);
                d.Kind = (nameIdx != 0 ? TryGetKind(c, idx, nameIdx) : null)
                         ?? (bf == F_ADC_MEASUREMENT ? DeviceKind.Headset : Util.GuessKind(d.Name, DeviceKind.Mouse));
                string unit = TryGetUnitId(c, idx);
                d.Id = unit != null ? "logi:" + unit : $"logi:{c.Info.Pid:X4}:{idx:X2}";
                if (bf == F_UNIFIED_BATTERY)
                {
                    try { d.UnifiedCaps = c.Ch.Request(idx, bi, 0)[1]; }
                    catch (HidppException) { d.UnifiedCaps = -1; }
                }
                ctx.T($"  found '{d.Name}' {d.Kind} id={d.Id} battery=0x{bf:X4}@{bi} caps={d.UnifiedCaps}");
                c.Devs.Add(d);
                c.Pending.Remove(slot);
                return true;
            }
            catch (HidppException ex)
            {
                ctx.T("    " + ex.Message);
                if (ex.IsIo) c.Broken = true;
                else if (ex.V1 && (ex.Code == 0x09 || ex.Code == 0x04))                                        // paired, asleep: retry every poll
                {
                    slot.Next = DateTime.UtcNow;
                    ctx.WantsFastPoll = true;
                }
                else if (ex.IsTimeout) slot.Next = DateTime.UtcNow.AddSeconds(60);
                else slot.Next = DateTime.UtcNow.AddMinutes(5);                                               // empty slot / not HID++ 2.0
                if (!c.Broken && !c.Pending.Contains(slot)) c.Pending.Add(slot);
                return false;
            }
        }

        static byte FeatureIndex(Channel c, byte idx, ushort feature)
        {
            try { return c.Ch.Request(idx, 0x00, 0, new[] { (byte)(feature >> 8), (byte)feature }, 500)[0]; }
            catch (HidppException ex) when (!ex.IsIo) { return 0; }
        }

        static string TryGetName(PollContext ctx, Channel c, byte idx, byte ni)
        {
            try
            {
                int len = c.Ch.Request(idx, ni, 0)[0];
                if (len <= 0 || len > 64) return null;
                var sb = new StringBuilder();
                while (sb.Length < len)
                {
                    var chunk = c.Ch.Request(idx, ni, 1, new[] { (byte)sb.Length });
                    int before = sb.Length;
                    for (int i = 0; i < 16 && sb.Length < len; i++)
                    {
                        if (chunk[i] == 0) { len = sb.Length; break; }
                        sb.Append((char)chunk[i]);
                    }
                    if (sb.Length == before) break;
                }
                var s = sb.ToString().Trim();
                return s.Length > 0 ? s : null;
            }
            catch (HidppException ex) when (!ex.IsIo)
            {
                ctx.T("    name: " + ex.Message);
                return null;
            }
        }

        /// <summary>DEVICE_NAME getDeviceType: 0 keyboard, 1 remote, 2 numpad, 3 mouse, 4 trackpad, 5 trackball,
        /// 6 presenter, 7 receiver, 8 headset, 9 webcam, 10 steering wheel, 11 joystick, 12 gamepad ...</summary>
        static DeviceKind? TryGetKind(Channel c, byte idx, byte ni)
        {
            try
            {
                switch (c.Ch.Request(idx, ni, 2)[0])
                {
                    case 0: case 2: return DeviceKind.Keyboard;
                    case 3: case 4: case 5: return DeviceKind.Mouse;
                    case 8: return DeviceKind.Headset;
                    case 10: case 11: case 12: return DeviceKind.Gamepad;
                    default: return DeviceKind.Other;
                }
            }
            catch (HidppException ex) when (!ex.IsIo) { return null; }
        }

        /// <summary>DEVICE_INFORMATION unit id: identical whether the device is on its receiver or on a cable.</summary>
        static string TryGetUnitId(Channel c, byte idx)
        {
            byte fi = FeatureIndex(c, idx, F_DEVICE_INFO);
            if (fi == 0) return null;
            try
            {
                var p = c.Ch.Request(idx, fi, 0);
                if (p[1] == 0 && p[2] == 0 && p[3] == 0 && p[4] == 0) return null;
                return $"{p[1]:X2}{p[2]:X2}{p[3]:X2}{p[4]:X2}";
            }
            catch (HidppException ex) when (!ex.IsIo) { return null; }
        }

        Reading ReadDevice(PollContext ctx, Channel c, Dev d)
        {
            try
            {
                return ReadBattery(ctx, c, d);
            }
            catch (HidppException ex)
            {
                ctx.T($"  {d.Name}: {ex.Message}");
                if (ex.IsIo)
                {
                    c.Broken = true;
                    return Reading.Offline(SourceName, d.Id, d.Name, d.Kind, L.NotConnected);
                }
                if (ex.Unreachable) return Reading.Offline(SourceName, d.Id, d.Name, d.Kind);
                return Reading.Error(SourceName, d.Id, d.Name, d.Kind, L.ReadError);
            }
        }

        static Reading ReadBattery(PollContext ctx, Channel c, Dev d)
        {
            int level;
            bool charging = false, full = false, approx = false;
            switch (d.BattFeat)
            {
                case F_UNIFIED_BATTERY:
                {
                    var p = c.Ch.Request(d.Index, d.BattIdx, 1);
                    int soc = p[0], flags = p[1], st = p[2];
                    bool socSupported = d.UnifiedCaps < 0 ? soc > 0 : (d.UnifiedCaps & 0x02) != 0;
                    level = socSupported ? soc
                        : (flags & 8) != 0 ? 100
                        : (flags & 4) != 0 ? 50
                        : (flags & 2) != 0 ? 20
                        : (flags & 1) != 0 ? 5 : soc;
                    approx = !socSupported;
                    charging = st == 1 || st == 2;
                    full = st == 3;
                    ctx.T($"  UNIFIED_BATTERY soc={soc} flags=0x{flags:X2} status={st}");
                    break;
                }
                case F_BATTERY_STATUS:
                {
                    var p = c.Ch.Request(d.Index, d.BattIdx, 0);
                    level = p[0];
                    int st = p[2];
                    charging = st == 1 || st == 2 || st == 4;
                    full = st == 3;
                    ctx.T($"  BATTERY_STATUS level={p[0]} next={p[1]} status={st}");
                    break;
                }
                case F_BATTERY_VOLTAGE:
                {
                    var p = c.Ch.Request(d.Index, d.BattIdx, 0);
                    int mv = (p[0] << 8) | p[1];
                    int flags = p[2];
                    level = VoltageToPercent(mv);
                    if ((flags & 0x80) != 0)
                    {
                        charging = true;
                        if ((flags & 0x03) == 1) { full = true; charging = false; }
                    }
                    ctx.T($"  BATTERY_VOLTAGE {mv} mV flags=0x{flags:X2} -> {level}%");
                    break;
                }
                default: // ADC_MEASUREMENT
                {
                    var p = c.Ch.Request(d.Index, d.BattIdx, 0);
                    int mv = (p[0] << 8) | p[1];
                    int flags = p[2];
                    ctx.T($"  ADC_MEASUREMENT {mv} mV flags=0x{flags:X2}");
                    if ((flags & 0x01) == 0) return Reading.Offline(SourceName, d.Id, d.Name, d.Kind);
                    level = VoltageToPercent(mv);
                    charging = (flags & 0x02) != 0;
                    break;
                }
            }
            var r = Reading.Ok(SourceName, d.Id, d.Name, d.Kind, level, charging, full);
            r.Approximate = approx;
            return r;
        }

        static readonly int[,] VoltageTable =
        {
            { 4186, 100 }, { 4067, 90 }, { 3989, 80 }, { 3922, 70 }, { 3859, 60 }, { 3811, 50 },
            { 3778, 40 }, { 3751, 30 }, { 3717, 20 }, { 3671, 10 }, { 3646, 5 }, { 3579, 2 }, { 3500, 0 },
        };

        static int VoltageToPercent(int mv)
        {
            if (mv >= VoltageTable[0, 0]) return 100;
            for (int i = 1; i < VoltageTable.GetLength(0); i++)
            {
                int v1 = VoltageTable[i, 0], p1 = VoltageTable[i, 1];
                if (mv >= v1)
                {
                    int v0 = VoltageTable[i - 1, 0], p0 = VoltageTable[i - 1, 1];
                    return p1 + (p0 - p1) * (mv - v1) / (v0 - v1);
                }
            }
            return 0;
        }

        void Close()
        {
            foreach (var c in channels) c.Dispose();
            channels.Clear();
        }

        public void Dispose() => Close();
    }
}
