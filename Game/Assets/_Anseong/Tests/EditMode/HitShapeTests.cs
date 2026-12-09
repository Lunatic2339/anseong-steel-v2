using System.Collections.Generic;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>
    /// 판정의 겉모양(2026-12-09, 선우: "너무 멀리서 닿는다, 모델링대로 닿게"): 상자는 가장 넓은 곳에 맞춰 모델보다 크다.
    /// 상자로 걸러 낸 것 가운데 모델의 꼭짓점을 감싼 겉모양끼리 실제로 겹친 것만 닿은 것으로 친다.
    /// </summary>
    public class HitShapeTests
    {
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void Clean()
        {
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
        }

        /// <summary>점들로 메시 하나를 가진 물체(삼각형은 앞에서부터 셋씩).</summary>
        GameObject Shape(string name, Vector3[] points, int[] tris)
        {
            var go = new GameObject(name);
            made.Add(go);
            var mesh = new Mesh { vertices = points, triangles = tris };
            mesh.RecalculateBounds();
            made.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            return go;
        }

        /// <summary>빗변이 x + y = 4인 쐐기(두께 1). 상자는 [0,4]×[0,4]인데 (4,4) 쪽 모서리는 비어 있다.</summary>
        GameObject Wedge()
        {
            var p = new[]
            {
                new Vector3(0, 0, -0.5f), new Vector3(4, 0, -0.5f), new Vector3(0, 4, -0.5f),
                new Vector3(0, 0, 0.5f), new Vector3(4, 0, 0.5f), new Vector3(0, 4, 0.5f),
            };
            var t = new[] { 0, 2, 1, 3, 4, 5, 0, 1, 4, 0, 4, 3, 0, 3, 5, 0, 5, 2, 1, 2, 5, 1, 5, 4 };
            return Shape("wedge", p, t);
        }

        /// <summary>한 변이 0.4인 작은 정육면체(날 끝 대신).</summary>
        GameObject Cube()
        {
            float h = 0.2f;
            var p = new[]
            {
                new Vector3(-h, -h, -h), new Vector3(h, -h, -h), new Vector3(h, h, -h), new Vector3(-h, h, -h),
                new Vector3(-h, -h, h), new Vector3(h, -h, h), new Vector3(h, h, h), new Vector3(-h, h, h),
            };
            var t = new[] { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 1, 2, 6, 1, 6, 5, 0, 4, 7, 0, 7, 3 };
            return Shape("tip", p, t);
        }

        bool Swing(HitBody.Part tip, Transform mover, Vector3 from, Vector3 to, HitBody target, out HitQuery.Contact contact)
        {
            mover.position = from;
            Physics.SyncTransforms();
            var fromPos = mover.position; var fromRot = mover.rotation;
            mover.position = to;
            Physics.SyncTransforms();
            return HitQuery.First(tip, fromPos, fromRot, target, out contact);
        }

        [Test]
        public void 상자에는_걸려도_모델의_겉모양에_안_닿으면_닿은_것이_아니다()
        {
            var wedge = Wedge();
            var target = HitBody.On(wedge);
            var face = target.AddBounds(wedge.GetComponent<Renderer>(), "쐐기", HitBody.Kind.Shield);
            Assert.AreEqual(1, face.hulls.Count, "겉모양이 붙는다");
            var cube = Cube();
            var mover = HitBody.On(cube);
            var tip = mover.AddBounds(cube.GetComponent<Renderer>(), "날 끝", HitBody.Kind.Blade);
            Assert.AreEqual(1, tip.hulls.Count);

            // 비어 있는 모서리(3.6, 3.6)로 들어간다: 상자에는 걸리지만 쐐기에는 안 닿는다.
            Assert.IsFalse(Swing(tip, cube.transform, new Vector3(3.6f, 3.6f, -5f), new Vector3(3.6f, 3.6f, 0f), target, out _), "빈 모서리");
            // 쐐기 안쪽(1, 1)으로 들어가면 닿는다. 닿은 자리는 쐐기의 앞면(z = -0.5) 근처.
            Assert.IsTrue(Swing(tip, cube.transform, new Vector3(1f, 1f, -5f), new Vector3(1f, 1f, 0f), target, out var c), "쐐기 안쪽");
            Assert.AreEqual(face, c.part);
            Assert.AreEqual(-0.5f, c.point.z, 0.35f);
            Assert.AreEqual(1f, c.point.x, 0.35f);
        }

        [Test]
        public void 빗변에_스치듯_닿으면_빗변에서_닿는다()
        {
            var wedge = Wedge();
            var target = HitBody.On(wedge);
            target.AddBounds(wedge.GetComponent<Renderer>(), "쐐기", HitBody.Kind.Shield);
            var cube = Cube();
            var tip = HitBody.On(cube).AddBounds(cube.GetComponent<Renderer>(), "날 끝", HitBody.Kind.Blade);
            // 빗변 바깥에서 빗변 쪽으로 옆으로 들어온다. 빗변(x + y = 4)에서 정육면체 반 변(0.2)과 대각선만큼 떨어진 곳에서 닿아야 한다.
            Assert.IsTrue(Swing(tip, cube.transform, new Vector3(4.5f, 4.5f, 0f), new Vector3(1.5f, 1.5f, 0f), target, out var c));
            float fromEdge = (c.point.x + c.point.y - 4f) / Mathf.Sqrt(2f);
            Assert.That(fromEdge, Is.InRange(-0.35f, 0.35f), "빗변에서 닿는다(상자라면 (4,4) 모서리에서 닿았다)");
        }

        [Test]
        public void 편집_모드에서도_상자와_겉모양이_물리_질의에_걸린다()
        {
            var wedge = Wedge();
            var target = HitBody.On(wedge);
            var face = target.AddBounds(wedge.GetComponent<Renderer>(), "쐐기", HitBody.Kind.Shield);
            Physics.SyncTransforms();
            var hits = Physics.OverlapBox(new Vector3(1f, 1f, 0f), Vector3.one * 0.2f, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
            CollectionAssert.Contains(hits, face.box, "상자");
            CollectionAssert.Contains(hits, face.hulls[0], "겉모양");
        }

        [Test]
        public void 모델끼리의_실제_거리를_잰다()
        {
            var a = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0) };
            var b = new List<Vector3> { new Vector3(0, 0, 2), new Vector3(1, 0, 2), new Vector3(0, 1, 2) };
            Assert.AreEqual(2f, MeshGap.Distance(a, b), 1e-4f);
            // 세운 삼각형이 누운 삼각형을 뚫으면 0.
            var c = new List<Vector3> { new Vector3(0.2f, 0.2f, -1), new Vector3(0.2f, 0.2f, 1), new Vector3(0.3f, 0.2f, 1) };
            Assert.AreEqual(0f, MeshGap.Distance(a, c), 1e-4f);
        }
    }
}
