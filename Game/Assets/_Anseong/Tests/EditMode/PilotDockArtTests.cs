using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    // 맵이 포함된 전시 프로젝트에서만 원본 재질 참조를 보장한다.
    public sealed class PilotDockArtTests
    {
        PilotDockArt art;

        [SetUp]
        public void Setup()
        {
            if (!Application.isEditor || !System.IO.Directory.Exists(System.IO.Path.Combine(Application.dataPath,"MapShowcase")))
                Assert.Ignore("출격 격납고가 있는 프로젝트에서 검사합니다.");
            art = Resources.Load<PilotDockArt>("PilotDock");
            Assert.That(art, Is.Not.Null);
        }

        [Test]
        public void TitleUsesOriginalWideWordmark()
        {
            var wordmark = Resources.Load<Texture2D>("ForceCo");
            Assert.IsNotNull(wordmark);
            Assert.AreEqual(wordmark.height * 4, wordmark.width);
            Assert.IsTrue(Resources.Load<Material>("TitleMill").HasProperty("_ForceCo"));
        }

        [Test]
        public void UsesTheSameMillSurfacesAsTheTitle()
        {
            var title = Resources.Load<Material>("TitleMill");
            foreach (var property in new[] { "_Brick", "_Shutter", "_Concrete", "_Trim" })
            {
                Assert.That(art.mill.GetTexture(property), Is.Not.Null, property);
                Assert.That(art.mill.GetTexture(property), Is.EqualTo(title.GetTexture(property)), property);
            }
            Assert.That(art.interior.bounds.size.x, Is.InRange(59f,61f));
            Assert.That(art.interior.bounds.size.y, Is.InRange(47f,49f));
            Assert.That(art.interior.bounds.size.z, Is.InRange(57f,61f));
        }

        [Test]
        public void BothGripsHaveSeparateMeshesAndDepthPass()
        {
            Assert.That(art.leftHand, Is.Not.EqualTo(art.rightHand));
            Assert.That(art.leftArm, Is.Not.EqualTo(art.rightArm));
            foreach (var m in new[] { art.leftHand, art.leftArm, art.rightHand, art.rightArm })
            {
                Assert.That(m.vertexCount, Is.GreaterThan(0));
                Assert.That(m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1), Is.True);
            }
            Assert.That(art.glove.passCount, Is.EqualTo(2));
            Assert.That(art.glove.mainTexture, Is.Not.Null);
            Assert.That(art.guide.mainTexture.width, Is.EqualTo(4096));
            Assert.That(art.guide.mainTexture.height, Is.EqualTo(2048));
        }
    }
}
