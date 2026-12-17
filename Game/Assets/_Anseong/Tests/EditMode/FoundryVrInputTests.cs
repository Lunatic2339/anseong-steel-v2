using System;
using System.Collections.Generic;
using System.Reflection;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    // Exercise the actual XR action paths without an OpenXR runtime. The edit-mode
    // assembly has no Input System reference, so keep the package calls here.
    public class FoundryVrInputTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type Local = typeof(SkirmishLocalInput);
        static Type InputType(string name) => Type.GetType("UnityEngine.InputSystem." + name + ", Unity.InputSystem", true);
        static readonly Type Input = InputType("InputSystem");
        static readonly MethodInfo Delta = Input.GetMethod("QueueDeltaStateEvent");
        static readonly MethodInfo UpdateInput = Input.GetMethod("Update", Type.EmptyTypes);
        object manager;
        PropertyInfo playerUpdates;
        bool previousUpdates;
        readonly List<object> devices = new List<object>();
        object headset, left, right;
        GameObject root;
        SkirmishLocalInput seat;
        SkirmishMechArms arms;
        Transform head;
        readonly Vector3 neutral = new Vector3(.2f, 1.65f, -.45f);
        readonly Vector3 feet = new Vector3(41, 2, 76);
        readonly Vector3 eye = new Vector3(0, 30, 2);
        bool enabledByTest;

        // Input System and OpenXR both register OculusTouchController, but
        // disagree about the thumbstick type. Keep the real XRController pose
        // controls and provide only the physical inputs this fixture feeds.
        const string Controller = "FoundryTestXRController";
        [OneTimeSetUp]
        public void RegisterController()
        {
            const string layout = @"{
                ""extend"": ""XRController"",
                ""controls"": [
                    { ""name"": ""thumbstick"", ""layout"": ""Stick"" },
                    { ""name"": ""primaryButton"", ""layout"": ""Axis"" },
                    { ""name"": ""secondaryButton"", ""layout"": ""Axis"" },
                    { ""name"": ""thumbstickClicked"", ""layout"": ""Axis"" },
                    { ""name"": ""menu"", ""layout"": ""Axis"" },
                    { ""name"": ""trigger"", ""layout"": ""Axis"" },
                    { ""name"": ""grip"", ""layout"": ""Axis"" }
                ]
            }";
            var matcher = typeof(Nullable<>).MakeGenericType(InputType("Layouts.InputDeviceMatcher"));
            Input.GetMethod("RegisterLayout", new[] { typeof(string), typeof(string), matcher })
                .Invoke(null, new object[] { layout, Controller, null });
        }

        [OneTimeTearDown]
        public void RemoveController() => Input.GetMethod("RemoveLayout").Invoke(null, new object[] { Controller });

        object Device(string layout, string hand = null)
        {
            var device = Input.GetMethod("AddDevice", new[] { typeof(string), typeof(string), typeof(string) })
                .Invoke(null, new object[] { layout, null, null });
            devices.Add(device);
            if (hand != null)
                Input.GetMethod("SetDeviceUsage", new[] { InputType("InputDevice"), typeof(string) })
                    .Invoke(null, new[] { device, hand });
            return device;
        }

        static void Set<T>(object device, string path, T value) where T : struct
        {
            var control = InputType("InputControl").GetProperty("Item").GetValue(device, new object[] { path });
            Delta.MakeGenericMethod(typeof(T)).Invoke(null, new object[] { control, value, -1d });
        }

        void Read()
        {
            UpdateInput.Invoke(null, null);
            Local.GetMethod("ReadTracked", Instance).Invoke(seat, new object[] { feet, 1f / 60f });
        }

        string Sample(string field)
        {
            var action = Local.GetField(field, Instance).GetValue(seat);
            var value = action.GetType().GetMethod("ReadValueAsObject").Invoke(action, null);
            return field + "=" + (value ?? "none");
        }

        bool Flag(string name) => (bool)Local.GetProperty(name, Instance).GetValue(seat);
        void Hands(bool extended)
        {
            Set(left, "devicePosition", neutral + (extended ? new Vector3(-.2f, -.18f, .55f) : new Vector3(-.16f, -.1f, .18f)));
            Set(right, "devicePosition", neutral + (extended ? new Vector3(.2f, -.18f, .61f) : new Vector3(.16f, -.1f, .18f)));
        }

        void Triggers(float value)
        {
            Set(left, "trigger", value);
            Set(right, "trigger", value);
            Read();
        }

        [SetUp]
        public void SetUp()
        {
            // InputActionState discards Editor updates. Temporarily use the same
            // player update pass as the Input System's own EditMode tests.
            manager = Input.GetProperty("manager", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            playerUpdates = manager.GetType().GetProperty("runPlayerUpdatesInEditMode");
            previousUpdates = (bool)playerUpdates.GetValue(manager);
            playerUpdates.SetValue(manager, true);
            headset = Device("XRHMD");
            left = Device(Controller, "LeftHand");
            right = Device(Controller, "RightHand");
            root = new GameObject("Foundry simulated rig");
            var offset = new GameObject("Camera offset").transform;
            offset.SetParent(root.transform, false);
            offset.localPosition = Vector3.up * .12f;
            head = new GameObject("Head").transform;
            head.SetParent(offset, false);
            head.localPosition = neutral;
            arms = root.AddComponent<SkirmishMechArms>();
            seat = root.AddComponent<SkirmishLocalInput>();
            seat.Bind(root.transform, offset, head, null, null, null, null);
            seat.BindMech(arms, eye);
            seat.SetSeat(SkirmishSeat.Mech);
            seat.MechYaw = 68;
            seat.ExhibitionControls = true;
            Local.GetProperty("FoundryVR", Instance).SetValue(seat, true);
            // EditMode does not automatically enable ordinary MonoBehaviours.
            enabledByTest = Local.GetField("headTracking", Instance).GetValue(seat) == null;
            if (enabledByTest) Local.GetMethod("OnEnable", Instance).Invoke(seat, null);
            foreach (var device in devices) Set(device, "trackingState", 3);
            Set(headset, "centerEyePosition", neutral);
            Set(headset, "centerEyeRotation", Quaternion.identity);
            Set(left, "deviceRotation", Quaternion.identity);
            Set(right, "deviceRotation", Quaternion.identity);
            Hands(false);
            Read();
            if (!Flag("HeadTracked") || !Flag("HandsTracked"))
            {
                var pass = InputType("LowLevel.InputState").GetProperty("currentUpdateType").GetValue(null);
                Assert.Fail($"XR input pass {pass}: " + string.Join(", ", Array.ConvertAll(new[] {
                    "headTracking", "headPosition", "headRotation", "leftTracking", "leftPosition", "leftRotation",
                    "rightTracking", "rightPosition", "rightRotation"
                }, Sample)));
            }
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                if (seat)
                {
                    seat.SkipCalibration();
                    if (enabledByTest) Local.GetMethod("OnDisable", Instance).Invoke(seat, null);
                }
                if (root) UnityEngine.Object.DestroyImmediate(root);
                foreach (var device in devices) Input.GetMethod("RemoveDevice").Invoke(null, new[] { device });
                devices.Clear();
            }
            finally
            {
                playerUpdates?.SetValue(manager, previousUpdates);
                UpdateInput.Invoke(null, null);
            }
        }

        [Test]
        public void 조준한_손의_모든_버튼은_새로_누를_때만_시작된다()
        {
            var title = root.AddComponent<TitleHangar>();
            typeof(TitleHangar).GetProperty("Presented").SetValue(title,true);
            Assert.False(seat.StartPressed(title,true));
            foreach (object hand in new[] { left, right })
            {
                var other = hand == left ? right : left;
                var aim = Quaternion.LookRotation(new Vector3(hand==left ? -1.26f : -1.58f,-.33f,3.32f));
                foreach (string key in new[] { "primaryButton", "secondaryButton", "thumbstickClicked", "menu", "trigger", "grip" })
                {
                    Set(hand,"deviceRotation",Quaternion.identity);
                    Set(hand,key,1f);
                    Read();
                    Assert.False(seat.StartPressed(title,true),key);
                    Set(hand,"deviceRotation",aim);
                    Read();
                    Assert.False(seat.StartPressed(title,true),"누른 채 조준: " + key);
                    Set(hand,key,0f);
                    Set(other,key,1f);
                    Read();
                    Assert.False(seat.StartPressed(title,true),"반대 손: " + key);
                    Set(other,key,0f);
                    Set(hand,key,1f);
                    Read();
                    Assert.True(seat.StartPressed(title,true),key);
                    Assert.False(seat.StartPressed(title,true),key);
                    Set(hand,key,0f);
                    Read();
                    Assert.False(seat.StartPressed(title,true),key);
                }
                Set(hand,"thumbstick",Vector2.right);
                Read();
                Assert.False(seat.StartPressed(title,true));
                Set(hand,"grip",1f);
                Read();
                Assert.True(seat.StartPressed(title,true));
                Set(hand,"primaryButton",1f);
                Read();
                Assert.True(seat.StartPressed(title,true),"그립을 쥔 상태에서 다른 버튼");
                Set(hand,"primaryButton",0f);
                Set(hand,"grip",0f);
                Set(hand,"deviceRotation",Quaternion.identity);
                Read();
                Assert.False(seat.StartPressed(title,true));
            }
        }

        [Test]
        public void 격납고의_두_자세를_마친_뒤_연습_입력은_전투로_새지_않는다()
        {
            // 렌더러 없이 실제 추적 입력, 양손 링, 자세 저장, 튜토리얼을 연결한다.
            var dockType = Local.Assembly.GetType("Anseong.Skirmish.PilotDock");
            var dock = root.AddComponent(dockType);
            void Hand(string side, int sign)
            {
                var field = dockType.GetField(side, Instance);
                field.SetValue(dock, Activator.CreateInstance(field.FieldType,Instance,null,new object[]{sign},null));
            }
            Hand("left",-1);
            Hand("right",1);
            Local.GetProperty("Dock",Instance).SetValue(seat,dock);
            seat.BeginCalibration();
            dockType.GetMethod("Begin",Instance).Invoke(dock,new object[]{false});
            var p = (PilotTraining)dockType.GetField("Training",Instance).GetValue(dock);
            p.Begin();
            void Frames(int count) { for (int i=0;i<count;i++) Read(); }
            Triggers(0);
            Triggers(1);
            Assert.Zero(SkirmishLocalInput.CalibrationStep);
            Hands(true);
            Frames(10);
            Assert.AreEqual(1,SkirmishLocalInput.CalibrationStep);
            Hands(false);
            Frames(12);
            Assert.AreEqual(1,SkirmishLocalInput.CalibrationStep);
            Triggers(0);
            Triggers(1);
            Assert.True(arms.Calibrated);
            Assert.False(p.Done);
            Triggers(0);
            Set(left,"thumbstick",Vector2.up);
            Frames(35);
            Assert.AreEqual(PilotTraining.Lesson.Guard,p.Step);
            Assert.Zero(seat.Mech.move.sqrMagnitude);
            Set(right,"secondaryButton",1f);
            Read();
            Assert.False(p.Success);
            Assert.False(seat.Mech.dash);
            Set(right,"primaryButton",1f);
            Frames(51);
            Assert.True(p.Done);
            Assert.True(arms.Calibrated);
            Assert.Zero(seat.Mech.punchSeq);
        }

        [Test]
        public void 보정한_시점은_카메라_오프셋과_실제_머리_방향을_반영한다()
        {
            Assert.IsTrue(Flag("HeadTracked") && Flag("HandsTracked"));
            seat.Recenter();
            head.localRotation = Quaternion.Euler(0, 24, 0);
            Set(headset, "centerEyeRotation", head.localRotation);
            Set(left, "thumbstick", Vector2.up);
            Read();
            Assert.Less(Vector3.Distance(head.position, feet + seat.MechEyeWorld), .001f);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(head.eulerAngles.y, seat.MechYaw)), .01f);
            Assert.Less(Vector3.Distance(head.forward, seat.Mech.move), .001f);
            var before = head.position;
            head.localPosition += .1f * Vector3.right;
            Set(headset, "centerEyePosition", head.localPosition);
            Read();
            Assert.AreEqual(.1f, Vector3.Distance(head.position, before), .001f);
        }

        [Test]
        public void 검을_든_동안_왼_그립으로_막고_오른_트리거와_휘두르기로_한번_반격한다()
        {
            seat.SwordFight = true;
            Set(left, "trigger", 1f);
            Read();
            Assert.IsFalse(seat.Mech.guard);
            Set(left, "grip", 1f);
            Read();
            Assert.IsTrue(seat.Mech.guard);
            Set(left, "grip", 0f);
            Set(right, "trigger", 1f);
            Read();
            Assert.IsFalse(seat.Mech.guard);
            int before = seat.Mech.punchSeq;
            Assert.AreEqual(0, before);
            // 반격 가능한 상태여도 전처럼 한 프레임에 7cm 옮긴 것만으로는 발동하지 않는다.
            // 실제 접촉을 검사할 오른팔을 구성한다. 손은 표적 안에 둔다.
            Transform Bone(Vector3 offset)
            {
                var bone = new GameObject("Test arm").transform;
                bone.SetParent(root.transform);
                bone.position = feet + Vector3.up * 18f + offset;
                return bone;
            }
            var arm = new SkirmishMechArms.Arm {
                upper = Bone(Vector3.back * 10f), fore = Bone(Vector3.back * 5f + Vector3.right),
                hand = Bone(Vector3.zero), fistForwardLocal = Vector3.forward, fistBackLocal = Vector3.up
            };
            arms.Bind(root.transform, new SkirmishMechArms.Arm(), arm, null);
            typeof(SkirmishMechArms).GetMethod("Prepare", Instance, null,
                new[] { typeof(SkirmishMechArms.Arm), typeof(Anseong.Pilot.PilotSide) }, null).Invoke(arms,
                new object[] { arm, Anseong.Pilot.PilotSide.Right });
            Assert.NotNull(arm.solver);
            seat.SetStrikeTarget(true, feet, feet + Vector3.up * 35f, 6.5f, 14.5f);
            Set(right, "devicePosition", neutral + new Vector3(.23f, -.1f, .18f));
            Read();
            Assert.AreEqual(before, seat.Mech.punchSeq);
            for (int i = 1; i <= 12; i++)
            {
                Set(right, "devicePosition", neutral + new Vector3(.23f + i * .02f, -.1f, .18f));
                Read();
                if (i <= 6) Assert.AreEqual(before, seat.Mech.punchSeq);
            }
            Assert.AreEqual(before + 1, seat.Mech.punchSeq);
            Read();
            Assert.AreEqual(before + 1, seat.Mech.punchSeq);
        }

        [Test]
        public void 보정한_방패는_가드에서만_올리고_이미_높은_팔과_전진량은_유지한다()
        {
            var lift=typeof(SkirmishMechArms).GetMethod("RaisedGuard",BindingFlags.Static|BindingFlags.NonPublic);
            Vector3 At(Vector3 p,float w)=>(Vector3)lift.Invoke(null,new object[]{p,10f,w});
            var p=new Vector3(1,-3.5f,6);
            Assert.AreEqual(p,At(p,0));
            Assert.AreEqual(Vector3.up,At(Vector3.up,1));
            var raised=At(p,1);
            Assert.AreEqual(.65f,raised.y,.001f);
            Assert.AreEqual(p.x,raised.x);
            Assert.AreEqual(p.z,raised.z);
        }

        [Test]
        public void 후진이_실제로_막힐_때만_안내하고_옆으로_움직이거나_손을_떼면_숨긴다()
        {
            var test=typeof(FoundryStage).GetMethod("RearBlocked",BindingFlags.Static|BindingFlags.NonPublic);
            bool At(Vector2 pos,Vector2 stick,Vector2 step)
            {
                var actual=FoundryDuel.ClampPlayer(pos+step,Vector2.up*32)-pos;
                return (bool)test.Invoke(null,new object[]{stick,Vector2.up,step,actual});
            }
            var wall=Vector2.down*3;
            var back=Vector2.down*.1f;
            Assert.True(At(wall,Vector2.down,back));
            Assert.False(At(Vector2.zero,Vector2.down,back));
            Assert.False(At(wall,Vector2.zero,back));
            Assert.False(At(wall,Vector2.up,back));
            Assert.False(At(wall,Vector2.down,Vector2.up*.1f));
            var diagonal=(Vector2.down+Vector2.right).normalized;
            Assert.False(At(wall,diagonal,diagonal*.1f));
            Assert.False(At(Vector2.right*11,Vector2.right,Vector2.right*.1f));
        }

        [Test]
        public void 이동은_후진이_더_빠르고_스틱_미입력은_멈춘다()
        {
            var speed=typeof(FoundryStage).GetMethod("WalkVelocity",BindingFlags.Static|BindingFlags.NonPublic);
            Vector2 At(Vector2 p)=>(Vector2)speed.Invoke(null,new object[]{p,Vector2.up});
            Assert.AreEqual(Vector2.zero,At(Vector2.zero));
            Assert.Greater(At(Vector2.up).y,6.3f);
            Assert.Greater(-At(Vector2.down).y,At(Vector2.up).y);
            Assert.LessOrEqual(At(new Vector2(1,1)).magnitude,7.26f);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 두_주먹_모두_가볍게_가속해_뻗어도_한번_입력된다(bool useLeft)
        {
            seat.TwoFists = true;
            var device = useLeft ? left : right;
            Set(device, "trigger", 1f);
            for (int i = 0; i < 5; i++) Read();
            float z = .18f;
            for (int i = 0; i < 8; i++)
            {
                z += (i < 4 ? .95f : 1.36f) / 60f;
                Set(device, "devicePosition", neutral + new Vector3(useLeft ? -.16f : .16f, -.1f, z));
                Read();
                if (i < 4) Assert.Zero(seat.Mech.punchSeq);
            }
            Assert.AreEqual(1, seat.Mech.punchSeq);
            Assert.AreEqual(useLeft, seat.Mech.leftPunch);
        }

        [Test]
        public void 연타_간격_직전에_뻗은_손은_계속_움직이는_경우에만_잡는다()
        {
            seat.TwoFists = true;
            var next = Local.GetField("nextPunchAt", Instance);
            Triggers(1);
            void Move(float z)
            {
                Set(right, "devicePosition", neutral + new Vector3(.16f, -.1f, z));
                Read();
            }
            next.SetValue(seat, Time.unscaledTime + .03f);
            Move(.21f);
            Assert.Zero(seat.Mech.punchSeq);
            next.SetValue(seat, 0f);
            Move(.21f);
            Assert.Zero(seat.Mech.punchSeq);
            next.SetValue(seat, Time.unscaledTime + .03f);
            Move(.24f);
            Assert.Zero(seat.Mech.punchSeq);
            next.SetValue(seat, 0f);
            Move(.27f);
            Assert.AreEqual(1, seat.Mech.punchSeq);
            next.SetValue(seat, 0f);
            Move(.30f);
            Assert.AreEqual(1, seat.Mech.punchSeq);
        }

        [Test]
        public void 개인_보정_후_두_트리거와_양손을_함께_뻗어야_마무리한다()
        {
            seat.BeginCalibration();
            Hands(true);
            Triggers(0);
            Triggers(1);
            Assert.AreEqual(1, SkirmishLocalInput.CalibrationStep);
            Hands(false);
            Triggers(1);
            Assert.AreEqual(1, SkirmishLocalInput.CalibrationStep);
            Triggers(0);
            Triggers(1);
            Assert.IsTrue(arms.Calibrated);
            seat.FinishStep = FinaleStep.Charge;
            Read();
            Assert.AreEqual(FinishPose.Ready, seat.Mech.finishPose);
            seat.FinishStep = FinaleStep.Armed;
            Set(right, "devicePosition", neutral + new Vector3(.2f, -.18f, .61f));
            Read();
            Assert.AreNotEqual(FinishPose.Extended, seat.Mech.finishPose);
            Hands(true);
            Read();
            Assert.AreEqual(FinishPose.Extended, seat.Mech.finishPose);
            Set(left, "trigger", 0f);
            Read();
            Assert.AreNotEqual(FinishPose.Extended, seat.Mech.finishPose);
        }

        [Test]
        public void 머리나_손의_위치나_회전을_잃으면_양손_마무리를_중단한다()
        {
            seat.FinishStep = FinaleStep.Charge;
            Triggers(1);
            Assert.AreEqual(FinishPose.Ready, seat.Mech.finishPose);
            foreach (var lost in devices)
            foreach (var partialPose in new[] { 1, 2, 0 })
            {
                Set(lost, "trackingState", partialPose);
                Read();
                Assert.IsFalse(Flag(lost == headset ? "HeadTracked" : "HandsTracked"));
                Assert.AreEqual(FinishPose.Lost, seat.Mech.finishPose);
                Set(lost, "trackingState", 3);
                Read();
                Assert.AreEqual(FinishPose.Ready, seat.Mech.finishPose);
            }
        }
    }
}
