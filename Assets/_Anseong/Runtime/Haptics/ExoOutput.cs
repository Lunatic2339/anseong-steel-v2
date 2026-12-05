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
    /// 잰 값이 나오기 전에는 넉넉하게 낮춰 둔다. 고건이 잰 뒤에 고친다.
    /// </summary>
    [Serializable]
    public class ExoSafetySettings
    {
        [Range(0, 255), Tooltip("세기의 위 한도(0-255). 이보다 센 명령은 이 값으로 낮춘다.")]
        public int maxStrength = 255;

        [Min(1f), Tooltip("당긴 시간을 더해 보는 구간(초).")]
        public float windowSeconds = 10f;

        [Min(0), Tooltip("그 구간 안에서 한 팔을 당길 수 있는 시간의 합(ms). 넘으면 남은 만큼만 당기고, 남은 것이 없으면 보내지 않는다.")]
        public int maxOnMs = 3000;

        [Min(1), Tooltip("이보다 짧게 남으면 보내지 않는다(ms).")]
        public int minMs = 20;
    }

    /// <summary>
    /// 한 팔의 명령을 한도 안으로 고친다(순수). 저항(R)만 본다: 세기를 한도로 낮추고, 최근 구간에 당긴 시간이 한도를 넘지 않게 길이를 줄이거나 버린다.
    /// </summary>
    public sealed class ExoLimiter
    {
        readonly ExoSafetySettings settings;
        readonly Queue<(double at, int ms)> recent = new Queue<(double, int)>();

        public ExoLimiter(ExoSafetySettings settings) => this.settings = settings ?? new ExoSafetySettings();

        /// <summary>최근 구간에 당긴 시간의 합(ms).</summary>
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
            if (!ExoProtocol.TryParseResist(command, out int strength, out int ms)) return command;
            if (strength > settings.maxStrength) { strength = settings.maxStrength; note = "세기 낮춤"; }
            int left = settings.maxOnMs - OnMs(now);
            if (ms > left) { ms = left; note = note.Length > 0 ? note + " 길이 줄임" : "길이 줄임"; }
            if (ms < settings.minMs || strength <= 0) { note = "한도라 버림"; return null; }
            recent.Enqueue((now, ms));
            return ExoProtocol.Resist(strength, ms);
        }

        public void Reset() => recent.Clear();
    }

    /// <summary>
    /// 두 팔의 포스피드백 장치로 나가는 길 하나. 명령을 한도 안으로 고쳐 장치에 보내고, 보낸 것을 전부 파일에 적는다.
    /// 장치가 없어도(포트가 비었거나 못 찾아도) 기록은 남는다: 실물 없이 어떤 순간에 무엇이 나가는지 볼 수 있다.
    /// 포트는 실행 인자 -exoLeft COM3 / -exoRight COM4, 기록 파일은 -exoLog &lt;파일&gt;.
    /// </summary>
    public sealed class ExoOutput : IDisposable
    {
        readonly ExoSerialLink[] links = new ExoSerialLink[2];
        readonly ExoLimiter[] limiters = new ExoLimiter[2];
        StreamWriter log;

        /// <summary>기록 파일 경로. 기록하지 않으면 null.</summary>
        public string LogPath { get; }
        public int Sent { get; private set; }

        public ExoOutput(string leftPort, string rightPort, ExoSafetySettings safety, string logPath)
        {
            links[0] = new ExoSerialLink(Clean(leftPort));
            links[1] = new ExoSerialLink(Clean(rightPort));
            limiters[0] = new ExoLimiter(safety);
            limiters[1] = new ExoLimiter(safety);
            foreach (var link in links) link.Start();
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

        public ExoLinkState State(PilotSide arm) => links[(int)arm].State;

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
            if (command != null && actuate) links[i].Send(command);
            if (!actuate) note = note.Length > 0 ? "기록만 " + note : "기록만";
            Write(now, arm.ToString(), reason, command ?? wanted, actuate ? links[i].State.ToString() : "Off", note);
        }

        /// <summary>매 프레임: 살아 있음 표시와, 장치가 보낸 상태 줄 기록.</summary>
        public void Tick(double now)
        {
            for (int i = 0; i < 2; i++)
            {
                links[i].MarkAlive();
                while (links[i].TryReceive(out var line)) Write(now, ((PilotSide)i).ToString(), "장치", line, links[i].State.ToString(), "받음");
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
