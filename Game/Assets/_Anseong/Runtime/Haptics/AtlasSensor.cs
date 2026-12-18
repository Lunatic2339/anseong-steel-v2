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
    // 7.4/8.0L continue to use a read key. 8.0G requires a separate opt-in,
    // a different key, and a fresh per-hand board challenge for each game sample.
    public sealed class AtlasSensor : IDisposable
    {
        public static long Now => Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency;
        readonly char side;
        readonly bool receipts, unloaded;
        readonly IPEndPoint local, board;
        readonly byte[] key;
        readonly string path;
        readonly Thread thread;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly ConcurrentQueue<Marker> queue = new ConcurrentQueue<Marker>();
        // 맞은 사건(방패·검·주먹)은 손 거리보다 먼저 보낸다. 줄이 밀려도 버리지 않는다.
        readonly ConcurrentQueue<Marker> urgent = new ConcurrentQueue<Marker>();
        static bool Hit(string kind, int duration) =>
            duration > 0 && (kind == "Shield" || kind == "Sword" || kind == "LeftPunch" || kind == "RightPunch");
        volatile bool closed, exiting;
        internal bool Unloaded => unloaded;
        internal bool Follow { get; }
        internal bool Spool { get; }
        // 9.0P: 착용하고 게임하는 펌웨어. 멈춤을 고장으로 보지 않는다.
        internal bool Play { get; }
        internal int InitialMm { get; }
        volatile bool failed;
        internal bool Failed => failed;
        long reachId, reachTicks, recoverId;
        internal long ReachId => Interlocked.Read(ref reachId);
        internal long FoldTicks => Ticks-Interlocked.Read(ref reachTicks);
        internal long RecoverId => Interlocked.Read(ref recoverId);
        internal bool MeasureOnly { get; }
        long encoder, readyAt, idleAt, guardId;
        internal long Ticks => Interlocked.Read(ref encoder);
        internal long ReadyAt => Interlocked.Read(ref readyAt);
        internal long IdleAt => Interlocked.Read(ref idleAt);
        internal long GuardId => Interlocked.Read(ref guardId);
        // 엔코더가 죽은 팔을 어떻게 할지는 게임을 켤 때 고른다. 보드에는 한 가지 펌웨어(r9-noenc)만 올려 둔다.
        //  스위치 없음: 0. 예전과 똑같은 묶음을 보낸다. 엔코더를 못 읽는 팔은 가만히 있는다.
        //  -atlasBorrow: 상태만 묻는 묶음의 둘째 칸에 0xB1("엔코더를 못 읽는 팔을 스텝 수로 돌려도 된다")을 실어 보낸다.
        //  -atlasBorrowTurn: 0xB2. 그리고 그 팔의 감는 방향을 반대로 한다(엔코더가 없으면 방향을 스스로 못 찾는다).
        // 예전 펌웨어는 그 칸을 읽지 않는다.
        internal static readonly byte Permit = PermitFromArgs();
        static byte PermitFromArgs()
        {
            var args = Environment.GetCommandLineArgs();
            return Array.IndexOf(args, "-atlasBorrowTurn") >= 0 ? (byte)0xB2 : Array.IndexOf(args, "-atlasBorrow") >= 0 ? (byte)0xB1 : (byte)0;
        }
        // -atlasBorrow용: 답이 올 때마다 보드가 알려 준 값을 적어 둔다. 결과가 OK가 아니어도 숫자는 읽힌 것이다.
        long liveTicks, liveAt;
        // 이 보드의 답이 마지막으로 온 때(Now와 같은 시계). 한 번도 안 왔으면 0.
        internal long LiveAt => Interlocked.Read(ref liveAt);
        volatile string liveMode = "", liveNote = "";
        volatile int liveStatus = -1;
        internal long LiveTicks => Interlocked.Read(ref liveTicks);
        internal string Mode => liveMode;
        // 상태 한 칸("G_OK/163/240F+...")의 첫 토막: 보드가 마지막으로 한 일
        internal string Reason { get { var n = liveNote; int i = n.IndexOf('/'); return i < 0 ? n : n.Substring(0, i); } }
        // 둘째 토막: 손 1mm에 엔코더 틱의 10배
        // (손 거리를 보낼 때마다 묻는다: 칸이 바뀌었을 때만 다시 푼다)
        string perNote; int perValue;
        internal int PerMm10 { get {
            var n = liveNote;
            if (n != perNote) { var p = n.Split('/'); perValue = p.Length >= 2 && int.TryParse(p[1], out int v) ? v : 0; perNote = n; }
            return perValue; } }
        // 펌웨어(r9-noenc)가 엔코더를 못 읽어 스텝 수로 도는 동안에는 상태 값의 맨 위 비트를 켠다.
        internal bool NoEncoder => liveStatus >= 0 && (liveStatus & 0x80) != 0;
        void Observe(Marker mark, string result, string[] data)
        {
            if (!unloaded) return;
            if (data != null && data.Length >= 18)
            {
                if (long.TryParse(data[17], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long live))
                    Interlocked.Exchange(ref liveTicks, live);
                // 모드를 맨 나중에 적는다: 읽는 쪽은 모드가 바뀐 것을 보고 나머지를 읽는다.
                liveNote = data[15];
                if (int.TryParse(data[9], out int bits)) liveStatus = bits;
                liveMode = data[14];
                Interlocked.Exchange(ref liveAt, Now);
            }
            if (Spool && !Play && (result=="Restart" || result=="SensorFault" || result=="OutputActive"))
                failed=true;
            if (result=="Restart" || result=="SensorFault" || result=="OutputActive" ||
                (result=="OK" && (data[14]=="IDLE" || data[14]=="WATCH" || data[14]=="MOVED" || data[14]=="PARK" || data[14]=="DRIFT")))
            {
                Interlocked.Exchange(ref guardId,0);
                Interlocked.Exchange(ref reachId,0);
            }
            if (result!="OK") return;
            Interlocked.Exchange(ref encoder,long.Parse(data[17],System.Globalization.CultureInfo.InvariantCulture));
            if (mark.kind=="Reach" && data[14]=="REACH")
            {
                Interlocked.Exchange(ref reachTicks,Ticks);
                Interlocked.Exchange(ref recoverId,0);
                Interlocked.Exchange(ref reachId,mark.id);
            }
            if (mark.kind=="Fold" && data[14]=="RECOVER") Interlocked.Exchange(ref recoverId,mark.id);
            if (mark.kind=="Guard" && data[14]=="READY") Interlocked.Exchange(ref guardId,mark.id);
            if (mark.kind=="Pose" && (data[14]=="READY" || data[14]=="RECOVER"))
                Interlocked.Exchange(ref readyAt,mark.time);
            if (data[14]=="PAUSED" && data[13]=="0") Interlocked.Exchange(ref idleAt,mark.time);
        }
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
            if (args.Length != 4) throw new InvalidOperationException(name);
            Play = args[2] == "9.0P";
            Spool = Play || args[2] == "8.2G";
            Follow = Spool || args[2] == "8.1G";
            unloaded = Follow || args[2] == "8.0G";
            MeasureOnly = unloaded && Array.IndexOf(Environment.GetCommandLineArgs(),"-atlasMeasure")>=0;
            if (Spool && !MeasureOnly)
            {
                string setting = Environment.GetEnvironmentVariable("ATLAS_TRIM_" + side) ?? "0";
                if (!int.TryParse(setting,out var mm) || (mm!=0 && (mm<10 || mm>100)))
                    throw new InvalidDataException("Initial length");
                InitialMm=mm;
            }
            if (unloaded)
            {
                if (UnityEngine.Application.isEditor || UnityEngine.Application.isBatchMode ||
                    Array.IndexOf(Environment.GetCommandLineArgs(), "-atlasUnloaded") < 0)
                    throw new InvalidOperationException("Unloaded mode required");
            }
            else if (args[2] != "7.4" && args[2] != "8.0L") throw new InvalidOperationException(name);
            local = new IPEndPoint(IPAddress.Parse(args[0]), 0);
            board = new IPEndPoint(IPAddress.Parse(args[1]), 3234);
            receipts = unloaded || args[2] == "8.0L";
            key = Convert.FromBase64String(args[3]);
            if (key.Length != 32) throw new InvalidDataException();
            path = Path.Combine(folder, side + ".csv");
            thread = new Thread(Run) { Name = "ATLAS sensor " + side, IsBackground = true };
            thread.Start();
        }

        internal void Mark(long id, string kind, int mm, int duration)
        {
            if (closed || exiting || (kind == "Pose" && !receipts)) return;
            if (kind == "EndHold" || kind == "Park" || kind == "Pause" || (Follow && kind=="Guard"))
            {
                while (queue.TryDequeue(out _)) { }
                while (urgent.TryDequeue(out _)) { }
            }
            if (Play && Hit(kind, duration))
            {
                if (urgent.Count < 4) urgent.Enqueue(new Marker { id = id, kind = kind, time = Now, mm = mm, duration = duration });
                wake.Set();
                return;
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
                "Sword" => 5, "LeftPunch" => 6, "RightPunch" => 7, "Pose" => 8, "EndHold" => 9, "Fold" => 10, "Park" => 11, _ => 0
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
            if (reply == null || reply.Length < 53 || reply.Length > 224 || query == null || (query.Length != 52 && query.Length != 64 && query.Length != 72) || reply.Length <= query.Length)
                return "Invalid";
            int header = query.Length - 32;
            int n = reply.Length - 32;
            var tag = auth.ComputeHash(reply, 0, n);
            int bad = 0;
            for (int i=0; i<32; i++) bad |= tag[i] ^ reply[n+i];
            if (bad != 0 || reply[0] != 'N' || reply[1] != (header == 20 ? 'R' : header == 40 ? 'V' : 'T') || reply[2] != '1') return "Invalid";
            for (int i=3; i<header; i++) if (reply[i] != query[i]) return "Unmatched";
            var d = Encoding.ASCII.GetString(reply,header,n-header).Split(',');
            bool locked = d.Length == 18 && d[0] == "8.0L" && d[16] == "LOCKED" &&
                long.TryParse(d[17],out _) && ((d[14]=="RECOVER" && d[15]=="80") ||
                (d[14]=="IMPACT" && d[15]=="100") || ((d[14]=="HOLD" || d[14]=="CHECK_HOLD") && d[15]=="-"));
            bool game = header == 40 && query[1] == 'G' && d.Length == 20 && (d[0]=="8.0G" || d[0]=="8.1G" || d[0]=="8.2G" || d[0]=="9.0P") &&
                d[16]=="BENCH" && long.TryParse(d[17],out _) && ulong.TryParse(d[18],out ulong token) &&
                token!=0 && (d[19]=="OK" || d[19]=="DROP");
            if ((header == 40 ? !game : !locked && (d.Length != 14 || header != 20 || d[0] != "7.4")) || d[1].Length != 8 ||
                !uint.TryParse(d[1],System.Globalization.NumberStyles.HexNumber,null,out _) ||
                !uint.TryParse(d[3],out uint seq) || seq == 0 || !uint.TryParse(d[4],out uint age) ||
                !uint.TryParse(d[6],out _) || !int.TryParse(d[8],out int ack) ||
                !int.TryParse(d[9],out int status) || !int.TryParse(d[10],out int raw) ||
                !int.TryParse(d[12],out _) || !int.TryParse(d[13],out int pwm)) return "Invalid";
            data = d;
            if (game && d[0]=="9.0P")
            {
                if (d[19]=="DROP") return "Expired";
            }
            else if (game)
            {
                bool valid = d[14] switch
                {
                    "RECOVER" => d[15]=="80" && pwm==204,
                    "BRAKE" => d[15]=="100" && pwm==255,
                    "PARK" or "DRIFT" => d[0]=="8.2G" && d[15]=="-" && pwm==0,
                    "IDLE" or "REACH" or "READY" or "PAUSED" or "FAULT" or "WATCH" or "MOVED" => d[15]=="-" && pwm==0,
                    _ => false
                };
                if (!valid) return "OutputActive";
                if (d[14]=="FAULT") return "SensorFault";
                if (d[19]=="DROP") return "Expired";
            }
            else if (pwm != 0) return "OutputActive";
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
                var game = new byte[72];
                ulong token = 0;
                Encoding.ASCII.GetBytes("NG1" + side).CopyTo(game,0);
                Encoding.ASCII.GetBytes("NS1" + side).CopyTo(sample,0);
                Encoding.ASCII.GetBytes("NA1" + side).CopyTo(annotated,0);
                IPEndPoint from = null;
                long last = -1000;
                string boot = null;
                while (!closed)
                {
                    bool idle = queue.IsEmpty && urgent.IsEmpty;
                    if (exiting && idle) break;
                    int delay = (int)(last + (idle ? 500 : receipts ? 3 : 65) - Now);
                    if (delay > 0) { wake.WaitOne(delay); continue; }
                    bool hit = urgent.TryDequeue(out var mark);
                    if (!hit && !queue.TryDequeue(out mark)) mark = new Marker { kind = "Sample", time = Now };
                    if (receipts && (mark.kind == "Pose" || mark.kind == "Fold" || (mark.duration > 0 && mark.kind != "Reach" && mark.kind != "Guard")) && Now - mark.time > (hit ? 250 : 40))
                    {
                        csv.WriteLine($"{mark.id},{mark.time},{side},{mark.kind},{mark.mm},0,{Now-mark.time},0,Expired,,,,,,,,Missing,,,,");
                        continue;
                    }
                    bool annotate = receipts && mark.id > 0;
                    var query = unloaded ? game : annotate ? annotated : sample;
                    if (unloaded)
                    {
                        Array.Clear(game,20,12);
                        BitConverter.GetBytes(token).CopyTo(game,32);
                    }
                    // A measurement session uses only status (kind 0), including
                    // calibration, pause and shutdown. The marker stays local to CSV.
                    if (!MeasureOnly && annotate) Annotate(query,mark);
                    if (unloaded && Permit != 0 && query[20] == 0) query[21] = Permit;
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
                        // 착용판: 응답을 오래 기다리지 않는다. 기다리는 동안 손 거리가 밀려 보드가 손을 놓친다.
                        while (!closed && Now-last < (Play ? 90 : receipts ? 140 : 850))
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
                            if (unloaded) token = ulong.Parse(data[18],System.Globalization.CultureInfo.InvariantCulture);
                        }
                    }
                    catch (SocketException) { }
                    long rtt = Now-last;
                    if (result == "OK" && rtt > 180) result = "Late";
                    Observe(mark,result,data);
                    string fields = data == null ? ",,,,,," :
                        $"{data[1]},{data[3]},{data[4]},{data[10]},{data[6]},{data[12]},{data[13]}";
                    string model = data?.Length >= 18 ? string.Join(",",data,14,4) : ",,,";
                    csv.WriteLine($"{mark.id},{mark.time},{side},{mark.kind},{mark.mm},{mark.duration},{last-mark.time},{rtt},{result},{fields},{(data==null ? "Missing" : MeasureOnly ? "ReadOnly" : annotate ? "Marker" : "Sensor")},{model}");
                }
            }
            catch (Exception e) { failed=Spool; UnityEngine.Debug.LogWarning("[ATLAS] Sensor " + side + " stopped: " + e.GetType().Name); }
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
