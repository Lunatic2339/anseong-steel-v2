using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Anseong.Haptics
{
    public interface IExoLink : IDisposable
    {
        string PortName { get; }
        ExoLinkState State { get; }
        int Session { get; }
        void Start();
        void MarkAlive();
        void Send(string line);
        bool TryReceive(out string line);
    }

    // One socket per arm. A reconnect gets new queues and must pass both calibration steps again.
    public sealed class ExoTcpLink : IExoLink
    {
        public const string Left = "tcp://192.168.4.200:3333";
        public const string Right = "tcp://192.168.4.1:3333";
        sealed class Connection
        {
            public readonly ConcurrentQueue<string> Input = new ConcurrentQueue<string>();
            public readonly ConcurrentQueue<(string command, long at)> Output = new ConcurrentQueue<(string, long)>();
            public volatile bool Release;
            public readonly int Id;
            public Connection(int id) => Id = id;
        }

        readonly IPEndPoint endpoint;
        readonly ManualResetEventSlim quit = new ManualResetEventSlim(false);
        volatile Connection current;
        Thread worker;
        long lastFrame;
        int accepted;
        public string PortName { get; }
        public int Session => current?.Id ?? 0;
        public ExoLinkState State => current != null ? ExoLinkState.Connected :
            endpoint == null || quit.IsSet ? ExoLinkState.Off : ExoLinkState.Searching;

        public ExoTcpLink(string address)
        {
            PortName = address;
            if (Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == "tcp" &&
                uri.Port > 0 && IPAddress.TryParse(uri.Host, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
                endpoint = new IPEndPoint(ip, uri.Port);
        }

        public void Start()
        {
            if (endpoint == null || worker != null) return;
            MarkAlive();
            worker = new Thread(Run) { IsBackground = true, Name = "Exo " + PortName };
            worker.Start();
        }

        public void MarkAlive() => Interlocked.Exchange(ref lastFrame, Stopwatch.GetTimestamp());
        static long Age(long then) => (Stopwatch.GetTimestamp() - then) * 1000L / Stopwatch.Frequency;

        public void Send(string line)
        {
            var c = current;
            // Main thread must observe this particular session before it may write.
            if (c == null || c.Id != accepted || string.IsNullOrEmpty(line)) return;
            if (line == ExoProtocol.Release)
            {
                while (c.Output.TryDequeue(out _)) { }
                c.Release = true;
            }
            else c.Output.Enqueue((line, Stopwatch.GetTimestamp()));
        }

        public bool TryReceive(out string line)
        {
            line = null;
            var c = current;
            if (c == null) return false;
            accepted = c.Id;
            return c.Input.TryDequeue(out line);
        }

        void Run()
        {
            int id = 0;
            while (!quit.IsSet)
            {
                try
                {
                    using (var client = new TcpClient { NoDelay = true, SendTimeout = 50, ReceiveTimeout = 50 })
                    {
                        var result = client.BeginConnect(endpoint.Address, endpoint.Port, null, null);
                        using (var wait = result.AsyncWaitHandle)
                            if (wait.WaitOne(350))
                            {
                                client.EndConnect(result);
                                Pump(client, new Connection(++id));
                            }
                    }
                }
                catch (Exception e) when (e is SocketException || e is System.IO.IOException || e is ObjectDisposedException || e is InvalidOperationException) { }
                finally { current = null; }
                quit.Wait(500);
            }
        }

        static void Write(NetworkStream stream, string command)
        {
            var bytes = Encoding.ASCII.GetBytes(command + "\n");
            stream.Write(bytes, 0, bytes.Length);
        }

        void Pump(TcpClient client, Connection c)
        {
            var stream = client.GetStream();
            Write(stream, "X\nI\nH");
            var clock = Stopwatch.StartNew();
            long lastHeartbeat = 0, lastStatus = 0;
            var buffer = new byte[512];
            var line = new StringBuilder(80);
            current = c;
            while (!quit.IsSet && clock.ElapsedMilliseconds - lastStatus < 450)
            {
                // Stalled main thread or delayed writes invalidate the whole session.
                if (Age(Interlocked.Read(ref lastFrame)) > 150) break;
                if (c.Release) { c.Release = false; Write(stream, "X\nH"); }
                if (clock.ElapsedMilliseconds - lastHeartbeat >= 100)
                {
                    Write(stream, "H");
                    lastHeartbeat = clock.ElapsedMilliseconds;
                }
                while (c.Output.TryDequeue(out var item))
                {
                    if (Age(item.at) > 100) { Write(stream, "X"); return; }
                    if (!c.Release) Write(stream, item.command);
                }
                if (client.Client.Poll(0, SelectMode.SelectRead))
                {
                    int count = stream.Read(buffer, 0, buffer.Length);
                    if (count == 0) break;
                    for (int i = 0; i < count; i++)
                    {
                        char ch = (char)buffer[i];
                        if (ch == '\n')
                        {
                            string message = line.ToString();
                            line.Clear();
                            if (ExoProtocol.TryParseStatus(message, out _)) lastStatus = clock.ElapsedMilliseconds;
                            if (message.Length != 0) c.Input.Enqueue(message);
                        }
                        else if (ch != '\r') line.Append(ch);
                        if (line.Length > 128 || c.Input.Count > 64) { Write(stream, "X"); return; }
                    }
                }
                quit.Wait(3);
            }
            Write(stream, "X");
        }

        public void Dispose()
        {
            quit.Set();
            if (worker == null || worker.Join(500)) quit.Dispose();
            current = null;
        }
    }
}
