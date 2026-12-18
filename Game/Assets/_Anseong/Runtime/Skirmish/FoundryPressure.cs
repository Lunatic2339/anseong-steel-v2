using UnityEngine;

namespace Anseong.Skirmish
{
    // One world-space mesh. Compression, the pressure front and its wake share the contact clock.
    internal sealed class FoundryPressure : System.IDisposable
    {
        readonly FoundryLight light=new FoundryLight();
        readonly MeshRenderer display;
        readonly Transform anchor;
        float start=-100;
        bool finale;
        static readonly Color Ice=new Color(.19f,.72f,1f);
        static readonly Color Copper=new Color(1f,.32f,.046f);

        internal FoundryPressure(Transform parent)
        {
            anchor=new GameObject("Pressure front").transform;
            anchor.SetParent(parent,false);
            anchor.gameObject.AddComponent<MeshFilter>().sharedMesh=light.mesh;
            display=anchor.gameObject.AddComponent<MeshRenderer>();
            display.sharedMaterial=light.material;
            display.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            Clear();
        }

        internal void Clear()
        {
            display.enabled=false;
            start=-100;
        }

        static Vector3 Ray(float radians)=>new Vector3(Mathf.Cos(radians),Mathf.Sin(radians),0);

        void DrawFront(float t,float span,float depth,Color hue,float power)
        {
            if(t<0 || t>=1)return;
            float radius=span*(.045f+t*(1.72f-.76f*t));
            float fade=power*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.22f,1,t)));
            var center=Vector3.forward*(depth*t);
            light.Front(center,radius,span*.105f,t,hue*(.48f*fade));
            light.Front(center,radius,.18f+span*.008f,t,Color.white*(.9f*fade));
            light.Front(center,radius*.89f,span*.038f,t+.27f,hue*(.4f*fade));
            // Streaks ride behind the expanding front. Break up the edge with uneven gaps.
            for(int i=0;i<47;i++)
            {
                var ray=Ray(i*2.4f);
                float u=.5f+.5f*Mathf.Sin(8.61f*i);
                var a=center+ray*radius*(.54f+.37f*u);
                var b=center+ray*radius*(.93f+.24f*u)+Vector3.forward*(depth*.24f*u);
                light.Line(a,b,.064f+.12f*u,hue*(fade*(.22f+.66f*u)),true);
            }
        }

        void Pull(Vector3 center,float radius,float t,float intensity)
        {
            for(int i=0;i<28;i++)
            {
                float u=Mathf.Repeat(t*(.79f+.12f*(i%5))+.618f*i,1);
                var dir=Ray(2.4f*i+u*.22f)+Vector3.forward*(.8f*Mathf.Sin(i*5.1f));
                var pos=center+dir*(radius*(1-u));
                var color=i%3==0 ? Copper : Ice;
                light.Line(pos,pos+dir*radius*(.08f+.23f*u),radius*.013f,
                    color*(Mathf.Sin(Mathf.PI*u)*intensity),true);
            }
        }

        internal void Show(FoundryDuel duel,float now,Vector3 contact,Quaternion facing,Transform left,Transform right)
        {
            if(duel.Finishing && left && right && duel.FinishTime>0)
            {
                anchor.SetPositionAndRotation((left.position+right.position)*.5f,facing);
                light.Begin();
                float charge=Mathf.Clamp01(duel.FinishTime/FoundryDuel.FinishCharge);
                for(int i=0;i<2;i++)
                {
                    var hand=i==0?left:right;
                    var p=anchor.InverseTransformPoint(hand.position+(hand.position-hand.parent.position)*.23f);
                    Pull(p,6+6*charge,now*1.73f,1.45f*charge);
                }
                light.End();
                display.enabled=true;
                return;
            }
            if(duel.Countered && (duel.PunchCount==3 || duel.Clip=="fall"))
            {
                start=now;
                finale=duel.Clip=="fall";
                anchor.SetPositionAndRotation(contact,facing);
            }
            float age=now-start;
            float blast=age-(finale?FoundryDuel.FinishStop:0);
            display.enabled=age>=0 && blast<(finale?1.95f:1.82f);
            if(!display.enabled)return;
            light.Begin();
            if(blast<0)
            {
                float u=age/FoundryDuel.FinishStop;
                Pull(Vector3.zero,16f-9f*u,age*2.2f,1.25f);
                light.Front(Vector3.zero,8*(1-u*u)+.4f,.61f,u,Ice*.85f);
                light.Circle(Vector3.zero,1.35f,2.2f,Ice*(.72f+u*u));
            }
            else
            {
                if(finale)
                {
                    DrawFront(blast/1.12f,32,5,Ice,1.38f);
                    DrawFront((blast-.24f)/1.71f,30,26,Copper,1.18f);
                }
                else
                {
                    DrawFront(blast/.82f,22,2,Ice,1f);
                    DrawFront((blast-.18f)/1.64f,16,6,Ice,.64f);
                }
                float core=Mathf.Clamp01(1-blast/(finale?.39f:.21f));
                if(core>0)
                {
                    float span=finale?23f:12f;
                    light.Line(Vector3.left*span,Vector3.right*span,.75f,Color.white*core,true);
                    light.Circle(Vector3.zero,span*.12f,span*.25f,Ice*(1.14f*core));
                }
            }
            light.End();
        }

        public void Dispose()=>light.Dispose();
    }
}
