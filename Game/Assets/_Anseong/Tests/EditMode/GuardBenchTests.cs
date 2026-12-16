using NUnit.Framework;
using Anseong.Haptics;
using Anseong.Skirmish;

namespace Anseong.Tests
{
    public sealed class GuardBenchTests
    {
        [TestCase(true, 5)]
        [TestCase(false, 0)]
        public void OnlyResolvedGuardsCountOncePerAttack(bool defend, int expected)
        {
            int count = 0;
            for (int i = 0; i < 5; ++i)
            {
                var trial = new GuardBenchRound(defend);
                for (int j = 0; j < 475; j++)
                {
                    var result = trial.Tick();
                    if (!result.HasValue) continue;
                    Assert.AreEqual(SkirmishEventKind.GruntBlocked, result.Value);
                    count++;
                }
                Assert.True(trial.Finished);
                Assert.IsNull(trial.Tick());
                TestContext.WriteLine("Attack " + (i + 1) + ", ticks " + trial.Ticks);
            }
            Assert.AreEqual(expected, count);
        }
    }
}
