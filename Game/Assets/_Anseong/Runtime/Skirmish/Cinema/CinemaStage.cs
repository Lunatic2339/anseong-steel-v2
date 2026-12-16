using System.Collections.Generic;
using UnityEngine;

namespace Anseong.Skirmish
{
    // Only present in the opt-in cinema build. All animation is indexed by the intro clock.
    [DefaultExecutionOrder(-850)]
    public sealed partial class CinemaStage : MonoBehaviour
    {
        public FoundryStage stage;
        public AudioClip score;
        public Mesh intact;
        public Material shutterMaterial;
        public Shader panelShader, cloudShader, steelShader;
        public Texture2D[] panels;
        public static CinemaStage Live { get; private set; }
        public const float Enter=-.12f;
        public const float Inside=55.69f;
        public static float CockpitDistance(float t)=>SkirmishSettings.IntroBossDistance-9.2f*(1-S(Inside,57.96f,t));
        public static float Blackout(float t)
        {
            if(t<0)return S(-1,-.15f,t);
            if(t<.4f)return 1-S(0,.4f,t);
            if(t>39.9f&&t<41.2f)return S(39.9f,40.56f,t)*(1-S(40.64f,41.2f,t));
            return S(55.59f,55.66f,t)*(1-S(55.71f,55.835f,t));
        }
        readonly List<Renderer> hidden=new List<Renderer>();
        readonly List<Object> created=new List<Object>();
        Transform offset;
        Vector3 oldPos;
        Quaternion oldRot;
        bool shifted, showing, ready;
        float time;
        float travel;
        Vector3 anchor;
        public Vector3 Viewpoint {get;private set;}
        public Quaternion Look {get;private set;}
        public float Fov {get;private set;}
        GameObject set;

        void Awake()
        {
            if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-filmOriginal")<0) Live=this;
        }

        void Update()=>RestoreRig();
        void RestoreRig()
        {
            if(!shifted)return;
            offset.localPosition=oldPos;
            offset.localRotation=oldRot;
            shifted=false;
        }

        public void Present(float seconds,Vector3 eyeAnchor)
        {
            travel=0;
            anchor=eyeAnchor;
            // Finish fading the calibration view before moving to the aerial view.
            if(seconds<Enter){End();return;}
            if(seconds>=Inside)
            {
                End();
                travel=SeatTravel(seconds);
                if(seconds<58f)
                {
                    var axis=Quaternion.Euler(0,stage.seat.MechYaw,0)*Vector3.forward;
                    stage.boss.position=eyeAnchor-stage.seat.MechEyeWorld+axis*CockpitDistance(seconds);
                }
            }
            else if(stage.loader.Loaded)Draw(seconds);
        }

        public Vector3 TrackingPosition=>time<4?Viewpoint-Vector3.up*62:Viewpoint;
        Quaternion Heading=>Quaternion.Euler(0,Look.eulerAngles.y-stage.seat.MechYaw,0);

        // The fade sphere is recorded before LateUpdate. It needs the same
        // world-space transform as the headset when the command buffer runs.
        public Vector3 TransformEye(Vector3 eye)=>showing?TrackingPosition+Heading*(eye-anchor):eye;

        // Transform the tracking space as a whole. Never overwrite HMD pitch, roll,
        // eye separation or per-frame tracking. Undo before reading the next input.
        void LateUpdate()
        {
            if((!showing && travel==0) || !Application.isPlaying)return;
            offset=stage.eye.transform.parent;
            oldPos=offset.localPosition;
            oldRot=offset.localRotation;
            if(showing)offset.SetPositionAndRotation(TransformEye(offset.position),Heading*offset.rotation);
            else offset.position+=Quaternion.Euler(0,stage.seat.MechYaw,0)*Vector3.forward*travel;
            shifted=true;
        }

        public void Draw(float t,bool poseOnly=false)
        {
            time=t;
            if(!ready)
            {
                set=new GameObject("Opening · temporary set");
                Rig();
                BuildSet();
                ready=true;
            }
            if(!showing)
            {
                set.SetActive(true);
                foreach(var root in new[]{stage.boss,stage.robot,stage.seat.CockpitRoot})
                    if(root)foreach(var r in root.GetComponentsInChildren<Renderer>(true))
                        if(!r.forceRenderingOff){r.forceRenderingOff=true;hidden.Add(r);}
                showing=true;
            }
            t=Mathf.Max(0,t);
            bool breach=t<40.6f;
            bool duel=t>=49.15f;
            giant.gameObject.SetActive(breach||duel);
            pilot.gameObject.SetActive(!breach);
            Vector3 focus=giant.position;
            if(breach||duel)focus=BossPose(t);
            if(!breach)PlayerPose(t);
            Shot(t,focus);
            if(!poseOnly)SetTime(t);
        }

        void Shot(float t,Vector3 focus)
        {
            void Frame(Vector3 position,Vector3 target,float degrees)
            {
                Viewpoint=position;Look=Quaternion.LookRotation(target-position);Fov=degrees;
            }
            if(t<4)
                Frame(V(-138+2*t,204,443),V(136,3,619),54);
            else if(t<8)
                Frame(Vector3.Lerp(V(190,56,602),V(188,52,615),S(4,8,t)),V(279,17,659),45);
            else if(t<14.1f)
                Frame(V(218-6*S(10,14,t),9,660),V(276,21,660),51);
            else if(t<15.6f)
                Frame(V(188,5,620),V(230,18,653),55);
            else if(t<20.6f)
                Frame(V(163,74,768-4*S(15.6f,20.6f,t)),V(215,10,653),53);
            else if(t<22.35f)
                Frame(V(140,26,632),Vector3.Lerp(V(157,30,639),focus,.12f),37);
            else if(t<40.6f)
                Frame(boothPoint,boothPoint+boothRotation*Vector3.forward,55);
            else if(t<44.15f)
                Frame(V(3,17.8f,61),V(0,21,0),56);
            else if(t<49.15f)
                Frame(V(-7,1.8f,27),V(0,15+3*S(45,49,t),-5),67);
            else if(t<Approach)
                Frame(WideEye,WideAim,48);
            else
            {
                ApproachPose(t,helmet.position,out var point,out var direction,out var fov);
                Viewpoint=point;Look=direction;Fov=fov;
            }
        }

        public void End()
        {
            travel=0;
            RestoreRig();
            if(!showing)return;
            showing=false;
            foreach(var r in hidden)if(r)r.forceRenderingOff=false;
            hidden.Clear();
            Hall(false);
            SetBay(false);
            giant.gameObject.SetActive(false);
            pilot.gameObject.SetActive(false);
            set.SetActive(false);
        }
        void OnDisable()
        {
            End();
            if(Live==this)Live=null;
        }
        public void ReleaseGraph()
        {
            if(graph.IsValid())graph.Destroy();
        }
        void OnDestroy()
        {
            ReleaseGraph();
            if(!Application.isPlaying)return;
            if(set)Destroy(set);
            foreach(var resource in created)if(resource)Destroy(resource);
        }
    }
}
