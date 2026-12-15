using UnityEngine;
using System.Collections.Generic;

namespace Anseong.Skirmish
{
    // 손목마다 한 메시. 검과 방패의 충돌체, 스킨, 본을 수정하지 않고 피니시 동안만 추가한다.
    internal sealed class PowerSleeves
    {
        readonly Transform[] wrists = new Transform[2];
        readonly Mesh mesh;
        readonly Material metal;
        static readonly int Heat = Shader.PropertyToID("_Heat");
        static readonly int Lift = Shader.PropertyToID("_Lift");

        public PowerSleeves(Transform root)
        {
            var shader = Resources.Load<Shader>("PowerSleeve");
            if (!shader || !shader.isSupported) return;
            mesh = Build();
            metal = new Material(shader);
            for (int i = 0; i < 2; ++i)
            {
                var holder = new GameObject(i == 0 ? "L / vent" : "R / vent");
                holder.transform.SetParent(root, false);
                holder.AddComponent<MeshFilter>().sharedMesh = mesh;
                var render = holder.AddComponent<MeshRenderer>();
                render.sharedMaterial = metal;
                render.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                wrists[i] = holder.transform;
            }
        }

        public void Update(SkirmishMechArms.Arm left, SkirmishMechArms.Arm right, float lift, float heat)
        {
            if (!metal) return;
            metal.SetFloat(Lift, lift);
            metal.SetFloat(Heat, heat);
            for (int i = 0; i < 2; i++)
            {
                var arm = i == 0 ? left : right;
                var t = wrists[i];
                bool on = lift > .01f && arm?.solver != null;
                if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
                if (!on) continue;
                var axis = arm.hand.position - arm.fore.position;
                if (axis.sqrMagnitude < .001f) continue;
                float radius = arm.solver.Bind.Total * .134f;
                t.SetPositionAndRotation(arm.hand.position - axis * .24f, Quaternion.LookRotation(axis, arm.fore.TransformDirection(arm.fistBackLocal)));
                t.localScale = Vector3.one * (radius / Mathf.Max(.001f, t.parent.lossyScale.x));
            }
        }

        public void Dispose()
        {
            if (metal) Object.Destroy(metal);
            if (mesh) Object.Destroy(mesh);
        }

        static Mesh Build()
        {
            var positions = new List<Vector3>();
            var paint = new List<Vector2>();
            var indices = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 tag)
            {
                int i = positions.Count;
                positions.Add(a); positions.Add(b); positions.Add(c); positions.Add(d);
                for (int j=0; j<4; j++) paint.Add(tag);
                indices.Add(i); indices.Add(i+1); indices.Add(i+2);
                indices.Add(i); indices.Add(i+2); indices.Add(i+3);
            }
            // 두 단의 사다리꼴 방열판 사이에 빛이 나는 코일과 가는 금속 테두리를 넣는다.
            for (int i = 0; i < 12; ++i)
            {
                var q = Quaternion.Euler(0, 0, i * 30f);
                void Slat(float z, float depth, float r, float width, float lift, float tint)
                {
                    var a = q * new Vector3(r,-width,z);
                    var b = q * new Vector3(r, width,z);
                    var c = q * new Vector3(r-.04f, width*.88f,z+depth);
                    var d = q * new Vector3(r-.04f,-width*.88f,z+depth);
                    Vector3 inset = q * Vector3.left * .19f;
                    Quad(a,b,c,d,new Vector2(lift,tint));
                    var dark = new Vector2(lift,.17f);
                    Quad(b,a,a+inset,b+inset,dark);
                    Quad(d,c,c+inset,d+inset,dark);
                    Quad(a,d,d+inset,a+inset,dark);
                    Quad(c,b,b+inset,c+inset,dark);
                }
                Slat(-.78f,.51f,1f,.24f,1f,.85f);
                Slat(-.30f,.72f,.94f,.247f,0f,.1f);
                for (int j = 0; j < 4; j++) Slat(-.249f + .15f*j,.064f,.997f,.198f,.15f,-1f);
                Slat(.33f,.31f,.99f,.24f,.68f,.72f);
                Slat(-.66f,.075f,1.04f,.216f,1f,.32f);
                Slat(.4f,.058f,1.025f,.19f,.68f,-1f);
            }
            var m = new Mesh { name = "Anseong / forearm vents" };
            m.SetVertices(positions); m.SetUVs(0, paint); m.SetTriangles(indices, 0);
            m.RecalculateNormals();
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 3f);
            return m;
        }
    }
}
