using System;
using System.IO;
using Anseong.Skirmish;

namespace Anseong.Haptics
{
    // A detached spool trial only. Controller distances are measured separately.
    // Positive ticks mean an increasing AS5600 angle. No inference about cable tension.
    public sealed class AtlasFit
    {
        public enum Phase { Sync, Release, Reach, Prime, Fold, Settle, Review, Off, Done }
        public Phase Step { get; private set; }
        public bool Right { get; private set; }
        public bool Active => Step != Phase.Done;
        public bool Enabled { get; private set; }
        public int LeftReach { get; }
        public int RightReach { get; }
        public long LeftTicks { get; private set; }
        public long RightTicks { get; private set; }
        public int Distance { get; private set; }
        public string Reason { get; private set; }
        long since, lastMotion, origin, previousFrame;
        // Same sign threshold, fold deadband and base jump allowance as 8.0G Motion.h.
        const int SignTicks=32, FoldMm=10, JumpMm=30;
        int start;
        bool released;
        public AtlasFit(int l, int r, long now)
        {
            LeftReach=l; RightReach=r; since=now;
        }

        public void Captured(long lt,long rt,bool moved)
        {
            if (Step!=Phase.Sync) return;
            LeftTicks=lt; RightTicks=rt;
            if (!moved || Math.Abs(lt)<SignTicks || Math.Abs(rt)<SignTicks)
            { Abort("양쪽 회전이 확인되지 않았어요"); return; }
            Step=Phase.Review;
            released=false;
        }

        public void Abort(string reason)
        {
            Reason=reason;
            Step=Phase.Off;
            Enabled=released=false;
        }

        // One arm only. A positive return always comes from the current tracked hand.
        // A zero terminates the trial stream and is never sent as a target.
        public int Tick(long now, bool tracked, bool calibrated, int mm, bool held, bool other,
            bool confirm, bool stop, long ticks, long readyAt, long idleAt)
        {
            if (!Active) return 0;
            if (stop && Step!=Phase.Off) { Abort("모터 연동을 중지했어요"); return 0; }
            if (Step==Phase.Off || Step==Phase.Review)
            {
                if (!confirm && !held && !other && !stop) released=true;
                if (tracked && released && confirm && !held && !other && !stop)
                {
                    Enabled=Step==Phase.Review;
                    Step=Phase.Done;
                }
                return 0;
            }
            bool moving=Step==Phase.Prime || Step==Phase.Fold || Step==Phase.Settle;
            if (moving && (!tracked || now-previousFrame>55 || !calibrated || mm<=0))
            { Abort("추적 또는 보드 응답이 끊겼어요"); return 0; }
            previousFrame=now;
            if (Step==Phase.Sync)
            {
                if (calibrated) Step=Phase.Release;
                else if (now-since>1800) Abort("보드 보정값을 확인하지 못했어요");
                return 0;
            }
            if (!calibrated) { Abort("보드 연결을 확인하세요"); return 0; }
            if (!tracked) { Step=Phase.Release; return 0; }
            int reach=Right?RightReach:LeftReach;
            if (Step==Phase.Release)
            {
                if (!held && !other && !confirm) Step=Phase.Reach;
                return 0;
            }
            if (Step==Phase.Reach)
            {
                if (!held && !other) return 0;
                if (other || mm<reach-45 || mm>reach+45) { Step=Phase.Release; return 0; }
                Step=Phase.Prime; start=Math.Min(reach,mm); since=now;
                return start;
            }
            if (Step==Phase.Settle)
            {
                if (now-since>1400) { Abort("정지 응답을 확인하지 못했어요"); return 0; }
                if (idleAt<since+100) return 0;
                long delta=ticks-origin;
                if (Math.Abs(delta)<SignTicks || Math.Abs(delta)>Distance*4096/250+48)
                { Abort("회전을 확인하지 못했어요"); return 0; }
                if (Right) { RightTicks=delta; Step=Phase.Review; released=false; }
                else { LeftTicks=delta; Right=true; Step=Phase.Release; }
                Distance=0;
                return 0;
            }
            if (!held || other || confirm)
            {
                if (Step==Phase.Prime || Distance==0) Step=Phase.Release;
                else Abort("트리거를 놓아 회수를 멈췄어요");
                return 0;
            }
            if (Step==Phase.Prime)
            {
                if (now-since>850) { Abort("모터 준비 응답이 없어요"); return 0; }
                if (mm<start-8 || mm>reach+70) { Step=Phase.Release; return 0; }
                if (readyAt>since && now-readyAt<55)
                {
                    origin=ticks; since=lastMotion=now; Step=Phase.Fold;
                }
                return start;
            }
            if (now-readyAt>=65 || mm>reach+80 || mm<start-130)
            { Abort("손 위치 또는 응답 지연을 확인하세요"); return 0; }
            // Use the first actual fold crossing, never a pre-selected stroke.
            // Stop on the first measured signed change. Never pursue the arm farther.
            int change=start-mm;
            if (Distance==0)
            {
                if (change>JumpMm || change< -JumpMm || now-since>4500)
                { Step=Phase.Release; return 0; }
                if (change>=FoldMm) { Distance=change; lastMotion=now; }
            }
            else if (Math.Abs(ticks-origin)>=SignTicks || change+2<Distance || now-lastMotion>=100)
            {
                Step=Phase.Settle; since=now;
                return 0;
            }
            return start-Distance;
        }
    }

