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
        readonly bool rightPunch;
        int blockedAt;
        public bool Finished { get; private set; }
        public int Ticks { get; private set; }
        public string Phase => session.State.gruntStep.ToString();

        public GuardBenchRound(bool guard,bool rightPunch=false)
        {
            this.guard = guard;
            this.rightPunch = rightPunch;
            var settings = SkirmishSettings.BossAct1OnMap();
            settings.intro = true;
            session = new SkirmishSession(settings) { Solo = true, Headset = true };
            session.SetReady(true, true);
            session.Tick(Dt);
            session.SkipStage();
            session.SkipStage();
            // Only this isolated test session enters the unarmed state. A block opens
            // the counter window, but only a real right PunchHit can trigger the right board.
            if (rightPunch) session.State.swordBroken=true;
            session.Tick(Dt);
            session.ForceBossPattern(GruntAttack.BigSlam);
        }
        public SkirmishEventKind? Tick()
        {
            if (Finished) return null;
            bool counter=rightPunch && blockedAt>0 && Ticks>=blockedAt+5;
            session.SetMech(new MechInput { guard = guard && blockedAt==0, guardSide = session.State.gruntSide,
                punchSeq=counter ? 1 : 0, punchDamage=counter ? 25f : 0f, leftPunch=false });
            session.Tick(Dt);
            Ticks++;
            foreach (var e in session.Events)
            {
                if (e.Kind == SkirmishEventKind.GruntBlocked || e.Kind == SkirmishEventKind.GruntPerfectBlock)
                {
                    if (rightPunch) { blockedAt=Ticks; continue; }
                    Finished = true;
                    return e.Kind;
                }
                if (counter && e.Kind==SkirmishEventKind.PunchHit && !e.LeftPunch)
                {
                    Finished=true;
                    return e.Kind;
                }
                if (counter && e.Kind==SkirmishEventKind.PunchBounced) Finished=true;
                if (e.Kind == SkirmishEventKind.MechHit) Finished = true;
            }
            if (Ticks >= 450) Finished = true;
            return null;
        }
    }
}
#endif
