using UnityEngine;
using UnityEngine.Rendering;

namespace Anseong.Skirmish
{
    // 대기 화면과 마찬가지로 전시용 조종사 카메라의 마지막 패스만 바꾼다.
    // 영상 패스보다 먼저 등록하고, 영상의 첫 암전이 끝날 때까지 뒤에 남겨 맵 노출을 막는다.
    internal sealed class PilotDock : MonoBehaviour
    {
        CameraEvent pass;
        PilotDockArt art;
        PilotDisplay display;
        PilotPrompt prompt;
        PilotHologram hologram;
        MaterialPropertyBlock example;
        internal readonly PilotTraining Training = new PilotTraining();
        internal Anseong.Haptics.AtlasFit Fit { get; set; }
        internal bool Follow { get; set; }
        internal Quaternion SwordWrist { get; set; } = Quaternion.AngleAxis(19.29f,Vector3.forward);
        internal float SwordTilt { get; set; } = 20f;
        bool Checking => learning && !Training.Done && Fit?.Active==true;
        float alignedTime;
        bool leftHeld, rightHeld, guarding, learning;
        CommandBuffer buffer;
        Camera attached;
        PilotHandGuide left, right;
        bool active;
        int sampledStep;
        float linkedAt = -1;
        internal bool Active => active;
        internal bool Tracked => left.Tracked && right.Tracked;
        internal bool Aligned => left.Ready && right.Ready;
        internal bool Stable => Aligned && alignedTime >= .12f;

        internal static PilotDock Create(Transform parent)
        {
            var data = Resources.Load<PilotDockArt>("PilotDock");
            if (!data || !data.Ready)
            {
                Debug.LogWarning("[Pilot] 보정용 격납고 자료가 없어 기본 보정 화면을 사용합니다.");
                return null;
            }
            var root = new GameObject("Pilot calibration");
            root.transform.SetParent(parent,false);
            var dock = root.AddComponent<PilotDock>();
            dock.art = data;
            dock.left = new PilotHandGuide(-1);
            dock.right = new PilotHandGuide(1);
            dock.display = new PilotDisplay();
            dock.prompt = new PilotPrompt();
            dock.example = new MaterialPropertyBlock();
            dock.buffer = new CommandBuffer { name = "Anseong pilot calibration" };
            return dock;
        }

        internal void Begin(bool teach)
        {
            Fit=null; Follow=false;
            left.Reset(); right.Reset();
            alignedTime = 0;
            leftHeld = rightHeld = guarding = false;
            learning = teach && prompt.Available;
            if (learning) Training.Begin();
            else Training.Skip();
            linkedAt = -1;
            sampledStep = 0;
            active = true;
        }

        internal void Track(int step, Vector3 eye, Quaternion facing, bool leftTracked, Pose a, bool rightTracked, Pose b)
        {
            sampledStep = step;
            var inv = Quaternion.Inverse(facing);
            left.Read(step,leftTracked,inv*(a.position-eye),inv*a.rotation);
            right.Read(step,rightTracked,inv*(b.position-eye),inv*b.rotation);
        }

        internal void Lost()
        {
            alignedTime = 0;
            Training.Lost();
            left.Read(0,false,default,default);
            right.Read(0,false,default,default);
        }

        internal void Input(int step, float dt, bool live, bool guard, bool lt, bool rt, bool skip)
        {
            leftHeld = lt; rightHeld = rt; guarding = guard;
            alignedTime = live && Aligned && dt <= .1f ? alignedTime + dt : 0;
            if (step >= 2 && !Checking) Training.Tick(dt, live && Tracked, guard, lt, rt, skip, left.grip, right.grip);
        }

        void ExampleHand(Matrix4x4 frame, bool isLeft, Vector3 grip)
        {
            PilotGlovePose.Solve(isLeft ? -1 : 1, grip, Quaternion.identity, out var hand, out var arm);
            var fist = isLeft ? art.leftHand : art.rightHand;
            var sleeve = isLeft ? art.leftArm : art.rightArm;
            // 실제 손을 먼저 그린 뒤 보이는 시범 손의 겉면만 반투명하게 그린다.
            for (int pass=0;pass<2;pass++)
            {
                example.SetFloat("_Example",1);
                buffer.DrawMesh(fist,frame*hand,art.glove,0,pass,example);
                example.SetFloat("_Example",.44f);
                buffer.DrawMesh(sleeve,frame*arm,art.glove,0,pass,example);
            }
        }