    // Game intent only. No PWM values, winding, force calibration or motor command.
    public enum AtlasContact { None, Shield, Sword, LeftPunch, RightPunch }

    public sealed class AtlasFeedback : IDisposable
    {
        public static AtlasContact Read(FoundryDuel duel, bool human, bool freshStrike, bool leftPunch)
        {
            if (!human || duel == null || duel.Finished || duel.Finishing || duel.Clip == "fall")
                return AtlasContact.None;
            // Counter() switches to break on the same tick as the final sword impact.
            if (freshStrike && duel.SwordCounter) return AtlasContact.Sword;
            if (duel.Forced) return AtlasContact.None;
            if (duel.Blocked) return AtlasContact.Shield;
            if (duel.Act == 2 && freshStrike && duel.Countered && duel.PunchCount > 0)
                return leftPunch ? AtlasContact.LeftPunch : AtlasContact.RightPunch;
            return AtlasContact.None;
        }

        public static bool Left(AtlasContact kind) => kind == AtlasContact.Shield || kind == AtlasContact.LeftPunch;
        public static int Duration(AtlasContact kind) => kind == AtlasContact.None ? 0 : kind == AtlasContact.Shield ? 120 : 90;

        // R8 separates a contact from a resistance request. The game still gives
        // instant controller feedback for a second fast hit with the same hand.
        public sealed class Gate
        {
            readonly long[] next = new long[2];
            long lastFrame = -1;
            public bool Accept(long frame, long ms, AtlasContact contact)
            {
                if (frame <= lastFrame || ms < 0 || contact == AtlasContact.None) return false;
                lastFrame = frame;
                int side = Left(contact) ? 0 : 1;
                if (ms < next[side]) return false;
                next[side] = ms + 260;
                return true;
            }
        }

        readonly Gate gate = new Gate();
        readonly AtlasSensor left, right;
        long id;
        bool paused, ended;
        long nextPose;
        int leftMm, rightMm, reachL, reachR;
        long guardId, reachId;
        bool folding, parkRequested;
        bool Spool => left.Spool && right.Spool;
        public bool Play => left.Play && right.Play;
        bool DeviceLost => left.Failed || right.Failed;
        public bool AutoSetup => left.Follow && right.Follow && !left.MeasureOnly && !disabled && !Play;
        public void Calibrating(float l, float r, bool live, bool lt, bool rt, bool stop)
        {
            if (!AutoSetup || ended || reachId==0 || guardId!=0) return;
            if (stop || DeviceLost || (folding && !live)) { Disable(); return; }
            if (!live || left.ReachId!=reachId || right.ReachId!=reachId) return;
            if (!folding && (lt || rt)) return;
            if (lt || rt)
            {
                if (folding) { BothStopped(); folding=false; }
                return;
            }
            long now=AtlasSensor.Now;
            if (now<nextPose) return;
            Pose(l,r);
            if (leftMm==0 || rightMm==0) { Disable(); return; }
            folding=true;
            Both("Fold");
            nextPose=now+15;
        }

