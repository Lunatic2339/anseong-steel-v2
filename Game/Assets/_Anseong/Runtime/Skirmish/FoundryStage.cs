using System;
using Anseong.Pilot;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>Opt-in single-player rehearsal. Only installed by the dedicated scene builder.</summary>
    [DefaultExecutionOrder(100)]
    public sealed partial class FoundryStage : MonoBehaviour
    {
        public Camera eye;
        public Transform robot, boss, reference;
        public SkirmishLocalInput seat;
        public SkirmishMechArms arms;
        public SkirmishMapLoader loader;
        public Vector3 eyeOffset;
        public TextAsset library;
        public Shader unlit, exhaust, fracture;
        public Vector3 shoulder;
        public float reach;
        public bool extended=true;
        FoundryDuel duel;
        FoundryRig rig;
        FoundryEffects effects;
        readonly SkirmishState presentation=new SkirmishState();
        Vector3? craneContact;
        bool contacted;
        Vector2 pilot, velocity;
        float rearPressure, rearWarning;
        float heading, pitch, wallAge, counterAt, impactAt, held, opened, elapsed;
        bool automatic;
        Vector3 start, pursuit, finishAdvance;
        Quaternion firstFacing;
        bool broken;
        FoundryPilot performer;
        FoundryFracture pieces;
        string shotResult;
        public FoundryDuel Duel => duel;
        public Vector2 Pilot => pilot;
        public float Elapsed => elapsed;
        public string Cue { get; private set; }
        public Vector3 BossHead => rig.Head;
        public bool Automatic { get => automatic; set => automatic=value; }

        public void Begin()
        {
            start=transform.position;
            firstFacing=transform.rotation;
            rig=new FoundryRig(library,boss,reference);
            effects=new FoundryEffects(transform,unlit,exhaust);
            performer=new FoundryPilot(robot,arms,shoulder,reach);
            pieces=new FoundryFracture(arms.Sword,fracture);
            arms.enabled=false;
            arms.SetLocalPilot(true);
            arms.ClearHands();
            ResetDuel();
        }

        void ResetDuel()
        {
            performer.Restore();
            transform.SetPositionAndRotation(start,firstFacing);
            pursuit=finishAdvance=Vector3.zero;
            pieces.Clear();
            broken=false;
            presentation.elapsed=0;
            ArenaWreck.Present(presentation,null);
            contacted=false;
            craneContact=FindCrane();
            Vector2? site=null;
            if(craneContact.HasValue)
            {
                var p=transform.InverseTransformPoint(craneContact.Value);
                site=new Vector2(p.x,p.z);
                Debug.Log("Foundry B07 contact "+craneContact.Value+" local "+site);
            }
            else Debug.Log("Foundry: no reachable gantry, using the open-ground recovery");
            duel=new FoundryDuel(rig.Timing,extended,site);
            rig.Reset();
            if(InVR)
            {
                var local=transform.InverseTransformPoint(boss.position);
                duel.StartFromIntro(new Vector2(local.x,local.z));
                rig.FromOpening(transform.rotation*Quaternion.LookRotation(new Vector3(duel.Facing.x,0,duel.Facing.y)));
                duel.SetVRPose(FinishPose.Lost);
            }
            heading=Mathf.Atan2(duel.Boss.x,duel.Boss.y)*Mathf.Rad2Deg;
            pitch=extended?7:13;
            shotResult="";
            elapsed=opened=0;
            pilot=velocity=Vector2.zero;
            rearPressure=rearWarning=0;
            counterAt=impactAt=wallAge=-100f;
            held=0;
            effects.Clear();
            Draw(1f/60f,false,false);
        }

        // Query the map's existing collision pieces. A missing or distant site is an empty yard.
        Vector3? FindCrane()
        {
            if(ArenaWreck.Ray==null)return null;
            Physics.SyncTransforms();
            Vector3? best=null;
            float cost=float.PositiveInfinity;
            for(int level=14;level<=25;level+=2)
            for(int angle=34;angle<=78;angle++)
            {
                var origin=transform.position+Vector3.up*level;
                var dir=transform.rotation*Quaternion.Euler(0,angle,0)*Vector3.forward;
                float dist=ArenaWreck.Distance(origin,dir,79f);
                if(dist<50 || !Physics.Raycast(origin,dir,out var hit,dist+.2f,1<<29,QueryTriggerInteraction.Ignore))continue;
                Transform node=hit.transform;
                while(node && !node.name.StartsWith("B07_",StringComparison.Ordinal))node=node.parent;
                if(!node)continue;
                float score=Mathf.Abs(angle-54)+Mathf.Abs(level-20)*.8f+Mathf.Abs(dist-59f)*.55f;
                if(score>=cost)continue;
                best=hit.point;
                cost=score;
            }
            return best;
        }

        // 스틱 방향은 시선 기준이므로 실제 보스와 멀어지는 성분에만 후진 가속을 더한다.
        internal static Vector2 WalkVelocity(Vector2 direction, Vector2 forward)
        {
            var steer=Vector2.ClampMagnitude(direction,1);
            float retreat=Mathf.Clamp01(-Vector2.Dot(steer,forward));
            return steer * Mathf.Lerp(7.25f,7.9f,retreat);
        }

        internal static bool RearBlocked(Vector2 intent, Vector2 forward, Vector2 requested, Vector2 actual)
        {
            if (Vector2.Dot(intent,forward)>=-.1f) return false;
            float wanted=Vector2.Dot(requested,intent);
            return wanted>.00001f && Vector2.Dot(actual,intent)<.3f*wanted;
        }

        public void Step(float dt,Vector2 steer,bool guard,bool counter,bool wide)
        {
            if(duel.Finished) { Draw(0,false,wide); return; }
            elapsed+=dt;
            if(duel.CounterWindow) opened+=dt; else opened=0;
            if(automatic && !InVR)
            {
                steer=Vector2.zero;
                bool evade=duel.Clip=="ranged" && duel.Act==1;
                if(evade && duel.Time>FoundryDuel.AimLock && duel.Time<2.43f)
                    steer=Vector2.left;
                if(duel.ApproachNeeded) steer=Vector2.up;
                guard=!evade && duel.NextHit<.46f;
                counter=duel.CounterOpen && opened>.64f;
            }
            if(duel.Forced) { steer=Vector2.zero;guard=counter=false;velocity=Vector2.zero; }
            Vector2 forward=(duel.Boss-pilot).normalized;
            // XR input already includes the pilot's gaze. Only the editor reel steers relative to the boss.
            Vector2 direction=InVR ? steer : forward*steer.y+new Vector2(forward.y,-forward.x)*steer.x;
            bool dashing=InVR && dashTime>0;
            if(dashing)
            {
                // Ease in and out, keeping the normal arena limits.
                dashTime=Mathf.Max(0,dashTime-dt);
                velocity=dashVector*(Mathf.Sin(Mathf.PI*dashTime/.42f)*17f);
            }
            else
            {
                var target=InVR ? WalkVelocity(direction,forward) : Vector2.ClampMagnitude(direction,1)*6.3f;
                velocity=Vector2.MoveTowards(velocity,target,dt*(InVR ? 36f : 30f));
            }
            if(!duel.Forced)
            {
                Vector2 requested=velocity*dt;
                var next=FoundryDuel.ClampPlayer(pilot+requested,duel.Boss);
                if(InVR)
                {
                    var intent=dashing ? dashVector : direction;
                    bool blocked=RearBlocked(intent,forward,requested,next-pilot);
                    rearPressure=blocked ? rearPressure+dt : 0;
                    if(blocked && (dashing || rearPressure>=.07f)) rearWarning=.55f;
                    else if(!blocked && intent.sqrMagnitude>.01f) rearWarning=0;
                    else rearWarning=Mathf.Max(0,rearWarning-dt);
                    if(blocked && !dashing && dt>0) velocity=(next-pilot)/dt;
                }
                pilot=next;
            }
            else rearWarning=rearPressure=0;
            duel.Tick(dt,pilot,guard && (!InVR || arms.ShieldReady),counter);
            if(duel.Clip=="ranged" && (duel.Whiffed||duel.Blocked||duel.Struck))
                shotResult=duel.Whiffed?"포탄 회피":duel.Blocked?"포탄 방어":"포탄 피격";
            if(duel.Blocked) held=.17f;
            else held=Mathf.Max(0,held-dt);
            if(duel.Countered && duel.Clip!="fall") counterAt=elapsed;
            if(duel.Struck||duel.Blocked) impactAt=elapsed;
            if(duel.Clip=="break")
            {
                var timing=rig.Timing(duel.Take);
                wallAge=duel.Time-timing.wall;
                guard=duel.Time>timing.clash-.65f && duel.Time<timing.snap+.34f;
            }
            else if(wallAge>=0f)wallAge+=dt;
            Draw(dt,guard||held>0,wide);
        }

        // Keep gameplay in the local frame of the current fight. The skid
        // passes between the existing pipe bridge and the furnace's west edge.
        Vector3 Travel(bool clash)
        {
            // VR은 검이 부러진 자리에서 그대로 주먹 전투를 이어 간다.
            // 다른 마당으로 미끄러지는 이동과 추격용 보정은 외부 카메라에서만 쓴다.
            if (InVR) return Vector3.zero;
            if(clash && duel.ReleaseAge>=0)
            {
                float p=Mathf.InverseLerp(.12f,extended?3.45f:2.55f,duel.ReleaseAge);
                float u=p+p*(1-p)*(.67f*p+.16f);
                var yard=new Vector3(-34,-.2f,730);
                // Two quadratic arcs share the same tangent at the turn.
                var corner=new Vector3(35,-.2f,675);
                var tangent=new Vector3(-25,0,24);
                Vector3 Arc(Vector3 a,Vector3 b,Vector3 c,float t)=>
                    Vector3.Lerp(Vector3.Lerp(a,b,t),Vector3.Lerp(b,c,t),t);
                var pos=u<.5f?Arc(start,corner-tangent,corner,u*2):
                               Arc(corner,corner+tangent,yard,u*2-1);
                transform.SetPositionAndRotation(pos,Quaternion.Slerp(firstFacing,Quaternion.Euler(0,100,0),u));
                var local=new Vector3(duel.Boss.x,0,duel.Boss.y);
                pursuit=start+firstFacing*local-transform.TransformPoint(local);
                return pursuit;
            }
            if(duel.Inbound && duel.Act==2)
            {
                float u=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.36f,1.74f,duel.Time));
                // Follow around the furnace instead of cutting across its corner.
                return pursuit*(1-u)+new Vector3(-11,0,-12)*(4*u*(1-u));
            }
            return Vector3.zero;
        }

        void Draw(float dt,bool guarding,bool wide)
        {
            bool clash=duel.Clip=="break";
            bool ending=duel.Clip=="fall" && duel.Time>.24f;
            bool cut=clash&&(!extended||duel.Time>.50f);
            wide=!InVR && (wide || cut || ending);
            performer.Restore();
            var offset=Travel(clash);
            Vector3 at=transform.TransformPoint(pilot.x,0,pilot.y);
            rig.Apply(duel,transform,offset,at);
            // Only the committed final move closes the extra cockpit clearance.
            // Keep this foot placement when the boss reels away.
            if(duel.Finishing && !InVR)
            {
                var line=Vector3.ProjectOnPlane(boss.position-at,Vector3.up);
                var push=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.06f,1.5f,duel.FinishTime));
                var drive=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.6f,FoundryDuel.FinishImpact,duel.FinishTime));
                finishAdvance=line.normalized*Mathf.Max(0,line.magnitude-23.4f)*(.7f*push+.3f*drive);
            }
            at+=finishAdvance;
            if(craneContact.HasValue && !contacted && wallAge>=0)
            {
                contacted=true;
                var p=craneContact.Value;
                var from=boss.position;
                from.y=p.y;
                if((p-from).sqrMagnitude<7f*7f)
                {
                    presentation.elapsed=elapsed;
                    ArenaWreck.Present(presentation,new[]{new SkirmishEvent {
                        Kind=SkirmishEventKind.BossCrashed,Id=1,From=from,To=p
                    }});
                }
            }
            var diff=transform.InverseTransformDirection(boss.position-at);
            var to=new Vector2(diff.x,diff.z);
            float desired=Mathf.Atan2(to.x,to.y)*Mathf.Rad2Deg;
            heading=Mathf.LerpAngle(heading,desired,1-Mathf.Exp(-dt*7.4f));
            Quaternion body=transform.rotation*Quaternion.Euler(0,heading,0);
            robot.SetPositionAndRotation(at,body);
            var origin=at+body*eyeOffset;
            if(InVR)
            {
                seat.MechTurn=Mathf.DeltaAngle(seat.MechYaw,body.eulerAngles.y);
                seat.FollowMech(at,dt);
                origin=at+seat.MechEyeWorld;
            }
            else
            {
                seat.MechYaw=body.eulerAngles.y;
                seat.PlaceCockpit(origin,!wide);
            }
            arms.SetLocalPilot(!wide);
            arms.SetPilotView(!wide);
            var beats=rig.Timing(duel.Take);
            if(cut || (!InVR && duel.FinishTime>=0))performer.Pose(duel,beats);
            arms.AssistTrackedGuard=InVR && !duel.Forced;
            arms.SetShield(guarding&&!clash,false,true);
            // The editor reel hides the blade. In VR the tracked right wrist carries it.
            // Solve the grip before hiding the intact renderer. The broken
            // hilt uses that same transform throughout the recoil.
            arms.SetSword((wide || InVR) && (duel.Act==1 || (cut && duel.ReleaseAge<FoundryFracture.HiltLife)));
            arms.SetPose(guarding&&!clash,InVR ? seat.Mech.guardSide : PilotSide.Left,elapsed-counterAt<.35f,null,!guarding||clash,InVR && seat.Mech.leftPunch && elapsed-counterAt<.35f);
            arms.Apply(dt,false);
            if(InVR && clash)performer.ClearFlightView(duel.Time,beats.clash);
            Vector3 bind=rig.Tip;
            if(cut)
            {
                bind=performer.Bind(duel,beats,rig,out var axis);
                if(duel.ReleaseAge>=0)
                {
                    if(!broken){pieces.Break(bind,axis,robot.right);broken=true;}
                    arms.SetSword(false);
                    pieces.Show(duel.ReleaseAge);
                }
            }
            else if(broken){pieces.Clear();broken=false;}
            if(!InVR && (cut || (extended && ending)))
            {
                Cinematic(at,ending);
            }
            else if(wide)
            {
                Vector3 forward=Vector3.ProjectOnPlane(boss.position-at,Vector3.up).normalized;
                Vector3 side=Vector3.Cross(Vector3.up,forward);
                float down=ending?Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.9f,4.4f,duel.Time)):0;
                Vector3 mid=Vector3.Lerp(at,boss.position,ending?.65f:.53f);
                mid.y=at.y;
                Vector3 from=mid+side*(ending?45f:clash?61f:-49f)-forward*(ending?17f:12f)+Vector3.up*(ending?15:24);
                if(clash && duel.Time<2.85f)
                {
                    mid=Vector3.Lerp(at,boss.position,.93f);
                    from=mid+side*43-forward*6+Vector3.up*21;
                }
                eye.fieldOfView=ending?48f:53f;
                eye.transform.SetPositionAndRotation(from,Quaternion.LookRotation(mid+Vector3.up*(18-10*down)-from));
            }
            else if(!InVR)
            {
                float aim=21.8f;
                float target=Mathf.Atan2(origin.y-at.y-aim,Mathf.Max(10,to.magnitude-eyeOffset.z))*Mathf.Rad2Deg;
                pitch=Mathf.Lerp(pitch,target,1-Mathf.Exp(-dt*4.2f));
                float kick=Mathf.Exp(-18*(elapsed-impactAt))*1.3f;
                if(duel.FinishTime>=0)
                {
                    float hit=duel.FinishTime-FoundryDuel.FinishImpact;
                    float lean=Mathf.SmoothStep(0,1,Mathf.Clamp01(duel.FinishTime/.45f));
                    pitch=Mathf.Lerp(pitch,19.5f,lean);
                    if(hit>=0)kick+=Mathf.Sin(32*hit)*Mathf.Exp(-8*hit)*2.8f;
                }
                if(extended && duel.Clip=="walk")
                {
                    float beat=Mathf.Repeat(duel.WalkCycles*2,1)*6.3f;
                    kick+=.21f*Mathf.Exp(-beat*2)*Mathf.Sin(beat*4)*Mathf.Clamp01(29/to.magnitude);
                }
                eye.fieldOfView=90;
                eye.transform.SetPositionAndRotation(origin,body*Quaternion.Euler(pitch-kick,0,0));
            }
            Vector3 contactPoint=default;
            if(duel.Countered || duel.Glanced)
            {
                Vector3 near=rig.Chest,far=near;
                if(duel.Clip=="fall" && performer.LeftHand && performer.RightHand)
                    near=far=(performer.LeftHand.position+performer.RightHand.position)*.5f;
                else if(arms.Fist(InVR && seat.Mech.leftPunch && duel.Act==2,out var fist,out var axis,out _,out _))
                {
                    near=fist;
                    far=fist+axis*(duel.Act==1 ? 14.5f : 1.5f);
                }
                contactPoint=FoundryRefraction.Contact(origin,rig.Chest,near,far);
            }
            Vector3 bladeBase=default, bladeAxis=default;
            bool visible=duel.Act==1 && arms.Sword && arms.Sword.enabled &&
                arms.RightFist(out bladeBase,out bladeAxis,out _,out _);
            effects.Blade(visible,bladeBase,bladeAxis,elapsed,duel.SwordCounter,duel.Glanced);
            effects.Show(duel,rig,origin,elapsed,wallAge,craneContact,bind,at,contactPoint,performer.LeftHand,performer.RightHand);
            effects.Finish(duel.FinishTime,performer.LeftHand,performer.RightHand,rig.Chest);
            Cue=GetCue();
        }

        void Cinematic(Vector3 at,bool ending)
        {
            float t=duel.Time;
            Vector3 f=Vector3.ProjectOnPlane(boss.position-at,Vector3.up).normalized;
            Vector3 side=Vector3.Cross(Vector3.up,f);
            Vector3 up=Vector3.up;
            Vector3 mid,from;
            float lens,impact;
            float Ease(float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
            float Jolt(float contact)
            {
                float dt=t-contact;
                return dt<=0?0:Mathf.Sin(32*dt)*Mathf.Exp(-6*dt);
            }
            if(ending)
            {
                // Keep the knees in view before following the weight into the ground.
                float sink=Ease(6.6f,10.65f), rest=Ease(10.4f,14.5f);
                float dolly=Ease(1.25f,6.7f);
                mid=Vector3.Lerp(at,boss.position,.64f);
                from=mid+side*(49-4*dolly-7*rest)-f*(17-6*rest)+up*(15-5*rest);
                mid+=up*(18-10*sink-2*rest);
                lens=49-3*rest;
                impact=.25f*Jolt(3.46f)+.54f*Jolt(8.5f)+.87f*Jolt(10.37f);
            }
            else
            {
                var beats=rig.Timing(duel.Take);
                if(t<beats.wall+(extended?2f:.85f))
                {
                    mid=Vector3.Lerp(at,boss.position,.93f);
                    from=mid+side*41-f*10+up*(21-3*Ease(1.6f,4.5f));
                    mid+=up*17;
                    lens=53;
                }
                else if(duel.ReleaseAge>=.36f)
                {
                    float slide=Ease(beats.snap+.36f,beats.snap+(extended?3.46f:2.55f));
                    // Track the skid low from the side and reveal the pursuit.
                    mid=at+f*(6+12*slide)+up*16;
                    from=at+side*(38+9*slide)-f*(19+8*slide)+up*(10+18*slide);
                    lens=56;
                }
                else if(t>=beats.clash+(extended?.58f:.19f))
                {
                    float pressure=Ease(beats.clash,beats.snap);
                    mid=at+f*(15-3*pressure)+up*(25-1.5f*pressure);
                    float arc=extended?pressure:.64f;
                    from=mid+side*(34-6*pressure)+f*(7-12*arc)+up*(9-15*arc);
                    lens=42-4*pressure;
                }
                else
                {
                    mid=Vector3.Lerp(at,boss.position,.53f);
                    from=mid+side*(63-4*Ease(4.5f,9f))-f*11+up*24;
                    mid+=up*18;
                    lens=53;
                }
                impact=.84f*Jolt(beats.wall)+.52f*Jolt(beats.clash)+.46f*Jolt(beats.snap);
            }
            eye.fieldOfView=lens;
            eye.transform.SetPositionAndRotation(from,Quaternion.LookRotation(mid-from)*Quaternion.Euler(impact,0,impact*.25f));
        }

        string GetCue()
        {
            if(duel.Finished)return "완료";
            if(duel.Finishing)return duel.FinishTime<FoundryDuel.FinishCharge?"양팔 충전":"양손 펀치";
            if(duel.Clip=="fall" && duel.Time<.87f)return "양손 펀치 적중";
            if(duel.FinalOpening)return "양손 반격 기회";
            if(duel.Clip=="shoulder" && duel.HitIndex==2 && !duel.GuardFailed && !duel.CounterOpen && duel.Time<rig.Timing("shoulder").open)
                return "한 걸음 전진";
            if(duel.ApproachNeeded)return "한 걸음 전진";
            if(duel.CounterOpen)return duel.Act==1?"검 반격":"주먹 반격";
            if(duel.Clip=="break")
            {
                var timing=rig.Timing(duel.Take);
                if(extended)
                    return duel.Time<timing.wall?"반격에 밀려남":duel.Time<4.5f?(craneContact.HasValue?"갠트리 크레인 충돌":"자세 회복"):
                        duel.Time<timing.clash?"재돌진":duel.Time<timing.snap?"힘겨루기":duel.ReleaseAge<1?"플레이어 검 파손":"서쪽 야드로 밀려나는 기체";
                return duel.Time<timing.wall?"반격에 밀려남":duel.Time<timing.clash-.4f?"자세 회복과 재돌진":duel.Time<timing.snap?"힘겨루기":duel.ReleaseAge<1?"검 파손":"서쪽 야드로 밀려나는 기체";
            }
            if(duel.Clip=="fall"&&extended)return duel.Time<2.6f?"마지막 일격":duel.Time<5.7f?"검을 놓친 보스":
                duel.Time<7.4f?"추진기 재점화 실패":duel.Time<9?"무릎이 꺾이는 보스":duel.Time<11.65f?"기체 추락":"기체 정지";
            if(duel.Clip=="fall")return duel.Time<1.8f?"마지막 반격":duel.Time<3.5f?"무릎 꺾임":"기체 정지";
            if(duel.Clip=="ranged")return duel.Time<FoundryDuel.ShotStart?"왼팔 충전":duel.Flying?(duel.Act==1?"옆으로 이동":"방패 전개"):shotResult;
            if(duel.GuardFailed)return "다음 기회 준비";
            if(duel.HitIndex>0)return float.IsInfinity(duel.NextHit)?"전체 방어 성공":"첫 방어와 연결";
            switch(duel.Clip)
            {
                case "arrival":return "기동";
                case "boost":return duel.Inbound?"추진 접근":"추진 이탈";
                case "ready":return "다음 공격 준비";
                case "walk":
                    if(duel.Intro)return "전장 진입";
                    float along=Vector2.Dot(duel.WalkDirection,duel.Facing);
                    return along>.68f?"간격 좁히기":along<-.68f?"간격 벌리기":"측면 이동";
                case "cross":return "사선 베기";
                case "lunge":return "낮은 돌진";
                case "shoulder":return "어깨 밀기";
                case "jump":return "도약 내려찍기";
                case "hurt":return duel.Act==1?"검 반격 적중":"주먹 반격 적중";
                default:return "";
            }
        }

        void OnDestroy()
        {
            ReleaseVR();
            pieces?.Dispose();
            effects?.Dispose();
        }
    }
}
