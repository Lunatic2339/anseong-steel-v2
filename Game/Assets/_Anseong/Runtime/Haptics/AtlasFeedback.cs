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
        readonly StreamWriter hands;
        int run;
        long nextFlush, nextReading;
        public void Record(float l, float r, bool live, bool lt, bool rt, string stage)
        {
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
            if (disabled || left.MeasureOnly) return;
            paused = ended = parkRequested = false;
            Pose(l,r);
            if (Unloaded && step==0) { reachL=leftMm; reachR=rightMm; Fit=null; guardId=0; sentFit=false; }
            Both(step == 0 ? "Reach" : "Guard");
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
        }

        public void End(bool normal=false)
        {
            if (ended) return;
            ended = paused = true;
            sentFit=false;
            leftMm = rightMm = 0;
            parkRequested=normal && Spool && Fit?.Enabled==true && !left.MeasureOnly && !disabled && !DeviceLost;
            Both(parkRequested?"Park":"EndHold");
            Record(0,0,false,false,false,"End");
        }

        public void Pause()
        {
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
                if (contact != AtlasContact.None && isLeft == Left(contact))
                    sensor.Mark(id, contact.ToString(), mm, accept ? Duration(contact) : 0);
                else if (pose) sensor.Mark(id, "Pose", mm, 0);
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
