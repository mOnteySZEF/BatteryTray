using System;
using System.Collections.Generic;
using System.Linq;

namespace BatteryTray
{
    /// <summary>Runs every provider once per poll and merges their readings.</summary>
    internal sealed class Poller : IDisposable
    {
        readonly List<IProvider> providers;
        readonly HashSet<ushort> vids;
        HashSet<string> lastPaths;
        List<HidInfo> lastHid;

        /// <summary>The last poll saw a paired device that is asleep and not identified yet.</summary>
        public bool WantsFastPoll { get; private set; }

        public Poller()
        {
            providers = new List<IProvider>
            {
                new LogitechProvider(),
                new HeadsetProvider(),
                new RazerProvider(),
                new SonyProvider(),
                new XInputProvider(),
                new BluetoothProvider(), // last: only fills in devices nobody else reads
            };
            vids = new HashSet<ushort>(providers.SelectMany(p => p.Vids));
        }

        /// <param name="rescan">Enumerate HID devices again (after a device change, or now and then).</param>
        public List<Reading> Poll(bool rescan = true, Action<string> trace = null)
        {
            var ctx = new PollContext { Trace = trace };
            if (rescan || lastHid == null)
            {
                try
                {
                    ctx.Hid = Hid.Enumerate(v => vids.Contains(v));
                }
                catch (Exception ex)
                {
                    ctx.T("HID enumeration failed: " + ex.Message);
                }
                var paths = new HashSet<string>(ctx.Hid.Select(h => h.Path), StringComparer.OrdinalIgnoreCase);
                ctx.HidChanged = lastPaths == null || !paths.SetEquals(lastPaths);
                lastPaths = paths;
                lastHid = ctx.Hid;
            }
            else
            {
                ctx.Hid = lastHid;
            }
            if (trace != null)
                foreach (var h in ctx.Hid) ctx.T("  HID " + h);

            foreach (var p in providers)
            {
                int before = ctx.Results.Count;
                ctx.T($"=== {p.Name} ===");
                try
                {
                    p.Poll(ctx);
                }
                catch (Exception ex)
                {
                    ctx.T($"{p.Name} failed: {ex}");
                    Log.Write($"{p.Name} failed: {ex.Message}");
                }
                foreach (var r in ctx.Results.Skip(before)) ctx.T("  -> " + r);
            }
            WantsFastPoll = ctx.WantsFastPoll;
            return Merge(ctx.Results);
        }

        /// <summary>Drops duplicates: same id (e.g. mouse on cable and on its receiver), or a Bluetooth
        /// reading of a device another provider already reads directly.</summary>
        static List<Reading> Merge(List<Reading> all)
        {
            int Rank(Reading r) => r.Status == DevStatus.Ok ? 0 : r.Status == DevStatus.Offline ? 1 : 2;
            var byId = all.GroupBy(r => r.Id).Select(g => g.OrderBy(Rank).First()).ToList();

            var direct = new HashSet<Guid>(byId.Where(r => r.Source != BluetoothProvider.SourceName && r.ContainerId != Guid.Empty)
                                               .Select(r => r.ContainerId));
            byId.RemoveAll(r => r.Source == BluetoothProvider.SourceName && direct.Contains(r.ContainerId));

            // Xbox controllers over Bluetooth report an exact % to Windows; XInput only knows 4 steps.
            if (byId.Any(r => r.Source == BluetoothProvider.SourceName && r.Kind == DeviceKind.Gamepad
                              && (r.Name ?? "").IndexOf("xbox", StringComparison.OrdinalIgnoreCase) >= 0))
                byId.RemoveAll(r => r.Source == XInputProvider.SourceName);
            return byId;
        }

        public void Dispose()
        {
            foreach (var p in providers)
            {
                try { p.Dispose(); } catch { }
            }
        }
    }
}
