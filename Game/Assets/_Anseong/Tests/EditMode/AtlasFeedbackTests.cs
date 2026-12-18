using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Anseong.Haptics;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public class AtlasFeedbackTests
    {
        [Test]
        public void FitNeedsTwoIndividualReachDistancesAndClearConfirmation()
        {
            var f=new AtlasFit(660,540,0);
            long t=0;
            int Sample(int mm,bool held=false,long ticks=0,bool confirm=false) =>
                f.Tick(t+=15,true,true,mm,held,false,confirm,false,ticks,t-1,t-1);
            Assert.Zero(Sample(300,true));
            Assert.Zero(Sample(300,true));
            Assert.Zero(Sample(300));
            Assert.Zero(Sample(530,true)); // too short for L
            Assert.Zero(Sample(300));
            foreach(int reach in new[]{660,540})
            {
                Assert.AreEqual(reach,Sample(reach,true));
                Assert.AreEqual(reach,Sample(reach,true));
                Assert.AreEqual(AtlasFit.Phase.Fold,f.Step);
                Assert.AreEqual(reach,Sample(reach-8,true));
                Assert.AreEqual(reach-13,Sample(reach-13,true));
                Assert.AreEqual(reach-13,Sample(reach-55,true));
                while(f.Step==AtlasFit.Phase.Fold) Sample(reach-55,true);
                Assert.AreEqual(AtlasFit.Phase.Settle,f.Step);
                long measured=reach==660?120:-90;
                for(int i=0;i<10;i++) Assert.Zero(Sample(reach-55,false,measured));
            }
            Assert.AreEqual(120,f.LeftTicks);
            Assert.AreEqual(-90,f.RightTicks);
            Assert.AreEqual(AtlasFit.Phase.Review,f.Step);
            Assert.IsFalse(f.Enabled);
            Sample(520,false,-170,true);
            Assert.IsTrue(f.Enabled);
            Assert.IsFalse(f.Active);
        }

        [TestCase("tracking")]
        [TestCase("button")]
        [TestCase("stop")]
        [TestCase("paired")]
        [TestCase("late")]
        [TestCase("opposite")]
        public void FitCancelsBothWithoutAutomaticRestart(string fault)
        {
            var f=new AtlasFit(550,590,0);
            for(int i=1;i<=5;i++)
                f.Tick(15*i,true,true,i==5?530:550,i>=3,false,false,false,0,15*i-1,0);
            Assert.AreEqual(AtlasFit.Phase.Fold,f.Step);
            Assert.AreEqual(20,f.Distance);
            Assert.Zero(f.Tick(fault=="late"?151:90,fault!="tracking",fault!="paired",530,
                fault!="button",fault=="opposite",false,fault=="stop",0,74,0));
            Assert.AreEqual(AtlasFit.Phase.Off,f.Step);
            Assert.Zero(f.Tick(200,true,true,550,false,false,false,false,0,200,200));
            Assert.Zero(f.Tick(215,true,true,550,false,false,true,false,0,215,215));
            Assert.IsFalse(f.Enabled);
            Assert.IsFalse(f.Active);
        }

        [Test]
        public void CalibrationWaitsUntilTheArmHasWoundAndNeverOnADeadBoard()
        {
            // failed, seen, winding, sinceSent, sinceReply
            Assert.IsFalse(AtlasFeedback.WindSettled(false, false, false, 100, 20), "묶음을 막 보냈다: 기다린다");
            Assert.IsFalse(AtlasFeedback.WindSettled(false, true, true, 2500, 20), "감는 중: 기다린다");
            Assert.IsTrue(AtlasFeedback.WindSettled(false, true, false, 2600, 20), "감기 시작했다가 끝났다");
            Assert.IsTrue(AtlasFeedback.WindSettled(false, false, false, 1500, 20), "1.5초가 지나도 감기 시작하지 않았다");
            Assert.IsTrue(AtlasFeedback.WindSettled(false, true, true, 2500, 1500), "감는 중이었는데 답이 끊겼다");
            Assert.IsTrue(AtlasFeedback.WindSettled(false, false, false, 10, long.MaxValue), "한 번도 답한 적이 없는 보드");
            Assert.IsTrue(AtlasFeedback.WindSettled(true, true, true, 500, 20), "고장난 보드");
        }

        [Test]
        public void FitRequiresBoardAckAndMeasuredMovement()
        {
            var f=new AtlasFit(620,610,0);
            f.Tick(2000,true,false,600,false,false,false,false,0,0,0);
            Assert.AreEqual(AtlasFit.Phase.Off,f.Step);
            f=new AtlasFit(620,610,0);
            for(int i=1;i<33;i++)
                f.Tick(15*i,true,true,i>=5?600:620,i>=3,false,false,false,0,15*i-1,15*i-1);
            Assert.AreEqual(AtlasFit.Phase.Off,f.Step);
            Assert.IsFalse(f.Enabled);
        }

        [Test]
        public void RateLimitsArePerHandAndNeverQueueAnotherPulse()
        {
            var g = new AtlasFeedback.Gate();
            Assert.IsTrue(g.Accept(1,0,AtlasContact.Shield));
            Assert.IsFalse(g.Accept(1,0,AtlasContact.Sword));
            Assert.IsTrue(g.Accept(2,10,AtlasContact.Sword));
            Assert.IsFalse(g.Accept(3,201,AtlasContact.RightPunch));
            Assert.IsTrue(g.Accept(4,260,AtlasContact.LeftPunch));
            Assert.IsTrue(g.Accept(5,270,AtlasContact.RightPunch));
            Assert.IsFalse(g.Accept(4,999,AtlasContact.LeftPunch));
            Assert.AreEqual(120,AtlasFeedback.Duration(AtlasContact.Shield));
            Assert.AreEqual(90,AtlasFeedback.Duration(AtlasContact.LeftPunch));
            Assert.AreEqual(0,AtlasFeedback.Duration(AtlasContact.None));
        }

        [TestCase(30)]
        [TestCase(90)]
        public void OnlyConfirmedHitsAndBlocksHaveASide(int hz)
        {
            Fight(hz,null);
        }

        static void Fight(int hz, AtlasFeedback monitor)
        {
            var d = new FoundryDuel(FoundryDuelTests.Sample,true);
            d.StartFromIntro(Vector2.up*32);
            int shields=0, swords=0, l=0, r=0, finish=0, misses=0;
            for(int i=0; i<hz*240 && !d.Finished; i++)
            {
                bool left = (l+r)%2==0;
                d.SetVRPose(d.VRArmed ? FinishPose.Extended : d.Finishing ? FinishPose.Ready : FinishPose.Tracking);
                bool swing=d.CounterOpen || (d.ComboOpen && d.PunchAge>.38f) ||
                    (d.SwordInReach && !d.CounterWindow && !d.Forced && i%37==0);
                d.Tick(1f/hz,Vector2.zero,true,swing);
                var kind=AtlasFeedback.Read(d,true,swing,left);
                Assert.AreEqual(AtlasContact.None,AtlasFeedback.Read(d,false,swing,left));
                if (d.Glanced) misses++;
                if (d.Blocked) { shields++; Assert.AreEqual(AtlasContact.Shield,kind); }
                else if (d.SwordCounter) { swords++; Assert.AreEqual(AtlasContact.Sword,kind); }
                else if (d.Countered && d.Clip!="fall")
                {
                    if(left) l++; else r++;
                    Assert.AreEqual(left?AtlasContact.LeftPunch:AtlasContact.RightPunch,kind);
                }
                else
                {
                    if (d.Countered) finish++;
                    Assert.AreEqual(AtlasContact.None,kind);
                }
                if (monitor != null && kind!=AtlasContact.None)
                {
                    monitor.Pose(.28f,.31f);
                    monitor.Contact(kind,i);
                    for(int j=0;j<16;j++)
                    {
                        Thread.Sleep(20);
                        monitor.Contact(AtlasContact.None,i);
                    }
                }
            }
            Assert.IsTrue(d.Finished);
            Assert.Greater(shields,0);
            Assert.Greater(swords,0);
            Assert.Greater(l,1);
            Assert.Greater(r,1);
            Assert.Greater(misses,0);
            Assert.AreEqual(1,finish);
            Debug.Log($"[ATLAS] full run hz={hz} shield={shields} sword={swords} left={l} right={r} glance={misses} finish={finish}");
        }

        [Test]
        public void RejectWrongHandStaleFaultAndUnsignedSensorPackets()
        {
            using var hmac = new HMACSHA256(new byte[32]);
            var query = new byte[52];
            query[3]=(byte)'L';
            byte[] Reply(string hand,string mag="MAG_OK",int age=10,int pwm=0)
            {
                var data=Encoding.ASCII.GetBytes("NR1"+hand+new string(' ',16)+
                    $"7.4,abcd1234,123456,234,{age},230,4,400,0,32,1234,{mag},-41,{pwm}");
                Array.Clear(data,4,16);
                var packet = new byte[data.Length+32];
                data.CopyTo(packet,0);
                hmac.ComputeHash(data).CopyTo(packet,data.Length);
                return packet;
            }
            string Result(byte[] p)=>AtlasSensor.Validate(p,query,hmac,out _);
            var packet=Reply("L");
            Assert.AreEqual("OK",Result(packet));
            Assert.AreEqual("Unmatched",Result(Reply("R")));
            Assert.AreEqual("Stale",Result(Reply("L",age:800)));
            Assert.AreEqual("SensorFault",Result(Reply("L","NO_MAG")));
            Assert.AreEqual("OutputActive",Result(Reply("L",pwm:1)));
            query[10]++;
            Assert.AreEqual("Unmatched",Result(packet));
            packet[21]++;
            Assert.AreEqual("Invalid",Result(packet));
            Assert.AreEqual("Invalid",Result(new byte[20]));
        }

        [Test]
        public void AnAnnotatedReceiptMustEchoTheWholeMarker()
        {
            using var auth = new HMACSHA256(new byte[32]);
            var query = new byte[64];
            Encoding.ASCII.GetBytes("NA1L").CopyTo(query,0);
            query[20]=4; query[21]=120; query[22]=244; query[23]=1; query[24]=7;
            var payload=Encoding.ASCII.GetBytes("8.0L,110088ff,100,2,1,2,0,400,0,32,1200,MAG_OK,-40,0,HOLD,-,LOCKED,0");
            var reply=new byte[64+payload.Length];
            Buffer.BlockCopy(query,0,reply,0,32);
            reply[1]=(byte)'T';
            payload.CopyTo(reply,32);
            auth.ComputeHash(reply,0,reply.Length-32).CopyTo(reply,reply.Length-32);
            Assert.AreEqual("OK",AtlasSensor.Validate(reply,query,auth,out _));
            query[24]++;
            Assert.AreEqual("Unmatched",AtlasSensor.Validate(reply,query,auth,out _));
            Assert.AreNotEqual("OK",AtlasSensor.Validate(reply,new byte[52],auth,out _));
        }

        [Test]
        public void UnloadedGameNeedsSeparateChallengeAndMatchedOutput()
        {
            var request = new byte[72];
            Encoding.ASCII.GetBytes("NG1L").CopyTo(request,0);
            using var key = new HMACSHA256(new byte[32]);
            string Check(string state, string duty, int pwm, string receipt="OK", string token="534")
            {
                var fields = Encoding.ASCII.GetBytes($"8.0G,01234567,120,3,1,2,0,400,0,32,2021,MAG_OK,-47,{pwm},{state},{duty},BENCH,-120,{token},{receipt}");
                var response = new byte[fields.Length+72];
                Buffer.BlockCopy(request,0,response,0,40);
                response[1]=(byte)'V';
                fields.CopyTo(response,40);
                key.ComputeHash(response,0,response.Length-32).CopyTo(response,response.Length-32);
                return AtlasSensor.Validate(response,request,key,out _);
            }
            Assert.AreEqual("OK",Check("RECOVER","80",204));
            Assert.AreEqual("OK",Check("BRAKE","100",255));
            Assert.AreEqual("OutputActive",Check("IDLE","-",204));
            Assert.AreEqual("Expired",Check("PAUSED","-",0,"DROP"));
            Assert.AreEqual("Invalid",Check("READY","-",0,"OK","0"));
            request[1]=(byte)'A';
            Assert.AreEqual("Invalid",Check("BRAKE","100",255));
        }

        [Test]
        public void OptionalPairedReadOnlyRun()
        {
            string folder=Environment.GetEnvironmentVariable("ATLAS_VERIFY_REPORT");
            if (string.IsNullOrEmpty(folder)) return;
            using (var monitor = new AtlasFeedback(folder))
            {
                monitor.Calibration(0,.67f,.70f);
                Thread.Sleep(320);
                monitor.Calibration(1,.28f,.31f);
                Thread.Sleep(320);
                for(int j=0;j<110;j++)
                {
                    float advance = Mathf.Clamp(40-Mathf.Abs(40-j),0,40)*.009f;
                    monitor.Pose(.28f+advance,.31f+advance);
                    monitor.Contact(AtlasContact.None,j);
                    Thread.Sleep(20);
                }
                Fight(90,monitor);
                monitor.Pause();
                Thread.Sleep(200);
                monitor.End();
                Thread.Sleep(400);
            }
            foreach (var side in new[]{"L","R"})
            {
                string log=File.ReadAllText(Path.Combine(folder,side+".csv"));
                Assert.That(log,Does.Contain(",OK,"));
                Assert.That(log,Does.Contain(",Reach,").And.Contain(",Guard,").And.Contain(",Pause,"));
                Assert.That(log,Does.Contain(side=="L"?",Shield,":",Sword,"));
                Assert.That(log,Does.Contain(side=="L"?",LeftPunch,":",RightPunch,"));
                Assert.That(log,Does.Not.Contain(",OutputActive,").And.Not.Contain(",SensorFault,"));
                Assert.That(log,Does.Contain(",EndHold,").And.Contain(",RECOVER,80,LOCKED,").And.Contain(",IMPACT,100,LOCKED,"));
                foreach(var row in File.ReadLines(Path.Combine(folder,side+".csv")))
                {
                    var fields=row.Split(',');
                    if(fields[0]=="id" || fields[0]=="0" || fields[3]=="Pose")continue;
                    Assert.That(fields[8],Is.EqualTo("OK").Or.EqualTo("Late"),row);
                    Assert.AreEqual("0",fields[15]);
                    Assert.AreEqual("Marker",fields[16]);
                    if (fields[3]=="EndHold") Assert.AreEqual("HOLD",fields[17]);
                }
            }
        }
    }
}
