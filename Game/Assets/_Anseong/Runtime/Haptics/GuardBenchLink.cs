#if UNITY_EDITOR || R7_GUARD_BENCH
using System;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Anseong.Haptics
{
    // One explicitly selected COM port. Simulation can only use localhost, never falls back to USB.
    internal sealed class GuardBenchLink : IDisposable
    {
        readonly byte[] bytes = new byte[512];
        readonly StringBuilder line = new StringBuilder();
        public long BytesRead { get; private set; }
        public long InvalidBytes { get; private set; }
        bool discard;
        SafeFileHandle serial;
        TcpClient local;
        [StructLayout(LayoutKind.Sequential)]
        struct Dcb
        {
            public uint length, baud, flags;
            public ushort reserved, xon, xoff;
            public byte bits, parity, stop, xc, xf, err, eof, evt;
            public ushort unused;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Timeouts { public uint interval, readMultiplier, readConstant, writeMultiplier, writeConstant; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint sharing, IntPtr sa, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetCommState(SafeFileHandle h, ref Dcb settings);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetCommState(SafeFileHandle h, ref Dcb settings);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetCommTimeouts(SafeFileHandle h, ref Timeouts t);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(SafeFileHandle h, [Out] byte[] buffer, int size, out int read, IntPtr overlap);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteFile(SafeFileHandle h, byte[] buffer, int size, out int written, IntPtr overlap);
        static void Check(bool ok, string stage)
        {
            if (ok) return;
            int code = Marshal.GetLastWin32Error();
            throw new Win32Exception(code, stage);
        }

        public GuardBenchLink(int port, bool loopback)
        {
            try
            {
                if (loopback)
                {
                    local = new TcpClient { NoDelay = true, SendTimeout = 60 };
                    local.Connect(IPAddress.Loopback, port);
                    return;
                }
                if (port < 1 || port > 999) throw new ArgumentOutOfRangeException(nameof(port));
                serial = CreateFile(@"\\.\COM" + port, 0xc0000000, 0, IntPtr.Zero, 3, 0, IntPtr.Zero);
                Check(!serial.IsInvalid, nameof(CreateFile));
                var d = new Dcb { length = (uint)Marshal.SizeOf<Dcb>() };
                Check(GetCommState(serial, ref d), nameof(GetCommState));
                d.baud = 115200;
                d.bits = 8;
                d.flags = 1; // binary, no flow control, DTR and RTS disabled
                d.parity = d.stop = 0;
                Check(SetCommState(serial, ref d), nameof(SetCommState));
                var t = new Timeouts { interval = uint.MaxValue, writeConstant = 40 };
                Check(SetCommTimeouts(serial, ref t), nameof(SetCommTimeouts));
            }
            catch { Dispose(); throw; }
        }

        public void Send(string command)
        {
            var data = Encoding.ASCII.GetBytes(command + "\n");
            if (local != null) local.GetStream().Write(data, 0, data.Length);
            else
            {
                Check(WriteFile(serial, data, data.Length, out int n, IntPtr.Zero), nameof(WriteFile));
                if (n != data.Length) throw new IOException("Incomplete serial write");
            }
        }
        public void Poll(Action<string> receive)
        {
            int n;
            if (local != null)
            {
                if (!local.Client.Poll(0, SelectMode.SelectRead)) return;
                n = local.GetStream().Read(bytes, 0, bytes.Length);
                if (n == 0) throw new EndOfStreamException();
            }
            else Check(ReadFile(serial, bytes, bytes.Length, out n, IntPtr.Zero), nameof(ReadFile));
            for (int i = 0; i < n; i++)
            {
                BytesRead++;
                char c = (char)bytes[i];
                if (c == '\n')
                {
                    if (!discard) receive(line.ToString());
                    line.Clear();
                    discard=false;
                }
                else if (c!='\r')
                {
                    if (c<' ' || c>'~' || line.Length>=96) { InvalidBytes++; discard=true; }
                    else if (!discard) line.Append(c);
                }
            }
        }

        public void Dispose() { serial?.Dispose(); local?.Close(); }
    }
}
#endif
