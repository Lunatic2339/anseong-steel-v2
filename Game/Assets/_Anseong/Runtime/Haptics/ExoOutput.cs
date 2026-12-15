using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Anseong.Pilot;
using UnityEngine;

namespace Anseong.Haptics
{
    /// <summary>
    /// 장치를 지키는 한도(임시값). 모터가 계속 당길 수 있는 시간(발열)을 팀이 아직 재지 않았다.
    /// 장치 펌웨어도 따로 한도를 둔다(최근 10초에 4초). 잰 값이 나오면 둘 다 고친다.
    /// </summary>
    [Serializable]
    public class ExoSafetySettings
    {
        [Range(0, 255), Tooltip("세기의 위 한도(0-255). 이보다 센 명령은 이 값으로 낮춘다.")]
        public int maxStrength = 255;

        [Min(1f), Tooltip("당긴 시간을 더해 보는 구간(초).")]
        public float windowSeconds = 10f;

        [Min(0), Tooltip("그 구간 안에서 한 팔을 붙잡을 수 있는 시간의 합(ms). 넘으면 남은 만큼만 붙잡고, 남은 것이 없으면 보내지 않는다.")]
        public int maxOnMs = 3000;

        [Min(1), Tooltip("이보다 짧게 남으면 보내지 않는다(ms).")]
        public int minMs = 20;
    }

    /// <summary>
    /// 한 팔의 명령을 한도 안으로 고친다(순수). 붙잡기(R)와 당기기(J)만 본다: 세기를 한도로 낮추고,
    /// 최근 구간에 붙잡은 시간이 한도를 넘지 않게 길이를 줄이거나 버린다. 그 밖의 명령은 그대로 지나간다.
    /// </summary>
    public sealed class ExoLimiter
    {
        readonly ExoSafetySettings settings;
        readonly Queue<(double at, int ms)> recent = new Queue<(double, int)>();

        public ExoLimiter(ExoSafetySettings settings) => this.settings = settings ?? new ExoSafetySettings();

        /// <summary>최근 구간에 붙잡은 시간의 합(ms).</summary>
        public int OnMs(double now)
        {
            while (recent.Count > 0 && recent.Peek().at <= now - settings.windowSeconds) recent.Dequeue();
            int sum = 0;
            foreach (var r in recent) sum += r.ms;
            return sum;
        }

        /// <param name="note">고친 것이 있으면 무엇을 고쳤는지("세기 낮춤", "길이 줄임", "한도라 버림"). 없으면 빈 글.</param>
        /// <returns>보낼 명령. 버렸으면 null.</returns>
        public string Apply(string command, double now, out string note)
        {
            note = "";
            int mm = 0;
            bool pull = false;
            if (!ExoProtocol.TryParseResist(command, out int strength, out int ms))
            {
                if (!ExoProtocol.TryParsePull(command, out strength, out mm, out ms)) return command;
                pull = true;
            }
            if (strength > settings.maxStrength) { strength = settings.maxStrength; note = "세기 낮춤"; }
            int left = settings.maxOnMs - OnMs(now);
            if (ms > left) { ms = left; note = note.Length > 0 ? note + " 길이 줄임" : "길이 줄임"; }
            if (ms < settings.minMs || strength <= 0) { note = "한도라 버림"; return null; }
            recent.Enqueue((now, ms));
            return pull ? ExoProtocol.Pull(strength, mm, ms) : ExoProtocol.Resist(strength, ms);
        }

        public void Reset() => recent.Clear();
    }

    /// <summary>장치 한 대의 보정 진행.</summary>
    public enum ExoCalibration
    {
        /// <summary>시킨 적 없음.</summary>
        None,
        /// <summary>장치가 줄을 감아 팽팽해지는 각도를 재는 중. 사람은 자세를 그대로 둔다.</summary>
        Running,
        Done,
        /// <summary>장치가 실패를 알렸거나, 답이 없었거나, 도중에 끊김. 이 판에는 그 장치에 자동을 켜지 않는다.</summary>
        Failed,
        /// <summary>장치가 이어져 있지 않아 건너뜀.</summary>
        Skipped,
    }

