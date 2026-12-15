using System.Globalization;

namespace Anseong.Haptics
{
    /// <summary>장치가 0.1초마다 보내는 상태 줄 S(Hardware/exo-stepper/규약.md).</summary>
    public struct ExoStatus
    {
        /// <summary>OFF·HOLD·MANUAL·CAL·FOLLOW·END·FREE·WIND·GRIP·PULL.</summary>
        public string State;
        /// <summary>지금 코일 전압(%). 전류가 꺼져 있으면 0.</summary>
        public int Output;
        /// <summary>0 없음, 1 엔코더, 2 자석, 3 연결 신호 끊김, 4 보정 실패, 5 발열 한도, R7의 6 출력 잠금, 7 추적, 8 규약 오류.</summary>
        public int Error;
        /// <summary>엔코더로 짐작한 어깨→손 거리(mm). 모르면 -1.</summary>
        public int ArmMm;
        /// <summary>보정: 1 펼침, 2 가드, 3 둘 다.</summary>
        public int Calibrated;
        public bool Auto;
    }

    /// <summary>
    /// 팔 줄 감기 장치(스텝모터, 팔 하나에 한 대)와 주고받는 글(순수). 115200bps, 한 줄에 명령 하나, 줄 끝 \n.
    /// 규약 전체는 Hardware/exo-stepper/규약.md. 펌웨어는 Hardware/exo-stepper/arm_winder.
    /// </summary>
    public static class ExoProtocol
    {
        public const int BaudRate = 115200;
        /// <summary>장치가 붙잡기·당기기 시간을 이 값으로 자른다. 게임도 같은 값으로 미리 자른다.</summary>
        public const int MaxResistMs = 500;
        /// <summary>예전 장치의 미리 감기(P) 최대 대기. 지금 장치는 P를 쓰지 않는다(예전 전투 경로만 보냄).</summary>
        public const int MaxPrepareMs = 3000;
        public const int MaxStrength = 255;
        /// <summary>당기기 한 번의 최대 길이(mm).</summary>
        public const int MaxPullMm = 200;

        /// <summary>다 끄기: 자동 끔, 전류 끔, 줄이 풀린다. R7에서는 보정도 지운다.</summary>
        public const string Release = "X";
        /// <summary>연결 신호. 0.1초마다. 장치는 0.3초 안 오면 다 끈다.</summary>
        public const string Heartbeat = "H";
        /// <summary>지금 하는 붙잡기·당기기를 끝내고 하던 것(자동이면 따라가기)으로 돌아간다.</summary>
        public const string EndAction = "N";
        public const string AutoOn = "A,1";
        public const string AutoOff = "A,0";
        /// <summary>맡은 팔 묻기. 답은 I,L / I,R / I,?.</summary>
        public const string Identify = "I";

        static readonly CultureInfo C = CultureInfo.InvariantCulture;

        /// <summary>예전 장치의 미리 감기. 지금 장치는 모르는 명령으로 무시한다.</summary>
        public static string Prepare(int ms)
        {
            return "P," + Clamp(ms, 1, MaxPrepareMs).ToString(C);
        }

        /// <summary>붙잡기: 지금 자리에서 세기(0-255)로 ms 동안 줄을 붙잡는다. 밀리면 장치가 브레이크로 바꾼다.</summary>
        public static string Resist(int strength, int ms)
        {
            return "R," + Clamp(strength, 0, MaxStrength).ToString(C) + "," + Clamp(ms, 1, MaxResistMs).ToString(C);
        }

        /// <summary>당기기: 몸 쪽으로 mm만큼 빠르게 감고 ms까지 붙잡는다.</summary>
        public static string Pull(int strength, int mm, int ms)
        {
            return "J," + Clamp(strength, 0, MaxStrength).ToString(C) + "," + Clamp(mm, 1, MaxPullMm).ToString(C) + "," + Clamp(ms, 1, MaxResistMs).ToString(C);
        }

        /// <summary>보정(1 = 팔을 쭉 편 자세, 2 = 가드). meters는 게임이 잰 어깨→손 거리. 0 이하면 거리 없이.</summary>
        public static string Calibrate(int step, float meters)
        {
            string head = "C," + (step == 2 ? "2" : "1");
            int mm = Millimeters(meters);
            return mm > 0 ? head + "," + mm.ToString(C) : head;
        }

