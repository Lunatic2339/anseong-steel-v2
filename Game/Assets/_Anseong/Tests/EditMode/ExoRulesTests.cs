using Anseong.Combat;
using Anseong.Haptics;
using Anseong.Pilot;
using NUnit.Framework;

namespace Anseong.Tests
{
    public class ExoRulesTests
    {
        static CombatEvent Event(CombatCue cue, PilotSide side) => new CombatEvent { Cue = cue, Side = side };

        [Test]
        public void Protocol_FormatsCommands()
        {
            Assert.AreEqual("P,400", ExoProtocol.Prepare(400));
            Assert.AreEqual("R,140,120", ExoProtocol.Resist(140, 120));
            Assert.AreEqual("X", ExoProtocol.Release);
            Assert.AreEqual("H", ExoProtocol.Heartbeat);
        }

        [Test]
        public void Protocol_ClampsStrengthAndDuration()
        {
            Assert.AreEqual("R,255,500", ExoProtocol.Resist(999, 2000));
            Assert.AreEqual("R,0,1", ExoProtocol.Resist(-5, 0));
            Assert.AreEqual("P,3000", ExoProtocol.Prepare(10000));
        }

        [Test]
        public void Protocol_ParsesStatus()
        {
            Assert.IsTrue(ExoProtocol.TryParseStatus("S,RESIST,180,0\r", out var s));
            Assert.AreEqual("RESIST", s.State);
            Assert.AreEqual(180, s.Output);
            Assert.AreEqual(0, s.Error);
        }

        [Test]
        public void Protocol_FormatsStepperCommands()
        {
            Assert.AreEqual("C,1,642", ExoProtocol.Calibrate(1, 0.6418f));
            Assert.AreEqual("C,2", ExoProtocol.Calibrate(2, -1f), "거리를 모르면 빼고 보낸다");
            Assert.AreEqual("L,455,-120", ExoProtocol.Arm(0.455f, -0.12f));
            Assert.AreEqual("L,0,0", ExoProtocol.Arm(float.NaN, float.PositiveInfinity));
            Assert.AreEqual("J,255,30,300", ExoProtocol.Pull(300, 30, 300));
            Assert.AreEqual("J,0,200,500", ExoProtocol.Pull(-1, 999, 9999));
            Assert.AreEqual("N", ExoProtocol.EndAction);
            Assert.AreEqual("A,1", ExoProtocol.AutoOn);
        }

        [Test]
        public void Protocol_ParsesStepperStatusAndEvents()
        {
            Assert.IsTrue(ExoProtocol.TryParseStatus("S,FOLLOW,60,0,452,3,1\r", out var s));
            Assert.AreEqual("FOLLOW", s.State);
            Assert.AreEqual(60, s.Output);
            Assert.AreEqual(452, s.ArmMm);
            Assert.AreEqual(3, s.Calibrated);
            Assert.IsTrue(s.Auto);
            Assert.IsTrue(ExoProtocol.TryParseStatus("S,OFF,0,3", out s));
            Assert.AreEqual(-1, s.ArmMm);
            Assert.IsFalse(s.Auto);

            Assert.IsTrue(ExoProtocol.TryParseCalibration("E,CAL,2,1,520.0", out int step, out bool ok, out int error));
            Assert.AreEqual(2, step);
            Assert.IsTrue(ok);
            Assert.IsTrue(ExoProtocol.TryParseCalibration("E,CAL,1,0,4", out step, out ok, out error));
            Assert.AreEqual(1, step);
            Assert.IsFalse(ok);
            Assert.AreEqual(4, error);
            Assert.IsFalse(ExoProtocol.TryParseCalibration("E,MAP,1.01", out _, out _, out _));
            Assert.IsFalse(ExoProtocol.TryParseCalibration("E,CAL,3,1", out _, out _, out _));

            Assert.IsTrue(ExoProtocol.TryParseIdentity("I,L\r", out char id));
            Assert.AreEqual('L', id);
            Assert.IsTrue(ExoProtocol.TryParseIdentity("I,?", out id));
            Assert.AreEqual('?', id);
            Assert.IsFalse(ExoProtocol.TryParseIdentity("S,OFF,0,0", out _));
        }

        [Test]
        public void Output_WithoutDevices_SkipsCalibrationAndSendsNothing()
        {
            using (var exo = new ExoOutput(null, null, new ExoSafetySettings(), null))
            {
                Assert.IsFalse(exo.Calibrate(1, 0.6f, 0.6f, 0.0), "장치가 없으면 보정을 기다리지 않는다");
                Assert.AreEqual(ExoCalibration.Skipped, exo.Calibration(PilotSide.Left));
                Assert.AreEqual(ExoCalibration.Skipped, exo.Calibration(PilotSide.Right));
                Assert.IsFalse(exo.CalibrationRunning);
                exo.StartAuto(0.0);
                exo.SendArm(PilotSide.Right, 0.5f, 0.1);
                exo.Tick(0.2);
                Assert.IsFalse(exo.AnyConnected);
            }
        }

        [TestCase("")]
        [TestCase(null)]
        [TestCase("S,IDLE,0")]
        [TestCase("S,IDLE,a,0")]
        [TestCase("Q,IDLE,0,0")]
        [TestCase("S,,0,0")]
        public void Protocol_RejectsBadStatus(string line)
        {
            Assert.IsFalse(ExoProtocol.TryParseStatus(line, out _));
        }