        void BothStopped()
        {
            leftMm=rightMm=0;
            Both("Pause");
        }
        bool sentFit, disabled;
        // -atlasBorrow(따로 둔 실행 폴더에서만 켠다): 한쪽 보드가 엔코더 없이 돌 때, 보정에서 다른 팔이 잰 값을 그 팔에 전한다.
        // 보정의 두 자세에서는 두 손이 같은 곳에 있으니, 다른 팔이 팽팽해질 때까지 감은 줄 길이를 그대로 쓴다.
        // 스위치가 없으면 아래 것들은 아무 일도 하지 않는다.
        readonly bool borrow = AtlasSensor.Permit != 0;
        long nextPermit;
        // 보드는 상태를 묻는 묶음에서 "엔코더 없이 돌아도 된다"를 듣는다. 싸우는 동안에는 손 거리만 가서 그 묶음이 안 나간다:
        // 1초에 한 번 따로 물어, 판 도중에 다시 켜진 보드도 다시 듣게 한다.
        void Remind(long now)
        {
            if (!borrow || now < nextPermit) return;
            nextPermit = now + 1000;
            left.Mark(0, "Sample", 0, 0);
            right.Mark(0, "Sample", 0, 0);
        }
        AtlasSensor lendTo, lendFrom;       // 값을 받을 팔(엔코더 없음), 값을 내는 팔
        int lendStep, lendMm;
        long lendId, lendAt, lendTicks, lendPoll;
        bool lendSeen;
        void Lend(string reason, int step)
        {
            ++id;
            lendTo = left.NoEncoder ? left : right;
            lendFrom = left.NoEncoder ? right : left;
            // 값을 내는 팔은 평소대로 바로 잰다. 받는 팔의 묶음은 그 결과가 나올 때까지 미룬다.
            lendFrom.Mark(id, reason, lendFrom == left ? leftMm : rightMm, 0);
            Sent(lendFrom);
            lendStep = step; lendId = id; lendMm = lendTo == left ? leftMm : rightMm;
            lendAt = AtlasSensor.Now; lendTicks = lendFrom.LiveTicks; lendPoll = 0; lendSeen = false;
        }
        void Relay()
        {
            if (lendTo == null) return;
            long now = AtlasSensor.Now;
            // 평소에는 0.5초에 한 번 묻는다. 기다리는 동안에는 값을 내는 팔에 자주 물어, 감기가 끝난 때를 바로 안다.
            if (now >= lendPoll) { lendFrom.Mark(0, "Sample", 0, 0); lendPoll = now + 40; }
            bool winding = lendFrom.Mode == "RECOVER";
            if (winding) lendSeen = true;
            bool finished = lendSeen && !winding;
            if (!finished && now - lendAt < 6000) return;
            // 다른 팔이 팽팽한 곳을 찾았을 때만 전한다: 감기 전과 놓은 뒤의 엔코더 차이가 감은 줄 길이다(줄 1mm는 16.384틱).
            // 덜 감겨 늘어지는 것보다 조금 미끄러지는 쪽이 낫다: 10mm를 얹는다. 2mm 단위, 500mm까지.
            // 못 찾았거나 6초 안에 안 끝났으면 0: 보드가 어림으로 감는다.
            int amount = 0;
            if (finished && lendFrom.Reason == (lendStep == 0 ? "R_OK" : "G_OK"))
                amount = Math.Max(1, Math.Min(250, (int)Math.Round((Math.Abs(lendFrom.LiveTicks - lendTicks) / 16.384 + 10) / 2)));
            lendTo.Mark(lendId, lendStep == 0 ? "Reach" : "Guard", lendMm, amount);
            Sent(lendTo);
            lendTo = null;
        }
        // 보정에서 기다리기(12-18 선우): 보정 자세를 받은 뒤 두 팔이 줄을 다 감을 때까지 게임이 그 단계에 머문다.
        // 엔코더 없는 팔은 다른 팔이 잰 길이를 그 자세에서 그대로 감기 때문에, 감는 동안 손이 그 자세에 있어야 값이 맞는다.
        // 보드는 감는 동안 RECOVER라고 답한다: 감기 시작했다가 끝난 것을 보면 그 팔은 끝난 것이다.
        sealed class Wind { public long at; public bool seen, done; }
        readonly Wind windL = new Wind(), windR = new Wind();
        long windPoll;
        void Sent(AtlasSensor sensor)
        {
            var w = sensor == left ? windL : windR;
            w.at = AtlasSensor.Now; w.seen = w.done = false;
        }
        // 그 팔을 더 기다리지 않아도 되는가. 끝난 것 말고도, 보드가 고장났거나 1.5초째 답이 없거나(끊겼다)
        // 묶음을 받고 1.5초가 지나도록 감기 시작하지 않았으면(그 팔은 보정을 받지 않는다) 기다리지 않는다.
        public static bool WindSettled(bool failed, bool seen, bool winding, long sinceSent, long sinceReply)
            => failed || (seen && !winding) || (!seen && sinceSent >= 1500) || sinceReply >= 1500;
        bool Settled(Wind w, AtlasSensor sensor, long now)
        {
            if (w.at == 0 || w.done) return true;
            bool winding = sensor.Mode == "RECOVER";
            if (winding) w.seen = true;
            long reply = sensor.LiveAt;
            w.done = WindSettled(sensor.Failed, w.seen, winding, now - w.at, reply == 0 ? long.MaxValue : now - reply);
            return w.done;
        }
        /// <summary>방금 받은 보정 자세에서 팔 장치가 아직 줄을 감는 중인가. 착용판(9.0P)에서만 기다린다.</summary>
        public bool CalibrationBusy()
        {
            if (!Play || disabled || ended || left.MeasureOnly) return false;
            Relay();
            long now = AtlasSensor.Now;
            // 평소에는 0.5초에 한 번 묻는다. 기다리는 동안에는 자주 물어, 감기가 끝난 때를 바로 안다.
            if (now >= windPoll) { left.Mark(0, "Sample", 0, 0); right.Mark(0, "Sample", 0, 0); windPoll = now + 50; }
            bool l = Settled(windL, left, now), r = Settled(windR, right, now);
            return lendTo != null || !l || !r;
        }
        // 엔코더 없이 도는 팔에는 다른 팔이 잰 "손 1mm에 틱"(10배)을 손 거리 묶음에 실어 보낸다. 12.0~22.0만.
        int Hint(AtlasSensor sensor)
        {
            if (!borrow || !sensor.NoEncoder) return 0;
            int v = (sensor == left ? right : left).PerMm10;
            return v >= 120 && v <= 220 ? v : 0;
        }
        readonly StreamWriter hands;
        int run;
        long nextFlush, nextReading;
        public void Record(float l, float r, bool live, bool lt, bool rt, string stage)
        {
            Relay();
            if (hands==null) return;
            long now=AtlasSensor.Now;
            if (left.MeasureOnly && now>=nextReading && stage!="End")
            {
                ++id;
                left.Mark(id,stage,live?Mm(l):0,0);
                right.Mark(id,stage,live?Mm(r):0,0);
                nextReading=now+15;
            }
            var f=Fit;
            string state=f==null?"":f.Step.ToString();
            string arm=f==null?"":f.Right?"R":"L";
            // Actual VR samples are independent of the network and its throttling.
            string buttons=stage=="End" || stage=="Combat" || stage=="Sword" || stage=="Shield" ||
                stage.EndsWith("Punch",StringComparison.Ordinal) ? "," : $"{(lt?1:0)},{(rt?1:0)}";
            hands.WriteLine($"{run},{now},{stage},{(live?1:0)},{(live?Mm(l):0)},{(live?Mm(r):0)},{buttons},{state},{arm},{f?.Distance??0},{left.Ticks},{right.Ticks},{(disabled?1:0)},{(f?.Enabled==true?1:0)},{f?.Reason}");
            if (now>=nextFlush || stage=="End" || stage=="Reach" || stage=="Guard")
            { hands.Flush(); nextFlush=now+500; }
        }
        public AtlasFit Fit { get; private set; }
        public bool Unloaded => left.Unloaded && right.Unloaded;
        public void Disable()
        {
            if (!Unloaded || left.MeasureOnly || disabled) return;
            disabled=true;
            if (Fit!=null && Fit.Active) Fit.Abort("모터 연동을 중지했어요");
            if (parkRequested)
            {
                parkRequested=false;
                leftMm=rightMm=0;
                Both("EndHold");
            }
            else End();
        }

