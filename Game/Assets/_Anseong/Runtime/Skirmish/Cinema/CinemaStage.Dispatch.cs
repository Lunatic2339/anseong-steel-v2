using UnityEngine;
using UnityEngine.Rendering;

namespace Anseong.Skirmish
{
    public sealed partial class CinemaStage
    {
        public readonly DispatchSequence Dispatch = new DispatchSequence();
        Transform controls, keyBase, keyCap, cursorL, cursorR;
        Transform ribbon, keyLabel;
        PilotPrompt deskText, capText;
        Material keySurface, lightStrip;
        static readonly Color Blue = new Color(.28f,.86f,1);
        static readonly Color Confirm = new Color(.23f,1,.64f);
        static readonly Color Amber = new Color(1,.54f,.075f);
        void BuildDispatch()
        {
            // Keep this space in metres, independent of the scaled video wall.
            controls=Group("Dispatch controls",set.transform,boothPoint);
            controls.rotation=boothRotation;
            ribbon=Group("Swipe instruction",controls,Vector3.zero);
            ribbon.localRotation=Quaternion.Euler(16,0,0);
            deskText=new PilotPrompt();
            deskText.Attach(ribbon,.00124f);
            var metal=Mat(steelShader,new Color(.11f,.15f,.18f));
            var dark=Mat(panelShader,new Color(.007f,.014f,.023f));
            keyBase=Group("Launch interlock",controls,DispatchSequence.Button);
            keyBase.localRotation=DispatchSequence.Tilt;
            keyBase.localScale=Vector3.one*.92f;
            keySurface=Mat(panelShader,Amber);
            keySurface.renderQueue=3006;
            dark.renderQueue=3005;
            lightStrip=Mat(panelShader,Amber);
            lightStrip.renderQueue=3004;
            Transform Shape(Transform parent,PrimitiveType type,Vector3 pos,Vector3 size,Material m)
            {
                var part=GameObject.CreatePrimitive(type);
                var t=part.transform;t.SetParent(parent,false);t.localPosition=pos;t.localScale=size;
                var collider=part.GetComponent<Collider>();
                collider.enabled=false;
                if(Application.isPlaying)Destroy(collider);else DestroyImmediate(collider);
                var renderer=part.GetComponent<Renderer>();
                renderer.sharedMaterial=m;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                return t;
            }
            Transform Disk(float z,float diameter,float depth,Material m)
            {
                var disk=Shape(keyBase,PrimitiveType.Cylinder,V(0,0,z),V(diameter,depth*.5f,diameter),m);
                disk.localRotation=Quaternion.Euler(90,0,0);
                return disk;
            }
            Disk(.055f,.198f,.048f,metal);
            Disk(.028f,.188f,.005f,lightStrip);
            Disk(.024f,.174f,.005f,dark);
            keyCap=Disk(.016f,.148f,.032f,keySurface);
            // Use an unscaled sibling so the label follows the button travel without stretching.
            keyLabel=Group("Launch label",keyBase,Vector3.zero);
            capText=new PilotPrompt();
            capText.Attach(keyLabel,.00030f);
            var pointer=Mat(panelShader,Blue);
            pointer.renderQueue=3014;
            cursorL=Shape(controls,PrimitiveType.Sphere,Vector3.zero,Vector3.one*.025f,pointer);
            cursorR=Shape(controls,PrimitiveType.Sphere,Vector3.zero,Vector3.one*.025f,pointer);
        }

