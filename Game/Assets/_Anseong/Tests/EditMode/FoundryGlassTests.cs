using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public class FoundryGlassTests
    {
        [Test]
        public void 새_전투가_유리_계기를_그리며_두_막의_경계와_엔딩에_정리한다()
        {
            var root=new GameObject("Cockpit");
            try
            {
                var duel=new FoundryDuel(FoundryDuelTests.Sample,true);
                duel.StartFromIntro(Vector2.up*32f);
                using(var screen=new FoundryVrHud(root.transform,root.transform))
                {
                    var glass=root.transform.Find("Steel glass | instruments");
                    Assert.IsTrue(glass);
                    var mesh=glass.GetComponent<MeshFilter>().sharedMesh;
                    Vector2 pilot=default;
                    float last=0;
                    bool broken=false,resumed=false,charged=false;
                    for(int i=0;i<4000&&!duel.Finished;i++)
                    {
                        const float dt=.04f;
                        if (duel.ApproachNeeded) pilot -= duel.Facing * (4*dt);
                        pilot=FoundryDuel.ClampPlayer(pilot,duel.Boss);
                        var pose=duel.VRArmed?FinishPose.Extended:duel.Finishing?FinishPose.Ready:FinishPose.Tracking;
                        duel.SetVRPose(pose);
                        duel.Tick(dt,pilot,true,duel.CounterOpen && duel.CounterRemaining<.8f);
                        screen.UpdateGlass(duel,Vector3.forward*32,pose,1f,dt);
                        bool on=duel.Clip!="break"&&duel.Clip!="fall";
                        Assert.AreEqual(on,glass.gameObject.activeSelf);
                        if (on) Assert.Greater(mesh.vertexCount,300);
                        if (duel.Clip=="break") broken=true;
                        if (on && broken) resumed=true;
                        if (duel.VRArmed && on) charged=true;
                        if (duel.CounterOpen && last>0) Assert.Less(duel.CounterRemaining,last);
                        last=duel.CounterRemaining;
                    }
                    Assert.True(broken && resumed && charged && duel.Finished);
                }
                Assert.IsNull(root.transform.Find("Steel glass | instruments"));
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
