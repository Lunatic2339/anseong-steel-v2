using UnityEngine;
using UnityEngine.Rendering;
using Lesson = Anseong.Skirmish.PilotTraining.Lesson;

namespace Anseong.Skirmish
{
    // 조종석 정면, 미터 단위. 시범 손과 실제 손을 그리기 전에 격납고 안에 투영한다.
    internal sealed class PilotHologram
    {
        readonly Material projection = new Material(Resources.Load<Shader>("PilotHologram"));
        readonly FoundryLight light = new FoundryLight();
        static readonly Color Cyan = new Color(.07f,.78f,1f), Amber = new Color(1f,.37f,.035f);
        static readonly Color Mint = new Color(.1f,1,.54f);
        static readonly Vector3 Target = PilotTraining.Target;
        readonly Vector3[] trail = new Vector3[14];
        int samples;

        readonly Matrix4x4[] joints=new Matrix4x4[256];
        readonly Mesh quad=Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        void Project(CommandBuffer buffer,Matrix4x4 frame,PilotTraining p,float kick)
        {
            var c=CinemaStage.Live;
            if(!c || !c.trainingBoss)return;
            float phase=p.SweepPhase;
            int last=c.trainingPoses.Length/c.trainingJoints-1;
            float sample=phase<=1 ? phase*c.trainingContact : Mathf.Lerp(c.trainingContact,last,phase-1);
            int lo=(int)sample,hi=Mathf.Min(lo+1,last);
            for(int i=0;i<c.trainingJoints;i++)
            {
                var a=c.trainingPoses[lo*c.trainingJoints+i];
                var b=c.trainingPoses[hi*c.trainingJoints+i];
                for(int k=0;k<4;k++)
                    joints[i].SetColumn(k,Vector4.LerpUnclamped(a.GetColumn(k),b.GetColumn(k),sample-lo));
            }
            projection.SetMatrixArray("_Joints",joints);
            projection.SetFloat("_Kick",kick);
            projection.SetFloat("_Sweep",p.Step==Lesson.Guard ? phase : -1);
            projection.SetFloat("_Clock",p.PreviewTime);
            projection.SetFloat("_Impact",p.Success && p.Step!=Lesson.Guard ? Mathf.Clamp01(1-p.HitAge/.15f)*.47f : 0);
            float scale=3.1f;
            var anchor=new Vector3(0,Target.y-.71f*scale,4.12f);
            var pose=frame*Matrix4x4.TRS(anchor,Quaternion.identity,Vector3.one*scale);
            var platform=Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(90,0,0),Vector3.one*1.27f);
            buffer.DrawMesh(quad,pose*platform,projection,0,2);
            buffer.DrawMesh(quad,pose*Matrix4x4.TRS(new Vector3(0,.54f,.33f),Quaternion.identity,new Vector3(1.42f,1.12f,1)),projection,0,3);
            for(int i=0;i<2;i++)buffer.DrawMesh(c.trainingBoss,pose,projection,0,i);
        }

        internal void Draw(CommandBuffer buffer,Matrix4x4 frame,PilotTraining p,Vector3 a,Vector3 b,
            bool lt,bool rt,bool tracked,bool paused)
        {
            buffer.ClearRenderTarget(true,false,Color.black);
            float kick=p.Success && p.Step!=Lesson.Guard ?
                Mathf.Sin(Mathf.PI*Mathf.Clamp01(p.HitAge/.5f))*(1-p.HitAge) : 0;
            Project(buffer,frame,p,kick);
            var cinema=CinemaStage.Live;
            if(cinema && cinema.trainingSword && cinema.trainingSwordMaterial && tracked && !paused && !p.Release &&
                p.Step==Lesson.Slash && b.z>.06f)
            {
                var axis=PilotTraining.Aim(b)-b;
                var blade=frame*Matrix4x4.TRS(b,Quaternion.LookRotation(axis,new Vector3(.82f,.57f,0)),
                    new Vector3(.8f,.8f,axis.magnitude));
                buffer.DrawMesh(cinema.trainingSword,blade,cinema.trainingSwordMaterial,0,0);
            }
            light.Begin();
            if(tracked && !paused && !p.Release)
            {
                if(p.Step==Lesson.Guard) Guard(p);
                else Attack(p,a,b,lt,rt);
            }
            else samples=0;
            light.End();
            buffer.DrawMesh(light.mesh,frame,light.material,0,0);
        }

