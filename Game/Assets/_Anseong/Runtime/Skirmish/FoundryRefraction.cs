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

        public void Tick(FoundryDuel duel,float time,Vector3 contact)
        {
            if(!waves[0])return;
            if(duel.Countered)
            {
                int i=next;
                next=(next+1)%Capacity;
                bool finish=duel.Clip=="fall", sword=duel.SwordCounter;
                // 2026-12-17 선우: 충격파를 더 크게, 더 천천히 퍼지게(상대가 서고 느려지는 동안 같이 간다).
                bool last=!sword && duel.PunchCount==3;
                float span=finish ? 45f : sword ? 40f : last ? 37f : 26f+duel.PunchCount;
                born[i]=time;
                duration[i]=finish ? .77f : sword ? .95f : last ? .9f : .6f;
                materials[i].SetFloat(Strength,finish ? .067f : sword ? .06f : last ? .056f : .047f);
                waves[i].position=contact;
                waves[i].localScale=Vector3.one*span;
                waves[i].gameObject.SetActive(true);
            }
            for(int i=0;i<Capacity;i++)
            {
                if(!waves[i].gameObject.activeSelf)continue;
                float t=(time-born[i])/duration[i];
                if(t>=1 || t<0)waves[i].gameObject.SetActive(false);
                else materials[i].SetFloat(Phase,t);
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
