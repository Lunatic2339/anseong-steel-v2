using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 사건 하나가 P1의 조종석에 주는 충격: 떨림, 내려앉음, 손의 진동, 타격 멈춤.
    /// 소리·불꽃과 같은 사건에서 같은 순간에 나가야 한 덩어리로 느껴진다(SkirmishSound가 소리를 낼 때 같이 부른다).
    /// 맞거나 막았을 때의 밀림과 기본 진동은 SkirmishLocalInput.React가 한다. 여기는 그 위에 얹는 것과, 몸에 직접 닿지 않는 사건이다.
    /// 전부 위치만 움직인다. 시야의 방향은 돌리지 않는다.
    /// </summary>
    public static class SkirmishImpactFeel
    {
        public struct Jolt
        {
            /// <summary>떨림의 세기(0~1)와 잦아드는 시간(초).</summary>
            public float shake, shakeSeconds;
            /// <summary>툭 내려앉는 세기(0~1).</summary>
            public float thud;
            /// <summary>손의 진동 세기(0~1)와 길이(초). rightOnly면 검을 쥔 오른손만.</summary>
            public float rumble, rumbleSeconds;
            public bool rightOnly, leftOnly;
            /// <summary>화면 전체가 잠깐 서는 시간(실제 초). 0이면 서지 않는다.</summary>
            public float stop;

            public void Take(Jolt other)
            {
                if (other.shake > shake) { shake = other.shake; shakeSeconds = other.shakeSeconds; }
                thud = Mathf.Max(thud, other.thud);
                if (other.rumble > rumble) { rumble = other.rumble; rumbleSeconds = other.rumbleSeconds; rightOnly = other.rightOnly; leftOnly = other.leftOnly; }
                stop = Mathf.Max(stop, other.stop);
            }
        }

        /// <summary>멀수록 약하다: 25m 안에서는 전부, 150m에서 0.2.</summary>
        public static float Near(Vector3 at, Vector3 mech)
        {
            at.y = mech.y;
            return Mathf.Lerp(1f, 0.2f, Mathf.InverseLerp(25f, 150f, Vector3.Distance(at, mech)));
        }

        static Jolt Make(float shake, float seconds, float thud = 0f, float rumble = 0f, float rumbleSeconds = 0f, float stop = 0f, bool rightOnly = false) =>
            new Jolt { shake = shake, shakeSeconds = seconds, thud = thud, rumble = rumble, rumbleSeconds = rumbleSeconds, stop = stop, rightOnly = rightOnly };

        /// <summary>사건 하나의 충격. 장면과 무관한 계산이다.</summary>
        public static Jolt For(SkirmishEvent e, SkirmishState st)
        {
            var jolt = Impact(e, st);
            if (e.LeftPunch && jolt.rightOnly) { jolt.rightOnly = false; jolt.leftOnly = true; }
            return jolt;
        }

        static Jolt Impact(SkirmishEvent e, SkirmishState st)
        {
            float near;
            switch (e.Kind)
            {
                // 대검이 방패에 걸렸다: 짧게 서고, 조종석이 떤다. 큰 내려베기는 더 세다.
                case SkirmishEventKind.GruntBlocked:
                {
                    bool big = MechSlide.Metres((GruntAttack)e.Id, true) >= 3f;
                    return Make(big ? 0.7f : 0.45f, big ? 0.4f : 0.28f, big ? 0.6f : 0.3f, stop: big ? 0.07f : 0.05f);
                }
                // 딱 맞춰 막으면 규칙이 시간을 느리게 하므로 여기서 또 세우지 않는다.
                case SkirmishEventKind.GruntPerfectBlock: return Make(0.55f, 0.17f, 0.18f);
                case SkirmishEventKind.FinaleCaught: return Make(0.6f, 0.35f, 0.4f);
                case SkirmishEventKind.ShellBlocked: return Make(0.5f, 0.3f, 0.2f, stop: 0.04f);
                // 맞았다: 가장 세다.
                case SkirmishEventKind.MechHit: return Make(1f, 0.5f, 0.8f, stop: 0.09f);
                // 내 검(주먹)이 들어갔다: 오른손에 온다. 멈춤은 규칙이 보스와 오른팔을 세운다.
                case SkirmishEventKind.PunchHit:
                    if (st.heavyHit) return Make(0.7f, 0.32f, 0.45f, 1f, 0.2f, 0f, true);
                    float strength = Mathf.Clamp01((st.fistChain - 1) / 2f);
                    return st.swordBroken ? Make(0.32f + 0.2f * strength, 0.2f, 0f, 0.75f + 0.2f * strength, 0.14f, 0f, true)
                        : Make(0.3f, 0.18f, 0f, 0.7f, 0.1f, 0f, true);
                case SkirmishEventKind.MechSliding: return Make(0.25f, 0.55f, 0f, 0.3f, 0.24f);
                case SkirmishEventKind.MechBraced: return Make(0.38f, 0.32f, 0.9f, 0.65f, 0.16f);
                case SkirmishEventKind.BossBraced:
                    near = Near(e.To, st.mech);
                    return Make((e.Id == 1 ? 0.7f : 0.35f) * near, 0.5f, 0.65f * near, 0.45f * near, 0.16f);
                case SkirmishEventKind.PunchBounced:
                case SkirmishEventKind.GuardClosed: return Make(0.15f, 0.12f, 0f, 0.4f, 0.06f, 0f, true);
                // 대검이 땅을 쳤다: 가까울수록 크게 내려앉는다.
                case SkirmishEventKind.GruntWhiffed:
                    near = Near(e.To, st.mech);
                    return Make(0.55f * near, 0.4f, near, 0.6f * near, 0.16f);
                case SkirmishEventKind.ThrustPassed:
                    return Make(0.3f, 0.3f, 0.3f, 0.3f, 0.1f);
                // 보스의 포: 쏘는 순간의 압력, 빗나가 땅에 꽂힌 포탄.
                case SkirmishEventKind.BossCannonFired:
                    near = Near(e.From, st.mech);
                    return e.Id == 1 ? Make(0.35f * near, 0.3f, 0.3f * near, 0.35f * near, 0.1f) : Make(0.15f * near, 0.2f, 0f, 0.15f * near, 0.06f);
                case SkirmishEventKind.ShellMissed:
                    near = Near(e.To, st.mech);
                    return Make(0.45f * near, 0.35f, 0.5f * near, 0.4f * near, 0.12f);
                case SkirmishEventKind.ShellReflected: return Make(0.6f, 0.35f, 0.3f, 0.8f, 0.14f);
                case SkirmishEventKind.ReflectedHit:
                    near = Near(e.To, st.mech);
                    return Make(0.35f * near, 0.4f, 0.3f * near, 0.3f * near, 0.12f);
                case SkirmishEventKind.GuardBroken:
                case SkirmishEventKind.EnemyStaggered:
                    near = Near(e.To, st.mech);
                    return Make(0.25f * near, 0.3f);
                // 보스가 쓰러졌다: 땅이 길게 울린다.
                case SkirmishEventKind.GruntDown:
                case SkirmishEventKind.EnemyDown:
                    near = Near(e.To, st.mech);
                    return Make(0.7f * near, 0.8f, near, 0.8f * near, 0.35f);
                // 막이 바뀐다, 검과 방패가 부서진다.
                case SkirmishEventKind.ActChanged: return Make(0.5f, 0.6f, 0.4f, 0.6f, 0.3f);
                case SkirmishEventKind.ShieldBroken:
                case SkirmishEventKind.SwordBroken: return Make(0.75f, 0.4f, 0.5f, 1f, 0.22f, 0.11f);
                // 확 빠지기: 분사하는 동안 잘게 떨고, 멈춰 설 때 쿵.
                case SkirmishEventKind.MechDashed: return Make(0.25f, 0.4f);
                case SkirmishEventKind.MechLanded: return Make(0.35f, 0.25f, 1f);
                case SkirmishEventKind.MissileHit:
                case SkirmishEventKind.FurnaceHit:
                    near = Near(e.To, st.mech);
                    return Make(0.3f * near, 0.3f);
                case SkirmishEventKind.FinaleOpened: return Make(0.5f, 0.5f, 0.3f, 0.5f, 0.2f);
                case SkirmishEventKind.FinaleBlow: return Make(1f, 0.7f, 0.8f, 1f, 0.3f, 0.12f);
                case SkirmishEventKind.Rebooting:
                case SkirmishEventKind.Failed: return Make(0.8f, 0.7f, 0.6f, 0.8f, 0.3f);
            }
            return default;
        }

        /// <summary>보스의 발이 땅을 디뎠을 때: 떨림 없이 툭 내려앉고 손에 짧게 온다.</summary>
        public static Jolt BossFootfall(SkirmishState st)
        {
            float near = Near(st.gruntPosition, st.mech);
            return Make(0f, 0f, 0.55f * near, 0.3f * near, 0.09f);
        }

        /// <summary>이번 프레임의 사건을 모아 가장 센 것 하나로 만든다(여러 사건이 겹쳐도 쌓이지 않는다).</summary>
        public static Jolt Sum(IReadOnlyList<SkirmishEvent> events, SkirmishState st, bool bossFootfall)
        {
            var total = bossFootfall ? BossFootfall(st) : default;
            for (int i = 0; events != null && i < events.Count; i++) total.Take(For(events[i], st));
            return total;
        }

        /// <summary>조종석과 손에 옮긴다. 타격 멈춤은 부른 쪽이 한다(반환값의 stop).</summary>
        public static void Apply(Jolt jolt, MechCameraFeel feel, float scale = 1f)
        {
            if (feel != null)
            {
                feel.Shake(jolt.shake * scale, jolt.shakeSeconds);
                feel.Thud(jolt.thud * scale);
            }
            float amplitude = Mathf.Clamp01(jolt.rumble * scale);
            if (amplitude <= 0.01f || !Application.isPlaying || !XRSettings.isDeviceActive) return;
            if (!jolt.rightOnly) InputDevices.GetDeviceAtXRNode(XRNode.LeftHand).SendHapticImpulse(0, amplitude, jolt.rumbleSeconds);
            if (!jolt.leftOnly) InputDevices.GetDeviceAtXRNode(XRNode.RightHand).SendHapticImpulse(0, amplitude, jolt.rumbleSeconds);
        }
    }
}
