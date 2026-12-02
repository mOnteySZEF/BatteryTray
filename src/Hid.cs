using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace BatteryTray
{
    internal static class Native
    {
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 0x1;
        public const uint FILE_SHARE_WRITE = 0x2;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        public const int ERROR_IO_PENDING = 997;
        public const int DIGCF_PRESENT = 0x2;
        public const int DIGCF_DEVICEINTERFACE = 0x10;
        public const int HIDP_STATUS_SUCCESS = 0x00110000;
        public static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVINFO_DATA
        {
            public int cbSize;
            public Guid ClassGuid;
            public int DevInst;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DEVPROPKEY
        {
            public Guid fmtid;
            public int pid;
            public DEVPROPKEY(string guid, int pid) { fmtid = new Guid(guid); this.pid = pid; }
        }

        public const int DIGCF_ALLCLASSES = 0x4;
        public static readonly DEVPROPKEY DEVPKEY_Device_ContainerId = new DEVPROPKEY("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);
        public static readonly DEVPROPKEY DEVPKEY_Device_FriendlyName = new DEVPROPKEY("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
        public static readonly DEVPROPKEY DEVPKEY_Device_DeviceDesc = new DEVPROPKEY("a45c254e-df1c-4efd-8020-67d146a850e0", 2);
        public static readonly DEVPROPKEY DEVPKEY_Device_Class = new DEVPROPKEY("a45c254e-df1c-4efd-8020-67d146a850e0", 9);
        public static readonly DEVPROPKEY DEVPKEY_Device_InstanceId = new DEVPROPKEY("78c34fc8-104a-4aca-9ea4-524d52996e57", 256);
        /// <summary>Battery % Windows shows in Settings for Bluetooth devices (DEVPROP_TYPE_BYTE).</summary>
        public static readonly DEVPROPKEY DEVPKEY_Bluetooth_Battery = new DEVPROPKEY("104ea319-6ee2-4701-bd47-8ddbf425bbe5", 2);
        /// <summary>Bluetooth "connected" flag (DEVPROP_TYPE_BOOLEAN).</summary>
        public static readonly DEVPROPKEY DEVPKEY_Bluetooth_IsConnected = new DEVPROPKEY("83da6326-97a6-4088-9453-a1923f573b29", 15);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr SetupDiGetClassDevsW(IntPtr classGuid, string enumerator, IntPtr hwndParent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, int memberIndex, ref SP_DEVINFO_DATA deviceInfoData);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool SetupDiGetDevicePropertyW(IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, ref DEVPROPKEY propertyKey,
            out int propertyType, byte[] propertyBuffer, int propertyBufferSize, out int requiredSize, int flags);

        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buffer, int length);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buffer, int length);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetInputReport(SafeFileHandle h, byte[] buffer, int length);

        [DllImport("hid.dll")] public static extern void HidD_GetHidGuid(out Guid hidGuid);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES attributes);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr preparsedData);
        [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr preparsedData);
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS caps);
        [DllImport("hid.dll")] public static extern bool HidD_FlushQueue(SafeFileHandle h);
        [DllImport("hid.dll")] public static extern bool HidD_GetProductString(SafeFileHandle h, byte[] buffer, int bufferLength);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, int memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr detail, int detailSize, out int requiredSize, ref SP_DEVINFO_DATA deviceInfoData);
        [DllImport("setupapi.dll")] public static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool ReadFile(SafeFileHandle h, IntPtr buffer, int toRead, IntPtr read, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool WriteFile(SafeFileHandle h, IntPtr buffer, int toWrite, IntPtr written, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr overlapped, out int transferred, bool wait);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool CancelIoEx(SafeFileHandle h, IntPtr overlapped);

        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr hIcon);
    }

    /// <summary>One HID top-level collection (on Windows every collection has its own device path).</summary>
    internal sealed class HidInfo
    {
        public string Path;
        public ushort Vid, Pid;
        public ushort UsagePage, Usage;
        public int InLen, OutLen, FeatLen;
        public string Product = "";
        /// <summary>Groups every devnode of one physical device (also its Bluetooth node).</summary>
        public Guid ContainerId;

        public int Interface
        {
            get
            {
                var m = Regex.Match(Path, @"mi_([0-9a-f]{2})", RegexOptions.IgnoreCase);
                return m.Success ? Convert.ToInt32(m.Groups[1].Value, 16) : -1;
            }
        }

        /// <summary>Same value for all collections (col01, col02...) of one USB interface.</summary>
        public string InterfaceKey
        {
            get
            {
                var p = Path.ToLowerInvariant();
                p = Regex.Replace(p, @"&col[0-9a-f]{2}", "");
                p = Regex.Replace(p, @"&[0-9a-f]{4}#\{", "#{");
                return p;
            }
        }

        /// <summary>Connected over Bluetooth (classic HID profile or HID over GATT).</summary>
        public bool IsBluetooth
        {
            get
            {
                var p = Path.ToLowerInvariant();
                return p.Contains("{00001124-0000-1000-8000-00805f9b34fb}") || p.Contains("{00001812-0000-1000-8000-00805f9b34fb}");
            }
        }

        public override string ToString() =>
            $"VID={Vid:X4} PID={Pid:X4} MI={Interface} UsagePage={UsagePage:X4} Usage={Usage:X4} in={InLen} out={OutLen} feat={FeatLen} '{Product}' {Path}";
    }

    /// <summary>Reads device properties (SetupAPI unified property model).</summary>
    internal static class DevProps
    {
        public static byte[] Get(IntPtr set, ref Native.SP_DEVINFO_DATA dev, Native.DEVPROPKEY key, out int type)
        {
            var buf = new byte[512];
            if (!Native.SetupDiGetDevicePropertyW(set, ref dev, ref key, out type, buf, buf.Length, out int req, 0))
            {
                if (req <= buf.Length || req > 65536) return null;
                buf = new byte[req];
                if (!Native.SetupDiGetDevicePropertyW(set, ref dev, ref key, out type, buf, buf.Length, out req, 0)) return null;
            }
            var r = new byte[Math.Min(req, buf.Length)];
            Array.Copy(buf, r, r.Length);
            return r;
        }

        public static Guid GetGuid(IntPtr set, ref Native.SP_DEVINFO_DATA dev, Native.DEVPROPKEY key)
        {
            var b = Get(set, ref dev, key, out int type);
            return b != null && b.Length >= 16 && type == 0x0D ? new Guid(b.Take16()) : Guid.Empty;
        }

        public static string GetString(IntPtr set, ref Native.SP_DEVINFO_DATA dev, Native.DEVPROPKEY key)
        {
            var b = Get(set, ref dev, key, out int type);
            if (b == null || type != 0x12) return null; // DEVPROP_TYPE_STRING
            var s = Encoding.Unicode.GetString(b);
            int z = s.IndexOf('\0');
            return (z >= 0 ? s.Substring(0, z) : s).Trim();
        }

        /// <summary>DEVPROP_TYPE_BYTE (0x03) or DEVPROP_TYPE_BOOLEAN (0x11) as int, null when missing.</summary>
        public static int? GetByte(IntPtr set, ref Native.SP_DEVINFO_DATA dev, Native.DEVPROPKEY key)
        {
            var b = Get(set, ref dev, key, out int type);
            if (b == null || b.Length < 1) return null;
            if (type == 0x11) return b[0] != 0 ? 1 : 0;
            if (type == 0x03 || type == 0x02) return b[0];
            return null;
        }

        static byte[] Take16(this byte[] b)
        {
            var r = new byte[16];
            Array.Copy(b, r, 16);
            return r;
        }
    }

    internal static class Hid
    {
        public static List<HidInfo> Enumerate(Func<ushort, bool> vidFilter)
        {
            var result = new List<HidInfo>();
            Native.HidD_GetHidGuid(out Guid guid);
            IntPtr set = Native.SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
            if (set == Native.INVALID_HANDLE_VALUE) return result;
            try
            {
                for (int i = 0; ; i++)
                {
                    var did = new Native.SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA)) };
                    if (!Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref did)) break;
                    var dev = new Native.SP_DEVINFO_DATA { cbSize = Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA)) };
                    string path = GetPath(set, ref did, ref dev);
                    if (path == null) continue;
                    // USB: "vid_046d&pid_c54d", Bluetooth LE: "vid&02046d_pid&b034", classic BT: "vid&0002054c_pid&0ce6"
                    ushort? vid = PathVid(path);
                    if (vid.HasValue && vidFilter != null && !vidFilter(vid.Value)) continue;
                    var info = Query(path);
                    if (info == null) continue;
                    if (vidFilter != null && !vidFilter(info.Vid)) continue;
                    info.ContainerId = DevProps.GetGuid(set, ref dev, Native.DEVPKEY_Device_ContainerId);
                    result.Add(info);
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(set);
            }
            return result;
        }

        static ushort? PathVid(string path)
        {
            foreach (var re in new[] { @"vid_([0-9a-f]{4})", @"vid&[0-9a-f]{4}([0-9a-f]{4})_pid", @"vid&[0-9a-f]{2}([0-9a-f]{4})_pid" })
            {
                var m = Regex.Match(path, re, RegexOptions.IgnoreCase);
                if (m.Success) return Convert.ToUInt16(m.Groups[1].Value, 16);
            }
            return null;
        }

        static string GetPath(IntPtr set, ref Native.SP_DEVICE_INTERFACE_DATA did, ref Native.SP_DEVINFO_DATA dev)
        {
            Native.SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out int size, ref dev);
            if (size <= 0) return null;
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref did, buf, size, out _, ref dev)) return null;
                return Marshal.PtrToStringUni(buf + 4);
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        static HidInfo Query(string path)
        {
            // Access = 0: allows reading attributes even of devices the system has opened exclusively.
            using (var h = Native.CreateFile(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                var info = new HidInfo { Path = path };
                var attr = new Native.HIDD_ATTRIBUTES { Size = Marshal.SizeOf(typeof(Native.HIDD_ATTRIBUTES)) };
                if (Native.HidD_GetAttributes(h, ref attr))
                {
                    info.Vid = attr.VendorID;
                    info.Pid = attr.ProductID;
                }
                if (Native.HidD_GetPreparsedData(h, out IntPtr pp))
                {
                    try
                    {
                        if (Native.HidP_GetCaps(pp, out var caps) == Native.HIDP_STATUS_SUCCESS)
                        {
                            info.UsagePage = caps.UsagePage;
                            info.Usage = caps.Usage;
                            info.InLen = caps.InputReportByteLength;
                            info.OutLen = caps.OutputReportByteLength;
                            info.FeatLen = caps.FeatureReportByteLength;
                        }
                    }
                    finally
                    {
                        Native.HidD_FreePreparsedData(pp);
                    }
                }
                var buf = new byte[256];
                if (Native.HidD_GetProductString(h, buf, buf.Length))
                {
                    var s = Encoding.Unicode.GetString(buf);
                    int z = s.IndexOf('\0');
                    info.Product = (z >= 0 ? s.Substring(0, z) : s).Trim();
                }
                return info;
            }
        }

        public static string Hex(byte[] d) => d == null ? "(null)" : BitConverter.ToString(d).Replace('-', ' ');

        /// <summary>Opens a collection for feature reports only. Mouse/keyboard collections are owned by Windows
        /// and cannot be opened for read/write, but feature reports still work with a zero-access handle.</summary>
        public static SafeFileHandle OpenForFeatures(string path)
        {
            var h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
            if (!h.IsInvalid) return h;
            h.Dispose();
            h = Native.CreateFile(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
            if (!h.IsInvalid) return h;
            int err = Marshal.GetLastWin32Error();
            h.Dispose();
            throw new Win32Exception(err, "Cannot open HID device");
        }
    }

    /// <summary>Opened HID collection with overlapped (timeout-capable) reads and writes.</summary>
    internal sealed class HidStream : IDisposable
    {
        public readonly HidInfo Info;
        readonly SafeFileHandle handle;
        readonly IntPtr readBuf, writeBuf, readOvl, writeOvl;
        readonly int readLen, writeCap;
        readonly ManualResetEvent readEvent = new ManualResetEvent(false);
        readonly ManualResetEvent writeEvent = new ManualResetEvent(false);
        bool readPending;
        bool disposed;

        public WaitHandle ReadEvent => readEvent;

        HidStream(HidInfo info, SafeFileHandle h)
        {
            Info = info;
            handle = h;
            readLen = Math.Max(info.InLen, 1);
            writeCap = Math.Max(info.OutLen, 64);
            readBuf = Marshal.AllocHGlobal(readLen);
            writeBuf = Marshal.AllocHGlobal(writeCap);
            readOvl = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
            writeOvl = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
        }

        public static HidStream Open(HidInfo info)
        {
            var h = Native.CreateFile(info.Path, Native.GENERIC_READ | Native.GENERIC_WRITE,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING,
                Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (h.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                h.Dispose();
                throw new Win32Exception(err, "Cannot open HID device");
            }
            return new HidStream(info, h);
        }

        /// <summary>Sends a feature report (byte 0 = report id), padded to the collection's feature length.</summary>
        public bool SetFeature(byte[] data)
        {
            int len = Math.Max(Info.FeatLen, data.Length);
            var buf = new byte[len];
            Array.Copy(data, buf, data.Length);
            return Native.HidD_SetFeature(handle, buf, len);
        }

        /// <summary>Asks the device for an input report over the control pipe (HidD_GetInputReport).</summary>
        public byte[] GetInputReport(byte reportId, int length = 0)
        {
            int len = length > 0 ? length : Math.Max(Info.InLen, 2);
            var buf = new byte[len];
            buf[0] = reportId;
            return Native.HidD_GetInputReport(handle, buf, len) ? buf : null;
        }

        /// <summary>Reads a feature report with the given report id, or null on failure.</summary>
        public byte[] GetFeature(byte reportId, int length = 0)
        {
            int len = length > 0 ? length : Math.Max(Info.FeatLen, 2);
            var buf = new byte[len];
            buf[0] = reportId;
            return Native.HidD_GetFeature(handle, buf, len) ? buf : null;
        }

        static void Prepare(IntPtr ovl, ManualResetEvent ev)
        {
            ev.Reset();
            var o = new NativeOverlapped { EventHandle = ev.SafeWaitHandle.DangerousGetHandle() };
            Marshal.StructureToPtr(o, ovl, false);
        }

        public void Flush() => Native.HidD_FlushQueue(handle);

        /// <summary>Writes one output report. Data is padded to the collection's report length (byte 0 = report id).</summary>
        public bool Write(byte[] data, int timeoutMs)
        {
            int len = Info.OutLen > 0 ? Info.OutLen : data.Length;
            if (len > writeCap) return false;
            var buf = new byte[len];
            Array.Copy(data, buf, Math.Min(data.Length, len));
            Marshal.Copy(buf, 0, writeBuf, len);
            Prepare(writeOvl, writeEvent);
            if (!Native.WriteFile(handle, writeBuf, len, IntPtr.Zero, writeOvl))
            {
                int err = Marshal.GetLastWin32Error();
                if (err != Native.ERROR_IO_PENDING) return false;
                if (!writeEvent.WaitOne(timeoutMs))
                {
                    Native.CancelIoEx(handle, writeOvl);
                    Native.GetOverlappedResult(handle, writeOvl, out _, true);
                    return false;
                }
            }
            return Native.GetOverlappedResult(handle, writeOvl, out int written, false) && written > 0;
        }

        /// <summary>Starts an asynchronous read if none is pending. ReadEvent is signalled when it completes.</summary>
        public void BeginRead()
        {
            if (readPending) return;
            Prepare(readOvl, readEvent);
            readPending = true;
            if (Native.ReadFile(handle, readBuf, readLen, IntPtr.Zero, readOvl))
            {
                readEvent.Set();
                return;
            }
            int err = Marshal.GetLastWin32Error();
            if (err != Native.ERROR_IO_PENDING)
            {
                // Failed immediately: EndRead will return null.
                readEvent.Set();
            }
        }

        /// <summary>Finishes a read whose event is signalled. Returns null on error.</summary>
        public byte[] EndRead()
        {
            if (!readPending) return null;
            readPending = false;
            if (!Native.GetOverlappedResult(handle, readOvl, out int n, false) || n <= 0) return null;
            var r = new byte[n];
            Marshal.Copy(readBuf, r, 0, n);
            return r;
        }

        public void CancelRead()
        {
            if (!readPending) return;
            Native.CancelIoEx(handle, readOvl);
            Native.GetOverlappedResult(handle, readOvl, out _, true);
            readPending = false;
        }

        /// <summary>Reads one input report (byte 0 = report id) or returns null on timeout/error.</summary>
        public byte[] Read(int timeoutMs)
        {
            BeginRead();
            if (!readEvent.WaitOne(timeoutMs))
            {
                CancelRead();
                return null;
            }
            return EndRead();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { CancelRead(); } catch { }
            handle.Dispose();
            Marshal.FreeHGlobal(readBuf);
            Marshal.FreeHGlobal(writeBuf);
            Marshal.FreeHGlobal(readOvl);
            Marshal.FreeHGlobal(writeOvl);
            readEvent.Dispose();
            writeEvent.Dispose();
        }
    }
}
