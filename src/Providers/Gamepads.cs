using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace BatteryTray
{
    // ------------------------------------------------------------------------------------------
    // Sony DualSense / DualShock 4: battery is part of every input report (USB or Bluetooth).
    // Layout as in the Linux hid-playstation driver.
    // ------------------------------------------------------------------------------------------

    internal sealed class SonyProvider : IProvider
    {
        public const string SourceName = "Sony";
        const ushort Vid = 0x054C;
        static readonly Dictionary<ushort, string> DualSense = new Dictionary<ushort, string>
        {
            { 0x0CE6, "DualSense" }, { 0x0DF2, "DualSense Edge" },
        };
        static readonly Dictionary<ushort, string> DualShock4 = new Dictionary<ushort, string>
        {
            { 0x05C4, "DualShock 4" }, { 0x09CC, "DualShock 4" }, { 0x0BA0, "DualShock 4" },
        };

        public string Name => "Sony controllers";
        public IEnumerable<ushort> Vids => new[] { Vid };

        public void Poll(PollContext ctx)
        {
            foreach (var h in ctx.Hid.Where(h => h.Vid == Vid && h.UsagePage == 0x0001 && h.Usage == 0x0005))
            {
                bool ds = DualSense.TryGetValue(h.Pid, out string name);
                if (!ds && !DualShock4.TryGetValue(h.Pid, out name)) continue;
                string id = "sony:" + (h.ContainerId != Guid.Empty ? h.ContainerId.ToString() : h.InterfaceKey);
                try
                {
                    var r = ReadOne(ctx, h, ds, name, id);
                    if (r != null)
                    {
                        r.ContainerId = h.ContainerId;
                        ctx.Add(r);
                    }
                }
                catch (Exception ex)
                {
                    ctx.T($"  {name}: {ex.Message}");
                    ctx.Add(Reading.Error(SourceName, id, name, DeviceKind.Gamepad, L.ReadError));
                }
            }
        }

        static Reading ReadOne(PollContext ctx, HidInfo h, bool ds, string name, string id)
        {
            using (var s = HidStream.Open(h))
            {
                bool switched = false;
                var sw = Stopwatch.StartNew();
                s.Flush();
                while (sw.ElapsedMilliseconds < 1000)
                {
                    var d = s.Read(300);
                    if (d == null) break;
                    int st = -1, dongleOff = 0;
                    if (ds)
                    {
                        if (d[0] == 0x01 && d.Length >= 64) st = d[53];
                        else if (d[0] == 0x31 && d.Length >= 78) st = d[54];
                    }
                    else
                    {
                        if (d[0] == 0x01 && d.Length >= 64) { st = d[30]; dongleOff = d[31] & 0x04; }
                        else if (d[0] == 0x11 && d.Length >= 78) st = d[32];
                    }
                    if (st < 0)
                    {
                        // Bluetooth starts in a reduced report mode; reading the calibration feature
                        // report switches it to full reports (what games do too).
                        if (!switched && h.IsBluetooth)
                        {
                            switched = true;
                            s.GetFeature(0x05);
                            s.Flush();
                        }
                        continue;
                    }
                    ctx.T($"  {name} report 0x{d[0]:X2} status=0x{st:X2}");
                    if (h.Pid == 0x0BA0 && dongleOff != 0) return Reading.Offline(SourceName, id, name, DeviceKind.Gamepad, L.NotConnected);
                    return ds ? ParseDualSense(st, id, name) : ParseDualShock4(st, id, name);
                }
                return null;
            }
        }

        static Reading ParseDualSense(int st, string id, string name)
        {
            int cap = st & 0x0F, cs = st >> 4;
            switch (cs)
            {
                case 0x0: return Reading.Ok(SourceName, id, name, DeviceKind.Gamepad, Math.Min(cap * 10 + 5, 100));
                case 0x1: return Reading.Ok(SourceName, id, name, DeviceKind.Gamepad, Math.Min(cap * 10 + 5, 100), charging: true);
                case 0x2: return Reading.Ok(SourceName, id, name, DeviceKind.Gamepad, 100, full: true);
                default: return Reading.Error(SourceName, id, name, DeviceKind.Gamepad, L.ReadError);
            }
        }

        static Reading ParseDualShock4(int st, string id, string name)
        {
            int cap = st & 0x0F;
            bool cable = (st & 0x10) != 0;
            if (cable)
                return cap < 10
                    ? Reading.Ok(SourceName, id, name, DeviceKind.Gamepad, cap * 10 + 5, charging: true)
                    : Reading.Ok(SourceName, id, name, DeviceKind.Gamepad, 100, full: true);
            return Reading.Ok(SourceName, id, name, DeviceKind.Gamepad, cap < 10 ? cap * 10 + 5 : 100);
        }

        public void Dispose() { }
    }

    // ------------------------------------------------------------------------------------------
    // Xbox controllers (and anything else on XInput): only 4 battery steps are available.
    // ------------------------------------------------------------------------------------------

    internal sealed class XInputProvider : IProvider
    {
        public const string SourceName = "XInput";

        [StructLayout(LayoutKind.Sequential)]
        struct XINPUT_BATTERY_INFORMATION
        {
            public byte BatteryType;
            public byte BatteryLevel;
        }

        [DllImport("xinput1_4.dll")]
        static extern int XInputGetBatteryInformation(int userIndex, byte devType, out XINPUT_BATTERY_INFORMATION info);

        public string Name => "XInput controllers";
        public IEnumerable<ushort> Vids => new ushort[0];
        bool unavailable;

        public void Poll(PollContext ctx)
        {
            if (unavailable) return;
            for (int i = 0; i < 4; i++)
            {
                XINPUT_BATTERY_INFORMATION b;
                try
                {
                    if (XInputGetBatteryInformation(i, 0 /* BATTERY_DEVTYPE_GAMEPAD */, out b) != 0) continue;
                }
                catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
                {
                    unavailable = true;
                    return;
                }
                ctx.T($"  XInput #{i}: type={b.BatteryType} level={b.BatteryLevel}");
                // 0 disconnected, 1 wired (no battery), 0xFF unknown
                if (b.BatteryType != 2 && b.BatteryType != 3) continue;
                int level = b.BatteryLevel == 0 ? 5 : b.BatteryLevel == 1 ? 30 : b.BatteryLevel == 2 ? 65 : 100;
                var r = Reading.Ok(SourceName, "xinput:" + i, "Xbox Controller " + (i + 1), DeviceKind.Gamepad, level);
                r.Approximate = true;
                ctx.Add(r);
            }
        }

        public void Dispose() { }
    }
}
