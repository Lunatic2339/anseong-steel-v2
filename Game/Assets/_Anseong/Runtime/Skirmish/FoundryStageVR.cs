using System;
using System.Collections;
using Anseong.Haptics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace Anseong.Skirmish
{
    // Only the Editor recorder drives Begin/Step without the live VR seat.
    public sealed partial class FoundryStage
    {
        enum Flight { Opening, Combat, Paused, Clear }
        public SkirmishServer opening;
        readonly System.Collections.Generic.List<Behaviour> suspended=new System.Collections.Generic.List<Behaviour>();
        Flight flight;
        FoundryVrHud guide;
        FoundryMonitor monitor;     // 구경하는 PC 창: 전투 동안만 넓은 시야로 따로 그린다
        FoundrySoundFrame combatSound;
        const float DashRecovery = 3f;
        InputAction accept, home;
        bool InVR => guide != null;
        bool hadTracking, acceptReleased, wasDashing;
        int lastStrike;
        float holdHome, dashTime, dashCooldown;
        Vector2 dashVector;

        static InputAction Button(string binding)
        {
            var action=new InputAction(type:InputActionType.Button,binding:binding);
            action.Enable();
            return action;
        }

        // The scene's own SkirmishServer owns the title, calibration, XR startup and film.
        // No action map, camera or character is replaced during that sequence.
        void Awake()
        {
            if(!opening)return;
            seat.FoundryVR=true;
            seat.UseBot=false;
        }

        IEnumerator Start()
        {
            if(!opening)yield break;
            var args=Environment.GetCommandLineArgs();
            extended=Array.IndexOf(args,"-foundryQuick")<0;
            if(Array.IndexOf(args,"-foundryProbe")<0)yield break;
            float until=Time.realtimeSinceStartup+40;
            while(Time.realtimeSinceStartup<until && (!opening.TitlePresented || !opening.IsSpawned || !loader.Loaded))
                yield return null;
            yield return new WaitForSecondsRealtime(1);
            Debug.Log("[Foundry VR] title="+opening.TitlePresented+" | spawn="+opening.IsSpawned+
                " | map="+loader.Loaded+" | stereo="+eye.stereoTargetEye+
                " | tracked camera="+eye.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>().isActiveAndEnabled+
                " | HMD="+XRSettings.isDeviceActive+" | phase="+opening.CurrentState.phase+" | combat seconds="+elapsed);
            Application.Quit();
        }

        void Suspend(Behaviour driver)
        {
            if(!driver || !driver.enabled)return;
            suspended.Add(driver);
            driver.enabled=false;
        }

        void EnterFight()
        {
            var firstBoss=boss.position;
            transform.SetPositionAndRotation(robot.position,Quaternion.Euler(0,seat.MechYaw,0));
            opening.FoundryControl(true);
            Suspend(boss.GetComponent<BossMotion>());
            Suspend(boss.GetComponent<BossPuppet>());
            Suspend(boss.GetComponent<IntroBossPose>());
            Suspend(boss.GetComponentInChildren<Animator>(true));
            Suspend(arms);
            seat.SetStrikeTarget(false,default,default,0,0);
            seat.FinishStep=FinaleStep.None;
            arms.IntroLower=0;
            arms.DualPose(false,false,0);
            accept=Button("<XRController>{RightHand}/primaryButton");
            home=Button("<XRController>{LeftHand}/secondaryButton");
            lastStrike=seat.Mech.punchSeq;
            hadTracking=true;
            acceptReleased=wasDashing=false;
            flight=Flight.Combat;
            guide=new FoundryVrHud(transform,seat.CockpitRoot,arms);
            monitor=FoundryMonitor.Open(eye);
            Begin();
            UpdateGlass(0);
            combatSound=new FoundrySoundFrame();
            UpdateCombatSound(0f,false);
            Debug.Log("[Foundry VR] Original opening complete. Full="+extended+" | boss delta="+
                Vector3.Distance(firstBoss,boss.position)+" | seated="+arms.Calibrated);
        }

        void UpdateCombatSound(float dt,bool dashed)
        {
            combatSound.Read(duel,rig.Timing(duel.Take),robot.position,boss.position,dashed);
            opening.PlayFoundry(combatSound,dt);
        }

        void UpdateGlass(float dt) => guide.UpdateGlass(duel,rig.Chest,seat.Mech.finishPose,
            Mathf.Clamp01(1f-dashCooldown/DashRecovery),dt);

        void Update()
        {
            if(!opening)return;
            if(flight==Flight.Opening)
            {
                if(opening.IsSpawned && opening.IsServer && opening.CurrentState.phase==SkirmishPhase.Fighting &&
                   opening.CurrentState.stage==SceneStage.Fight && loader.Loaded)EnterFight();
                return;
            }
            var headset=InputDevices.GetDeviceAtXRNode(XRNode.Head);
            bool worn=!headset.TryGetFeatureValue(UnityEngine.XR.CommonUsages.userPresence,out bool present) || present;
            bool head=worn && XRSettings.isDeviceActive && seat.HeadTracked;
            bool live=head && seat.HandsTracked;
            if(!live)
            {
                if(hadTracking)
                {
                    seat.Feedback?.Pause();
                    duel.SetVRPose(FinishPose.Lost);
                    arms.ClearHands();
                    if(flight==Flight.Combat)
                    {
                        flight=Flight.Paused;
                        AudioListener.pause=true;
                    }
                    velocity=Vector2.zero;
                    holdHome=dashTime=0;
                    acceptReleased=false;
                    hadTracking=false;
                    Debug.Log("[Foundry VR] Tracking lost. Paused.");
                }
                if(head) {
                    seat.ReadTracked(robot.position,0);
                    arms.ClearHands();
                    Hint("컨트롤러 연결 대기","양손 컨트롤러를 헤드셋 앞에 들어 주세요");
                }
                return;
            }
            float dt=Mathf.Min(.05f,Time.deltaTime);
            bool reacquired=!hadTracking;
            if(reacquired)
            {
                hadTracking=true;
                Debug.Log("[Foundry VR] HMD + both hands tracked");
            }
            bool playing=flight==Flight.Combat;
            seat.SwordFight=playing && duel.Act==1 && !duel.Forced;
            seat.TwoFists=playing && duel.Act==2 && !duel.Forced;
            seat.FinishStep=playing && duel.Finishing ?
                (duel.VRArmed ? FinaleStep.Armed : FinaleStep.Charge) : FinaleStep.None;
            seat.ChargeLevel=Mathf.Clamp01(duel.FinishTime/FoundryDuel.FinishCharge);
            // 직전에 그린 몸통과 오른팔을 함께 사용한다. 반격 기회 밖에서 한 동작은 저장하지 않는다.
            bool armor = seat.SwordFight && !duel.CounterOpen;
            // 방어 중에는 몸통뿐 아니라 넓은 어깨와 앞 장갑에 스친 검도 소리만 낸다.
            seat.SetStrikeTarget(seat.SwordFight && duel.SwordInReach,
                rig.Chest - Vector3.up * 5f, rig.Head, armor ? 10.5f : 6.5f, 14.5f, glanceOnly:armor);
            seat.ReadTracked(robot.position,reacquired || Time.deltaTime > .1f ? 0f : dt);
            var input=seat.Mech;
            bool struck=input.punchSeq!=lastStrike;
            lastStrike=input.punchSeq;
            if(!accept.IsPressed())acceptReleased=true;
            bool confirmed=acceptReleased && accept.WasPressedThisFrame();
            if(confirmed)acceptReleased=false;

            holdHome=home.IsPressed()?holdHome+dt:0;
            if(holdHome>=1.2f){ ToMenu(); return; }
            switch(flight)
            {
                case Flight.Paused:
                    if(confirmed){AudioListener.pause=false;flight=Flight.Combat;}
                    break;
                case Flight.Clear:
                    if(confirmed){ ToMenu();return; }
                    UpdateCombatSound(dt,false);
                    break;
                case Flight.Combat:
                    var local=transform.InverseTransformDirection(input.move);
                    var steer=new Vector2(local.x,local.z);
                    if(steer.sqrMagnitude<.12f*.12f)steer=Vector2.zero;
                    dashCooldown=Mathf.Max(0,dashCooldown-dt);
                    bool dashed=input.dash && !wasDashing && !duel.Forced && dashCooldown<=0;
                    if(dashed)
                    {
                        dashTime=.42f;
                        dashCooldown=DashRecovery;
                        dashVector=steer.sqrMagnitude>.04f ? steer.normalized : (pilot-duel.Boss).normalized;
                    }
                    wasDashing=input.dash;
                    if(duel.Forced)dashTime=0;
                    duel.SetVRPose(input.finishPose);
                    Step(dt,steer,input.guard,struck,false);
                    UpdateGlass(dt);
                    UpdateCombatSound(dt,dashed);
                    if (!RouteFeedback(struck, input.leftPunch))
                    {
                        if(duel.SwordCounter)Pulse(.98f,.26f);
                        else if(duel.Blocked)Pulse(.46f,.08f);
                        else if(duel.Countered && duel.PunchCount==3)Pulse(1f,.26f);
                        else if(duel.Struck || duel.Countered)Pulse(.78f,.12f);
                        else if(duel.Glanced)InputDevices.GetDeviceAtXRNode(XRNode.RightHand).SendHapticImpulse(0,.22f,.036f);
                    }
                    if(duel.Finished)flight=Flight.Clear;
                    break;
            }
            ShowInstructions();
        }

        bool RouteFeedback(bool struck, bool left)
        {
            var link = seat.Feedback;
            if (link == null) return false;
            bool live = !seat.UseBot && !seat.MenuOpen && arms.Calibrated && !automatic &&
                Time.timeScale > 0 && Time.unscaledDeltaTime <= .1f && seat.HandsTracked && seat.HeadTracked;
            var contact = AtlasFeedback.Read(duel, live, struck, left);
            if (duel.Finished || duel.Clip == "fall") link.End(normal:live);
            // 착용판: 손 거리는 조종석 입력이 늘 보낸다(연출 중에도 감긴다). 여기서는 맞은 사건만 보탠다.
            else if (link.Play) { if (live && contact != AtlasContact.None) link.Contact(contact, Time.frameCount); }
            else if (!live || (duel.Forced && contact == AtlasContact.None)) link.Pause();
            else link.Contact(contact, Time.frameCount);
            if (contact == AtlasContact.None) return false;

            var node = AtlasFeedback.Left(contact) ? XRNode.LeftHand : XRNode.RightHand;
            float amplitude = contact == AtlasContact.Shield ? .46f :
                contact == AtlasContact.Sword ? .98f : duel.PunchCount == 3 ? 1f : .78f;
            // 검과 연타의 마지막 주먹은 상대가 서 있는 동안 내내 울린다.
            bool heavy = contact == AtlasContact.Sword || (contact != AtlasContact.Shield && duel.PunchCount == 3);
            InputDevices.GetDeviceAtXRNode(node).SendHapticImpulse(0, amplitude, heavy ? .26f : AtlasFeedback.Duration(contact)*.001f);
            return true;
        }

        void ToMenu()
        {
            seat.Feedback?.End();
            flight=Flight.Opening;
            holdHome=dashTime=dashCooldown=0;
            seat.FinishStep=FinaleStep.None;
            seat.ChargeLevel=0;
            seat.MechTurn=0;
            arms.AssistTrackedGuard=false;
            seat.SwordFight=seat.TwoFists=false;
            seat.Recenter();
            arms.ClearHands();
            performer.Restore();
            foreach(var driver in suspended)if(driver)driver.enabled=true;
            suspended.Clear();
            pieces.Dispose();
            effects.Dispose();
            pieces=null;
            effects=null;
            ReleaseVR();
            opening.FoundryControl(false);
        }

        static void Pulse(float amount,float duration)
        {
            InputDevices.GetDeviceAtXRNode(XRNode.LeftHand).SendHapticImpulse(0,amount,duration);
            InputDevices.GetDeviceAtXRNode(XRNode.RightHand).SendHapticImpulse(0,amount,duration);
        }

        void Hint(string title,string detail="",float progress=-1f)
        {
            var anchor=robot.position+seat.MechEyeWorld;
            guide.Show(anchor,robot.rotation,title,detail,progress,
                flight==Flight.Combat && !duel.Forced && rearWarning>0);
        }

        void ShowInstructions()
        {
            if(holdHome>.14f)
                Hint("처음으로 돌아가기","Y를 계속 누르세요",holdHome/1.2f);
            else if(flight==Flight.Paused) Hint("추적 복구   ·   일시 정지","A  계속하기     ·     Y 길게  처음으로");
            else if(flight==Flight.Clear) Hint("고로 방어 성공","A  처음으로");
            else if(duel.Finishing)
                Hint(duel.VRArmed?"양손 펀치":"양팔 충전",duel.VRArmed?
                    "양쪽 트리거를 당긴 채 두 손을 함께 뻗으세요":"가슴 앞으로 두 손을 당기고 양쪽 트리거를 유지하세요",
                    duel.FinishTime/FoundryDuel.FinishCharge);
            else if(duel.Forced) Hint("");
            else if(duel.ApproachNeeded) Hint(duel.Act==2 ? "주먹 거리까지 접근" : "한 걸음 더",
                dashCooldown<=0f ? "보스를 보고 왼쪽 스틱 앞으로  +  B 대시" : "보스를 보고 왼쪽 스틱을 앞으로 미세요");
            else if(duel.CounterOpen) Hint(duel.Act==1?"지금  ·  검 반격":"지금  ·  주먹 반격",
                duel.Act==1?"오른손 트리거를 당긴 채 크게 베세요":"그립을 놓고 트리거를 당겨 앞으로 펀치");
            else if(duel.ComboOpen) Hint(duel.PunchCount==1?"1타 적중":"2연타 적중",
                duel.PunchCount==1?"주먹을 이어서 뻗으세요":"한 번 더!",1f-duel.Time/FoundryDuel.ComboSeconds);
            else if(duel.PunchCount==3 && duel.PunchAge<.65f) Hint("3연타 성공");
            else if(duel.Clip=="ranged" && duel.HitIndex==0) Hint("원거리 공격","왼쪽 스틱으로 피하거나 왼쪽 그립을 쥐세요");
            else if(duel.NextHit<1.3f || (duel.HitIndex>0 && !float.IsInfinity(duel.NextHit)))
                Hint("방패 방어","마지막 타격까지 왼쪽 그립을 쥐세요");
            else if(duel.GuardFailed) Hint("다음 공격을 준비하세요");
            else if(duel.HitIndex>0 && duel.Clip!="ranged") Hint("방어 성공");
            else Hint((duel.Act==1?"1막   ·   검":"2막   ·   주먹")+"     "+duel.Health+"%",
                "왼쪽 스틱  이동     ·     B  회피     ·     왼쪽 그립  방어");
        }

        void ReleaseVR()
        {
            if(combatSound!=null)AudioListener.pause=false;
            combatSound=null;
            guide?.Dispose();
            if(monitor)monitor.Close();
            monitor=null;
            accept?.Dispose();
            home?.Dispose();
            guide=null;
            accept=home=null;
        }
    }
}
