using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace BatteryTray
{
    // ------------------------------------------------------------------------------------------
    // Any Bluetooth device whose battery Windows already knows (the % shown in
    // Settings > Bluetooth & devices): headphones, mice, keyboards, controllers ...
    // ------------------------------------------------------------------------------------------

    internal sealed class BluetoothProvider : IProvider
    {
        public const string SourceName = "Bluetooth";

        public string Name => "Bluetooth (Windows)";
        public IEnumerable<ushort> Vids => new ushort[0];

        sealed class Found
        {
            public Guid Container;
            public string Name, Instance;
            public int Level;
            public int? Connected;
        }

        public void Poll(PollContext ctx)
        {
            var classes = new Dictionary<Guid, HashSet<string>>();
            var found = new List<Found>();
            IntPtr set = Native.SetupDiGetClassDevsW(IntPtr.Zero, null, IntPtr.Zero, Native.DIGCF_ALLCLASSES | Native.DIGCF_PRESENT);
            if (set == Native.INVALID_HANDLE_VALUE) return;
            try
            {
                for (int i = 0; ; i++)
                {
                    var dev = new Native.SP_DEVINFO_DATA { cbSize = Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA)) };
                    if (!Native.SetupDiEnumDeviceInfo(set, i, ref dev)) break;
                    var container = DevProps.GetGuid(set, ref dev, Native.DEVPKEY_Device_ContainerId);
                    string cls = DevProps.GetString(set, ref dev, Native.DEVPKEY_Device_Class);
                    if (container != Guid.Empty && cls != null)
                    {
                        if (!classes.TryGetValue(container, out var hs)) classes[container] = hs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        hs.Add(cls);
                    }
                    int? level = DevProps.GetByte(set, ref dev, Native.DEVPKEY_Bluetooth_Battery);
                    if (level == null || level > 100) continue;
                    found.Add(new Found
                    {
                        Container = container,
                        Level = level.Value,
                        Name = DevProps.GetString(set, ref dev, Native.DEVPKEY_Device_FriendlyName)
                               ?? DevProps.GetString(set, ref dev, Native.DEVPKEY_Device_DeviceDesc) ?? "Bluetooth",
                        Instance = DevProps.GetString(set, ref dev, Native.DEVPKEY_Device_InstanceId),
                        Connected = DevProps.GetByte(set, ref dev, Native.DEVPKEY_Bluetooth_IsConnected),
                    });
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(set);
            }

            var seen = new HashSet<string>();
            foreach (var f in found)
            {
                string id = "bt:" + (f.Container != Guid.Empty ? f.Container.ToString() : f.Instance);
                if (!seen.Add(id)) continue; // one reading per physical device
                classes.TryGetValue(f.Container, out var cls);
                var kind = Util.GuessKind(f.Name);
                if (kind == DeviceKind.Other && cls != null)
                {
                    if (cls.Contains("Mouse")) kind = DeviceKind.Mouse;
                    else if (cls.Contains("AudioEndpoint") || cls.Contains("MEDIA")) kind = DeviceKind.Headset;
                    else if (cls.Contains("Keyboard")) kind = DeviceKind.Keyboard;
                    else if (cls.Contains("XnaComposite") || cls.Contains("XboxComposite")) kind = DeviceKind.Gamepad;
                }
                ctx.T($"  {f.Name}: {f.Level}% connected={f.Connected?.ToString() ?? "?"} classes={(cls != null ? string.Join(",", cls) : "-")} {f.Instance}");
                Reading r = f.Connected == 0
                    ? Reading.Offline(SourceName, id, f.Name, kind, L.NotConnected)
                    : Reading.Ok(SourceName, id, f.Name, kind, f.Level);
                r.ContainerId = f.Container;
                ctx.Add(r);
            }
        }

        public void Dispose() { }
    }
}
