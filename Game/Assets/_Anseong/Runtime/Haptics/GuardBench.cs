#if UNITY_EDITOR || R7_GUARD_BENCH
using System;
using System.ComponentModel;
using System.IO;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Anseong.Haptics
{
    public sealed partial class GuardBench : MonoBehaviour
    {
        bool fixture, quarter;
        bool station, monitorOnly, driveReady;
        string capabilityTicket, announcedTicket, turnTicket;
        string openCapability, openTicket;
        bool openDone;
        double openCooldown;
        bool MotorOnly => right && station && mode=="O";
        bool OpenAvailable => right && station && announcedTicket!=null && openCapability==announcedTicket;
        bool OpenReady => OpenAvailable && Fresh && driveReady && now-lastStatus<.35 && now>=openCooldown;
        string angleText="7.2", pwmText="35";
        int chosenSteps=8, chosenPower=35;
        bool SingleTurn => station && mode=="T";
        bool Custom => station && (mode=="C" || mode=="T");
        bool TurnAvailable => Adjustable && turnTicket==announcedTicket;
        bool holding, releasing;
        int? reached, afterRelease;
        double holdAt;
        bool right, wrongHand;
        string leftPort="14", rightPort="18";
        int encoderSign=-1;
        string Hand => right ? "R" : "L";
        string HandName => right ? "오른손" : "왼손";
        string Cue => right ? "펀치" : "방어";
        int ExpectedSign => encoderSign*direction;
        bool NeedsDirection => right && SingleTurn && encoderSign==0;
        bool AtThirty(int counts) => counts>=-351 && counts<=351 && ExpectedSign*counts>=336;
        string TurnSummary => afterRelease.HasValue
            ? $"해제 전 {Math.Abs(turnNet)*360f/4096:F1}°  →  후 {ExpectedSign*afterRelease.Value*360f/4096:F1}°"
            : $"이동 {ExpectedSign*turnNet*360f/4096:F1}°  /  30°";
        void ResetTurn() { holding=releasing=false; reached=afterRelease=null; }
        bool Adjustable => station && announcedTicket!=null && capabilityTicket==announcedTicket;
        bool CustomValid => chosenSteps>=(MotorOnly ? 1 : 4) && chosenSteps<=100 && chosenPower>=1 && chosenPower<=100;
        int TargetSteps => Custom || MotorOnly ? chosenSteps : 100;
        string OpenArgs => $"{direction},{chosenSteps},{chosenPower}";
        int TargetCounts => SingleTurn ? 341 : (TargetSteps*4096+200)/400;
        int TargetMinimum => Math.Max(34,TargetCounts-34);
        string TargetAngle => SingleTurn ? "30°" : (TargetSteps*.9).ToString("0.#",CultureInfo.InvariantCulture)+"°";
        string CustomArgs => SingleTurn ? $"T,{direction},341,{chosenPower},80" : $"C,{direction},{chosenSteps},{chosenPower}";
        string mode="", field="", sensorLogPath;
        int rawField=-1, agc=-1, magnitude=-1, khz, statusBits=-1, ack=-1, dataPin, clockPin;
        int seen, readable, good, streak, missing, lastSeq=-1, zero=-1;
        readonly int[] history=new int[100];
        double lastDiag=-10;
        StreamWriter sensorLog;
        bool Fresh => link!=null && seen>0 && now-lastDiag<.45;
        bool Good => Fresh && field=="MAG_OK";
        bool StationReady => station && Good && driveReady && streak>=5 && ticket!=null && now-lastStatus<.35;
        bool MayConfirm => link!=null && !awaitingIdle && !monitorOnly && !wrongHand &&
            (MotorOnly ? OpenReady && CustomValid :
             ticket!=null && !NeedsDirection &&
             (station ? StationReady && mode!="" && (!Custom || Adjustable && CustomValid) && (!SingleTurn || TurnAvailable) : known));
        string LockLabel => link==null ? "USB 연결 필요" : wrongHand ? "좌우 불일치" :
            monitorOnly ? "진단 전용 보드" : !known || station && !Fresh ? "보드 응답 대기" :
            station && !driveReady ? "출력 초기화 실패" : MotorOnly ?
                (!OpenAvailable ? "시험 지원 확인 중" : now<openCooldown ? "재시험 대기" :
                    chosenSteps==0 ? "각도 0.9~90° 입력" : chosenPower==0 ? "PWM 1~100% 입력" : "보드 준비 중") :
            station && !Good ? field switch {
                "FIELD_WEAK"=>"자석 신호 약함", "FIELD_STRONG"=>"자석 신호 강함",
                "NO_MAGNET"=>"자석 미감지", _=>"센서 응답 확인" } :
            NeedsDirection ? "7.2°로 방향 확인" : station && mode=="" ? "시험 모드 선택" :
            Custom && !CustomValid ? "입력 범위 확인" : "보드 준비 중";
        int parts, turnNet;
        double continueAt;
        int Limit => fixture && !preview ? 3 : 5;
        bool canExtend, needRelease;
        int lastSteps;
        double retryAt;
        bool NextStroke => fixture && benchConfirmed && measured>0 && (station || measured<Limit);
        bool Cooling => NextStroke && !running && now<retryAt;
        int? releasedDelta;
        string com = "14", ticket, info = "실물 시험은 아래에서 USB를 먼저 연결하세요.", last = "대기";
        int sensorRaw = -1;
        string sensorPort;
        bool sensorFault;
        bool awaitingIdle;
        string stoppedTicket;
        bool lostResponse;
        long lastBytes, lastInvalid;
        double nextHealth;
        int idleSamples;
        int direction = -1, blocks, sent, measured, lastDelta, loopPort, sign;
        bool benchConfirmed, running, preview, armed, waiting, known, fault, finishing, autoStarted;
        double now, lastStatus, beat, nextAttack, request, frame, simTime, deadline;
        double quitAt;
        int exitCode;
        bool probe;
        int samples;
        string capture;
        GuardBenchLink link;
        GuardBenchRound round;
        StreamWriter log;

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i+1 < args.Length ? args[i+1] : null;
        }

        void ChooseHand(bool selectRight)
        {
            if (link!=null || running || finishing) return;
            if (right) rightPort=com; else leftPort=com;
            right=selectRight;
            com=right ? rightPort : leftPort;
            encoderSign=right ? 0 : -1;
            direction=-1;
            mode=""; station=monitorOnly=known=quarter=fixture=wrongHand=false;
            openTicket=openCapability=announcedTicket=null; openDone=false;
            benchConfirmed=needRelease=preview=fault=lostResponse=false;
            seen=good=readable=missing=streak=blocks=sent=measured=lastSteps=parts=turnNet=0;
            zero=sensorRaw=rawField=-1; field="";
            chosenPower=35; chosenSteps=8; pwmText="35"; angleText="7.2";
            ResetTurn();
            last=HandName+" 선택";
            info=HandName+" ESP32의 COM 번호를 확인하고 USB를 연결하세요.";
        }
        void Send(string command) => link.Send(right && command!="X" ? "R,"+command : command);

        void Start()
        {
            ChooseHand(Arg("-checkHand")=="R" || (Arg("-checkHand")==null && !Application.isBatchMode && Arg("-checkPort")==null && Arg("-guardRig")==null));
            Application.targetFrameRate = 60;
            Application.runInBackground = true; // Continue listening while unfocused. Drive still requires focus.
            QualitySettings.vSyncCount = 0;
            if (!Application.isBatchMode) Screen.SetResolution(1080, 836, false);
            now = frame = Time.realtimeSinceStartupAsDouble;
            try
            {
                string path = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs");
                Directory.CreateDirectory(path);
                sensorLogPath=Path.Combine(path,"Sensor-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".csv");
                log = new StreamWriter(Path.Combine(path, "Guard-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".csv"),
                    false, new UTF8Encoding(true)) { AutoFlush = true };
                log.WriteLine("time_s,event,detail,blocks,commands,encoder_ok");
            }
            catch (Exception e) { Debug.LogWarning(e.Message); }
            capture = Arg("-guardCapture");
            probe = Array.IndexOf(Environment.GetCommandLineArgs(), "-guardProbe") >= 0;
            if (probe)
            {
                com = Arg("-guardProbe");
                if (!Application.isBatchMode || Arg("-guardRig") != null || Arg("-guardPreview") != null ||
                    !int.TryParse(com, out int port) || port < 1 || port > 999)
                { FinishAuto(5); return; }
                Connect();
            }
            else if (Arg("-guardRig") != null)
            {
                if (!int.TryParse(Arg("-guardRig"), out loopPort) || loopPort < 1024 || loopPort > 65535)
                { Application.Quit(5); return; }
                autoStarted=Arg("-guardTestStop")=="idle";
                Connect();
            }
            else if (Arg("-guardPreview") == "1") Begin(true);
            else if (!Application.isBatchMode && int.TryParse(Arg("-checkPort"),out int selected) && selected>=1 && selected<=999)
            { com=selected.ToString(); Connect(); }
        }

        void Record(string kind, string note)
        {
            string row = string.Join(",", now.ToString("F3", CultureInfo.InvariantCulture), kind,
                note.Replace(',', '/'), blocks.ToString(), sent.ToString(), measured.ToString());
            Debug.Log("[GUARD] " + row);
            try { log?.WriteLine(row); } catch (IOException) { log = null; }
        }

        void Connect()
        {
            if (link != null || running || finishing || (Application.isBatchMode && loopPort==0 && !probe)) return;
            try
            {
                if (loopPort==0 && (!int.TryParse(com, out int port) || port < 1 || port > 999))
                { info = "COM 뒤의 숫자를 확인하세요."; return; }
                link = new GuardBenchLink(loopPort != 0 ? loopPort : int.Parse(com), loopPort != 0);
                ticket = null; known = false; lastStatus = now; fault = false; benchConfirmed = false;
                wrongHand=false; encoderSign=right ? 0 : -1;
                awaitingIdle = fixture = quarter = false; stoppedTicket = null; releasedDelta=null;
                station=monitorOnly=driveReady=false;
                capabilityTicket=announcedTicket=turnTicket=openCapability=openTicket=null;
                openDone=false;
                ResetTurn();
                angleText="7.2"; pwmText="35"; chosenSteps=8; chosenPower=35;
                field=mode="";
                lastSeq=zero=sensorRaw=-1;
                seen=readable=good=streak=missing=0;
                lastDiag=-10;
                parts=turnNet=0; continueAt=0;
                canExtend = needRelease = false; lastSteps=0;
                lostResponse=false; lastBytes=lastInvalid=idleSamples=0; nextHealth=now+10;
                preview = sensorFault = false;
                blocks = sent = measured = lastDelta = 0;
                last = "연결 확인 중";
                info = HandName+" 점검 펌웨어의 응답을 기다리는 중";
                Record("CONNECT", loopPort != 0 ? "SIMULATOR" : "COM" + com);
                if (loopPort==0 || right) Record("HAND",Hand);
            }
            catch (Win32Exception e) when (loopPort == 0) { PortFailed(e); }
            catch (Exception e) { Fail("연결을 시작하지 못했어요. 로그를 확인하세요.", e.ToString()); }
        }

        void PortFailed(Win32Exception e)
        {
            string hint = e.NativeErrorCode switch
            {
                2 or 3 => "연결된 보드의 COM 번호를 확인하세요.",
                5 or 32 when e.Message=="CreateFile" => "시리얼 모니터 등 포트를 쓰는 앱을 닫으세요.",
                5 or 32 => "USB 통신이 중단됐어요. 모터 전원을 끄고 COM 포트 상태를 확인하세요.",
                31 or 1167 => "모터 전원을 끄고 USB를 다시 연결하세요.",
                _ => "USB 연결과 드라이버를 확인하세요."
            };
            Fail($"COM{com} · {e.Message} · 오류 {e.NativeErrorCode} · {hint}", e.ToString(), true);
        }

        void CloseLink()
        {
            var old = link;
            link = null;
            if (old != null)
            {
                try { if (known && !probe && (!station || armed || waiting || running)) old.Send("X"); } catch (Exception) { }
                old.Dispose();
            }
            known = armed = waiting = benchConfirmed = awaitingIdle = false;
            wrongHand=false;
            ticket = stoppedTicket = null;
            lostResponse = false;
        }

        void ResponseTimeout()
        {
            long bytes=link.BytesRead-lastBytes, bad=link.InvalidBytes-lastInvalid;
            string reason=bytes==0 ? "USB 데이터 수신 중단" : bad>0 ? "USB 데이터 깨짐" : "정상 형식의 보드 응답 없음";
            Record("RX_TIMEOUT",$"bytes={bytes} invalid={bad} active={running}");
            lostResponse=true;
            string message=reason+"  ·  모터 전원을 끄고 USB 상태를 확인하세요.";
            if (running)
            {
                // An active trial still requires an explicit stop and a different board token.
                Fail(message,"active timeout");
                return;
            }
            // An idle pause may resume on the same token. Never send a motion command on recovery.
            benchConfirmed=false;
            fault=true;
            last="수신 중단";
            info=message;
            Record("STOP_ERROR",info);
            WaitForIdle(false);
            stoppedTicket=null;
        }

        // X disables the bridges, clears a latched board fault and rotates the session token.
        // Only a verified successful stroke may carry confirmation to the next IDLE.
        void WaitForIdle(bool requestStop)
        {
            if (!awaitingIdle) stoppedTicket = MotorOnly ? announcedTicket : ticket;
            awaitingIdle = true;
            canExtend = false;
            ticket = null;
            lastStatus = now;
            if (!requestStop || !known || probe) return;
            try { link.Send("X"); }
            catch (Exception e)
            {
                Debug.LogWarning("[GUARD] " + e);
                CloseLink();
                fault = true;
                last = "통신 오류";
                info = "정지 신호 전송 실패  ·  모터 전원을 끄세요.";
                Record("USB_ERROR",info);
            }
        }

        void Stop(string message, bool failure = false, bool disconnect = false)
        {
            if (MotorOnly && running) { openCooldown=now+1.55; openDone=false; openTicket=null; }
            holding=releasing=false;
            running = armed = waiting = benchConfirmed = false;
            round = null;
            fault = failure;
            last = failure ? "중단" : "정지";
            info = message;
            Record(failure ? "STOP_ERROR" : "STOP", message);
            if (disconnect || probe) CloseLink();
            else if (link!=null && !awaitingIdle) WaitForIdle(true);
            if (probe || (loopPort!=0 && link==null) || Arg("-guardPreview")=="1") FinishAuto(3);
        }
        void Fail(string message,string detail,bool disconnect=false)
        {
            Debug.LogWarning("[GUARD] " + detail);
            Stop(message,true,disconnect);
        }
        void FinishAuto(int code)
        {
            if (finishing) return;
            finishing = true;
            exitCode = code; quitAt = now + 0.45;
        }
        decimal ReadSettings(string angle, string power, decimal minimum)
        {
            angleText=angle??""; pwmText=power??"";
            chosenSteps=decimal.TryParse(angleText,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out decimal degrees) &&
                degrees>=minimum && degrees<=90m ? (int)decimal.Round(degrees/0.9m,0,MidpointRounding.AwayFromZero) : 0;
            chosenPower=int.TryParse(pwmText,NumberStyles.None,CultureInfo.InvariantCulture,out int percent) &&
                percent>=1 && percent<=100 ? percent : 0;
            return degrees;
        }
        bool SetCustom(string angle, string power)
        {
            if (!Adjustable || running || awaitingIdle || link==null) return false;
            decimal degrees=ReadSettings(angle,power,3.6m);
            SelectMode(degrees==30m && TurnAvailable ? "T" : "C");
            ResetTurn();
            benchConfirmed=needRelease=false;
            blocks=sent=measured=sign=lastDelta=lastSteps=parts=turnNet=0;
            last=CustomValid ? "직접 설정" : "입력 확인";
            info=SingleTurn && CustomValid ? $"30°까지 PWM {chosenPower}%  ·  도달 후 80% 고정  ·  키를 놓으면 해제" :
                CustomValid ? $"명령각 {TargetAngle}  ·  PWM {chosenPower}%  ·  설정이 바뀌어 시험대 확인이 필요해요." :
                "회전각 3.6~90°와 PWM 1~100% 정수를 입력하세요.";
            return CustomValid;
        }
        void SetOpenSettings(string angle, string power)
        {
            if (!MotorOnly || running || awaitingIdle) return;
            ReadSettings(angle,power,.9m);
            benchConfirmed=openDone=false; sent=lastSteps=0;
            last="모터만 시험";
            info=!CustomValid ? "각도 0.9~90°와 PWM 1~100% 정수를 입력하세요." :
                $"입력 {angleText}°   ·   명령 {TargetAngle}   ·   {chosenSteps}반스텝   ·   무부하 상태와 덮개를 다시 확인하세요.";
        }
        void SelectMode(string choice)
        {
            if (running || !station || mode==choice) return;
            if (choice=="O" && !OpenAvailable) return;
            openDone=false; openTicket=null;
            benchConfirmed=needRelease=false;
            preview=false; mode=choice; fixture=true; quarter=mode=="Q" || mode=="C";
            ResetTurn();
            if (choice!="C" && choice!="T")
            {
                chosenSteps=choice=="Q" ? 100 : choice=="F" ? 10 : 8;
                chosenPower=choice=="F" ? 80 : 35;
                angleText=(chosenSteps*.9).ToString("0.#",CultureInfo.InvariantCulture);
                pwmText=chosenPower.ToString();
            }
            blocks=sent=measured=sign=lastDelta=lastSteps=parts=turnNet=0;
            last=choice=="" ? "센서 점검" : "시험 선택";
            info=choice=="" ? "모터 출력 없이 상태만 확인합니다." : "모터는 아직 정지 상태입니다. 아래 시험 조건을 확인하세요.";
            if (MotorOnly) info="회전각과 PWM을 입력하세요. 명령각은 0.9° 단위로 반올림합니다. 실제 회전은 미측정입니다.";
            Record("MODE",choice=="" ? "SENSOR" : choice);
        }
        void CheckBlockOnly()
        {
            if (running || finishing || loopPort!=0) return;
            if (link==null) { Begin(true); return; }
            benchConfirmed=needRelease=false;
            ResetTurn();
            blocks=sent=measured=lastDelta=lastSteps=parts=turnNet=sign=0;
            // Keep the current USB session. No arming, motor or stop command in this test.
            var trial=new GuardBenchRound(true,right);
            while (!trial.Finished)
            {
                var result=trial.Tick();
                if (!result.HasValue) continue;
                blocks=1; Record("GUARD",result.Value.ToString()); break;
            }
            last=blocks==1 ? Cue+" 성공" : "판정 미확인";
            info=Cue+" 판정만 검사했어요. 모터 명령 0회  ·  USB 연결 유지";
            Record("SIGNAL_ONLY",info);
        }
        void ConfirmBench()
        {
            if (!MayConfirm) return;
            benchConfirmed=true;
            ResetTurn();
            needRelease=false;
            blocks=sent=measured=sign=lastDelta=lastSteps=0;
            parts=turnNet=0;
            openDone=false;
            info=MotorOnly ? $"스페이스를 출력 종료까지 누르세요. 명령 {TargetAngle}  ·  {chosenSteps}반스텝  ·  PWM {chosenPower}%  ·  종료 시 해제" :
                SingleTurn ? $"스페이스를 누르면 {Cue} 후 30°까지 회전하고 80%로 유지해요. 놓으면 해제됩니다." :
                station ? (Custom ? $"{TargetAngle}  ·  PWM {chosenPower}%  ·  " : "")+"스페이스를 누를 때마다 한 번씩, 횟수 제한 없이 시험합니다." :
                quarter ? "스페이스를 누르는 동안 90°까지 구간별로 회전합니다. 키를 놓으면 중단합니다." :
                fixture ? "스페이스를 회전 확인까지 누르세요. 한 번 누를 때마다 1회씩, 최대 3회입니다." :
                "키를 누른 뒤 첫 방어까지 약 2초 걸려요.";
        }
        void Begin(bool dry)
        {
            if (probe || running || finishing || (dry && link != null)) return;
            if (!dry && (!MayConfirm || !benchConfirmed || needRelease || Cooling ||
                (loopPort==0 && !Application.isFocused))) return;
            if (dry || !NextStroke) blocks = sent = measured = sign = lastDelta = lastSteps = 0;
            preview = dry; fault = false; running = true;
            if (dry) fixture=quarter=false;
            parts=turnNet=0; continueAt=0;
            ResetTurn();
            if (quarter || SingleTurn) lastSteps=0;
            releasedDelta=null;
            waiting = armed = false; round = null;
            nextAttack = now + .6; deadline = now + (SingleTurn ? 30 : 26);
            last = "준비";
            info = dry ? "모터 명령 없이 실제 게임 판정만 반복합니다." : "스페이스를 놓거나 창을 벗어나면 중단합니다.";
            if (!dry && MotorOnly)
            {
                openTicket=announcedTicket;
                nextAttack=now+.75; deadline=now+3.1; request=now; beat=0;
                Record("BEGIN",$"UNLOADED input={angleText} command={TargetAngle} steps={chosenSteps} PWM={chosenPower} DIR {direction}");
                Send($"OA,{openTicket},{OpenArgs}");
                return;
            }
            Record("BEGIN", dry ? "NO_DEVICE" : SingleTurn ? $"30 deg PWM={chosenPower} HOLD=80 DIR {direction}" :
                Custom ? $"CUSTOM degrees={angleText} steps={chosenSteps} PWM={chosenPower} DIR {direction}" :
                (quarter ? "UNLOADED90 DIR " : station && mode=="S" ? "SHORT35 DIR " : fixture ? "FIXTURE80 DIR " : "DIR ")+direction);
            if (!dry)
            {
                Send(Custom ? $"TA,{ticket},{CustomArgs}" : station ? $"TA,{ticket},{mode},{direction}" :
                    (quarter ? "ARM90," : fixture ? "ARM80," : "ARM,") + ticket + "," + direction);
                request = now; beat = 0;
            }
        }
        void Complete()
        {
            holding=releasing=false;
            running = armed = waiting = false; round = null;
            if (NextStroke)
            {
                needRelease=true;
                retryAt=now+1.5;
                last=$"{measured}회 완료";
                info=SingleTurn ? $"도달 {Math.Abs(lastDelta)*360f/4096:F1}°   ·   {TurnSummary}   ·   출력 해제" :
                    $"스페이스를 놓으세요. 잠시 뒤 다시 누르면 다음 {Cue} 시험을 시작합니다.";
                Record("STROKE",info);
            }
            else
            {
                benchConfirmed=false;
                last = "완료";
                info = preview ? Cue+" 5회 확인  ·  USB 명령 없음" :
                    fixture ? "3회 완료  ·  스페이스를 놓고 다시 시험하려면 시험대와 남은 줄 길이를 확인하세요." :
                    $"방어와 엔코더 응답을 {Limit}회 확인했어요. 스페이스를 놓으세요.";
                Record("COMPLETE", info);
            }
            // The board releases both bridges and changes the token after the last OK.
            if (link!=null) WaitForIdle(false);
            if (Arg("-guardPreview")=="1") FinishAuto(0);
        }

        static string Reason(string code) => code switch
        {
            "1" => "AS5600 센서 배선과 자석 위치를 확인하세요.",
            "2" => "통신 신호가 끊겼거나 제한 시간이 지났어요.",
            "3" => "모터 구동 시간 초과",
            "4" => "명령 순서 또는 간격 오류",
            "5" => "예상 범위를 벗어난 축 움직임",
            "6" => "회전 미확인  ·  전원, 축과 센서를 점검하세요.",
            "7" => "목표 각도 도달 미확인  ·  추가로 감지 않고 멈췄어요.",
            "8" => "유지 중 목표에서 약 3° 이상 벗어나 출력을 껐어요.",
            "9" => "회전 방향이 예상과 다르거나 축이 되돌아와 출력을 껐어요.",
            "10" => "목표 초과 또는 급격한 축 움직임으로 출력을 껐어요.",
            _ => "보드 오류 " + code
        };
        void ReadDiagnostic(string line)
        {
            bool integrated=line.StartsWith("ASGT,",StringComparison.Ordinal);
            var p=line.Split(',');
            if (p.Length!=(integrated ? 13 : 12) || p[1]!=Hand || integrated && p[12]!="0" && p[12]!="1") return;
            int[] v=new int[11];
            for (int i=2;i<=10;i++) if (!int.TryParse(p[i],out v[i])) return;
            if (v[2]<0 || (v[3]!=100 && v[3]!=400) || v[4]<0 || v[4]>1 || v[5]<0 || v[5]>1 ||
                v[6]<-1 || v[6]>5 || v[7]<-1 || v[7]>255 || v[8]<-1 || v[8]>4095 ||
                v[9]<-1 || v[9]>255 || v[10]<-1 || v[10]>4095 ||
                (v[7]>=0 && (v[6]!=0 || v[8]<0))) return;
            if ((known && (!station || !integrated)) || (seen>0 && monitorOnly==integrated))
            { Fail("펌웨어가 변경됐어요. 다시 연결하세요.","diagnostic profile change",true); return; }
            string label=p[11];
            if (v[7]>=0)
            {
                int flags=v[7]&0x38;
                string expected=(flags&24)==24 ? "STATUS_INVALID" : (flags&16)!=0 ? "FIELD_WEAK" :
                    (flags&8)!=0 ? "FIELD_STRONG" : flags==32 ? "MAG_OK" : "NO_MAGNET";
                if (label!=expected) return;
            }
            else if (label!="BUS_INIT" && label!="NO_ACK" && label!="TIMEOUT" && label!="BUS_ERROR" && label!="READ_ERROR") return;
            bool gap=lastSeq>=0 && (v[2]!=lastSeq+1 || now-lastDiag>.45);
            if (gap) { missing++; streak=0; zero=-1; }
            if (seen==0 || label!=field || gap) Record("SENSOR",label+" status="+v[7]+" seq="+v[2]);
            lastSeq=v[2]; lastDiag=now; field=label; monitorOnly=!integrated;
            driveReady=integrated && p[12]=="1";
            khz=v[3]; dataPin=v[4]; clockPin=v[5]; ack=v[6]; statusBits=v[7]; rawField=v[8]; agc=v[9]; magnitude=v[10];
            history[seen%100]=label=="MAG_OK" ? 2 : statusBits<0 || label=="STATUS_INVALID" ? 0 : 1;
            seen++;
            if (statusBits>=0 && label!="STATUS_INVALID") readable++;
            if (Good) { good++; streak++; } else { zero=-1; streak=0; }
            if (monitorOnly) { lastStatus=now; awaitingIdle=lostResponse=false; }
            if ((!Good && !MotorOnly) || gap || !driveReady)
            {
                benchConfirmed=false;
                if (running) Fail("센서 상태가 바뀌어 모터를 정지했어요.",label);
            }
            if (sensorLogPath==null) return;
            try
            {
                if (sensorLog==null)
                {
                    sensorLog=new StreamWriter(sensorLogPath,false,new UTF8Encoding(true)) { AutoFlush=true };
                    sensorLog.WriteLine("pc_time,tag,hand,sequence,kHz,SDA,SCL,ack,status,raw,agc,magnitude,result,pwm_ready");
                }
                sensorLog.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+","+line+(integrated?"":","));
            }
            catch (IOException) { sensorLogPath=null; }
        }
        void Parse(string line)
        {
            if (link==null || finishing || wrongHand) return;
            int comma=line.IndexOf(',');
            if (comma>0 && line.Length>comma+2 && line[comma+2]==',' && line[comma+1]==(right ? 'L' : 'R'))
            {
                string tag=line.Substring(0,comma);
                if (tag=="GT" || tag=="ASGT" || tag=="AS56" || tag=="G7" || tag=="G8" ||
                    tag=="G9" || tag=="I" || tag=="TCAP" || tag=="T30" || tag=="OCAP")
                {
                    wrongHand=true;
                    if (running) Send("X");
                    running=armed=waiting=benchConfirmed=false;
                    ResetTurn();
                    ticket=null; fault=true;
                    last="좌우 불일치";
                    info=(right ? "왼손" : "오른손")+" 보드가 응답했어요. 연결 해제 후 손과 COM 번호를 확인하세요.";
                    Record("WRONG_HAND",Hand);
                    if (loopPort!=0 || probe) FinishAuto(6);
                    return;
                }
            }
            if (right && station && !running && !awaitingIdle && announcedTicket!=null && line==$"OCAP,R,{announcedTicket},1,100,100")
            {
                if (openCapability==null) Record("OPEN_READY","1-100 half steps / no angle measurement");
                openCapability=announcedTicket;
                return;
            }
            if (station && announcedTicket!=null && !running && line.StartsWith("T30,",StringComparison.Ordinal))
            {
                string prefix=$"T30,{Hand},{announcedTicket},341,36,80";
                if (right) {
                    if (line!=prefix+",0" && line!=prefix+",1" && line!=prefix+",-1") return;
                    int next=line==prefix+",0" ? 0 : line==prefix+",1" ? 1 : -1;
                    if (next!=encoderSign) {
                        if (!MotorOnly && (next==0 || encoderSign!=0 || SingleTurn)) benchConfirmed=false;
                        encoderSign=next;
                        Record("DIRECTION",encoderSign.ToString());
                        if (next!=0) info="오른손 엔코더 방향 확인 완료  ·  30° 유지 시험을 선택할 수 있어요.";
                    }
                }
                else if (line!=prefix) return;
                if (turnTicket==null) Record("TURN_READY","30 deg / hold 80");
                turnTicket=announcedTicket;
                return;
            }
            if (station && announcedTicket!=null && !running && line==$"TCAP,{Hand},{announcedTicket},4,100,100")
            {
                if (capabilityTicket==null) Record("ADJUSTABLE","4-100 half steps / PWM 1-100");
                capabilityTicket=announcedTicket;
                return;
            }
            if (line.StartsWith("ASGT,"+Hand+",",StringComparison.Ordinal) || (!right && line.StartsWith("AS56,L,",StringComparison.Ordinal)))
            { ReadDiagnostic(line); return; }
            if (!right && !station && fixture && !quarter && !running && ticket!=null && line=="CAP80,L,"+ticket+",10")
            {
                if (probe && !canExtend) Record("CAP80","10 half steps supported");
                canExtend=true;
                return;
            }
            if (line.StartsWith("rst:",StringComparison.Ordinal))
            {
                Record("BOARD_BOOT",line.Split(',')[0]);
                capabilityTicket=announcedTicket=turnTicket=openCapability=null;
                ticket=null; streak=0;
                if (right) encoderSign=0;
                benchConfirmed=canExtend=false;
                if (running) Fail("보드 재시작으로 구동을 중단했어요.","board boot");
                return;
            }
            bool incomingStation=line.StartsWith("GT,"+Hand+",",StringComparison.Ordinal);
            if (right && !incomingStation) return;
            bool incomingQuarter=incomingStation ? mode=="Q" || mode=="C" : line.StartsWith("G9,L,",StringComparison.Ordinal);
            bool incomingFixture=incomingStation || incomingQuarter || line.StartsWith("G8,L,",StringComparison.Ordinal);
            if (!incomingFixture && !line.StartsWith("G7,L,",StringComparison.Ordinal)) return;
            var p = line.Split(',');
            if (p.Length<5 || p[2].Length!=8 || !uint.TryParse(p[2],NumberStyles.HexNumber,CultureInfo.InvariantCulture,out _))
            {
                benchConfirmed=false;
                if (!awaitingIdle) Fail("보드 응답 형식 오류", "bad board packet");
                return;
            }
            if (monitorOnly || (known && (incomingStation!=station || incomingFixture!=fixture || incomingQuarter!=quarter)))
            {
                benchConfirmed=false;
                if (!awaitingIdle) Fail("펌웨어가 변경됐어요. USB 연결을 다시 확인하세요.", "profile changed");
                return;
            }
            station=incomingStation;
            fixture=incomingFixture;
            quarter=incomingQuarter;
            known = true;
            if (station && !running && (p[3]=="IDLE" || p[3]=="WAIT"))
            {
                if (MotorOnly && announcedTicket!=p[2]) benchConfirmed=false;
                announcedTicket=p[2];
            }
            if (MotorOnly && !running && p.Length==5 && (p[3]=="WAIT" && p[4]=="-1" ||
                p[3]=="IDLE" && int.TryParse(p[4],out int idleAngle) && idleAngle>=0 && idleAngle<4096))
            {
                if (awaitingIdle && p[2]==stoppedTicket) return;
                if (awaitingIdle && loopPort!=0) FinishAuto(openDone ? 0 : 3);
                ticket=stoppedTicket=null;
                awaitingIdle=lostResponse=false;
                sensorFault=p[3]=="WAIT";
                lastStatus=now; lastBytes=link.BytesRead; lastInvalid=link.InvalidBytes;
                return;
            }
            if (station && p[3]=="WAIT" && p.Length==5 && p[4]=="-1")
            {
                if (MotorOnly && running && !armed && p[2]==openTicket) return;
                if (running) { Fail("센서 미확인  ·  구동 중단",line); return; }
                if (ticket!=null || awaitingIdle) Record("LOCKED","WAIT");
                ticket=stoppedTicket=null;
                benchConfirmed=awaitingIdle=lostResponse=false;
                lastStatus=now; lastBytes=link.BytesRead; lastInvalid=link.InvalidBytes;
                sensorFault=true;
                if (probe && ++samples==20) { Record("PROBE_WAIT","sensor not ready"); CloseLink(); FinishAuto(3); }
                return;
            }
            if (p[3]=="ERR")
            {
                benchConfirmed=false;
                lostResponse=false;
                sensorFault = p[4]=="1";
                if (!awaitingIdle) Fail(Reason(p[4]),line);
                else if (sensorFault) { fault=true; info=Reason("1"); }
                return;
            }
            if (awaitingIdle && (p[3]!="IDLE" || p[2]==stoppedTicket)) return;
            if (running && MotorOnly)
            {
                if (p[2]!=openTicket) { Fail("보드 세션이 바뀌어 시험을 중단했어요.",line); return; }
                if (!armed && p[3]=="IDLE") return;
                if (lastSteps==0 && line==$"GT,R,{openTicket},OARM,{OpenArgs},0")
                {
                    armed=true; lastStatus=now;
                    return;
                }
                if (waiting && p.Length==8 && int.TryParse(p[7],out int emitted) && emitted>=lastSteps && emitted<=chosenSteps &&
                    line==$"GT,R,{openTicket},OPULSE,{OpenArgs},{emitted}")
                {
                    lastSteps=emitted; lastStatus=now;
                    info=$"보드 출력 {lastSteps} / {chosenSteps}반스텝   ·   스페이스를 놓으면 중단합니다.";
                    return;
                }
                if (!waiting || line!=$"GT,R,{openTicket},ODONE,{OpenArgs},{chosenSteps}")
                { Fail("무부하 시험 응답 불일치",line); return; }
                lastSteps=chosenSteps;
                running=armed=waiting=benchConfirmed=false; openDone=true; openCooldown=now+1.55;
                openTicket=openCapability=null;
                last="출력 종료"; info=$"명령 {TargetAngle}  ·  {lastSteps}반스텝 출력 후 해제했어요. 실제 회전각은 미측정입니다.";
                Record("OUTPUT_ONLY",$"steps={lastSteps} PWM={chosenPower} command={TargetAngle} unmeasured");
                WaitForIdle(false);
                return;
            }
            // Only status packets contain an absolute angle. OK carries a sequence and a delta.
            if (p[3]=="IDLE" || p[3]=="ARM" || p[3]=="BUSY")
            {
                if (p.Length!=5 || !int.TryParse(p[4],out int raw) || raw<0 || raw>4095)
                {
                    benchConfirmed=false;
                    sensorFault=true;
                    if (!awaitingIdle) Fail("AS5600 각도 값이 유효하지 않아요.",line);
                    return;
                }
                if ((ticket == p[2] && running) || (!running && p[3]=="IDLE"))
                {
                    sensorRaw = raw;
                    sensorPort = loopPort != 0 ? "가상" : "COM"+com;
                    if (p[3]=="BUSY") Record("BUSY_RAW",raw.ToString());
                }
            }
            if (!running)
            {
                if (p[3]!="IDLE") return;
                if (awaitingIdle)
                {
                    if (NextStroke && (fault || sensorFault || now-lastStatus>.42 ||
                        !uint.TryParse(stoppedTicket,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out uint previous) ||
                        unchecked(previous+0x9E3779B9u).ToString("X8")!=p[2]))
                    {
                        benchConfirmed=false;
                        info="보드 응답이 바뀌어 다음 시험을 취소했어요. 시험대를 다시 확인하세요.";
                        Record("CANCEL","unexpected idle token or delay");
                    }
                    awaitingIdle = sensorFault = false;
                    stoppedTicket = null;
                    if (lostResponse)
                    {
                        lostResponse=fault=false;
                        last="수신 복구";
                        info="엔코더 응답이 돌아왔어요. 모터는 정지 상태입니다.";
                        Record("RX_RECOVERED","AS5600 "+sensorRaw);
                    }
                    Record("USB_READY","AS5600 "+sensorRaw);
                    // Test runner exits only after the same connection returns to idle.
                    if (loopPort!=0 && !NextStroke) FinishAuto(fault || measured!=Limit ? 3 : 0);
                }
                else if (ticket != p[2])
                {
                    if (station) sensorFault=false;
                    if (probe && ticket != null) { Fail("검사 중 보드 재시작", "session changed"); return; }
                    if (ticket!=null) { zero=-1; streak=0; Record("SESSION_CHANGED","new board session while idle"); }
                    Record("IDLE","AS5600 "+sensorRaw);
                    last=ticket!=null ? "보드 재연결" : "연결됨";
                    info=ticket!=null ? "대기 중 보드 세션 변경  ·  전원과 USB 상태를 확인하세요." :
                        station ? "통합 보드 연결  ·  현재 출력은 꺼져 있어요." :
                        quarter ? "90° 전용  ·  와이어와 하중을 분리하고 고정 시험대 덮개를 확인하세요." :
                        fixture ? "고정 시험대 전용  ·  사람에게 연결하지 마세요. 스페이스 한 번에 1회 동작합니다." :
                        "엔코더 인식 완료  ·  팔과 와이어를 분리한 경우에만 시험하세요.";
                    benchConfirmed=canExtend=false;
                }
                ticket=p[2];
                lastStatus=now;
                lastBytes=link.BytesRead; lastInvalid=link.InvalidBytes;
                if (!probe && loopPort==0)
                {
                    idleSamples++;
                    if (now>=nextHealth)
                    {
                        Record("RX_IDLE",$"samples={idleSamples} AS5600={sensorRaw} invalid_total={lastInvalid}");
                        nextHealth=now+10;
                        idleSamples=0;
                    }
                }
                if (probe && ++samples == 20)
                {
                    Record("PROBE_OK","COM"+com+" 20 IDLE / AS5600 "+sensorRaw);
                    CloseLink();
                    FinishAuto(0);
                }
                return;
            }
            if (ticket!=p[2]) { Fail("보드가 재시작되거나 시험이 중단됐어요.",line); return; }
            if (p[3]=="IDLE" && !armed) return;
            if (p[3]=="ARM" || (p[3]=="BUSY" && waiting))
            {
                if (p[3]=="ARM") armed=true;
                lastBytes=link.BytesRead; lastInvalid=link.InvalidBytes;
                lastStatus=now;
                return;
            }
            if (SingleTurn && (p[3]=="HOLD" || p[3]=="TURN" || p[3]=="HALT"))
            {
                bool halt=p[3]=="HALT";
                if (!waiting || p.Length!=(halt ? 6 : 7) ||
                    !int.TryParse(p[4],out int count) || count<0 || count>36 ||
                    !int.TryParse(p[5],out int angle) || angle< -2048 || angle>2047)
                { Fail("30° 측정값 오류",line); return; }
                if (halt)
                {
                    turnNet=angle; lastSteps=count;
                    Record("HALT",$"steps={count} delta={angle}");
                    return;
                }
                if (!int.TryParse(p[6],out int current) || current< -2048 || current>2047 ||
                    count==0 || (reached.HasValue && count!=lastSteps))
                { Fail("30° 응답 불일치",line); return; }
                lastSteps=count;
                if (p[3]=="HOLD")
                {
                    if (!AtThirty(angle) || (reached.HasValue && reached.Value!=angle) ||
                        Math.Abs(ExpectedSign*current-341)>34 || afterRelease.HasValue)
                    { Fail("목표 위치 유지 실패",line); return; }
                    if (!reached.HasValue)
                    {
                        reached=angle; holdAt=now; holding=true;
                        Record("HOLD",$"PWM=80 steps={count} arrival={angle}");
                    }
                    turnNet=current;
                    if (!releasing)
                    {
                        last="80% 유지 중";
                        info=$"도달 {Math.Abs(angle)*360f/4096:F1}°   ·   현재 {Math.Abs(current)*360f/4096:F1}°   ·   키를 놓으면 해제";
                    }
                }
                else
                {
                    if (!releasing || !reached.HasValue || afterRelease.HasValue || Math.Abs(ExpectedSign*angle-341)>34)
                    { Fail("출력 해제 응답 불일치",line); return; }
                    turnNet=angle; afterRelease=current; releasedDelta=reached;
                    Record("TURN",$"before_off={angle} after_65ms={current}");
                }
                lastStatus=now;
                return;
            }
            if (quarter && p[3]=="PART")
            {
                if (!waiting || continueAt!=0 || releasedDelta.HasValue || p.Length!=7 ||
                    !int.TryParse(p[4],out int part) || part!=parts+1 || part>13 ||
                    !int.TryParse(p[5],out int steps) || steps<=lastSteps || steps>lastSteps+8 || steps>TargetSteps ||
                    !int.TryParse(p[6],out int net) || net< -TargetCounts-34 || net>TargetCounts+34 ||
                    Math.Abs(net)-Math.Abs(turnNet)<34 || Math.Abs(net-turnNet)>148 ||
                    turnNet*net<0 || sign*net<0)
                { Fail("구간 측정 불일치",line); return; }
                parts=part; lastSteps=steps; turnNet=net;
                last=$"{part}구간 측정";
                info=$"실측 {Math.Abs(net)*360f/4096f:F1}°  /  목표 {TargetAngle}   ·   스페이스를 놓으면 중단합니다.";
                Record("PART",$"part={part} steps={steps} net={net}");
                request=lastStatus=now;
                if (Math.Abs(net)>=TargetMinimum) releasedDelta=net;
                else if (part<13 && steps<TargetSteps) continueAt=now+.30;
                return;
            }
            if (fixture && !quarter && !SingleTurn && p[3]=="TRACE")
            {
                int steps=8;
                if (!waiting || releasedDelta.HasValue || p.Length!=(station || canExtend ? 8 : 7) || p[4]!="1" ||
                    ((station || canExtend) && (!int.TryParse(p[7],out steps) || steps<8 || steps>10 || station && mode=="S" && steps!=8)) ||
                    !int.TryParse(p[5],out int before) || before < -136 || before > 136 ||
                    !int.TryParse(p[6],out int after) || after < -136 || after > 136)
                { Fail("센서 변화량 기록 오류",line); return; }
                lastSteps=steps;
                Record("TRACE",$"before_off={before} after_65ms={after} steps={steps}");
                if (Math.Abs(before)>=34 && before*after>0) releasedDelta=after;
                return;
            }
            if (p[3]!="OK" || p.Length!=6 || !waiting || !int.TryParse(p[4],out int seq) || seq!=(fixture ? 1 : sent) ||
                !int.TryParse(p[5],out int delta) || delta < -1058 || delta > 1058 ||
                (SingleTurn ? !AtThirty(delta) || !releasing || !afterRelease.HasValue :
                 quarter ? Math.Abs(delta)<TargetMinimum || Math.Abs(delta)>TargetCounts+34 : Math.Abs(delta)>136 || Math.Abs(delta)<34) ||
                (fixture && releasedDelta!=delta) || (sign!=0 && sign*delta<0))
            { Fail("엔코더 응답이 일치하지 않아요.",line); return; }
            sign=Math.Sign(delta);
            lastBytes=link.BytesRead; lastInvalid=link.InvalidBytes;
            lastStatus=now; measured++; waiting=false; lastDelta=delta;
            last="회전 확인";
            Record("ENCODER",delta.ToString());
            if (fixture || measured==Limit) Complete();
        }

        void Update()
        {
            now = Time.realtimeSinceStartupAsDouble;
            double dt=now-frame; frame=now;
            if (finishing)
            {
                if (now>=quitAt) Application.Quit(exitCode);
                return;
            }
            try
            {
                if (probe)
                {
                    // Read only. Never run the input, arming or command paths in this mode.
                    link?.Poll(Parse);
                    if (!finishing && now-lastStatus > (ticket != null ? .42 : 5.0))
                        Fail(HandName+" 보드 대기 응답이 없어요.", "probe timeout");
                    return;
                }
                var kb=Keyboard.current;
                bool held=kb!=null && kb.spaceKey.isPressed;
                bool escape=kb!=null && kb.escapeKey.wasPressedThisFrame;
                bool release=loopPort==0 && !held;
#if R7_GUARD_CAPTURE
                if (loopPort!=0 && running && armed && waiting)
                {
                    // Simulate input loss only on the TCP test rig, never on a COM port.
                    switch (Arg("-guardTestStop"))
                    {
                        case "focus": OnApplicationFocus(false); return;
                        case "release": release=true; break;
                        case "between": release=quarter && parts>0 && continueAt>0; break;
                        case "escape": escape=true; break;
                    }
                }
#endif
                if (escape)
                {
                    if (running || link!=null) Stop("사용자 정지");
                    else Application.Quit();
                    return;
                }
                if (running && !preview && dt>.18) { Stop("프레임 지연으로 중단했어요."); return; }
                if (loopPort!=0 && holding && now-holdAt>=1.2) release=true;
                if (running && SingleTurn && holding && release && (loopPort!=0 || Application.isFocused))
                {
                    // One-way release. No heartbeat or retry while waiting for the post-release sample.
                    holding=false; releasing=true; request=now;
                    Send("TR,"+ticket);
                    last="출력 해제 중";
                    Record("RELEASE","space up");
                }
                if (running && !preview && ((release && !releasing) || (loopPort==0 && !Application.isFocused)))
                {
                    Stop(loopPort==0 && !Application.isFocused ? "창을 벗어나 모터를 정지했어요." :
                        sent==0 ? "구동 전에 키를 놓았어요. 모터 명령은 0회입니다." : "키를 놓아 시험을 멈췄어요.");
                    return;
                }
                link?.Poll(Parse);
                if (finishing || wrongHand) return;
                if (station && benchConfirmed && !Fresh)
                {
                    benchConfirmed=false;
                    if (running) { Fail("센서 진단 수신이 중단됐어요.","stale ASGT"); return; }
                }
                if (awaitingIdle)
                {
                    if (NextStroke && now-lastStatus>.42) { ResponseTimeout(); return; }
                    if (loopPort!=0 && now-lastStatus>2) FinishAuto(4);
                    return;
                }
                if (link!=null && now-lastStatus>(known ? .42 : 5.0))
                { ResponseTimeout(); return; }
                bool pressed=kb!=null && held && kb.spaceKey.wasPressedThisFrame;
                if (!running && loopPort!=0 && (ticket!=null || Arg("-guardMode")=="O" && OpenReady))
                {
                    // Test input is confined to the loopback rig. No COM port here.
                    pressed=false;
                    // Let the screenshot player finish opening its first window before simulating a press.
                    if (!autoStarted && station && capture!=null && !Application.isBatchMode && seen<18) return;
                    if (!autoStarted && (!station || StationReady || Arg("-guardMode")=="O" && OpenReady))
                    {
                        autoStarted=true;
                        if (station)
                        {
                            string choice=Arg("-guardMode");
                            if (choice=="C")
                            {
                                if (!SetCustom(Arg("-testAngle"),Arg("-testPwm"))) { FinishAuto(5); return; }
                            }
                            else if (choice=="O" && OpenReady)
                            {
                                SelectMode(choice);
                                SetOpenSettings(Arg("-testAngle")??angleText,Arg("-testPwm")??pwmText);
                                if (!CustomValid) { FinishAuto(5); return; }
                            }
                            else if (choice=="S" || choice=="F" || choice=="Q") SelectMode(choice);
                            else { FinishAuto(5); return; }
                        }
                        ConfirmBench(); pressed=true;
                    }
                    else if (NextStroke)
                    {
                        string test=Arg("-guardTestStop");
                        bool series=(test=="series" && measured<3) || (test=="repeat" && measured<5);
                        held=!series || !Cooling;
                        pressed=series && !Cooling;
                        if (!series && !Cooling) { FinishAuto(0); return; }
                    }
                }
                if (!running && NextStroke && !held && (loopPort!=0 || kb!=null))
                {
                    needRelease=false;
                    if (!SingleTurn) info=$"다음 {Cue} 시험은 {measured+1}회차입니다. 남은 이동 거리를 확인하고 다시 누르세요.";
                }
                if (!running && pressed && (needRelease && NextStroke || Cooling))
                {
                    info="스페이스를 놓고 대기가 끝나면 다시 누르세요.";
                    Record("BLOCKED","WAIT_FOR_RELEASE_OR_COOLDOWN");
                    return;
                }
                if (!running && loopPort==0 && pressed &&
                    (!MayConfirm || !benchConfirmed))
                {
                    info=!MayConfirm ? LockLabel :
                        MotorOnly || quarter ? "와이어와 하중 분리 및 덮개를 확인하세요." :
                        fixture ? "시험대 고정과 방호 덮개를 먼저 확인하세요." : "팔과 와이어를 분리해야 실물 시험을 할 수 있어요.";
                    Record("BLOCKED",link==null ? "NO_USB" : !MayConfirm ? LockLabel+" "+field : "SPOOL_NOT_CONFIRMED");
                    return;
                }
                if (!running && pressed && benchConfirmed) Begin(false);
                if (!running) return;
                if (now>deadline) { Fail("시험 제한 시간 초과","deadline"); return; }
                if (!preview && MotorOnly)
                {
                    if (now-beat>=.055) { Send("H,"+openTicket); beat=now; }
                    if (!armed || waiting)
                    {
                        if (!armed ? now-request>.45 : now-lastStatus>.25 || now-request>.25+.020*chosenSteps)
                            Fail("무부하 시험 응답 지연","output timeout");
                        return;
                    }
                    if (now>=nextAttack)
                    {
                        if (now-lastStatus>.18) { Fail("출력 준비 응답 지연","stale OARM"); return; }
                        request=now; waiting=true; sent++;
                        Send($"OB,{openTicket},{OpenArgs}");
                        last="출력 중";
                        Record("COMMAND",$"{TargetAngle} PWM={chosenPower}% / {chosenSteps} half steps");
                    }
                    return;
                }
                if (!preview)
                {
                    if (releasing)
                    {
                        if (now-request>.30) Fail("출력 해제 응답 지연","release timeout");
                        return;
                    }
                    if (holding && now-lastStatus>.18) { Fail("유지 응답 지연","hold timeout"); return; }
                    if (now-beat>=.055) { Send("H,"+ticket); beat=now; }
                    if (holding) return;
                    if (quarter && waiting && continueAt>0 && now>=continueAt)
                    {
                        if (now-lastStatus>.18 || now-request>.50)
                        { Fail("후속 구간 응답 지연","stale quarter continuation"); return; }
                        Send(Custom ? $"TB,{ticket},{CustomArgs},{parts+1}" : "NEXT90,"+ticket+","+(parts+1));
                        continueAt=0; request=now;
                        Record("CONTINUE","part="+(parts+1));
                    }
                    if (!armed || waiting)
                    {
                        if (now-request>(SingleTurn && waiting ? .95 : .68)) Fail("보드 확인 응답이 늦어 중단했어요.","ack timeout");
                        return;
                    }
                }
                if (now<nextAttack) return;
                if (round==null) { round=new GuardBenchRound(true,right); simTime=0; last=Cue+" 판정 중"; }
                simTime+=Math.Min(dt,.05)*4;
                while (simTime>=GuardBenchRound.Dt)
                {
                    simTime-=GuardBenchRound.Dt;
                    var result=round.Tick();
                    if (result.HasValue)
                    {
                        blocks++;
                        last=Cue+" 성공";
                        Record("GUARD",result.Value.ToString());
                        round=null; nextAttack=now+.6;
                        if (!preview)
                        {
                            waiting=true; request=now;
                            Send(Custom ? $"TB,{ticket},{CustomArgs},1" : station ? $"TB,{ticket},{mode},1" : quarter ? "B90,"+ticket+",1" :
                                fixture ? "B80,"+ticket+(canExtend ? ",1,10" : ",1") : "B,"+ticket+","+(sent+1));
                            sent++;
                            Record("COMMAND",(SingleTurn ? $"30° PWM={chosenPower}% HOLD=80% / max 36" :
                                Custom ? $"{TargetAngle} PWM={chosenPower}% / max {chosenSteps}" :
                                quarter ? "90 deg / max 100" : canExtend || station && mode=="F" ? "max 10" : "8")+" half steps / last raw "+sensorRaw);
                        }
                        if (blocks==Limit && preview) Complete();
                        break;
                    }
                    if (round.Finished) { Fail(Cue+" 판정 실패  ·  구동 명령 없이 종료했어요.","no game event"); break; }
                }
            }
            catch (Win32Exception e) when (loopPort == 0) { PortFailed(e); }
            catch (IOException e) { Fail("USB 통신 오류  ·  보드와 케이블을 확인하세요.",e.ToString(),true); }
            catch (Exception e) { Fail("처리 오류로 구동을 중단했어요.",e.ToString()); }
        }

#if R7_GUARD_CAPTURE
        void LateUpdate()
        {
            if (capture!=null && (measured==3 || (preview && blocks==3) || finishing))
            {
                ScreenCapture.CaptureScreenshot(capture);
                capture=null;
            }
        }
#endif
        void OnApplicationFocus(bool focus)
        {
            if (focus || probe || link==null) return;
            if (running) Stop("창을 벗어나 모터를 정지했어요.");
            else if (benchConfirmed)
            {
                benchConfirmed=false;
                info="창을 벗어나 구동 준비를 취소했어요. USB 연결은 유지됩니다.";
                Record("SPOOL","FOCUS_LOST");
            }
        }
        void OnDisable() { CloseLink(); log?.Dispose(); log=null; sensorLog?.Dispose(); sensorLog=null; }
    }
}
#endif