    /// <summary>
    /// 두 팔의 포스피드백 장치로 나가는 길 하나(Hardware/exo-stepper/규약.md). 명령을 한도 안으로 고쳐 장치에 보내고, 보낸 것을 파일에 적는다.
    /// 장치가 없어도(포트가 비었거나 못 찾아도) 기록은 남는다: 실물 없이 어떤 순간에 무엇이 나가는지 볼 수 있다.
    /// 포트는 실행 인자 -exoLeft COM3 / -exoRight COM4, 기록 파일은 -exoLog &lt;파일&gt;.
    /// <para>장치가 하는 일: 보정(게임의 팔 보정 두 단계에 맞춰), 자동 따라가기(팔을 펴면 브레이크로 끌리게 풀고, 굽히면 감음),
    /// 붙잡기(맞을 때). 게임은 보정을 시키고, 팔 거리(<see cref="SendArm"/>)를 보내고, 사건에 따라 붙잡기를 보낸다.</para>
    /// </summary>
    public sealed class ExoOutput : IDisposable
    {
        /// <summary>팔 거리를 보내는 가장 짧은 간격(초). 초당 50번.</summary>
        public const double ArmInterval = 0.02;
        /// <summary>팔 거리 줄은 기록이 너무 많아져서 이만큼에 하나만 적는다.</summary>
        const int ArmLogEvery = 5;

        readonly IExoLink[] links = new IExoLink[2];
        readonly int[] session = new int[2], step = new int[2];
        readonly float[] poseMeters = new float[2];
        readonly bool[] autoReady = new bool[2];
        readonly ExoLimiter[] limiters = new ExoLimiter[2];
        readonly ExoLinkState[] lastLink = new ExoLinkState[2];
        readonly ExoStatus[] status = new ExoStatus[2];
        readonly bool[] hasStatus = new bool[2];
        readonly ExoCalibration[] calibration = new ExoCalibration[2];
        readonly char[] identity = { '?', '?' };
        readonly double[] armSentAt = { -1.0, -1.0 };
        readonly float[] armLast = new float[2], armRate = new float[2];
        readonly int[] armCount = new int[2];
        readonly bool[] autoWanted = new bool[2];
        readonly double[] autoSentAt = { -10.0, -10.0 };
        StreamWriter log;

        /// <summary>기록 파일 경로. 기록하지 않으면 null.</summary>
        public string LogPath { get; }
        public int Sent { get; private set; }

        public ExoOutput(string leftPort, string rightPort, ExoSafetySettings safety, string logPath)
        {
            links[0] = Open(Clean(leftPort));
            links[1] = Open(Clean(rightPort));
            limiters[0] = new ExoLimiter(safety);
            limiters[1] = new ExoLimiter(safety);
            foreach (var link in links) link.Start();
            for (int i = 0; i < 2; i++) lastLink[i] = links[i].State;
            LogPath = string.IsNullOrWhiteSpace(logPath) ? null : logPath;
            if (LogPath == null) return;
            try
            {
                var folder = Path.GetDirectoryName(Path.GetFullPath(LogPath));
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                log = new StreamWriter(LogPath, false, new UTF8Encoding(false));
                log.WriteLine("time_s,arm,event,command,link,note");
                log.Flush();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                Debug.LogWarning($"[Exo] 기록 파일을 열지 못함({LogPath}): {e.Message}");
                log = null;
            }
        }

        static string Clean(string port) => string.IsNullOrWhiteSpace(port) ? null : port.Trim();
        static IExoLink Open(string port) => port != null && port.StartsWith("tcp://", StringComparison.OrdinalIgnoreCase)
            ? (IExoLink)new ExoTcpLink(port) : new ExoSerialLink(port);