        void ShowDispatch(bool visible)
        {
            if (!visible)
            {
                if (controls && controls.gameObject.activeSelf) controls.gameObject.SetActive(false);
                return;
            }
            if (!controls) BuildDispatch();
            if (!controls.gameObject.activeSelf) controls.gameObject.SetActive(true);
            bool approved=Dispatch.Approved, button=Dispatch.CanLaunch;
            var tone=approved ? Confirm : button ? Amber : Blue;
            deskText.ConsoleLabel(Dispatch,false,tone);
            float reveal=S(2.62f,3,Dispatch.Scroll);
            ribbon.localPosition=V(0,-.515f+.295f*reveal,1.78f);
            ribbon.gameObject.SetActive(!approved);
            keyBase.gameObject.SetActive(button);
            if(button)
            {
                float push=S(0,.10f,Dispatch.PressTime)*.016f;
                keyCap.localPosition=V(0,0,.016f+push);
                keyLabel.localPosition=V(0,0,push-.001f);
                capText.ConsoleLabel(Dispatch,true,tone);
                keySurface.color=tone;
                lightStrip.color=tone*(approved ? 1f : .81f+.19f*Mathf.Cos(Dispatch.Clock*5f));
            }
            void Cursor(Transform dot, Vector3? position)
            {
                bool on=!approved && position.HasValue && position.Value.z>.16f;
                dot.gameObject.SetActive(on);
                if(on) dot.localPosition=position.Value;
            }
            Cursor(cursorL,Dispatch.Left);
            Cursor(cursorR,Dispatch.Right);
        }
    }

    internal sealed partial class PilotPrompt
    {
        static readonly string[] Transmission = {
            "A구역 AI 로봇이 통제를 벗어났습니다.", "원격으로 정지시킬 수 있나?",
            "불가능합니다. 제철소로 향하고 있습니다!", "ATLAS를 출격시켜."
        };
        static readonly string[] Orders = {
            "한 손을 왼쪽으로 쓸어 넘기세요", "왼쪽으로 한 번 더 넘기세요", "왼쪽으로 넘겨 기체를 확인하세요",
            "ATLAS 출격 버튼을 눌러 주세요", "출격 승인 완료"
        };

        internal void Attach(Transform node,float scale)
        {
            if(!Available)return;
            node.localScale=Vector3.one*scale;
            node.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=node.gameObject.AddComponent<MeshRenderer>();
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.receiveShadows=false;
            material.renderQueue=3010;
            r.sharedMaterial=material;
        }

        internal void ConsoleLabel(DispatchSequence s,bool cap,Color tint)
        {
            if(!Available)return;
            int id=s.Approved?4:s.Page;
            int pulse=!s.CanAdvance && !s.Approved ? -1 : id<3 ? (int)(s.Clock*6)%3 : 0;
            if(lastFill==id && lastControl==pulse && lastSuccess==s.CanLaunch)return;
            string title=cap ? (s.Approved?"승인":"출격") : pulse<0 ? Transmission[id] : Orders[id];
            string detail=cap ? "LAUNCH  READY" : id==4 ? "격납고 연결 중" :
                         pulse<0 ? (id%2==0 ? "관제실  ·  교신 중" : "지휘관  ·  교신 중") :
                         id==3 ? "검지 트리거 또는 A 버튼" : "A 버튼으로도 넘길 수 있어요";
            font.RequestCharactersInTexture(title+detail,Size,Style);
            lastFill=id;lastControl=pulse;lastSuccess=s.CanLaunch;
            points.Clear(); colors.Clear(); uv.Clear(); triangles.Clear();
            if(cap)
            {
                Ring(0,0,215,5,Ink);
                Label(title,0,22,119,355,Ink);
                Label(s.Approved?"READY":"LAUNCH",0,-82,42,270,Ink);
                Box(0,126,82,8,Ink);
            }
            else
            {
                Box(0,0,1224,182,new Color(.005f,.012f,.021f,.99f));
                for(int i=0;i<3;i++)
                {
                    Box((i-1)*406,90,400,6,i<s.Page?tint:Edge);
                    if(id>=3 || pulse<0)continue;
                    var c=pulse==2-i?tint:Edge;
                    for(int k=0;k<2;k++)
                    {
                        float x=(k==0?-579:496)+i*32;
                        Bar(x,0,x+23,32,9,c);
                        Bar(x,0,x+23,-32,9,c);
                    }
                }
                Label(title,0,27,51,940,Color.white);
                Label(detail,0,-43,37,948,tint);
            }
            mesh.Clear(false);
            mesh.SetVertices(points); mesh.SetUVs(0,uv); mesh.SetColors(colors);
            mesh.SetTriangles(triangles,0);
            material.mainTexture=font.material.mainTexture;
        }
    }
}
