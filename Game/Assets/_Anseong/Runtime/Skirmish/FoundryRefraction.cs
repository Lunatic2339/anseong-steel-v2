using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Anseong.Skirmish
{
    // Bound to the attack clock, not to the recoiling robot or the headset.
    public sealed class FoundryRefraction : IDisposable
    {
        const int Capacity=3;
        readonly Transform[] waves=new Transform[Capacity];
        readonly Material[] materials=new Material[Capacity];
        readonly float[] born=new float[Capacity], duration=new float[Capacity];
        static readonly int Phase=Shader.PropertyToID("_Phase"), Strength=Shader.PropertyToID("_Strength");
        static readonly int CutAxis=Shader.PropertyToID("_CutAxis");
        readonly float[] compression=new float[Capacity];
        int next;

        public FoundryRefraction(Transform parent)
        {
            var shader=Resources.Load<Shader>("FoundryRefraction");
            if (!shader || !shader.isSupported)
            {
                Debug.LogWarning("Foundry | refraction unavailable, retaining sparks");
                return;
            }
            for(int i=0;i<Capacity;i++)
            {
                var quad=GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name="Impact ripple";
                quad.SetActive(false);
                quad.transform.SetParent(parent,false);
                quad.GetComponent<Collider>().enabled=false;
                var r=quad.GetComponent<Renderer>();
                r.shadowCastingMode=ShadowCastingMode.Off;
                r.receiveShadows=false;
                r.sharedMaterial=materials[i]=new Material(shader);
                waves[i]=quad.transform;
            }
        }

        // Combat accepts gestures within reach. Estimate their visual contact on the front
        // of the torso using the nearest point of the solved blade or the striking hand.
        public static Vector3 Contact(Vector3 eye,Vector3 chest,Vector3 start,Vector3 end)
        {
            Vector3 toward=(eye-chest).normalized;
            Vector3 front=chest+toward*5.6f;
            Vector3 axis=end-start;
            float t=Mathf.Clamp01(Vector3.Dot(front-start,axis)/Mathf.Max(.0001f,axis.sqrMagnitude));
            Vector3 deviation=Vector3.ProjectOnPlane(start+axis*t-front,toward);
            return front+Vector3.ClampMagnitude(deviation,4.4f);
        }

        public void Clear()
        {
            next=0;
            foreach(var w in waves)if(w)w.gameObject.SetActive(false);
        }

        public void Tick(FoundryDuel duel,float time,Vector3 contact,Vector3 swing=default)
        {
            if(!waves[0])return;
            if(duel.Countered)
            {
                int i=next;
                next=(next+1)%Capacity;
                bool finish=duel.Clip=="fall";
                bool last=duel.PunchCount==3, sword=duel.SwordCounter;
                float span=finish ? 68f : last ? 48f : sword ? 32f : 26f+duel.PunchCount;
                born[i]=time;
                compression[i]=finish ? FoundryDuel.FinishStop : 0f;
                duration[i]=finish ? 1.12f : last ? .82f : sword ? .36f : .6f;
                materials[i].SetFloat(Strength,finish ? .085f : last ? .071f : sword ? .036f : .047f);
                materials[i].SetVector(CutAxis,sword ? (swing.sqrMagnitude>.0001f ? swing.normalized :
                    new Vector3(-.8f,-.6f,0)) : Vector3.zero);
                waves[i].position=contact;
                waves[i].localScale=Vector3.one*span;
                waves[i].gameObject.SetActive(true);
            }
            for(int i=0;i<Capacity;i++)
            {
                if(!waves[i].gameObject.activeSelf)continue;
                float age=time-born[i], t=(age-compression[i])/duration[i];
                if(t>=1 || age<0)waves[i].gameObject.SetActive(false);
                else materials[i].SetFloat(Phase,t<0 ? -.36f*(1-age/compression[i]) : t);
            }
        }

        public void Dispose()
        {
            void Release(Object item)
            {
                if (!item) return;
                if (Application.isPlaying) Object.Destroy(item); else Object.DestroyImmediate(item);
            }
            for(int i=0;i<Capacity;i++)
            {
                if(waves[i]) Release(waves[i].gameObject);
                Release(materials[i]);
            }
        }
    }
}