        bool Identified(int i) => session[i] != 0 && session[i] == links[i].Session &&
            identity[i] == (i == 0 ? 'L' : 'R') && hasStatus[i];
        public bool Ready(PilotSide arm) => Identified((int)arm) && autoReady[(int)arm] && autoWanted[(int)arm];
        public bool InUse => autoWanted[0] || autoWanted[1] || CalibrationRunning || step[0] != 0 || step[1] != 0;

        public ExoLinkState State(PilotSide arm) => links[(int)arm].State;
        public bool Connected(PilotSide arm) => links[(int)arm].State == ExoLinkState.Connected;
        public bool AnyConnected => Connected(PilotSide.Left) || Connected(PilotSide.Right);
        public ExoCalibration Calibration(PilotSide arm) => calibration[(int)arm];
        /// <summary>어느 장치든 아직 보정 중이다(사람은 자세를 그대로 둔다).</summary>
        public bool CalibrationRunning => calibration[0] == ExoCalibration.Running || calibration[1] == ExoCalibration.Running;
        /// <summary>장치가 마지막으로 보낸 상태 줄. 아직 없으면 false.</summary>
        public bool TryGetStatus(PilotSide arm, out ExoStatus s) { s = status[(int)arm]; return hasStatus[(int)arm]; }

        /// <summary>한 팔에 명령 한 줄. 장치가 이어져 있지 않으면 기록만 남는다.</summary>
        /// <param name="reason">왜 보내는가(사건 이름). 기록에만 쓴다.</param>
        /// <param name="actuate">false면 장치에는 보내지 않고 기록만 한다(자동 조작이 대신 싸울 때: 사람 팔을 당기지 않는다).</param>
        public void Send(PilotSide arm, string command, string reason, double now, bool actuate = true)
        {
            if (string.IsNullOrEmpty(command)) return;
            int i = (int)arm;
            string wanted = command;
            command = limiters[i].Apply(command, now, out string note);
            if (command != null && command != wanted) note += $" ({wanted})";
            if (command != null) Sent++;
            actuate &= Ready(arm) && armSentAt[i] >= 0 && now - armSentAt[i] < 0.15;
            if (command != null && actuate) links[i].Send(command);
            if (!actuate) note = note.Length > 0 ? "기록만 " + note : "기록만";
            Write(now, arm.ToString(), reason, command ?? wanted, actuate ? links[i].State.ToString() : "Off", note);
        }

        /// <summary>
        /// 보정 한 단계(1 = 팔을 쭉 편 자세, 2 = 가드)를 이어져 있는 장치에 시킨다. 거리는 그 팔의 어깨→손(m, 모르면 0).
        /// 이어진 장치가 하나라도 있으면 true: 장치가 끝을 알릴 때까지(<see cref="CalibrationRunning"/>) 사람은 자세를 그대로 둔다.
        /// </summary>
        public bool Calibrate(int step, float leftMeters, float rightMeters, double now)
        {
            if (step != 1 && step != 2) return false;
            bool any = false;
            for (int i = 0; i < 2; i++)
            {
                var arm = (PilotSide)i;
                if (step == 2 && (this.step[i] != 1 || calibration[i] != ExoCalibration.Done)) continue;
                if (!Identified(i) || status[i].Error != 0)
                {
                    calibration[i] = ExoCalibration.Skipped;
                    if (Connected(arm)) links[i].Send(ExoProtocol.Release);
                    Write(now, arm.ToString(), "보정" + step, "", State(arm).ToString(), "장치 미확인 또는 오류");
                    continue;
                }
                float meters = i == 0 ? leftMeters : rightMeters;
                if (!(meters >= 0.05f && meters <= 1.5f)) { Disarm(i, now, "팔 길이 오류"); continue; }
                string command = ExoProtocol.Calibrate(step, meters);
                poseMeters[i] = meters;
                this.step[i] = step;
                autoWanted[i] = autoReady[i] = false;
                calibration[i] = ExoCalibration.Running;
                links[i].Send(command);
                Write(now, arm.ToString(), "보정" + step, command, links[i].State.ToString(), "");
                any = true;
            }
            return any;
        }

