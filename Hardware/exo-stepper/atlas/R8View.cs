// Read-only desktop companion. Runs outside Unity on Windows PowerShell 5.1.
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace AtlasR8
{
    public sealed class MonitorWindow : Form
    {
        const int WidthPx = 852, HeightPx = 532;
        readonly string root;
        readonly Stopwatch watch = Stopwatch.StartNew();
        readonly Timer pulse = new Timer { Interval = 100 };
        readonly ConcurrentQueue<Reading> mailbox = new ConcurrentQueue<Reading>();
        public readonly Hashtable Mode = Hashtable.Synchronized(new Hashtable());
        readonly Arm[] arms = { new Arm(), new Arm() };
        int gameId;
        long nextScan;
        string session;
        bool checkFailed;
        sealed class Reading
        {
            public int Index, Raw, Rssi, Pwm, Age, Rtt = -1, Mm;
            public long Time, Ticks, Clock;
            public bool Bench;
            public double Rpm;
            public string State, Model, Percent, Event, Boot;
        }
        sealed class Arm
        {
            public Reading Last;
            public readonly List<Reading> History = new List<Reading>();
            public string Marker, LastBoot;
            public long Offset = -1, MarkerTime, LastGood = -1;
            public int Faults, Restarts;
            public string Fragment = "";

            public void Accept(Reading r)
            {
                Last = r;
                if (r.State != "OK") { Faults++; History.Clear(); return; }
                if (LastBoot != null && LastBoot != r.Boot)
                {
                    Restarts++;
                    History.Clear();
                    Marker = null;
                }
                if (LastGood >= 0 && r.Time - LastGood > 1600) History.Clear();
                LastBoot = r.Boot;
                LastGood = r.Time;
                if (!String.IsNullOrEmpty(r.Event) && r.Event != "Pose" && r.Event != "Sample")
                {
                    Marker = r.Event;
                    MarkerTime = r.Time;
                }
                for (int i=History.Count-1; i>=0; --i)
                {
                    long dt=r.Clock-History[i].Clock;
                    if (dt<80) continue;
                    if (dt<=650) r.Rpm=Math.Abs((double)r.Ticks-History[i].Ticks)*60000/(4096*dt);
                    break;
                }
                History.Add(r);
                History.RemoveAll(p => r.Time - p.Time > 8000);
            }

            // AtlasSensor appends complete, comma-free fields. Start at EOF so old
            // data cannot impersonate a live board, and retain incomplete lines.
            public void Follow(string file, int index, long now)
            {
                if (!File.Exists(file)) return;
                try
                {
                    using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        long end = stream.Length;
                        if (Offset < 0 || Offset > end || end - Offset > 65536)
                        {
                            Offset = end;
                            Fragment = "";
                            Last = null;
                            return;
                        }
                        if (Offset == end) return;
                        stream.Position = Offset;
                        byte[] bytes = new byte[end - Offset];
                        int count = stream.Read(bytes, 0, bytes.Length);
                        Offset += count;
                        string[] lines = (Fragment + Encoding.UTF8.GetString(bytes, 0, count)).Split('\n');
                        Fragment = lines[lines.Length - 1];
                        if (Fragment.Length > 512) Fragment = "";
                        for (int i = 0; i < lines.Length - 1; i++)
                        {
                            string[] f = lines[i].TrimEnd('\r').Split(',');
                            if (f.Length != 21 || f[2] != (index == 0 ? "L" : "R")) continue;
                            var r = new Reading { Time = now, Event = f[3], State = f[8], Boot = f[9], Model = f[17], Percent = f[18], Bench = f[19]=="BENCH" };
                            if (r.State == "OK" && ((!r.Bench && f[19] != "LOCKED") || !Int32.TryParse(f[15], out r.Pwm) ||
                                !Int64.TryParse(f[1], out r.Clock) ||
                                r.Pwm != (!r.Bench ? 0 : r.Model=="RECOVER" ? 204 : r.Model=="BRAKE" ? 255 : 0) ||
                                !Int32.TryParse(f[12], out r.Raw) || r.Raw < 0 || r.Raw > 4095 ||
                                !Int64.TryParse(f[20], out r.Ticks) || !Int32.TryParse(f[14], out r.Rssi) ||
                                !Int32.TryParse(f[11], out r.Age) || !Int32.TryParse(f[7], out r.Rtt) ||
                                !Int32.TryParse(f[4], out r.Mm))) r.State = "Invalid";
                            Accept(r);
                        }
                    }
                }
                catch (IOException) { Accept(new Reading { Time = now, State = "기록 읽기 실패" }); }
                catch (UnauthorizedAccessException) { Accept(new Reading { Time = now, State = "기록 접근 불가" }); }
            }
        }

        // Called only from the two read-only sensor workers, never from Unity.
        public void Submit(int side, string state, int raw, long ticks, int rssi, int pwm,
            int age, string model, string percent, string boot, bool bench=false)
        {
            if (!(bool)Mode["Game"])
                mailbox.Enqueue(new Reading { Index = side, Time = watch.ElapsedMilliseconds, State = state,
                    Raw = raw, Ticks = ticks, Rssi = rssi, Pwm = pwm, Age = age, Model = model, Percent = percent, Boot = boot, Bench=bench, Clock=watch.ElapsedMilliseconds });
        }

        public MonitorWindow(string folder, int launched, bool failed)
        {
            root = folder;
            gameId = launched;
            checkFailed = failed;
            Mode["Stop"] = false;
            Mode["Game"] = launched > 0;
            Text = "FORCE.CO    /    ATLAS R8    ·    양팔 엔코더";
            BackColor = Color.FromArgb(12,18,26);
            DoubleBuffered = true;
            ResizeRedraw = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(WidthPx, HeightPx);
            MinimumSize = SizeFromClientSize(new Size(650,406));
            KeyPreview = true;
            KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.F2) TopMost = !TopMost; };
            pulse.Tick += delegate { RefreshData(); Invalidate(); };
            RefreshData();
            pulse.Start();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { Mode["Stop"] = true; pulse.Dispose(); }
            base.Dispose(disposing);
        }
        // Only sessions started next to THIS copy of the game can be selected.
        // Neither Validation nor a stopped game's Reports directory is eligible.
        string FindSession()
        {
            string reports = Path.Combine(root, "Reports");
            if (!Directory.Exists(reports)) return null;
            foreach (var p in Process.GetProcessesByName("Anseong"))
            using (p)
            {
                try
                {
                    if (!String.Equals(p.MainModule.FileName, Path.Combine(root, "Anseong.exe"), StringComparison.OrdinalIgnoreCase)) continue;
                    if (gameId == p.Id && session != null) return session;
                    DateTime start = p.StartTime.ToUniversalTime();
                    foreach (var dir in new DirectoryInfo(reports).GetDirectories("????????-??????-???"))
                    {
                        double delta = (dir.CreationTimeUtc - start).TotalSeconds;
                        if (delta < -8 || delta > 1) continue;
                        string marker = Path.Combine(dir.FullName, "game.pid");
                        if (File.Exists(marker) ? File.ReadAllText(marker).Trim() != p.Id.ToString() :
                            (p.Id != gameId && !File.Exists(Path.Combine(dir.FullName,"L.csv")) && !File.Exists(Path.Combine(dir.FullName,"R.csv")))) continue;
                        gameId = p.Id;
                        return dir.FullName;
                    }
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            gameId = 0;
            return null;
        }
        public void RefreshData()
        {
            long now = watch.ElapsedMilliseconds;
            if (now >= nextScan)
            {
                nextScan = now + 600;
                string active = FindSession();
                Mode["Game"] = active != null;
                if (session != active)
                {
                    session = active;
                    arms[0] = new Arm(); arms[1] = new Arm();
                    if (active != null) checkFailed = false;
                }
            }
            Reading r;
            while (mailbox.TryDequeue(out r))
                if (session == null && now - r.Time < 1600) arms[r.Index].Accept(r);
            if (session != null)
            {
                arms[0].Follow(Path.Combine(session, "L.csv"), 0, now);
                arms[1].Follow(Path.Combine(session, "R.csv"), 1, now);
            }
        }
        static readonly Color white = Color.FromArgb(238,244,250), soft = Color.FromArgb(157,178,199),
            edge = Color.FromArgb(44,61,78), card = Color.FromArgb(21,31,43),
            green = Color.FromArgb(99,235,173), amber = Color.FromArgb(255,189,92), red = Color.FromArgb(255,121,110);
        static void Label(Graphics g, string text, float x, float y, int size, Color color, bool bold = false, bool right = false)
        {
            using (var brush = new SolidBrush(color))
            using (var font = new Font("Malgun Gothic", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var format = new StringFormat { Alignment = right ? StringAlignment.Far : StringAlignment.Near })
                g.DrawString(text, font, brush, x, y, format);
        }
        static string Describe(string value)
        {
            switch (value)
            {
                case "Sword": return "검 반격";
                case "Shield": return "방어";
                case "LeftPunch": case "RightPunch": return "펀치 적중";
                case "Park": return "엔딩 · 제동 요청";
                case "EndHold": return "출력 해제 · 축 감시";
                case "Fold": return "보정 회수";
                case "Pause": return "일시 정지";
                case "Guard": return "가드 보정";
                case "Reach": return "뻗기 보정";
                case "Timeout": return "응답 없음";
                case "Expired": return "요청 만료";
                case "Late": case "Stale": return "수신 지연";
                case "SensorFault": return "센서 이상";
                case "OutputActive": return "출력 감지";
                case "Restart": return "보드 재시작";
                case "Invalid": case "Unmatched": return "응답 불일치";
                default: return value;
            }
        }
        static void Plot(Graphics g, Arm arm, long now, Color accent)
        {
            using (var baseline = new Pen(edge))
            using (var curve = new Pen(accent, 2))
            {
                for (int j=0;j<=4;j++) g.DrawLine(baseline, 22+j*90, 195, 22+j*90, 249);
                g.DrawLine(baseline,22,222,382,222);
                long lo = arm.Last.Ticks, hi = lo;
                foreach (var p in arm.History) { lo = Math.Min(lo,p.Ticks); hi = Math.Max(hi,p.Ticks); }
                double mid = lo + (hi-lo)*.5, scale = 48.0 / Math.Max(16,hi-lo);
                PointF prev = PointF.Empty;
                foreach (var p in arm.History)
                {
                    if (now - p.Time > 8000) continue;
                    var pos = new PointF(382 - (now-p.Time)*.045f, (float)(222 - (p.Ticks-mid)*scale));
                    if (!prev.IsEmpty) g.DrawLine(curve,prev,pos);
                    prev = pos;
                }
                if (!prev.IsEmpty) using (var b = new SolidBrush(accent)) g.FillEllipse(b,prev.X-3,prev.Y-3,6,6);
            }
        }
        void DrawArm(Graphics g, int index, long now)
        {
            var a = arms[index];
            var r = a.Last;
            bool fresh = r != null && now - r.Time <= 1600;
            bool ok = fresh && r.State == "OK";
            bool bench=r!=null && r.Bench;
            string state = ok ? (bench ? "MAG_OK   /   무부하" : "MAG_OK   /   LOCKED") : r == null ? "수신 대기" : fresh ? Describe(r.State) : "수신 끊김";
            var accent = index == 0 ? Color.FromArgb(72,216,224) : Color.FromArgb(255,166,96);
            using (var b = new SolidBrush(card)) g.FillRectangle(b,0,0,400,405);
            using (var b = new SolidBrush(accent)) g.FillRectangle(b,0,0,4,48);
            Label(g,index == 0 ? "L    왼팔" : "R    오른팔",17,10,19,accent,true);
            Label(g,state,382,13,15,ok ? green : r == null ? soft : red,true,true);
            using (var pen = new Pen(edge))
                foreach (int y in new int[] {48,263,355}) g.DrawLine(pen,20,y,380,y);
            Label(g,"엔코더 각도",18,62,14,soft);
            Label(g,"RAW   /   4095",231,62,14,soft);
            Label(g,ok ? (r.Raw * 360.0 / 4096).ToString("F1") + "°" : "—",14,76,46,white,true);
            Label(g,ok ? r.Raw.ToString() : "—",229,85,35,white,true);
            using (var track = new SolidBrush(edge)) g.FillRectangle(track,21,146,358,4);
            if (ok) using (var b = new SolidBrush(accent)) g.FillRectangle(b,21,146,358*r.Raw/4095f,4);
            Label(g,"누적 틱   " + (ok ? r.Ticks.ToString("+#,0;-#,0;0") : "—"),18,163,16,white,true);
            Label(g,ok ? r.Rpm.ToString("F1")+" RPM    /    8초" : "최근 8초",382,165,13,soft,false,true);
            if (ok) Plot(g,a,now,accent);
            else Label(g,r == null ? "센서 데이터 대기 중" : "유효한 센서 값 없음",18,207,16,soft);
            Label(g,"Wi-Fi",18,277,13,soft);
            Label(g,"센서 경과",119,277,13,soft);
            Label(g,session != null ? "왕복 시간" : "재시작",218,277,13,soft);
            bool braking = ok && bench && (r.Model=="BRAKE" || r.Model=="PARK" || r.Model=="DRIFT");
            Label(g,braking ? "브리지" : "설정 PWM",381,277,13,soft,false,true);
            Label(g,ok ? r.Rssi+" dBm" : "—",18,298,15,white,true);
            Label(g,ok ? r.Age+" ms" : "—",119,298,15,white,true);
            Label(g,session == null ? a.Restarts+"회" : ok ? r.Rtt+" ms" : "—",218,298,15,white,true);
            Label(g,braking ? "제동" : ok ? r.Pwm.ToString() : fresh && r.State == "OutputActive" ? "확인 필요" : "—",381,297,16,ok ? green : red,true,true);
            string seen = a.LastGood >= 0 ? ((now-a.LastGood)/1000.0).ToString("F1")+"초 전" : "없음";
            Label(g,"정상 수신  "+seen+"     /     오류  "+a.Faults+"회",18,326,13,soft);
            string request = braking ? "BRAKE  순간 제동" : ok ? r.Model + (r.Percent=="-" ? "" : "  "+r.Percent+"%") : "—";
            Label(g,bench ? "구동 상태" : "가상 요청",18,369,14,soft);
            if (ok && r.Model=="PARK") request="PARK  종료 제동";
            if (ok && r.Model=="DRIFT") request="DRIFT  제동 중 축 이동";
            if (ok && r.Model=="WATCH") request="정지 후 감시";
            if (ok && r.Model=="MOVED") request="정지 후 축 이동";
            Label(g,request,92,367,16,ok && (r.Model=="MOVED" || r.Model=="DRIFT" || r.Model=="CHECK_HOLD") ? amber : white,true);
            string marker = a.Marker != null && now-a.MarkerTime < 1800 ? Describe(a.Marker) :
                ok && r.Mm > 0 ? r.Mm+" mm" : "";
            Label(g,marker,382,368,14,accent,true,true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float scale = Math.Min(ClientSize.Width/(float)WidthPx,ClientSize.Height/(float)HeightPx);
            g.TranslateTransform((ClientSize.Width-WidthPx*scale)/2,(ClientSize.Height-HeightPx*scale)/2);
            g.ScaleTransform(scale,scale);
            Label(g,"ATLAS",15,12,24,white,true);
            Label(g,"R8    /    양팔 엔코더",114,19,16,soft,true);
            Label(g,session != null ? "게임 연동   •   LIVE" : checkFailed ? "게임 실행 보류   •   직접 조회" : "보드 직접 조회",605,19,15,checkFailed ? amber : white,true,true);
            Label(g,"F2   항상 위  "+(TopMost ? "ON" : "OFF"),828,20,14,TopMost ? green : soft,false,true);
            long now = watch.ElapsedMilliseconds;
            for (int i=0;i<2;i++)
            {
                var saved = g.Save();
                g.TranslateTransform(18+i*416,60);
                DrawArm(g,i,now);
                g.Restore(saved);
            }
            bool bench=(arms[0].Last!=null && arms[0].Last.Bench) || (arms[1].Last!=null && arms[1].Last.Bench);
            Label(g,bench ? "무부하 게임 시험    /    착용 금지  ·  와이어 및 하중 분리  ·  방호 덮개 필수" :
                "무부하 전용    /    착용 금지  ·  배선 변경 및 업데이트 전 12V와 외부 VIN 분리",16,478,15,amber,true);
            Label(g,bench ? "RECOVER 회수    ·    BRAKE 순간 제동    ·    RPM은 엔코더 변화량 기준    ·    장력 측정 불가" :
                "HOLD는 실제 고정력이 없습니다.     CHECK_HOLD는 고정 상태 확인이 필요합니다.",16,502,14,soft);
            Label(g,DateTime.Now.ToString("HH:mm:ss"),835,482,21,white,true,true);
        }
    }
}