        public void CheckFit(bool live, float l, float r, bool lt, bool rt, bool confirm, bool stop)
        {
            var f=Fit;
            if (f==null || !f.Active || ended && f.Step!=AtlasFit.Phase.Off) return;
            if (DeviceLost && !disabled) { Disable(); return; }
            var arm=f.Right?right:left;
            var now=AtlasSensor.Now;
            bool paired=guardId>0 && left.GuardId==guardId && right.GuardId==guardId;
            if (left.Follow && f.Step==AtlasFit.Phase.Sync && paired)
                f.Captured(left.FoldTicks,right.FoldTicks,left.RecoverId>reachId && right.RecoverId>reachId);
            if (left.Follow && f.Step==AtlasFit.Phase.Review && !paired) f.Abort("보드 연결이 바뀌었어요");
            int mm=f.Tick(now,live,paired,Mm(f.Right?r:l),f.Right?rt:lt,f.Right?lt:rt,
                confirm,stop,arm.Ticks,arm.ReadyAt,arm.IdleAt);
            if (f.Step==AtlasFit.Phase.Off && !disabled)
            {
                disabled=true;
                End();
            }
            else if (mm>0 && !disabled && now>=nextPose)
            {
                arm.Mark(++id,"Pose",mm,0);
                sentFit=true;
                nextPose=now+15;
            }
            else if (mm==0 && sentFit)
            {
                arm.Mark(++id,"Pause",0,0);
                sentFit=false;
            }
        }
        public static AtlasFeedback Open()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-atlasMonitor") < 0) return null;
            try { return new AtlasFeedback(Environment.GetEnvironmentVariable("ATLAS_REPORT")); }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[ATLAS] Sensor monitor unavailable: " + e.GetType().Name);
                return null;
            }
        }

        public AtlasFeedback(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Path.IsPathRooted(folder) || !Directory.Exists(folder))
                throw new DirectoryNotFoundException();
            left = new AtlasSensor('L', folder);
            try { right = new AtlasSensor('R', folder); }
            catch { left.Dispose(); throw; }
            if (Unloaded)
            {
                try
                {
                    if (left.Spool!=right.Spool) throw new InvalidDataException("Mismatched boards");
                    File.WriteAllText(Path.Combine(folder,"mode.txt"),left.MeasureOnly?"MEASURE":Play?"PLAY90":Spool?"SPOOL82":"UNLOADED");
                    if (Spool) File.WriteAllText(Path.Combine(folder,"initial-mm.csv"),
                        $"leftMm,rightMm\n{left.InitialMm},{right.InitialMm}\n");
                    hands=new StreamWriter(Path.Combine(folder,"hands.csv"),false,System.Text.Encoding.UTF8);
                    hands.WriteLine("run,clockMs,stage,tracked,leftMm,rightMm,leftTrigger,rightTrigger,trial,trialHand,trialMm,lastLeftTicks,lastRightTicks,disabled,confirmed,reason");
                }
                catch { left.Dispose(); right.Dispose(); throw; }
            }
        }

        static int Mm(float metres) => metres >= .05f && metres <= 1.5f ? (int)Math.Round(metres * 1000) : 0;

        public void Pose(float l, float r)
        {
            leftMm = Mm(l);
            rightMm = Mm(r);
        }

        // The controller distances here are not proof of spool position or cable tension.
        public void Calibration(int step, float l, float r)
        {
            if (step==0) { run++; Fit=null; }
            Record(l,r,true,true,true,step==0?"Reach":"Guard");
            // 착용판은 새로 보정하면 다시 켠다. 방향 확인 단계도 없다.
            if (Play && step==0) disabled=false;
            windL.at = windR.at = 0;
            if (disabled || left.MeasureOnly) return;
            paused = ended = parkRequested = false;
            Pose(l,r);
            if (Unloaded && step==0) { reachL=leftMm; reachR=rightMm; Fit=null; guardId=0; sentFit=false; }
            if (borrow && Play && left.NoEncoder != right.NoEncoder) Lend(step == 0 ? "Reach" : "Guard", step);
            else { lendTo = null; Both(step == 0 ? "Reach" : "Guard"); }
            if (AutoSetup && step==0) { reachId=id; folding=false; nextPose=0; }
            if (Unloaded && step==1)
            {
                folding=false;
                guardId=id;
                Fit=Play?null:new AtlasFit(reachL,reachR,AtlasSensor.Now);
            }
        }

        void Both(string reason)
        {
            ++id;
            // Only the first reach in a launch can claim the measured allowance.
            bool trim=Spool && reason=="Reach" && run==1;
            left.Mark(id, reason, leftMm, trim?left.InitialMm:0);
            right.Mark(id, reason, rightMm, trim?right.InitialMm:0);
            if (reason == "Reach" || reason == "Guard") { Sent(left); Sent(right); }
        }

        public void End(bool normal=false)
        {
            if (ended) return;
            ended = paused = true;
            lendTo = null;
            sentFit=false;
            leftMm = rightMm = 0;
            parkRequested=normal && Spool && Fit?.Enabled==true && !left.MeasureOnly && !disabled && !DeviceLost;
            Both(parkRequested?"Park":"EndHold");
            Record(0,0,false,false,false,"End");
        }

        public void Pause()
        {
            Relay();
            leftMm = rightMm = 0;
            if (!paused && !ended && !left.MeasureOnly) Both("Pause");
            paused = true;
        }

        // 착용판: 보정을 마친 뒤에는 전투 밖(도입부, 막 전환 연출)에서도 손 거리를 계속 보낸다.
        // 손이 가드 쪽으로 오면 보드가 그만큼 감는다.
        public void Track(long frame)
        {
            if (Play && guardId != 0) Contact(AtlasContact.None, frame);
        }

        public void Contact(AtlasContact contact, long frame)
        {
            Relay();
            Remind(AtlasSensor.Now);
            if (hands!=null) Record(leftMm*.001f,rightMm*.001f,leftMm>0 && rightMm>0,false,false,
                contact==AtlasContact.None?"Combat":contact.ToString());
            if (left.MeasureOnly || ended || disabled || (Unloaded && !Play && (Fit==null || !Fit.Enabled))) return;
            paused = false;
            long now = AtlasSensor.Now;
            bool pose = now >= nextPose;
            if (!pose && contact == AtlasContact.None) return;
            if (pose) nextPose = now + 15;
            ++id;
            bool accept = gate.Accept(frame, now, contact);
            void Route(AtlasSensor sensor, bool isLeft, int mm)
            {
                // After paired calibration, each arm owns its own failure.
                // Keep F8/Disable global, but never stop a healthy peer for a
                // fault or missing pose on the other board.
                if (sensor.Failed || mm == 0)
                {
                    if (pose) sensor.Mark(id, "Pause", 0, 0);
                    return;
                }
                // 빌린 값이 아직 안 간 팔에는 손 거리를 보내지 않는다(보드가 보정을 건너뛰고 전투로 넘어가 버린다).
                if (sensor == lendTo) return;
                if (contact != AtlasContact.None && isLeft == Left(contact))
                    sensor.Mark(id, contact.ToString(), mm, accept ? Duration(contact) : 0);
                else if (pose) sensor.Mark(id, "Pose", mm, Hint(sensor));
            }
            Route(left,true,leftMm);
            Route(right,false,rightMm);
        }

        public void Dispose()
        {
            End();
            left.Dispose();
            right.Dispose();
            hands?.Dispose();
        }
    }
}