        /// <summary>보정을 기다리는 한도가 지났다: 아직 답이 없는 장치는 실패로 친다.</summary>
        public void GiveUpCalibration(double now)
        {
            for (int i = 0; i < 2; i++)
            {
                if (calibration[i] != ExoCalibration.Running) continue;
                Disarm(i, now, "보정 시간 초과");
                Debug.LogWarning($"[Exo] {(PilotSide)i} 장치가 보정에 답하지 않아 이 판에는 쓰지 않는다.");
            }
        }

        /// <summary>같은 연결에서 이번 착용자의 두 단계를 순서대로 마친 팔만 켠다.</summary>
        public void StartAuto(double now)
        {
            for (int i = 0; i < 2; i++)
            {
                var arm = (PilotSide)i;
                if (!Identified(i) || step[i] != 2 || calibration[i] != ExoCalibration.Done || autoWanted[i]) continue;
                autoWanted[i] = true;
                if (!Connected(arm)) continue;
                links[i].Send(ExoProtocol.AutoOn);
                autoSentAt[i] = now;
                Write(now, arm.ToString(), "자동", ExoProtocol.AutoOn, links[i].State.ToString(), "");
            }
        }

        void Disarm(int i, double now, string reason)
        {
            step[i] = 0;
            autoReady[i] = autoWanted[i] = false;
            armSentAt[i] = -1.0;
            calibration[i] = ExoCalibration.Failed;
            links[i].Send(ExoProtocol.Release);
            Write(now, ((PilotSide)i).ToString(), "중단", ExoProtocol.Release, links[i].State.ToString(), reason);
        }

        /// <summary>한 팔만 추적이 끊긴 경우 다른 팔의 보정은 유지한다.</summary>
        public void TrackingLost(PilotSide arm, double now)
        {
            int i = (int)arm;
            if (step[i] != 0) Disarm(i, now, "추적 끊김");
        }

        // 줄을 감는 동안 자세가 달라지면 처음 잰 팔 길이와 나중의 축 각도를 짝지을 수 없다.
        public void CheckPose(PilotSide arm, float meters, double now)
        {
            int i = (int)arm;
            if (calibration[i] == ExoCalibration.Running && !(Mathf.Abs(meters - poseMeters[i]) <= 0.05f))
                Disarm(i, now, "보정 중 팔 길이가 5cm 넘게 변함");
        }

        /// <summary>두 장치 다 끄기(자동 끔, 전류 끔). 새 사람의 보정을 시작할 때.</summary>
        public void StopAll(double now)
        {
            for (int i = 0; i < 2; i++)
            {
                calibration[i] = ExoCalibration.None;
                step[i] = 0;
                autoReady[i] = autoWanted[i] = false;
                armSentAt[i] = -1.0;
                if (!Connected((PilotSide)i)) continue;
                links[i].Send(ExoProtocol.Release);
                Write(now, ((PilotSide)i).ToString(), "다 끄기", ExoProtocol.Release, links[i].State.ToString(), "");
            }
        }

        /// <summary>
        /// 그 팔의 지금 어깨→손 거리(m). 초당 50번까지 장치에 보낸다. 변화 속도는 여기서 잰다(늘어나면 +, 팔을 펴는 중).
        /// 장치는 속도로 미리 풀고 감고, 거리로 늘어진 줄을 빠르게 감는다. 손을 놓치면 TrackingLost로 해제한다.
        /// </summary>
        public void SendArm(PilotSide arm, float meters, double now)
        {
            int i = (int)arm;
            if (!Identified(i) || !autoWanted[i]) return;
            if (!(meters >= 0.05f && meters <= 1.5f)) { TrackingLost(arm, now); return; }
            if (armSentAt[i] >= 0.0 && now - armSentAt[i] < ArmInterval) return;
            double dt = armSentAt[i] >= 0.0 ? now - armSentAt[i] : 0.0;
            // 한동안 안 보냈으면 속도를 처음부터 잰다.
            armRate[i] = dt > 0.0 && dt < 0.2 ? Mathf.Lerp(armRate[i], (meters - armLast[i]) / (float)dt, 0.6f) : 0f;
            armLast[i] = meters;
            armSentAt[i] = now;
            string command = ExoProtocol.Arm(meters, armRate[i]);
            links[i].Send(command);
            if (++armCount[i] % ArmLogEvery == 0) Write(now, arm.ToString(), "팔거리", command, links[i].State.ToString(), "");
        }

