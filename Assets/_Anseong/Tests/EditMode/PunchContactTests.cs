using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>주먹이나 검이 적의 몸에 실제로 닿았는지, 휘두르기 한 번이 한 대로만 쳐지는지.</summary>
    public class PunchContactTests
    {
        static readonly Vector3 Bottom = new Vector3(0f, 0f, 20f), Top = new Vector3(0f, 35f, 20f);

        [Test]
        public void 검_끝이_몸통에_들어가면_닿은_것이다()
        {
            // 주먹은 몸통 8 밖에 있지만 검 길이 14가 닿는다.
            Assert.IsTrue(PunchContact.Touches(new Vector3(0f, 20f, 0f), Vector3.forward, 14f, Bottom, Top, 8f, out var point));
            Assert.AreEqual(14f, point.z, 0.01f, "몸통에 가장 가까운 자리는 검 끝이다");
            Assert.IsFalse(PunchContact.Touches(new Vector3(0f, 20f, 0f), Vector3.forward, 2f, Bottom, Top, 8f, out _), "맨주먹은 안 닿는다");
            Assert.IsFalse(PunchContact.Touches(new Vector3(0f, 20f, 0f), Vector3.right, 14f, Bottom, Top, 8f, out _), "옆으로 뻗으면 안 닿는다");
            Assert.IsFalse(PunchContact.Touches(new Vector3(0f, 60f, 0f), Vector3.forward, 14f, Bottom, Top, 8f, out _), "머리 위로 지나가면 안 닿는다");
        }

        [Test]
        public void 휘두르기_한_번은_닿는_순간_한_대만_친다()
        {
            var swing = new PunchSwing();
            Assert.AreEqual(SwingEvent.None, swing.Tick(true, 0.5f, 1.5f, true, 0.02f, 0.6f), "느리면 시작하지 않는다");
            Assert.AreEqual(SwingEvent.None, swing.Tick(false, 3f, 1.5f, true, 0.02f, 0.6f), "쥐지 않으면 시작하지 않는다");
            Assert.AreEqual(SwingEvent.Started, swing.Tick(true, 3f, 1.5f, false, 0.02f, 0.6f));
            Assert.AreEqual(SwingEvent.None, swing.Tick(true, 3f, 1.5f, false, 0.02f, 0.6f), "아직 안 닿았다");
            Assert.AreEqual(SwingEvent.Hit, swing.Tick(true, 3f, 1.5f, true, 0.02f, 0.6f));
            Assert.AreEqual(SwingEvent.None, swing.Tick(true, 3f, 1.5f, true, 0.02f, 0.6f), "닿아 있어도 한 대뿐이다");
            Assert.AreEqual(SwingEvent.None, swing.Tick(true, 0.1f, 1.5f, true, 0.02f, 0.6f), "맞힌 휘두르기는 조용히 끝난다");
            Assert.IsFalse(swing.Swinging);
        }

        [Test]
        public void 닿지_못하고_끝나면_빗나간_것이다()
        {
            var swing = new PunchSwing();
            Assert.AreEqual(SwingEvent.Started, swing.Tick(true, 3f, 1.5f, false, 0.02f, 0.6f));
            Assert.AreEqual(SwingEvent.Missed, swing.Tick(true, 0.2f, 1.5f, false, 0.02f, 0.6f), "손이 느려지면 끝난다");
            Assert.AreEqual(SwingEvent.Started, swing.Tick(true, 3f, 1.5f, false, 0.02f, 0.6f));
            Assert.AreEqual(SwingEvent.Missed, swing.Tick(true, 3f, 1.5f, false, 0.7f, 0.6f), "너무 오래 걸려도 끝난다");
        }
    }
}
