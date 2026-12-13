using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>쳐내졌을 때 들어오던 대검의 반대쪽으로 튕겨 나가는 동작을 고르고, 틈이 열린 동안 그 동작의 어디를 트는지.</summary>
    public class BossParryTests
    {
        static AnimationClip Clip(string name, float length)
        {
            var clip = new AnimationClip { name = name };
            clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, length, 0f));
            return clip;
        }

        static BossMotion.Parry[] Four() => new[]
        {
            new BossMotion.Parry { clip = Clip("right", 2.47f), toward = new Vector2(16f, 17f), from = 0.10f, open = 0.22f, back = 0.47f, end = 0.85f },
            new BossMotion.Parry { clip = Clip("left", 2.47f), toward = new Vector2(-44f, 36f), from = 0.14f, open = 0.30f, back = 0.55f, end = 0.90f },
            new BossMotion.Parry { clip = Clip("up", 2.47f), toward = new Vector2(8f, 20f), from = 0.12f, open = 0.20f, back = 0.225f, end = 0.225f },
            new BossMotion.Parry { clip = Clip("down", 2.47f), toward = new Vector2(-10f, -22f), from = 0.33f, open = 0.45f, back = 0.62f, end = 0.90f },
        };

        [Test]
        public void TheBladeIsThrownBackTheWayItCame()
        {
            var parries = Four();
            // 내려치기: 칼끝이 아래로(조금 앞으로) 내려오다 막히면 위로 튕긴다.
            Assert.AreEqual("up", BossMotion.PickParry(parries, new Vector3(-0.6f, -1.5f, 1.5f)).clip.name);
            // 보스의 오른쪽에서 왼쪽으로 베다 막히면 오른쪽으로 튕긴다.
            Assert.AreEqual("right", BossMotion.PickParry(parries, new Vector3(-11f, 3f, 2f)).clip.name);
            // 왼쪽에서 오른쪽으로 베다 막히면 왼쪽으로 튕긴다.
            Assert.AreEqual("left", BossMotion.PickParry(parries, new Vector3(20f, 4f, -1f)).clip.name);
            // 오른쪽 위로 올려 베다 막히면 왼쪽 아래로 처박힌다.
            Assert.AreEqual("down", BossMotion.PickParry(parries, new Vector3(11f, 11f, 2f)).clip.name);
        }

        [Test]
        public void AThrustOrNothingMeasuredTakesTheFirst()
        {
            var parries = Four();
            Assert.AreEqual("right", BossMotion.PickParry(parries, new Vector3(0.5f, 0.3f, 20f)).clip.name);
            Assert.AreEqual("right", BossMotion.PickParry(parries, Vector3.zero).clip.name);
            Assert.IsNull(BossMotion.PickParry(new BossMotion.Parry[0], Vector3.down));
            Assert.IsNull(BossMotion.PickParry(null, Vector3.down));
        }

        [Test]
        public void ItSnapsOutHoldsOpenAndComesBackAsTheOpeningEnds()
        {
            var p = Four()[0];
            float len = p.clip.length, total = 3f;
            // 처음에는 막힌 자리에서 제 빠르기로 튕겨 나간다.
            Assert.AreEqual(p.from, BossMotion.ParryAt(p, 0f, total), 1e-4f);
            Assert.AreEqual(p.from + 0.1f / len, BossMotion.ParryAt(p, 0.1f, total), 1e-4f);
            float go = (p.open - p.from) * len, home = (p.end - p.back) * len;
            Assert.AreEqual(p.open, BossMotion.ParryAt(p, go, total), 1e-3f);
            // 벌어진 채 늘여 버틴다.
            float mid = BossMotion.ParryAt(p, (go + total - home) * 0.5f, total);
            Assert.Greater(mid, p.open); Assert.Less(mid, p.back);
            // 틈이 끝나는 때에 다 돌아와 있다.
            Assert.AreEqual(p.back, BossMotion.ParryAt(p, total - home, total), 1e-3f);
            Assert.AreEqual(p.end, BossMotion.ParryAt(p, total, total), 1e-3f);
            Assert.AreEqual(p.end, BossMotion.ParryAt(p, total + 1f, total), 1e-3f);
        }

        [Test]
        public void ASlamTakesTurnsBetweenUpAndUpRight()
        {
            var parries = Four();
            // 내려치기(칼끝이 아래로, 조금 왼쪽으로): 위(가장 맞음)와 오른쪽 위(비슷함)를 번갈아 쓴다. 비슷한 것이 없으면 늘 가장 맞는 것.
            var slam = new Vector3(-2.9f, -9.6f, 3.3f);
            Assert.AreEqual("up", BossMotion.PickParry(parries, slam, 0, 0.15f).clip.name);
            Assert.AreEqual("right", BossMotion.PickParry(parries, slam, 1, 0.15f).clip.name);
            Assert.AreEqual("up", BossMotion.PickParry(parries, slam, 2, 0.15f).clip.name);
            Assert.AreEqual("up", BossMotion.PickParry(parries, slam, 1, 0f).clip.name);
            // 왼쪽에서 오른쪽으로 베다 막히면 번갈아도 왼쪽뿐이다.
            Assert.AreEqual("left", BossMotion.PickParry(parries, new Vector3(20f, 4f, -1f), 1, 0.15f).clip.name);
        }

        [Test]
        public void AnotherReactionTakesOverFromTheOpenPose()
        {
            var p = Four()[0];
            float len = p.clip.length, total = 2.8f, home = (p.end - p.back) * len;
            // 벌어진 자리에서 시작해 늘여 버티다가 틈이 끝나는 때에 다 돌아와 있다.
            Assert.AreEqual(p.open, BossMotion.ParryTailAt(p, 0f, total), 1e-4f);
            float mid = BossMotion.ParryTailAt(p, (total - home) * 0.5f, total);
            Assert.Greater(mid, p.open); Assert.Less(mid, p.back);
            Assert.AreEqual(p.back, BossMotion.ParryTailAt(p, total - home, total), 1e-3f);
            Assert.AreEqual(p.end, BossMotion.ParryTailAt(p, total, total), 1e-3f);
            // 짧으면 벌어진 자리에서 끝까지 통째로 줄인다.
            Assert.AreEqual(Mathf.Lerp(p.open, p.end, 0.5f), BossMotion.ParryTailAt(p, 0.25f, 0.5f), 1e-4f);
        }

        [Test]
        public void AShortOpeningSqueezesTheWholeReaction()
        {
            var p = Four()[0];
            Assert.AreEqual(p.from, BossMotion.ParryAt(p, 0f, 0.5f), 1e-4f);
            Assert.AreEqual(Mathf.Lerp(p.from, p.end, 0.5f), BossMotion.ParryAt(p, 0.25f, 0.5f), 1e-4f);
            Assert.AreEqual(p.end, BossMotion.ParryAt(p, 0.5f, 0.5f), 1e-4f);
        }
    }
}