        internal void Present(Camera camera, SkirmishState st, Vector3 seat, float yaw, bool paused)
        {
            if (!active) return;
            bool entering = st.stage == SceneStage.Entrance && st.stageTimer < SkirmishSettings.IntroLead;
            if (!camera || st.phase != SkirmishPhase.Fighting ||
                (st.stage != SceneStage.None && st.stage != SceneStage.Setup && !entering))
            {
                Hide();
                return;
            }
            var next = PilotScreen.Pass(camera);
            if (attached != camera || pass != next)
            {
                Detach();
                attached = camera;
                pass = next;
                attached.AddCommandBuffer(pass,buffer);
            }
            int step = SkirmishLocalInput.CalibrationStep;
            // 트리거가 눌린 프레임에는 입력 처리 중 단계가 바뀔 수 있다.
            if (sampledStep != step)
            {
                sampledStep = step;
                alignedTime = 0;
                left.ChangeStep(step); right.ChangeStep(step);
            }
            if (step == 2 && linkedAt < 0) linkedAt = Time.time;
            float armor = linkedAt < 0 ? 0 : Mathf.SmoothStep(0,1,(Time.time-linkedAt)/.45f);
            var facing = Quaternion.Euler(0,yaw,0);
            var frame = Matrix4x4.TRS(camera.transform.position,facing,Vector3.one);
            buffer.Clear();
            buffer.ClearRenderTarget(true,true,Color.black);
            buffer.DrawMesh(art.interior,Matrix4x4.TRS(seat,facing,Vector3.one),art.mill,0,0);
            left.Pose(out var lh,out var la,armor);
            right.Pose(out var rh,out var ra,armor);
            if(step>=2 && !Checking && !Training.Done)
            {
                hologram ??= new PilotHologram();
                var blade=PilotGlovePose.Sword(right.grip,SwordWrist,SwordTilt);
                if(Training.Step==PilotTraining.Lesson.Slash && Tracked && !paused && !Training.Release)
                {
                    var wrist=right.grip-SwordWrist*new Vector3(-.017f,.008f,.068f);
                    rh=Matrix4x4.TRS(wrist,SwordWrist,Vector3.one);
                    ra.SetColumn(3,new Vector4(wrist.x,wrist.y,wrist.z,1));
                }
                hologram.Draw(buffer,frame,Training,left.grip,right.grip,leftHeld,rightHeld,Tracked,paused,blade);
            }
            // 먼저 두 팔의 가장 가까운 면을 구해, 투명한 손가락 뒤로 자기 메시가 겹치지 않게 한다.
            for (int pass=0; pass<2; pass++)
            {
                if (left.Tracked)
                {
                    buffer.DrawMesh(art.leftHand,frame*lh,art.glove,0,pass,left.properties);
                    buffer.DrawMesh(art.leftArm,frame*la,art.glove,0,pass,left.properties);
                }
                if (right.Tracked)
                {
                    buffer.DrawMesh(art.rightHand,frame*rh,art.glove,0,pass,right.properties);
                    buffer.DrawMesh(art.rightArm,frame*ra,art.glove,0,pass,right.properties);
                }
            }
            if (step>=2 && Checking)
            {
                prompt.MotorCheck(buffer,frame,Fit,paused,Tracked);
                return;
            }
            if (learning && !paused && !SkirmishLocalInput.CalibrationDeviceWait)
            {
                if (step < 2)
                {
                    if (!left.Ready) ExampleHand(frame,true,left.goal);
                    if (!right.Ready) ExampleHand(frame,false,right.goal);
                }
                else if (!Training.Done && !Training.Success && !Training.Release && Tracked &&
                    !guarding && !leftHeld && !rightHeld)
                {
                    bool useLeft = Training.Step == PilotTraining.Lesson.Guard ||
                        (Training.Step == PilotTraining.Lesson.Punch && leftHeld && !rightHeld);
                    ExampleHand(frame,useLeft,PilotTraining.Example(Training.Step,Training.PreviewTime,useLeft));
                }
            }
            if (step < 2 || Training.Done)
            {
                bool assist = learning && step < 2;
                display.Build(step,left,right,paused,assist);
                buffer.DrawMesh(display.mesh,frame,art.guide,0,0);
                if (assist) prompt.Calibration(buffer,frame,step,paused,Tracked,Aligned,leftHeld,rightHeld,Follow);
            }
            else prompt.Practice(buffer,frame,Training,paused,Tracked,leftHeld,rightHeld,guarding);
        }

        void Detach()
        {
            if (attached) attached.RemoveCommandBuffer(pass,buffer);
            attached = null;
        }

        internal void Hide()
        {
            active = false;
            Detach();
            buffer?.Clear();
        }

        void OnDisable() => Hide();
        void OnDestroy()
        {
            buffer?.Release();
            hologram?.Dispose();
            prompt?.Dispose();
            if (display != null) Destroy(display.mesh);
        }
    }
}
