using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Anseong.Haptics;
using Anseong.Pilot;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public class ExoR7Tests
    {
        const PilotSide L = PilotSide.Left, R = PilotSide.Right;
        // By default use in-process peers. tests/Run.ps1 substitutes the real C++ firmware core on loopback.
        sealed class Board : IDisposable
        {
            readonly TcpListener listener;
            TcpClient peer;
            readonly string id;
            readonly StringBuilder line = new StringBuilder();
            readonly Stopwatch timer = Stopwatch.StartNew();
            long next;
            int mask;
            string mode = "OFF";
            public readonly string Address;
            public string Received = "";
            public bool Reply = true;
            public bool Native => listener == null;

            public Board(string side, bool allowNative = false, string simulator = null)
            {
                id = side;
                var host = IPAddress.Loopback;
                if (!allowNative || !int.TryParse(Environment.GetEnvironmentVariable("R7_TEST_" + (simulator ?? side)), out int port))
                {
                    listener = new TcpListener(host, 0);
                    listener.Start();
                    port = ((IPEndPoint)listener.LocalEndpoint).Port;
                }
                Address = "tcp://127.0.0.1:" + port;
            }

            public void Write(string text)
            {
                var data = Encoding.ASCII.GetBytes(text + "\n");
                peer.GetStream().Write(data, 0, data.Length);
            }

            public void Pump()
            {
                if (Native) return;
                if (peer == null && listener.Pending()) { peer = listener.AcceptTcpClient(); peer.NoDelay = true; }
                if (peer == null) return;
                while (peer.Available > 0)
                {
                    char ch = (char)peer.GetStream().ReadByte();
                    if (ch != '\n') { line.Append(ch); continue; }
                    var cmd = line.ToString();
                    line.Clear();
                    Received += cmd + "\n";
                    if (cmd == "I") Write("I," + id);
                    if (cmd == "X") { mode = "OFF"; mask = 0; }
                    if (cmd.StartsWith("C,") && Reply)
                    {
                        mask = cmd[2] == '1' ? 1 : 3;
                        Write("E,CAL," + cmd[2] + ",1,20.5");
                    }
                    if (cmd == "A,1" || cmd == "N") mode = "FREE";
                    if (cmd.StartsWith("R,")) mode = "GRIP";
                }
                if (timer.ElapsedMilliseconds >= next)
                {
                    next = timer.ElapsedMilliseconds + 25;
                    Write($"S,{mode},0,0,-1,{mask},{(mode == "OFF" ? 0 : 1)}");
                }
            }
            public void Dispose() { peer?.Dispose(); listener?.Stop(); }
        }

        readonly Stopwatch clock = new Stopwatch();
        double Now => clock.Elapsed.TotalSeconds;
        Board left, right;
        ExoOutput exo;
        bool play;
        void Open(bool native = false, string rightId = "R")
        {
            clock.Restart(); play = false;
            left = new Board("L", native);
            right = new Board(rightId, native);
            string log = left.Native ? Path.GetFullPath("Logs/R7-wire.csv") : null;
            exo = new ExoOutput(left.Address, right.Address, null, log);
            Wait(() => exo.TryGetStatus(L, out _) && exo.TryGetStatus(R, out _));
            WaitFor(60);
        }

        [TearDown]
        public void Close()
        {
            exo?.Dispose(); left?.Dispose(); right?.Dispose();
            exo = null; left = right = null;
        }

        void Wait(Func<bool> until, double timeout = 2)
        {
            double end = Now + timeout;
            do
            {
                left.Pump(); right?.Pump(); exo.Tick(Now);
                if (play) { exo.SendArm(L, .35f, Now); exo.SendArm(R, .35f, Now); }
                if (until()) return;
                Thread.Sleep(3);
            } while (Now < end);
            Assert.Fail($"Timeout L {exo.State(L)} {exo.Calibration(L)} R {exo.State(R)} {exo.Calibration(R)}");
        }

        void WaitFor(int ms)
        {
            double end = Now + ms / 1000.0;
            Wait(() => Now >= end);
        }

        [Test]
        public void TwoPosesToTwoBoardsThenShieldFistsAndDualFinish()
        {
            Open(true);
            var pilot = new GameObject("Virtual pilot");
            pilot.SetActive(false);
            try
            {
                var arms = pilot.AddComponent<SkirmishMechArms>();
                var eye = Vector3.up * 1.65f;
                var facing = Quaternion.Euler(0, 90, 0);
                Vector3 Hand(float x, float z) => eye + facing * new Vector3(x, -.22f, z);
                for (int step = 1; step <= 2; step++)
                {
                    float distance = step == 1 ? .54f : .26f;
                    var l = Hand(-.18f, distance);
                    var r = Hand(.18f, distance);
                    Assert.True(step == 1 ? arms.CalibrateReach(eye, facing, l, r) : arms.CalibrateGuard(eye, facing, l, r));
                    Assert.True(exo.Calibrate(step, arms.ShoulderToHand(L, eye, facing, l), arms.ShoulderToHand(R, eye, facing, r), Now));
                    Wait(() => !exo.CalibrationRunning, 8);
                    Assert.AreEqual(ExoCalibration.Done, exo.Calibration(L));
                    Assert.AreEqual(ExoCalibration.Done, exo.Calibration(R));
                }
                Assert.True(arms.Calibrated);
            }
            finally { UnityEngine.Object.DestroyImmediate(pilot); }

            WaitFor(160); // movie, no grip or automatic winding yet
            Assert.False(exo.Ready(L) || exo.Ready(R));
            play = true;
            exo.StartAuto(Now);
            Wait(() => exo.Ready(L) && exo.Ready(R));
            bool Grip(PilotSide arm) => exo.TryGetStatus(arm, out var s) && s.State == "GRIP";
            void Cue(SkirmishEventKind kind, bool leftPunch = false)
            {
                foreach (var side in new[] { L, R })
                    exo.Send(side, SkirmishExoRules.CommandFor(kind, side, new ExoCueSettings(), leftPunch, true), kind.ToString(), Now);
            }

            Cue(SkirmishEventKind.GruntBlocked);
            Wait(() => Grip(L)); Assert.False(Grip(R));
            Cue(SkirmishEventKind.GruntDown);
            Wait(() => !Grip(L));
            Cue(SkirmishEventKind.PunchHit);
            Wait(() => Grip(R)); Assert.False(Grip(L));
            Cue(SkirmishEventKind.GruntDown);
            Wait(() => !Grip(R));
            Cue(SkirmishEventKind.PunchHit, true);
            Wait(() => Grip(L)); Assert.False(Grip(R));
            Cue(SkirmishEventKind.FinaleBlow);
            Wait(() => Grip(L) && Grip(R));
            exo.TrackingLost(R, Now);
            Wait(() => !Grip(R));
            Assert.True(exo.Ready(L)); Assert.False(exo.Ready(R));
            play = false; exo.StopAll(Now);
            Wait(() => !Grip(L)); Assert.False(exo.InUse);
            TestContext.WriteLine(left.Native ? "Native C++ L/R via TCP" : "C# TCP peers");
        }

        [Test]
        public void LeftDemoCalibratesAloneAndNeverMirrorsRightHits()
        {
            clock.Restart(); play = false;
            left = new Board("L", true, "DEMO");
            exo = new ExoOutput(left.Address, null, null, left.Native ? Path.GetFullPath("Logs/R7-left-wire.csv") : null);
            Wait(() => exo.TryGetStatus(L, out _));
            WaitFor(60);
            Assert.AreEqual(ExoLinkState.Off, exo.State(R));
            for (int stage = 1; stage <= 2; ++stage)
            {
                Assert.True(exo.Calibrate(stage, stage == 1 ? .63f : .35f, .50f, Now));
                Wait(() => !exo.CalibrationRunning, 8);
                Assert.AreEqual(ExoCalibration.Done, exo.Calibration(L));
                Assert.AreEqual(ExoCalibration.Skipped, exo.Calibration(R));
            }
            Assert.False(exo.Ready(L));
            play = true; exo.StartAuto(Now);
            Wait(() => exo.Ready(L));
            Assert.False(exo.Ready(R));
            bool Grip() => exo.TryGetStatus(L, out var status) && status.State == "GRIP";
            void Cue(SkirmishEventKind kind, bool leftHit = false)
            {
                foreach (var arm in new[] { L, R })
                    exo.Send(arm, SkirmishExoRules.CommandFor(kind, arm, new ExoCueSettings(), leftHit, true), kind.ToString(), Now);
            }

            Cue(SkirmishEventKind.PunchHit);
            WaitFor(70);
            Assert.False(Grip());
            if (!left.Native) StringAssert.DoesNotContain("R,255", left.Received);
            exo.TrackingLost(R, Now);
            Assert.True(exo.Ready(L));
            foreach (var kind in new[] { SkirmishEventKind.GruntBlocked, SkirmishEventKind.GruntPerfectBlock,
                         SkirmishEventKind.PunchHit, SkirmishEventKind.FinaleCaught, SkirmishEventKind.FinaleBlow })
            {
                Cue(kind, kind == SkirmishEventKind.PunchHit);
                Wait(Grip);
                Cue(SkirmishEventKind.GruntDown);
                Wait(() => !Grip());
            }
            exo.TrackingLost(L, Now);
            play = false;
            Wait(() => exo.TryGetStatus(L, out var status) && status.State == "OFF");
            Assert.False(exo.InUse || exo.Ready(L) || exo.Connected(R));
        }

        [Test]
        public void PoseDriftStopsOnlyThatArmAndMalformedAcknowledgementIsIgnored()
        {
            Open();
            left.Reply = right.Reply = false;
            Assert.True(exo.Calibrate(1, .63f, .65f, Now));
            WaitFor(50);
            left.Write("E,CAL,1,1"); right.Write("E,CAL,1,1,NaN");
            WaitFor(60);
            Assert.AreEqual(ExoCalibration.Running, exo.Calibration(L));
            Assert.AreEqual(ExoCalibration.Running, exo.Calibration(R));
            exo.CheckPose(L, .56f, Now); exo.CheckPose(R, .64f, Now);
            Assert.AreEqual(ExoCalibration.Failed, exo.Calibration(L));
            Assert.AreEqual(ExoCalibration.Running, exo.Calibration(R));
            right.Write("E,CAL,1,1,-25");
            Wait(() => !exo.CalibrationRunning);
            Assert.True(exo.Calibrate(2, .35f, .35f, Now));
            WaitFor(60);
            StringAssert.DoesNotContain("C,2", left.Received);
            StringAssert.Contains("C,2,350", right.Received);
        }

        [Test]
        public void MismatchedIdentityInactiveAndLateOrWrongStageCannotArm()
        {
            Open(false, "L");
            left.Reply = false;
            Assert.True(exo.Calibrate(1, .63f, .63f, Now));
            WaitFor(30);
            left.Write("E,CAL,2,1,9.5");
            WaitFor(60);
            Assert.True(exo.CalibrationRunning);
            exo.GiveUpCalibration(Now);
            left.Write("E,CAL,1,1,9.5");
            WaitFor(60);
            Assert.False(exo.Calibrate(2, .35f, .35f, Now));
            exo.StartAuto(Now);
            exo.Send(L, "R,255,120", "PunchHit", Now);
            WaitFor(60);
            Assert.AreEqual(ExoCalibration.Failed, exo.Calibration(L));
            StringAssert.DoesNotContain("C,", right.Received);
            StringAssert.DoesNotContain("A,1", left.Received + right.Received);
            StringAssert.DoesNotContain("R,255", left.Received);
        }

        [Test]
        public void NoPreviousOwnerOrAutoRecoveryAfterStopAndNoBotActuation()
        {
            Open();
            exo.StartAuto(Now); WaitFor(40);
            StringAssert.DoesNotContain("A,1", left.Received + right.Received);
            Assert.True(exo.Calibrate(1, .63f, .63f, Now)); Wait(() => !exo.CalibrationRunning);
            Assert.True(exo.Calibrate(2, .35f, .35f, Now)); Wait(() => !exo.CalibrationRunning);
            play = true; exo.StartAuto(Now);
            Wait(() => exo.Ready(L) && exo.Ready(R));
            exo.Send(R, "R,255,300", "PunchBounced", Now, false);
            left.Write("E,STOP,2");
            Wait(() => !exo.Ready(L));
            left.Received = "";
            exo.StartAuto(Now); WaitFor(80);
            Assert.True(exo.Ready(R));
            StringAssert.DoesNotContain("A,1", left.Received);
            StringAssert.DoesNotContain("R,255", right.Received);
            StringAssert.Contains("L,350,0", right.Received);
        }
    }
}
