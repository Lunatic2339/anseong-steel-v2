using System.Linq;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public class HitMeshSourceTests
    {
        // 판정용 메시와 표시용 메시의 크기를 다르게 두어 판정이 어느 쪽을 쓰는지 확인한다.
        static Mesh Skin(float scale)
        {
            var vertices = (from x in Enumerable.Range(-2, 5)
                            from y in Enumerable.Range(-1, 3)
                            from z in Enumerable.Range(-1, 3)
                            select new Vector3(x, y, z * .5f) * scale).ToArray();
            return new Mesh
            {
                vertices = vertices,
                bindposes = new[] { Matrix4x4.identity },
                boneWeights = Enumerable.Repeat(new BoneWeight { weight0 = 1 }, vertices.Length).ToArray()
            };
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 외장에만_원본_판정을_쓰고_다른_스킨으로_바뀌면_새_형상을_따른다(bool replaced)
        {
            var root = new GameObject("mixamorig:RightHand");
            var original = Skin(1);
            var detail = Skin(2);
            var replacement = Skin(3);
            try
            {
                var skin = root.AddComponent<SkinnedMeshRenderer>();
                skin.rootBone = root.transform;
                skin.bones = new[] { root.transform };
                skin.sharedMesh = replaced ? replacement : detail;
                root.AddComponent<HitMeshSource>().Bind(detail, original);
                var body = root.AddComponent<HitBody>();
                Assert.That(body.BuildBody(null, null, null), Is.EqualTo(1));
                var part = body.Parts[0];
                Assert.That(part.hulls.Count, Is.EqualTo(1));
                float expected = replaced ? 12 : 4;
                Assert.That(part.hulls[0].sharedMesh.bounds.size.x, Is.EqualTo(expected).Within(.001f));
                Assert.That(Mathf.Max(part.box.size.x, part.box.size.y, part.box.size.z), Is.EqualTo(expected).Within(.01f));
            }
            finally
            {
                var hulls = root.GetComponentsInChildren<MeshCollider>().Select(c => c.sharedMesh).ToArray();
                Object.DestroyImmediate(root);
                foreach (var mesh in hulls) Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(original);
                Object.DestroyImmediate(detail);
                Object.DestroyImmediate(replacement);
            }
        }
    }
}