        [Test]
        public void Hit_OnOwnArm_Resists()
        {
            var s = new ExoCueSettings { hitStrength = 150, hitMs = 120 };
            Assert.AreEqual("R,150,120", ExoCueRules.CommandFor(Event(CombatCue.Hit, PilotSide.Left), PilotSide.Left, s));
        }

        [Test]
        public void OtherArmEvents_AreIgnored()
        {
            var s = new ExoCueSettings();
            foreach (var cue in new[] { CombatCue.Hit, CombatCue.StrikeLaunch, CombatCue.Miss, CombatCue.Boost })
                Assert.IsNull(ExoCueRules.CommandFor(Event(cue, PilotSide.Right), PilotSide.Left, s), cue.ToString());
        }

        [Test]
        public void StrikeLaunch_Prepares_OnlyWhenOn()
        {
            var s = new ExoCueSettings { strikePrepareMs = 300 };
            Assert.AreEqual("P,300", ExoCueRules.CommandFor(Event(CombatCue.StrikeLaunch, PilotSide.Right), PilotSide.Right, s));
            s.prepareOnStrike = false;
            Assert.IsNull(ExoCueRules.CommandFor(Event(CombatCue.StrikeLaunch, PilotSide.Right), PilotSide.Right, s));
        }

        [Test]
        public void MissAndBoost_Release()
        {
            var s = new ExoCueSettings();
            Assert.AreEqual("X", ExoCueRules.CommandFor(Event(CombatCue.Miss, PilotSide.Left), PilotSide.Left, s));
            Assert.AreEqual("X", ExoCueRules.CommandFor(Event(CombatCue.Boost, PilotSide.Left), PilotSide.Left, s));
            s.releaseOnMiss = false;
            Assert.IsNull(ExoCueRules.CommandFor(Event(CombatCue.Miss, PilotSide.Left), PilotSide.Left, s));
        }

        [Test]
        public void BossDefeated_ReleasesBothArms()
        {
            var s = new ExoCueSettings();
            Assert.AreEqual("X", ExoCueRules.CommandFor(Event(CombatCue.BossDefeated, PilotSide.Left), PilotSide.Right, s));
            Assert.AreEqual("X", ExoCueRules.CommandFor(Event(CombatCue.BossDefeated, PilotSide.Left), PilotSide.Left, s));
        }

        [Test]
        public void NonExoCues_SendNothing()
        {
            var s = new ExoCueSettings();
            foreach (var cue in new[] { CombatCue.GripLock, CombatCue.GripRelease, CombatCue.ComboStep, CombatCue.ComboBroken, CombatCue.BoostReady, CombatCue.BoostMissed })
                Assert.IsNull(ExoCueRules.CommandFor(Event(cue, PilotSide.Left), PilotSide.Left, s), cue.ToString());
        }

        [Test]
        public void PortFromCommandLine_ReadsValueAfterKey()
        {
            var args = new[] { "game.exe", "-exoRight", "COM4", "-exoLeft", "COM3" };
            Assert.AreEqual("COM3", ExoArmLink.PortFromCommandLine(args, "-exoLeft"));
            Assert.AreEqual("COM4", ExoArmLink.PortFromCommandLine(args, "-EXORIGHT"));
            Assert.IsNull(ExoArmLink.PortFromCommandLine(new[] { "game.exe", "-exoLeft" }, "-exoLeft"));
            Assert.IsNull(ExoArmLink.PortFromCommandLine(null, "-exoLeft"));
        }

        [Test]
        public void M5Signals_GuardRecoilHitHack()
        {
            var s = new ExoCueSettings();
            // 방패 막기: 왼팔만, 두 손 내려찍기(3)는 두 팔.
            Assert.IsNotNull(ExoCueRules.CommandFor(new CombatEvent { Cue = CombatCue.GuardBlock, Code = 0 }, PilotSide.Left, s));
            Assert.IsNull(ExoCueRules.CommandFor(new CombatEvent { Cue = CombatCue.GuardBlock, Code = 0 }, PilotSide.Right, s));
            Assert.IsNotNull(ExoCueRules.CommandFor(new CombatEvent { Cue = CombatCue.GuardBlock, Code = 3 }, PilotSide.Right, s));
            // 포 반동: 쏜 팔만.
            Assert.AreEqual(ExoProtocol.Resist(s.recoilStrength, s.recoilMs), ExoCueRules.CommandFor(Event(CombatCue.CannonFire, PilotSide.Right), PilotSide.Right, s));
            Assert.IsNull(ExoCueRules.CommandFor(Event(CombatCue.CannonFire, PilotSide.Right), PilotSide.Left, s));
            // 피격: 두 팔.
            Assert.IsNotNull(ExoCueRules.CommandFor(Event(CombatCue.PilotHit, PilotSide.Left), PilotSide.Right, s));
            // 해킹: 붙은 팔만 무겁고, 떼면 풀림.
            Assert.IsNotNull(ExoCueRules.CommandFor(Event(CombatCue.HackStart, PilotSide.Left), PilotSide.Left, s));
            Assert.IsNull(ExoCueRules.CommandFor(Event(CombatCue.HackStart, PilotSide.Left), PilotSide.Right, s));
            Assert.AreEqual(ExoProtocol.Release, ExoCueRules.CommandFor(Event(CombatCue.HackCleared, PilotSide.Left), PilotSide.Left, s));
            s.hackStrength = 0;
            Assert.IsNull(ExoCueRules.CommandFor(Event(CombatCue.HackStart, PilotSide.Left), PilotSide.Left, s));
        }
    }
}
