using UnityEngine;

namespace Anseong.Skirmish
{
    public sealed partial class CinemaStage
    {
        public const float Approach=54.04f;
        static readonly Vector3 WideEye=V(109,6,576);
        static readonly Vector3 WideAim=V(108,17,632);

        // World-space Hermite keys, shared tangents in metres/second. The
        // position follows the shoulder, visor and rear of the helmet in one take.
        readonly struct Key
        {
            public readonly float at;
            public readonly Vector3 p,v;
            public Key(float at,Vector3 point,Vector3 velocity)
            {this.at=at;p=point;v=velocity;}
        }

        static Vector3 Path(Key[] keys,float t)
        {
            for(int i=1;i<keys.Length;i++)
            {
                var a=keys[i-1];var b=keys[i];
                if(t>b.at)continue;
                float dt=b.at-a.at,u=Mathf.Clamp01((t-a.at)/dt);
                return Vector3.LerpUnclamped(a.p,b.p,u*u*(3-2*u))
                    +dt*u*(1-u)*((1-u)*a.v-u*b.v);
            }
            return keys[keys.Length-1].p;
        }

        // Offsets from the helmet pivot in the final braced stance.
        static readonly Vector3 Mark=V(87.42f,28.66f,632);
        static readonly Key[] Route={
            new Key(Approach,WideEye-Mark,Vector3.zero),
            new Key(54.54f,V(14, -11,-38),V(-25,33,51)),
            new Key(54.97f,V(5.25f,1.05f,-14.5f),V(-15,14,44)),
            new Key(55.21f,V(1.33f,2.1f,-6.2f),V(-18,-1.4f,22)),
            new Key(55.43f,V(-2.07f,1.78f,-2.77f),V(-9,-1.1f,13)),
            new Key(55.57f,V(-2.4f,1.62f,-.89f),V(5,-1,11)),
            new Key(Inside,V(-1.47f,1.52f,0),V(11,-.4f,1))
        };
        static readonly Key[] Sight={
            new Key(Approach,WideAim-Mark,Vector3.zero),
            new Key(54.54f,V(10,-4,0),V(-26,19,0)),
            new Key(54.97f,V(.97f,1.4f,0),V(-6,5,0)),
            new Key(55.22f,V(.15f,1.45f,0),V(-1,0,0)),
            new Key(55.51f,V(-.14f,1.4f,0),V(0,0,0)),
            new Key(Inside,V(1.5f,1.47f,0),V(21,0,0))
        };

        public static void ApproachPose(float t,Vector3 pivot,out Vector3 p,out Quaternion rotation,out float fov)
        {
            var basis=Vector3.Lerp(Mark,pivot,S(Approach,54.95f,t));
            p=basis+Path(Route,t);
            rotation=Quaternion.LookRotation(basis+Path(Sight,t)-p);
            fov=Mathf.Lerp(48,75.2f,S(55.15f,Inside,t));
        }

        // The remaining short translation is local to the seat after crossing
        // the hull. Do not animate the headset projection or roll.
        public static float SeatTravel(float t)
        {
            float u=1-Mathf.InverseLerp(Inside,56.22f,t);
            return -.46f*u*u*u;
        }
    }
}
