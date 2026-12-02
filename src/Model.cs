using System;
using System.Collections.Generic;

namespace BatteryTray
{
    internal enum DeviceKind { Mouse, Keyboard, Headset, Gamepad, Other }

    internal enum DevStatus { Ok, Offline, Error }

    /// <summary>One battery reading of one device, produced by a provider on every poll.</summary>
    internal sealed class Reading
    {
        /// <summary>Stable key, used for the tray slot and for settings (e.g. hidden icons).</summary>
        public string Id;
        public string Name;
        public DeviceKind Kind;
        public DevStatus Status;
        public int Level;
        public bool Charging, Full;
        /// <summary>The device only reports a few steps (e.g. 0/25/50/75/100) instead of exact %.</summary>
        public bool Approximate;
        /// <summary>Why the reading is not Ok (shown in the tooltip).</summary>
        public string Message;
        public string Source;
        /// <summary>Physical-device grouping from Windows, used to drop duplicates between providers.</summary>
        public Guid ContainerId;

        public static Reading Ok(string source, string id, string name, DeviceKind kind, int level, bool charging = false, bool full = false) =>
            new Reading
            {
                Source = source, Id = id, Name = name, Kind = kind, Status = DevStatus.Ok,
                Level = Util.Clamp(level, 0, 100), Charging = charging, Full = full,
            };

        public static Reading Offline(string source, string id, string name, DeviceKind kind, string message = null) =>
            new Reading { Source = source, Id = id, Name = name, Kind = kind, Status = DevStatus.Offline, Message = message ?? L.Asleep };

        public static Reading Error(string source, string id, string name, DeviceKind kind, string message) =>
            new Reading { Source = source, Id = id, Name = name, Kind = kind, Status = DevStatus.Error, Message = message };

        public override string ToString() =>
            $"[{Source}] {Id} '{Name}' {Kind}: {Status}" +
            (Status == DevStatus.Ok ? $" {Level}%{(Approximate ? " (approx)" : "")}{(Charging ? " charging" : "")}{(Full ? " full" : "")}" : $" ({Message})");
    }

    internal sealed class PollContext
    {
        /// <summary>HID collections of every vendor some provider asked for.</summary>
        public List<HidInfo> Hid = new List<HidInfo>();
        /// <summary>The set of HID collections changed since the previous poll: providers should re-discover.</summary>
        public bool HidChanged;
        public Action<string> Trace;
        public readonly List<Reading> Results = new List<Reading>();
        /// <summary>A provider knows of a device that is paired but asleep and not identified yet: poll more often.</summary>
        public bool WantsFastPoll;

        public void Add(Reading r) => Results.Add(r);
        public void T(string s) => Trace?.Invoke(s);
    }

    /// <summary>Reads the batteries of one family of devices. Keeps its own state (open handles, discovered devices).</summary>
    internal interface IProvider : IDisposable
    {
        string Name { get; }
        /// <summary>USB/Bluetooth vendor ids whose HID collections the provider needs in <see cref="PollContext.Hid"/>.</summary>
        IEnumerable<ushort> Vids { get; }
        void Poll(PollContext ctx);
    }

    internal static class Util
    {
        public static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        /// <summary>Guesses the device type from its name (used when the protocol does not say).</summary>
        public static DeviceKind GuessKind(string name, DeviceKind fallback = DeviceKind.Other)
        {
            if (string.IsNullOrEmpty(name)) return fallback;
            string n = name.ToLowerInvariant();
            bool Has(params string[] words)
            {
                foreach (var w in words) if (n.Contains(w)) return true;
                return false;
            }
            if (Has("controller", "gamepad", "dualsense", "dualshock", "joy-con", "xbox", "joystick")) return DeviceKind.Gamepad;
            if (Has("headset", "headphone", "earbud", "buds", "airpods", "arctis", "cloud", "void", "hands-free", "audio")) return DeviceKind.Headset;
            if (Has("keyboard", "klawiatura", "keys", "tastatur")) return DeviceKind.Keyboard;
            if (Has("mouse", "mysz", "trackball", "maus", "souris", "viper", "deathadder", "basilisk")) return DeviceKind.Mouse;
            return fallback;
        }
    }
}
