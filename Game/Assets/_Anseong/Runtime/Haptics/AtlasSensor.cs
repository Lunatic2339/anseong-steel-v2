using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Anseong.Haptics
{
    // v7.4 supports signed reads, R8L echoes annotated model measurements. The game gets only the derived
    // read key. No USB, OTA, R7 drive link or motor command exists here.
    public sealed class AtlasSensor : IDisposable
    {
        public static long Now => Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency;
        readonly char side;
        readonly bool receipts;
        readonly IPEndPoint local, board;
        readonly byte[] key;
        readonly string path;
        readonly Thread thread;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly ConcurrentQueue<Marker> queue = new ConcurrentQueue<Marker>();
        volatile bool closed, exiting;
        struct Marker
        {
            public long id, time;
            public int mm, duration;
            public string kind;
        }

        internal AtlasSensor(char side, string folder)
        {
            this.side = side;
            string name = "ATLAS_SENSOR_" + side;
            string[] args = (Environment.GetEnvironmentVariable(name) ?? "").Split('|');
            if (args.Length != 4 || (args[2] != "7.4" && args[2] != "8.0L")) throw new InvalidOperationException(name);
            local = new IPEndPoint(IPAddress.Parse(args[0]), 0);
            board = new IPEndPoint(IPAddress.Parse(args[1]), 3234);
            receipts = args[2] == "8.0L";
            key = Convert.FromBase64String(args[3]);
            if (key.Length != 32) throw new InvalidDataException();
            path = Path.Combine(folder, side + ".csv");
            thread = new Thread(Run) { Name = "ATLAS sensor " + side, IsBackground = true };
            thread.Start();
        }

        internal void Mark(long id, string kind, int mm, int duration)
        {
            if (closed || exiting || (kind == "Pose" && !receipts)) return;
            if (kind == "EndHold" || kind == "Pause")
            {
                while (queue.TryDequeue(out _)) { }
            }
            if (queue.Count >= 32) return;
            queue.Enqueue(new Marker { id = id, kind = kind, time = Now, mm = mm, duration = duration });
            wake.Set();
        }

        // R8L runs the cable model on the board. No drive command or duty field.
        static void Annotate(byte[] query, Marker m)
        {
            query[20] = m.kind switch {
                "Reach" => 1, "Guard" => 2, "Pause" => 3, "Shield" => 4,
                "Sword" => 5, "LeftPunch" => 6, "RightPunch" => 7, "Pose" => 8, "EndHold" => 9, _ => 0
            };
            query[21] = (byte)m.duration;
            query[22] = (byte)m.mm;
            query[23] = (byte)(m.mm >> 8);
            for (int i=0; i<4; ++i)
            {
                query[24+i]=(byte)(m.id >> (8*i));
                query[28+i]=(byte)(m.time >> (8*i));
            }
        }

        // Enforce side, nonce, HMAC and board status before accepting a measurement.
        public static string Validate(byte[] reply, byte[] query, HMACSHA256 auth, out string[] data)
        {
            data = null;
            if (reply == null || reply.Length < 53 || reply.Length > 224 || query == null || (query.Length != 52 && query.Length != 64) || reply.Length <= query.Length)
                return "Invalid";
            int header = query.Length - 32;
            int n = reply.Length - 32;
            var tag = auth.ComputeHash(reply, 0, n);
            int bad = 0;
            for (int i=0; i<32; i++) bad |= tag[i] ^ reply[n+i];
            if (bad != 0 || reply[0] != 'N' || reply[1] != (header == 20 ? 'R' : 'T') || reply[2] != '1') return "Invalid";
            for (int i=3; i<header; i++) if (reply[i] != query[i]) return "Unmatched";
            var d = Encoding.ASCII.GetString(reply,header,n-header).Split(',');
            bool locked = d.Length == 18 && d[0] == "8.0L" && d[16] == "LOCKED" &&
                long.TryParse(d[17],out _) && ((d[14]=="RECOVER" && d[15]=="80") ||
                (d[14]=="IMPACT" && d[15]=="100") || ((d[14]=="HOLD" || d[14]=="CHECK_HOLD") && d[15]=="-"));
            if ((!locked && (d.Length != 14 || header != 20 || d[0] != "7.4")) || d[1].Length != 8 ||
                !uint.TryParse(d[1],System.Globalization.NumberStyles.HexNumber,null,out _) ||
                !uint.TryParse(d[3],out uint seq) || seq == 0 || !uint.TryParse(d[4],out uint age) ||
                !uint.TryParse(d[6],out _) || !int.TryParse(d[8],out int ack) ||
                !int.TryParse(d[9],out int status) || !int.TryParse(d[10],out int raw) ||
                !int.TryParse(d[12],out _) || !int.TryParse(d[13],out int pwm)) return "Invalid";
            data = d;
            if (pwm != 0) return "OutputActive";
            if (age > 180) return "Stale";
            if (ack != 0 || raw < 0 || raw > 4095 || status < 0 || (status & 0x38) != 0x20 ||
                d[11] != "MAG_OK") return "SensorFault";
            return "OK";
        }

        void Run()
        {
            try
            {
                using var csv = new StreamWriter(path, false, Encoding.UTF8) { AutoFlush = true };
                csv.WriteLine("id,clockMs,hand,event,controllerMm,previewMs,waitMs,rttMs,status,boot,sequence,ageMs,raw,badTotal,rssi,pwm,receipt,model,previewPercent,outputLock,encoderTicks");
                using var udp = new UdpClient(local);
                udp.Connect(board);
                using var auth = new HMACSHA256(key);
                using var rng = RandomNumberGenerator.Create();
                var nonce = new byte[16];
                var sample = new byte[52];
                var annotated = new byte[64];
                Encoding.ASCII.GetBytes("NS1" + side).CopyTo(sample,0);
                Encoding.ASCII.GetBytes("NA1" + side).CopyTo(annotated,0);
                IPEndPoint from = null;
                long last = -1000;
                string boot = null;
                while (!closed)
                {
                    if (exiting && queue.IsEmpty) break;
                    int delay = (int)(last + (queue.IsEmpty ? 500 : receipts ? 3 : 65) - Now);
                    if (delay > 0) { wake.WaitOne(delay); continue; }
                    if (!queue.TryDequeue(out var mark)) mark = new Marker { kind = "Sample", time = Now };
                    if (receipts && (mark.kind == "Pose" || mark.duration > 0) && Now - mark.time > 40)
                    {
                        if(mark.kind!="Pose")
                            csv.WriteLine($"{mark.id},{mark.time},{side},{mark.kind},{mark.mm},0,{Now-mark.time},0,Expired,,,,,,,,Missing,,,,");
                        continue;
                    }
                    bool annotate = receipts && mark.id > 0;
                    var query = annotate ? annotated : sample;
                    if (annotate) Annotate(query,mark);
                    rng.GetBytes(nonce);
                    nonce.CopyTo(query,4);
                    auth.ComputeHash(query,0,query.Length-32).CopyTo(query,query.Length-32);
                    last = Now;
                    string[] data = null;
                    string result = "Timeout";
                    try
                    {
                        udp.Send(query,query.Length);
                        // v7.4 may wake a few hundred ms after a request. Discard another
                        // request's delayed answer without spending this one's entire slot.
                        while (!closed && Now-last < (receipts ? 140 : 850))
                        {
                            if (!udp.Client.Poll(15000, SelectMode.SelectRead)) continue;
                            var reply = udp.Receive(ref from);
                            result = Validate(reply, query, auth, out data);
                            if (result != "Unmatched" && result != "Invalid") break;
                        }
                        if (data != null)
                        {
                            if (boot != null && boot != data[1]) result = "Restart";
                            boot = data[1];
                        }
                    }
                    catch (SocketException) { }
                    long rtt = Now-last;
                    if (result == "OK" && rtt > 180) result = "Late";
                    string fields = data == null ? ",,,,,," :
                        $"{data[1]},{data[3]},{data[4]},{data[10]},{data[6]},{data[12]},{data[13]}";
                    string model = data?.Length == 18 ? string.Join(",",data,14,4) : ",,,";
                    csv.WriteLine($"{mark.id},{mark.time},{side},{mark.kind},{mark.mm},{mark.duration},{last-mark.time},{rtt},{result},{fields},{(data==null ? "Missing" : annotate ? "Marker" : "Sensor")},{model}");
                }
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[ATLAS] Sensor " + side + " stopped: " + e.GetType().Name); }
            finally { Array.Clear(key,0,key.Length); }
        }

        public void Dispose()
        {
            if (exiting) return;
            exiting = true;
            wake.Set();
            if (!thread.Join(400)) { closed = true; wake.Set(); }
            if (thread.Join(50)) wake.Dispose();
        }
    }
}