        /// <summary>지금 어깨→손 거리와 그 변화 속도(늘어나면 +). 장치가 미리 풀고 감는 데 쓴다.</summary>
        public static string Arm(float meters, float metersPerSecond)
        {
            int mm = Clamp(Millimeters(meters), 0, 1500);
            int mmps = Clamp(Millimeters(metersPerSecond), -5000, 5000);
            return "L," + mm.ToString(C) + "," + mmps.ToString(C);
        }

        static int Millimeters(float meters)
        {
            if (float.IsNaN(meters) || float.IsInfinity(meters)) return 0;
            return (int)System.Math.Round(meters * 1000f);
        }

        /// <summary>"R,220,300" 같은 붙잡기 명령에서 세기와 길이를 읽는다. 붙잡기가 아니면 false.</summary>
        public static bool TryParseResist(string command, out int strength, out int ms)
        {
            strength = ms = 0;
            if (string.IsNullOrEmpty(command)) return false;
            var parts = command.Split(',');
            return parts.Length == 3 && parts[0] == "R"
                   && int.TryParse(parts[1], NumberStyles.Integer, C, out strength)
                   && int.TryParse(parts[2], NumberStyles.Integer, C, out ms);
        }

        /// <summary>"J,255,30,300" 같은 당기기 명령을 읽는다. 당기기가 아니면 false.</summary>
        public static bool TryParsePull(string command, out int strength, out int mm, out int ms)
        {
            strength = mm = ms = 0;
            if (string.IsNullOrEmpty(command)) return false;
            var parts = command.Split(',');
            return parts.Length == 4 && parts[0] == "J"
                   && int.TryParse(parts[1], NumberStyles.Integer, C, out strength)
                   && int.TryParse(parts[2], NumberStyles.Integer, C, out mm)
                   && int.TryParse(parts[3], NumberStyles.Integer, C, out ms);
        }

        /// <summary>"S,FOLLOW,60,0,452,3,1" 같은 상태 줄을 읽는다(앞 네 칸은 꼭, 뒤 세 칸은 있으면). 앞뒤 공백·\r은 무시.</summary>
        public static bool TryParseStatus(string line, out ExoStatus status)
        {
            status = default;
            if (string.IsNullOrEmpty(line)) return false;
            var parts = line.Trim().Split(',');
            if (parts.Length < 4 || parts[0] != "S" || parts[1].Length == 0) return false;
            if (!int.TryParse(parts[2], NumberStyles.Integer, C, out var output)) return false;
            if (!int.TryParse(parts[3], NumberStyles.Integer, C, out var error)) return false;
            status = new ExoStatus { State = parts[1], Output = output, Error = error, ArmMm = -1 };
            if (parts.Length > 4 && int.TryParse(parts[4], NumberStyles.Integer, C, out var arm)) status.ArmMm = arm;
            if (parts.Length > 5 && int.TryParse(parts[5], NumberStyles.Integer, C, out var cal)) status.Calibrated = cal;
            if (parts.Length > 6) status.Auto = parts[6] == "1";
            return true;
        }

        /// <summary>보정 결과 줄 "E,CAL,1,1,520.0"(성공) / "E,CAL,2,0,4"(실패, 오류 번호)를 읽는다.</summary>
        public static bool TryParseCalibration(string line, out int step, out bool ok, out int error)
        {
            step = 0; ok = false; error = 0;
            if (string.IsNullOrEmpty(line)) return false;
            var parts = line.Trim().Split(',');
            if (parts.Length != 5 || parts[0] != "E" || parts[1] != "CAL") return false;
            if (!int.TryParse(parts[2], NumberStyles.Integer, C, out step) || (step != 1 && step != 2)) return false;
            if (parts[3] == "0") return int.TryParse(parts[4], NumberStyles.Integer, C, out error);
            if (parts[3] != "1" || !float.TryParse(parts[4], NumberStyles.Float, C, out float angle) ||
                float.IsNaN(angle) || float.IsInfinity(angle)) return false;
            ok = true;
            return true;
        }

        /// <summary>맡은 팔 줄 "I,L" / "I,R" / "I,?"를 읽는다. arm은 'L', 'R', '?'.</summary>
        public static bool TryParseIdentity(string line, out char arm)
        {
            arm = '?';
            if (string.IsNullOrEmpty(line)) return false;
            var t = line.Trim();
            if (t.Length != 3 || t[0] != 'I' || t[1] != ',') return false;
            arm = t[2] == 'L' || t[2] == 'R' ? t[2] : '?';
            return true;
        }

        static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
    }
}
