using UnityEngine;

namespace Anseong.Skirmish
{
    public sealed partial class CinemaStage
    {
        Camera feed;
        RenderTexture relay;
        int lastChannel;
        float lastFrame;

        // Only the security monitor cuts. The pilot remains at the same desk
        // as the feed clears to a stereo view through the actual front window.
        public static int Channel(float t) => t < 4f ? 1 : t < 14.1f ? 2 : t < 19.55f ? 3 : 0;

        void PrepareFeed(float t)
        {
            int channel = Channel(t);
            security.SetFloat("_Signal",1f-S(18.85f,19.55f,t));
            security.SetFloat("_Channel",channel);
            if(channel==0) { StopFeed(); return; }
            if (!feed)
            {
                var node = Group("Dispatch | security camera", set.transform,Vector3.zero);
                feed = node.gameObject.AddComponent<Camera>();
                feed.enabled = false;
                feed.stereoTargetEye = StereoTargetEyeMask.None;
                feed.nearClipPlane = .5f;
                feed.farClipPlane = 1600f;
                feed.useOcclusionCulling = false;
                feed.allowHDR = false;
                feed.allowMSAA = false;
                // The control room must not appear in its own surveillance feed.
                const int roomLayer = 2;
                foreach (var mesh in booth.GetComponentsInChildren<Renderer>(true))
                    mesh.gameObject.layer = roomLayer;
                feed.cullingMask = stage.eye.cullingMask & ~(1<<roomLayer);
                relay = new RenderTexture(1536,608,24,RenderTextureFormat.ARGB32)
                {
                    name="Dispatch | live feed", wrapMode=TextureWrapMode.Clamp
                };
                created.Add(relay);
            }
            if(!feed.targetTexture)
            {
                relay.Create();
                feed.targetTexture=relay;
                feed.aspect=(float)relay.width/relay.height;
                security.SetTexture("_Feed",relay);
            }
            if(channel==lastChannel)return;
            lastChannel=channel;
            lastFrame=float.NegativeInfinity;
            void CameraAt(Vector3 at,Vector3 target,float fov)
            {
                feed.transform.SetPositionAndRotation(at,Quaternion.LookRotation(target-at));
                feed.fieldOfView=fov;
            }
            if(channel==1)CameraAt(V(-138,204,443),V(136,3,619),43);
            if(channel==2)CameraAt(V(193,13,641),V(274,18,657),36);
            if(channel==3)CameraAt(V(164,62,756),V(210,14,650),41);
        }

        public void RenderFeed()
        {
            if(!showing || !feed || !feed.targetTexture || lastChannel==0)return;
            // Limit the additional mono pass, never the headset's own refresh.
            if(Application.isPlaying && time>=lastFrame && time-lastFrame < 1f/30f-.001f)return;
            lastFrame=time;
            feed.Render();
        }

        void StopFeed()
        {
            if(!feed || !feed.targetTexture)return;
            lastChannel=0;
            security.SetTexture("_Feed",null);
            feed.targetTexture=null;
            relay.Release();
        }
    }
}