        /// <summary>매 프레임: 살아 있음 표시, 이어질 때 맡은 팔 묻기, 장치가 보낸 줄 읽기(상태, 보정 결과, 맡은 팔).</summary>
        public void Tick(double now)
        {
            for (int i = 0; i < 2; i++)
            {
                var arm = (PilotSide)i;
                var link = links[i];
                link.MarkAlive();
                var state = link.State;
                int connectedSession = link.Session;
                if (state != lastLink[i] || session[i] != connectedSession)
                {
                    if (step[i] != 0) Disarm(i, now, "장치 재연결");
                    identity[i] = '?';
                    hasStatus[i] = false;
                    session[i] = connectedSession;
                    Write(now, arm.ToString(), "연결", "", state.ToString(), lastLink[i].ToString() + " → " + state);
                    if (state == ExoLinkState.Connected) link.Send(ExoProtocol.Identify);
                    lastLink[i] = state;
                }
                while (link.TryReceive(out var line))
                {
                    if (ExoProtocol.TryParseStatus(line, out var s))
                    {
                        // 상태 줄은 0.1초마다 오니 바뀔 때만 적는다.
                        var p = status[i];
                        bool changed = !hasStatus[i] || s.State != p.State || s.Error != p.Error || s.Calibrated != p.Calibrated || s.Auto != p.Auto;
                        status[i] = s;
                        hasStatus[i] = true;
                        if (changed) Write(now, arm.ToString(), "상태", line, state.ToString(), "");
                        if (step[i] != 0 && (s.Error != 0 || (autoReady[i] && (!s.Auto || s.Calibrated != 3))))
                            Disarm(i, now, "장치 오류 또는 자동 중단");
                        else if (autoWanted[i] && s.Auto && s.Calibrated == 3) autoReady[i] = true;
                        continue;
                    }
                    if (ExoProtocol.TryParseCalibration(line, out int reported, out bool ok, out _) &&
                        calibration[i] == ExoCalibration.Running && reported == step[i] && Identified(i))
                    {
                        if (ok) calibration[i] = ExoCalibration.Done;
                        else Disarm(i, now, "보정 실패");
                    }
                    if (step[i] != 0 && (line.StartsWith("E,STOP,") || line.StartsWith("E,AUTO,0")))
                        Disarm(i, now, "장치 중단");
                    if (ExoProtocol.TryParseIdentity(line, out char id))
                    {
                        identity[i] = id;
                        char expected = arm == PilotSide.Left ? 'L' : 'R';
                        if (id != expected)
                        {
                            Disarm(i, now, "좌우 불일치");
                            Debug.LogWarning($"[Exo] {arm} 포트({link.PortName})의 ID가 {id}여서 해당 팔을 사용하지 않습니다.");
                        }
                    }
                    Write(now, arm.ToString(), "장치", line, state.ToString(), "받음");
                }
                if (autoWanted[i] && !autoReady[i] && now - autoSentAt[i] >= 0.5) Disarm(i, now, "자동 응답 없음");
            }
        }

        void Write(double now, string arm, string reason, string command, string link, string note)
        {
            if (log == null) return;
            try
            {
                // 명령에 쉼표가 있으므로 따옴표로 싼다.
                log.WriteLine(string.Join(",", now.ToString("F3", CultureInfo.InvariantCulture), arm, reason, "\"" + command + "\"", link, note));
                log.Flush();
            }
            catch (IOException) { log = null; }
            catch (ObjectDisposedException) { log = null; }
        }

        public void Dispose()
        {
            foreach (var link in links) link?.Dispose();
            try { log?.Dispose(); } catch (IOException) { }
            log = null;
        }
    }
}
