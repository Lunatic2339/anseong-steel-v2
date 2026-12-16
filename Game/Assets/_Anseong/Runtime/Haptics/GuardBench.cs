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
        bool fixture;
        int Limit => fixture && !preview ? 1 : 5;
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

        void Start()
        {
            Application.targetFrameRate = 60;
            Application.runInBackground = true; // Continue listening while unfocused. Drive still requires focus.
            QualitySettings.vSyncCount = 0;
            if (!Application.isBatchMode) Screen.SetResolution(1040, 660, false);
            now = frame = Time.realtimeSinceStartupAsDouble;
            try
            {
                string path = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs");
                Directory.CreateDirectory(path);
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
                awaitingIdle = fixture = false; stoppedTicket = null; releasedDelta=null;
                lostResponse=false; lastBytes=lastInvalid=idleSamples=0; nextHealth=now+10;
                preview = sensorFault = false;
                blocks = sent = measured = lastDelta = 0;
                last = "연결 확인 중";
                info = "왼손 전용 펌웨어의 응답을 기다리는 중";
                Record("CONNECT", loopPort != 0 ? "SIMULATOR" : "COM" + com);
            }
            catch (Win32Exception e) when (loopPort == 0) { PortFailed(e); }
            catch (Exception e) { Fail("연결을 시작하지 못했어요. 로그를 확인하세요.", e.ToString()); }
        }

        void PortFailed(Win32Exception e)
        {
            string hint = e.NativeErrorCode switch
            {
                2 or 3 => "연결된 보드의 COM 번호를 확인하세요.",
                5 or 32 => "시리얼 모니터 등 포트를 쓰는 앱을 닫으세요.",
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
                try { if (known && !probe) old.Send("X"); } catch (Exception) { }
                old.Dispose();
            }
            known = armed = waiting = benchConfirmed = awaitingIdle = false;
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
        // Keep the same USB handle. Require a fresh IDLE and a new user confirmation before ARM.
        void WaitForIdle(bool requestStop)
        {
            if (!awaitingIdle) stoppedTicket = ticket;
            awaitingIdle = true;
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
        void Begin(bool dry)
        {
            if (probe || running || finishing || (dry && link != null)) return;
            if (!dry && (!known || ticket==null || (loopPort==0 && (!benchConfirmed || !Application.isFocused)))) return;
            preview = dry; fault = false; running = true;
            if (dry) fixture=false;
            releasedDelta=null;
            blocks = sent = measured = sign = lastDelta = 0;
            waiting = armed = false; round = null;
            nextAttack = now + .6; deadline = now + 26;
            last = "준비";
            info = dry ? "모터 명령 없이 실제 게임 판정만 반복합니다." : "스페이스를 놓거나 창을 벗어나면 중단합니다.";
            Record("BEGIN", dry ? "NO_DEVICE" : (fixture ? "FIXTURE80 DIR " : "DIR ")+direction);
            if (!dry)
            {
                link.Send((fixture ? "ARM80," : "ARM,") + ticket + "," + direction);
                request = now; beat = 0;
            }
        }
        void Complete()
        {
            running = armed = waiting = benchConfirmed = false; round = null;
            last = "완료";
            info = preview ? "방어 5회 확인  ·  USB 명령 없음" :
                loopPort != 0 ? $"가상 보드 응답 {Limit}회 확인  ·  실물 미연결" : $"방어와 엔코더 응답을 {Limit}회 확인했어요. 스페이스를 놓으세요.";
            Record("COMPLETE", info);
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
            _ => "보드 오류 " + code
        };
        void Parse(string line)
        {
            if (link==null || finishing) return;
            if (line.StartsWith("rst:",StringComparison.Ordinal))
            {
                Record("BOARD_BOOT",line.Split(',')[0]);
                benchConfirmed=false;
                if (running) Fail("보드 재시작으로 구동을 중단했어요.","board boot");
                return;
            }
            bool incomingFixture=line.StartsWith("G8,L,",StringComparison.Ordinal);
            if (!incomingFixture && !line.StartsWith("G7,L,",StringComparison.Ordinal)) return;
            var p = line.Split(',');
            if (p.Length<5 || p[2].Length!=8 || !uint.TryParse(p[2],NumberStyles.HexNumber,CultureInfo.InvariantCulture,out _))
            {
                if (!awaitingIdle) Fail("보드 응답 형식 오류", "bad board packet");
                return;
            }
            if (known && incomingFixture!=fixture)
            {
                if (!awaitingIdle) Fail("펌웨어가 변경됐어요. USB 연결을 다시 확인하세요.", "profile changed");
                return;
            }
            fixture=incomingFixture;
            known = true;
            if (p[3]=="ERR")
            {
                lostResponse=false;
                sensorFault = p[4]=="1";
                if (!awaitingIdle) Fail(Reason(p[4]),line);
                else if (sensorFault) { fault=true; info=Reason("1"); }
                return;
            }
            if (awaitingIdle && (p[3]!="IDLE" || p[2]==stoppedTicket)) return;
            // Only status packets contain an absolute angle. OK carries a sequence and a delta.
            if (p[3]=="IDLE" || p[3]=="ARM" || p[3]=="BUSY")
            {
                if (p.Length!=5 || !int.TryParse(p[4],out int raw) || raw<0 || raw>4095)
                {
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
                    awaitingIdle = sensorFault = benchConfirmed = false;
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
                    if (loopPort!=0) FinishAuto(fault || measured!=Limit ? 3 : 0);
                }
                else if (ticket != p[2])
                {
                    if (probe && ticket != null) { Fail("검사 중 보드 재시작", "session changed"); return; }
                    if (ticket!=null) Record("SESSION_CHANGED","new board session while idle");
                    Record("IDLE","AS5600 "+sensorRaw);
                    last=ticket!=null ? "보드 재연결" : "연결됨";
                    info=ticket!=null ? "대기 중 보드 세션 변경  ·  전원과 USB 상태를 확인하세요." :
                        fixture ? "고정 시험대 전용  ·  사람에게 연결하지 마세요. PWM 80% 1회만 동작합니다." :
                        "엔코더 인식 완료  ·  팔과 와이어를 분리한 경우에만 시험하세요.";
                    benchConfirmed=false;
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
            if (fixture && p[3]=="TRACE")
            {
                if (!waiting || releasedDelta.HasValue || p.Length!=7 || p[4]!="1" ||
                    !int.TryParse(p[5],out int before) || before < -136 || before > 136 ||
                    !int.TryParse(p[6],out int after) || after < -136 || after > 136)
                { Fail("센서 변화량 기록 오류",line); return; }
                Record("TRACE",$"before_off={before} after_65ms={after}");
                if (Math.Abs(before)>=34 && before*after>0) releasedDelta=after;
                return;
            }
            if (p[3]!="OK" || p.Length!=6 || !waiting || !int.TryParse(p[4],out int seq) || seq!=sent ||
                !int.TryParse(p[5],out int delta) || delta < -136 || delta > 136 || Math.Abs(delta)<34 ||
                (fixture && releasedDelta!=delta) || (sign!=0 && sign*delta<0))
            { Fail("엔코더 응답이 일치하지 않아요.",line); return; }
            sign=Math.Sign(delta);
            lastBytes=link.BytesRead; lastInvalid=link.InvalidBytes;
            lastStatus=now; measured++; waiting=false; lastDelta=delta;
            last="회전 확인";
            Record("ENCODER",delta.ToString());
            if (measured==Limit) Complete();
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
                        Fail("왼손 보드 대기 응답이 없어요.", "probe timeout");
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
                if (running && !preview && (release || (loopPort==0 && !Application.isFocused)))
                {
                    Stop(loopPort==0 && !Application.isFocused ? "창을 벗어나 모터를 정지했어요." :
                        sent==0 ? "첫 방어 전에 키를 놓았어요. 모터 명령은 0회입니다." : "키를 놓아 시험을 멈췄어요.");
                    return;
                }
                link?.Poll(Parse);
                if (finishing) return;
                if (awaitingIdle)
                {
                    if (loopPort!=0 && now-lastStatus>2) FinishAuto(4);
                    return;
                }
                if (link!=null && now-lastStatus>(known ? .42 : 5.0))
                { ResponseTimeout(); return; }
                if (!running && loopPort==0 && kb!=null && kb.spaceKey.wasPressedThisFrame &&
                    (ticket==null || !benchConfirmed))
                {
                    info=ticket==null ? "먼저 USB를 연결하고 엔코더 인식을 확인하세요." :
                        fixture ? "시험대 고정과 방호 덮개를 먼저 확인하세요." : "팔과 와이어를 분리해야 실물 시험을 할 수 있어요.";
                    Record("BLOCKED",ticket==null ? "NO_USB" : "SPOOL_NOT_CONFIRMED");
                    return;
                }
                if (!running && ticket!=null && ((loopPort!=0 && !autoStarted) ||
                    (kb!=null && kb.spaceKey.wasPressedThisFrame && benchConfirmed)))
                {
                    autoStarted=true;
                    Begin(false);
                }
                if (!running) return;
                if (now>deadline) { Fail("시험 제한 시간 초과","deadline"); return; }
                if (!preview)
                {
                    if (now-beat>=.055) { link.Send("H,"+ticket); beat=now; }
                    if (!armed || waiting)
                    {
                        if (now-request>.68) Fail("보드 확인 응답이 늦어 중단했어요.","ack timeout");
                        return;
                    }
                }
                if (now<nextAttack) return;
                if (round==null) { round=new GuardBenchRound(true); simTime=0; last="방어 중"; }
                simTime+=Math.Min(dt,.05)*4;
                while (simTime>=GuardBenchRound.Dt)
                {
                    simTime-=GuardBenchRound.Dt;
                    var result=round.Tick();
                    if (result.HasValue)
                    {
                        blocks++;
                        last="방어 성공";
                        Record("GUARD",result.Value.ToString());
                        round=null; nextAttack=now+.6;
                        if (!preview)
                        {
                            waiting=true; request=now;
                            link.Send((fixture ? "B80," : "B,")+ticket+","+(sent+1));
                            sent++;
                            Record("COMMAND","8 half steps / last raw "+sensorRaw);
                        }
                        if (blocks==Limit && preview) Complete();
                        break;
                    }
                    if (round.Finished) { Fail("방어 실패  ·  구동 명령 없이 종료했어요.","no guard event"); break; }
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
        void OnDisable() { CloseLink(); log?.Dispose(); log=null; }
    }
}
#endif
