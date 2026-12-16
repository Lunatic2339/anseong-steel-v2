#if UNITY_EDITOR || R7_GUARD_BENCH
using Anseong.Skirmish;

namespace Anseong.Haptics
{
    // Replay just one real exhibition attack. The timer can start an attack but never creates a block.
    public sealed class GuardBenchRound
    {
        public const float Dt = 0.02f;
        readonly SkirmishSession session;
        readonly bool guard;
        public bool Finished { get; private set; }
        public int Ticks { get; private set; }
        public string Phase => session.State.gruntStep.ToString();

        public GuardBenchRound(bool guard)
        {
            this.guard = guard;
            var settings = SkirmishSettings.BossAct1OnMap();
            settings.intro = true;
            session = new SkirmishSession(settings) { Solo = true, Headset = true };
            session.SetReady(true, true);
            session.Tick(Dt);
            session.SkipStage();
            session.SkipStage();
            session.Tick(Dt);
            session.ForceBossPattern(GruntAttack.BigSlam);
        }
        public SkirmishEventKind? Tick()
        {
            if (Finished) return null;
            session.SetMech(new MechInput { guard = guard, guardSide = session.State.gruntSide });
            session.Tick(Dt);
            Ticks++;
            foreach (var e in session.Events)
            {
                if (e.Kind == SkirmishEventKind.GruntBlocked || e.Kind == SkirmishEventKind.GruntPerfectBlock)
                {
                    Finished = true;
                    return e.Kind;
                }
                if (e.Kind == SkirmishEventKind.MechHit) Finished = true;
            }
            if (Ticks >= 450) Finished = true;
            return null;
        }
    }
}
#endif