        void Guard(PilotTraining p)
        {
            samples=0;
            var goal=PilotTraining.GuardCenter;
            if(p.Defending)
            {
                Color edge=p.GuardRaised ? Mint : Cyan;
                light.Circle(p.Shield,PilotTraining.ShieldRadius,.007f,edge,6);
                light.Circle(p.Shield,PilotTraining.ShieldRadius*.94f,.002f,edge,6);
                light.Circle(p.Shield,.19f,.052f,edge*.33f,6);
                light.Circle(p.Shield,.066f,.003f,edge,6);
            }
            if(p.Success)
            {
                Vector3 strike=goal+new Vector3(.04f,.12f,0);
                Ripple(strike,p.HitAge,.205f,Mint);
                return;
            }
            // 방패가 비어 있는 위치만 작게 표시한다. 검은 실제 보스의 손에 붙어 움직인다.
            if(!p.GuardRaised || !p.Defending)
                light.Circle(goal,.088f,.0023f,Cyan*.78f,6,.24f);
        }

        void Attack(PilotTraining p,Vector3 a,Vector3 b,bool lt,bool rt)
        {
            bool sword=p.Step==Lesson.Slash;
            if(!p.Success)
            {
                light.Circle(Target,PilotTraining.Radius,.018f,Amber,40,.32f);
                light.Circle(Target,.116f,.018f,Amber,12,.16f);
                light.Circle(Target,.035f,.036f,Color.white);
            }
            if(sword && rt && b.z>.06f && !p.Success)
            {
                var point=PilotTraining.Aim(b);
                if(!CinemaStage.Live || !CinemaStage.Live.trainingSword || !CinemaStage.Live.trainingSwordMaterial)
                    light.Line(b,point,.021f,Cyan);
                light.Circle(point,.052f,.021f,Cyan);
                for(int i=Mathf.Min(samples,trail.Length-1);i>0;i--)
                {
                    trail[i]=trail[i-1];
                    Vector3 from=i==1 ? point : trail[i-2];
                    light.Line(from,trail[i],.078f,Cyan*(1-i/(float)trail.Length));
                }
                trail[0]=point;
                samples=Mathf.Min(samples+1,trail.Length);
            }
            else samples=0;
            if(!sword && !p.Success)
            {
                if(lt)light.Circle(PilotTraining.Aim(a),.103f,.03f,Cyan,6);
                if(rt)light.Circle(PilotTraining.Aim(b),.103f,.03f,Cyan,6);
            }
            if(!p.Success)return;
            if(sword)light.Cut(Target,p.Swing,1.32f,p.HitAge);
            else
            {
                Ripple(Target,p.HitAge,1.07f,Amber);
                var hand=p.StrikingLeft ? a : b;
                light.Line(hand,Target,.1f,Amber*Mathf.Clamp01(1-p.HitAge/.19f),true);
            }
        }

        void Ripple(Vector3 point,float age,float size,Color color)
        {
            float t=Mathf.Clamp01(age/.56f);
            light.Circle(point,size*(.1f+.9f*Mathf.Sqrt(t)),size*.053f,color*(1-t));
            light.Circle(point,size*(.04f+.64f*Mathf.Sqrt(t)),size*.021f,Color.white*(1-t));
            light.Circle(point,size*.12f,size*.16f,color*Mathf.Clamp01(1-t*4));
        }

        internal void Dispose()
        {
            light.Dispose();
            if(Application.isPlaying)Object.Destroy(projection); else Object.DestroyImmediate(projection);
        }
    }
}
