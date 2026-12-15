using System.Collections.Generic;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// Z2 교전 상태를 화면에 옮긴다(회색 상자 단계). 규칙은 <see cref="SkirmishSession"/>에만 있고 여기는 보여 주기만 한다.
    /// 씬 구성은 메뉴 'Anseong → Sandbox → Build Z2 Skirmish'가 한다.
    /// </summary>
    public class SkirmishView : MonoBehaviour
    {
        [SerializeField] Transform mech;
        [SerializeField, Tooltip("어깨에서 조준 방향으로 도는 오른팔(포).")] Transform mechRightArm;
        [SerializeField, Tooltip("가드 방향으로 도는 왼팔(방패).")] Transform mechLeftArm;
        [SerializeField, Tooltip("0 = G3, 1 = G4.")] Transform[] enemies = new Transform[2];
        [SerializeField, Tooltip("발사 예고 때 커지는 포구 빛.")] Renderer[] enemyGlow = new Renderer[2];
        [SerializeField] Transform bigShellTemplate, furnaceShellTemplate, missileTemplate;
        [SerializeField] LineRenderer cannonTracer, mechTracer;
        [SerializeField, Tooltip("고로 상태등(초록 → 주황 → 빨강).")] Renderer furnaceLight;
        [SerializeField] Transform gunnerRig;
        [SerializeField, Tooltip("공중포대 포신(사수의 오른손 방향으로 돈다).")] Transform gunnerBarrel;

        [SerializeField, Tooltip("돌격형(한 번에 한 명). 없으면 안 그린다.")] Transform grunt;
        [SerializeField, Tooltip("예고 표시: 공격이 오는 쪽에 뜨는 빛.")] Renderer gruntTelegraph;
        [SerializeField, Tooltip("가드 굳힘 표시: 가슴 앞을 막는 판.")] Renderer gruntGuard;
        [SerializeField, Tooltip("실제 로봇 모델의 팔(있으면 상자 팔 대신 쓴다).")] SkirmishMechArms mechArms;
        [SerializeField, Tooltip("뒤에서 기다리는 돌격형(둘이 같이 오는 장면에서만).")] Transform gruntBack;

        [SerializeField, Min(0.01f), Tooltip("사격 궤적이 보이는 시간(초).")] float tracerSeconds = 0.06f;
        [Header("돌격형 테두리 빛(전용 셰이더가 있는 재질에서만 보인다)")]
        [SerializeField, ColorUsage(false, true)] Color gruntRim = new Color(0.3f, 0.17f, 0.1f);
        [SerializeField, ColorUsage(false, true), Tooltip("공격을 예고하는 동안.")] Color gruntRimTelegraph = new Color(1.3f, 0.16f, 0.08f);
        [SerializeField, ColorUsage(false, true), Tooltip("멈칫해서 빈틈이 난 동안.")] Color gruntRimStagger = new Color(0.7f, 0.7f, 0.65f);
        [SerializeField, ColorUsage(false, true), Tooltip("가드를 굳힌 동안.")] Color gruntRimGuard = new Color(0.8f, 0.5f, 0.08f);
        [SerializeField] Color furnaceSafe = new Color(0.2f, 0.9f, 0.3f);
        [SerializeField] Color furnaceWarn = new Color(1f, 0.6f, 0.1f);
        [SerializeField] Color furnaceDanger = new Color(1f, 0.1f, 0.05f);

        [SerializeField, Tooltip("공격 예고를 큰 빛 덩어리로도 보여 준다. 테두리 빛이 되는 프로젝트에서는 끈다(표시가 겹친다).")] bool telegraphGlow = true;
        public bool TelegraphGlow { get => telegraphGlow; set => telegraphGlow = value; }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        Renderer[] gruntRenderers;
        float finaleLean, shownTurn;
        Quaternion bossTurn;
        bool bossTurnSet;
        MaterialPropertyBlock rimBlock;

        readonly Dictionary<int, Transform> shells = new Dictionary<int, Transform>();
        readonly List<int> stale = new List<int>();
        MaterialPropertyBlock block;
        float cannonTracerUntil, mechTracerUntil, punchUntil, leftPunchUntil;

        public Transform Mech => mech;
        /// <summary>규칙은 1초에 50번 돌고 화면은 더 자주 그리므로, 그 사이를 이은 위치를 서버가 넣는다. null이면 상태의 위치.</summary>
        public Vector3? MechPosition { get; set; }
        public Transform GunnerRig => gunnerRig;

        /// <summary>씬을 만드는 에디터 메뉴가 참조를 채운다.</summary>
        public void Bind(Transform mechRoot, Transform rightArm, Transform leftArm, Transform[] enemyRoots, Renderer[] glows,
            Transform bigShell, Transform furnaceShell, Transform missile, LineRenderer cannonLine, LineRenderer mechLine,
            Renderer furnace, Transform gunner, Transform barrel)
        {
            mech = mechRoot; mechRightArm = rightArm; mechLeftArm = leftArm;
            enemies = enemyRoots; enemyGlow = glows;
            bigShellTemplate = bigShell; furnaceShellTemplate = furnaceShell; missileTemplate = missile;
            cannonTracer = cannonLine; mechTracer = mechLine;
            furnaceLight = furnace; gunnerRig = gunner; gunnerBarrel = barrel;
        }

        public void BindMechArms(SkirmishMechArms arms) => mechArms = arms;
        internal SkirmishMechArms MechArms => mechArms;
#if UNITY_EDITOR
        // 접촉 시험에서 팔이 올라오는 시간도 재려면 규칙과 같은 간격으로 움직인다.
        public bool StepPreviewArms { get; set; }
#endif

        public void BindGruntBack(Transform root) => gruntBack = root;
        Renderer[] backRenderers;

        /// <summary>뒤에서 기다리는 돌격형. 큰 탄을 겨누는 동안 붉게 빛난다.</summary>
        void ShowBack(SkirmishState st)
        {
            if (gruntBack == null) return;
            bool present = st.backIndex >= 0;
            if (gruntBack.gameObject.activeSelf != present) gruntBack.gameObject.SetActive(present);
            if (!present) return;
            gruntBack.position = st.backPosition;
            var facing = st.mech - st.backPosition;
            facing.y = 0f;
            if (facing.sqrMagnitude > 1e-4f) gruntBack.rotation = Quaternion.LookRotation(facing);
            backRenderers ??= gruntBack.GetComponentsInChildren<Renderer>(true);
            rimBlock ??= new MaterialPropertyBlock();
            rimBlock.SetColor(RimColorId, st.backShell > 0f ? gruntRimTelegraph : st.backStep == GruntStep.Frozen ? gruntRimStagger : gruntRim);
            foreach (var r in backRenderers) r.SetPropertyBlock(rimBlock);
        }

        [SerializeField, Tooltip("보스의 팔과 대검 자세(임시 표현). 없으면 몸을 기울이는 것만 한다.")] BossPuppet bossPuppet;
        public void BindBossPuppet(BossPuppet puppet)
        {
            bossPuppet = puppet;
            bossMotion = puppet != null ? puppet.GetComponent<BossMotion>() : null;
        }
        [SerializeField, Tooltip("보스의 온몸 동작(받은 동작 파일). 있으면 몸을 통째로 기울이는 임시 표현을 쓰지 않는다.")] BossMotion bossMotion;
        /// <summary>보스의 온몸 동작. 교전 규칙이 여기서 보스 공격의 닿음을 가져간다.</summary>
        public BossMotion BossMotion => bossMotion;
        IntroBossPose introPose;
        [SerializeField, Tooltip("P2의 스캔이 끝났을 때 보스의 약점 자리에 뜨는 표시.")] Transform weakMarker;
        public void BindWeakMarker(Transform marker) => weakMarker = marker;

        LineRenderer markBeam;
        /// <summary>P2가 짚은 땅에 빛기둥을 세운다. 시간이 다 되어 가면 흐려진다.</summary>
        void ShowMark(SkirmishState st)
        {
            bool on = st.markTimer > 0f;
            if (markBeam == null)
            {
                if (!on) return;
                markBeam = new GameObject("P2 mark").AddComponent<LineRenderer>();
                markBeam.gameObject.hideFlags = HideFlags.DontSave;
                markBeam.transform.SetParent(transform, false);
                markBeam.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.HideAndDontSave };
                markBeam.useWorldSpace = true;
                markBeam.positionCount = 2;
                markBeam.numCapVertices = 4;
                markBeam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (markBeam.gameObject.activeSelf != on) markBeam.gameObject.SetActive(on);
            if (!on) return;
            float fade = Mathf.Clamp01(st.markTimer / 0.8f);
            var color = new Color(1f, 0.85f, 0.2f, 0.75f * fade);
            markBeam.startColor = color;
            markBeam.endColor = new Color(color.r, color.g, color.b, 0f);
            markBeam.startWidth = 3.2f; markBeam.endWidth = 1.2f;
            markBeam.SetPosition(0, st.gunnerMark);
            markBeam.SetPosition(1, st.gunnerMark + Vector3.up * 45f);
        }
        [SerializeField, Tooltip("준비 장면에서 P2가 쏴 보는 폐차 셋.")] Transform[] wrecks = new Transform[0];
        public void BindWrecks(Transform[] value) => wrecks = value;

        public void BindGrunt(Transform root, Renderer telegraph, Renderer guardPlate)
        {
            grunt = root; gruntTelegraph = telegraph; gruntGuard = guardPlate;
        }

        /// <summary>서버 쪽(규칙을 직접 돌리는 PC)에서 쓰는 짧은 형태.</summary>
        public void Show(SkirmishSession session, Vector3 mechAim, float now) =>
            Show(session.State, session.Settings, session.Events, mechAim, Vector3.zero, now);

        /// <param name="events">이번에 새로 일어난 일(사격 궤적 표시).</param>
        /// <param name="mechAim">메카 오른팔이 향한 방향(화면 표시용).</param>
        /// <param name="gunnerAim">공중포대 포신 방향(0이면 그대로 둔다).</param>
        /// <param name="now">궤적을 끄는 데 쓰는 현재 시각(초).</param>
        public void Show(SkirmishState st, SkirmishSettings s, IReadOnlyList<SkirmishEvent> events, Vector3 mechAim, Vector3 gunnerAim, float now)
        {
            block ??= new MaterialPropertyBlock();
            if (gunnerBarrel != null && gunnerAim.sqrMagnitude > 1e-6f) gunnerBarrel.rotation = Quaternion.LookRotation(gunnerAim);

            // 몸이 도는 것은 틱 사이를 이어서 보여 준다.
            shownTurn = Application.isPlaying ? Mathf.MoveTowardsAngle(shownTurn, st.mechTurn, 45f * Time.deltaTime) : st.mechTurn;
            mech.SetPositionAndRotation(MechPosition ?? st.mech, Quaternion.Euler(0f, s.mechYaw + shownTurn, 0f));
            if (mechRightArm != null && mechAim.sqrMagnitude > 1e-6f) mechRightArm.rotation = Quaternion.LookRotation(mechAim);
            for (int i = 0; events != null && i < events.Count; i++)
            {
                bool finishing = s.Exhibition && events[i].Kind == SkirmishEventKind.FinaleBlow;
                if (finishing || events[i].Kind == SkirmishEventKind.PunchHit || events[i].Kind == SkirmishEventKind.PunchBounced)
                {
                    float until = now + (finishing ? s.grunt.finishStopSeconds + 0.25f : 0.15f);
                    if (finishing) leftPunchUntil = punchUntil = now + DualStrike.Stop + .18f;
                    else if (events[i].LeftPunch) leftPunchUntil = until;
                    else punchUntil = until;
                }
                // 쳐냈다: 보스의 대검이 닿은 자리에서 더 크게 튕겨 돌아간다.
                if (events[i].Kind == SkirmishEventKind.GruntPerfectBlock && bossMotion != null) bossMotion.Parried();
                // 헛쳤다: 큰 공격(회전 베기, 뛰어 내려찍기)을 헛쳐 틈이 나면 대검이 땅에 박혔다가 뽑는다.
                if (events[i].Kind == SkirmishEventKind.GruntWhiffed && bossMotion != null) bossMotion.Whiffed();
                // 타격 멈춤: 꽂힌 순간 적(규칙 쪽)과 함께 로봇 오른팔도 선다. 튕길 때는 서지 않는다.
                if (mechArms != null && (events[i].Kind == SkirmishEventKind.PunchHit || finishing))
                {
                    float hold = st.gruntHp <= 0f ? s.grunt.finishStopSeconds : s.grunt.hitStopSeconds * (st.heavyHit ? 1.5f : 1f);
                    if (finishing) { mechArms.HoldLeft(DualStrike.Stop); mechArms.HoldRight(DualStrike.Stop); }
                    else if (events[i].LeftPunch) mechArms.HoldLeft(hold);
                    else mechArms.HoldRight(hold);
                }
            }
            // 임시 표현: 주먹을 낸 순간 오른팔이 앞으로 늘어난다.
            if (mechRightArm != null) mechRightArm.localScale = new Vector3(1f, 1f, now < punchUntil ? 1.6f : 1f);
            if (mechLeftArm != null)
            {
                var guard = st.guarding && st.guardDirection.sqrMagnitude > 0f ? st.guardDirection + Vector3.up * 0.2f : new Vector3(0f, -0.6f, 0.8f);
                mechLeftArm.rotation = Quaternion.LookRotation(guard);
            }
            bool inMovie = st.stage == SceneStage.Entrance && s.IntroVideoTotal > 0f;
            float remaining = s.IntroVideoTotal - st.stageTimer;
            if (mechArms != null)
            {
                bool dual = s.Exhibition && (st.finale == FinaleStep.Charge || st.finale == FinaleStep.Armed);
                bool hit = s.Exhibition && st.finale == FinaleStep.Blow && st.finaleProgress * DualStrike.End <= .55f;
                mechArms.DualPose(dual, hit, st.finaleProgress);
                mechArms.IntroLower = inMovie ? Mathf.SmoothStep(0f, 1f, remaining / 1.05f) : 0f;
                bool duel = !inMovie && st.finale == FinaleStep.None && st.gruntBreaker == 0 && SkirmishSettings.IsBoss(s, st.gruntIndex);
                bool incoming = duel && (st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike);
                mechArms.SetPose(st.guarding, st.guardSide, now < punchUntil,
                    incoming && st.guardSide == st.gruntSide ? st.gruntAttack : (GruntAttack?)null,
                    lowerShield: duel && !(s.Exhibition && st.swordBroken), leftPunch: now < leftPunchUntil);
                mechArms.SetShield(st.shieldOpen, st.shieldBroken, onGuard: s.Exhibition && st.swordBroken);
                mechArms.SetSword(!st.swordBroken);
#if UNITY_EDITOR
                // 에디터에서 화면을 찍을 때는 LateUpdate가 돌지 않는다. 접촉 시험도 접힌 방패는 처음에 펴 둔다.
                if (!Application.isPlaying) mechArms.Apply(StepPreviewArms ? 0.02f : 0f, !StepPreviewArms || !mechArms.ShieldReady);
#endif
            }
            if (gunnerRig != null)
            {
                // 1인 게임에는 헬기가 없다.
                if (gunnerRig.gameObject.activeSelf == s.singlePlayer) gunnerRig.gameObject.SetActive(!s.singlePlayer);
                gunnerRig.position = SkirmishSession.GunnerAt(st, s);
            }
            // 준비 장면의 폐차 셋: 그 장면에서만 보이고, 맞히면 사라진다.
            for (int i = 0; i < wrecks.Length; i++)
            {
                if (wrecks[i] == null) continue;
                bool on = s.intro && st.stage == SceneStage.Setup && (st.tried & (SkirmishState.TryWreck << i)) == 0;
                if (wrecks[i].gameObject.activeSelf != on) wrecks[i].gameObject.SetActive(on);
            }

            for (int i = 0; i < enemies.Length; i++)
            {
                var e = st.enemies[i];
                var t = enemies[i];
                if (t.gameObject.activeSelf != s.rangedEnemies) t.gameObject.SetActive(s.rangedEnemies);
                if (!s.rangedEnemies)
                {
                    Off(enemyGlow[i]);
                    continue;
                }
                t.position = e.position;
                var facing = i == SkirmishSession.G3 ? st.mech - e.position
                    : e.step == EnemyStep.Advance ? s.g4Post - e.position : s.furnacePoint - e.position;
                facing.y = 0f;
                var rotation = facing.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(facing) : t.rotation;
                // 임시 표현: 쓰러지면 눕히고, 멈칫하면 뒤로 젖힌다. 동작 클립이 붙으면 대체한다.
                if (e.step == EnemyStep.Dead) rotation *= Quaternion.Euler(-88f, 0f, 0f);
                else if (e.step == EnemyStep.Stagger) rotation *= Quaternion.Euler(-14f, 0f, 0f);
                t.rotation = rotation;

                var glow = enemyGlow[i];
                if (glow == null) continue;
                bool winding = e.step == EnemyStep.Windup;
                glow.enabled = winding;
                if (!winding) continue;
                float total = i == SkirmishSession.G4 ? s.g4Charge : s.g3Windup;
                glow.transform.position = SkirmishSession.Muzzle(st, s, i) + rotation * Vector3.forward * 5f;
                glow.transform.localScale = Vector3.one * Mathf.Lerp(1.5f, 7f, 1f - Mathf.Clamp01(e.timer / total));
            }

            ShowGrunt(st, s);
            ShowBack(st);
            ShowMark(st);
            if (weakMarker != null)
            {
                bool shown = st.weakTimer > 0f || !s.Exhibition && st.finale == FinaleStep.Open;
                if (weakMarker.gameObject.activeSelf != shown) weakMarker.gameObject.SetActive(shown);
                if (shown) weakMarker.position = st.weakPoint;
            }
            SyncShells(st);
            ShowCannon(st, s, now);
            ShowHeldWreck(st);
            ShowTracers(events, now);

            if (furnaceLight != null)
            {
                float left = (float)st.furnace / Mathf.Max(1, s.furnaceHits);
                var lamp = left > 0.67f ? furnaceSafe : left > 0.34f ? furnaceWarn : furnaceDanger;
                // 보스전: 고로에는 내구도가 없고 경고등만 있다. 싸우는 동안 붉게 깜빡이고, 이기면 초록으로 바뀐다.
                if (SkirmishSettings.IsBoss(s, 0))
                    lamp = st.phase == SkirmishPhase.Cleared ? furnaceSafe
                        : Color.Lerp(furnaceWarn, furnaceDanger, 0.5f + 0.5f * Mathf.Sin(now * 4f));
                block.SetColor(BaseColorId, lamp);
                furnaceLight.SetPropertyBlock(block);
            }
        }

        static void Off(Renderer r) { if (r != null) r.enabled = false; }

        /// <summary>돌격형을 임시로 표현한다: 예고는 공격이 오는 쪽의 빛, 가드는 가슴 앞의 판. 동작 클립이 붙으면 대체한다.</summary>
        void ShowGrunt(SkirmishState st, SkirmishSettings s)
        {
            if (grunt == null) return;
            bool present = st.gruntIndex >= 0;
            if (grunt.gameObject.activeSelf != present) grunt.gameObject.SetActive(present);
            if (!present) { Off(gruntTelegraph); Off(gruntGuard); return; }

            bool dead = st.gruntStep == GruntStep.Dead;
            // 마무리 한 방에 밀려나는 것은 순간 이동하지 않고 미끄러지게 한다.
            float glide = 60f * (Application.isPlaying ? Time.deltaTime : 1f);
            // 쓰러짐 동작이 스스로 물러나면(BossMotion.TravelsOnDeath) 자리는 그대로 두고 동작이 몸을 옮긴다(발걸음과 맞게).
            bool carried = dead && bossMotion != null && bossMotion.TravelsOnDeath;
            grunt.position = carried ? grunt.position : dead ? Vector3.MoveTowards(grunt.position, st.gruntPosition, glide) : st.gruntPosition;
            // 로봇이 옆으로 비켜도 따라 돌지 않는다(비키기 전의 자리를 본다).
            var facing = st.mech - Quaternion.Euler(0f, s.mechYaw, 0f) * Vector3.right * st.sideStep - st.gruntPosition;
            facing.y = 0f;
            var rotation = facing.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(facing) : grunt.rotation;
            // 헬기를 노리는 동안에는 헬기 쪽으로 돌아선다(칼끝이 P2를 향하게). 끝나면 다시 로봇을 본다.
            if (!dead && st.gruntAttack == GruntAttack.AimHeli
                && (st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike))
            {
                var toHeli = s.gunnerPost - st.gruntPosition;
                toHeli.y = 0f;
                if (toHeli.sqrMagnitude > 1e-4f) rotation = Quaternion.LookRotation(toHeli);
            }
            // 돌아서는 것은 한 번에 튀지 않게 한다.
            if (Application.isPlaying && bossTurnSet) rotation = Quaternion.RotateTowards(bossTurn, rotation, 220f * Time.deltaTime);
            bossTurn = rotation; bossTurnSet = true;
            var pose = rotation;
            bool finale = !dead && st.finale != FinaleStep.None;
            bool moving = bossMotion != null && bossMotion.Ready;
            // 마무리: 가슴이 터지면 뒤로 젖혀지고, 일격이 들어가면 넘어가기 시작한다. 몸 전체를 발을 축으로 기울인다.
            float lean = !finale ? 0f : st.finale == FinaleStep.Together ? -12f : st.finale == FinaleStep.Blow ? -45f : st.finale == FinaleStep.Open ? 6f : 0f;
            finaleLean = Application.isPlaying ? Mathf.MoveTowards(finaleLean, lean, 30f * Time.deltaTime) : lean;
            // 온몸 동작이 있으면 비틀거림과 쓰러짐은 동작이 한다. 없을 때만 몸을 통째로 기울인다.
            if (!moving)
            {
                if (finale || Mathf.Abs(finaleLean) > 0.01f) pose *= Quaternion.Euler(dead ? 0f : finaleLean, 0f, 0f);
                if (dead) pose *= Quaternion.Euler(-88f, 0f, 0f);
                else if (st.gruntStep == GruntStep.Stagger) pose *= Quaternion.Euler(-16f, 0f, 0f);
                else if (st.gruntStep == GruntStep.Guard) pose *= Quaternion.Euler(10f, 0f, 0f);
            }
            // 충격 직후 기체가 뒤로 젖혀진 채 날아간다. 낙하 직전부터 원래 쓰러짐 클립에 맞춘다.
            if (s.Exhibition && finale && st.finale == FinaleStep.Blow)
            {
                float t = st.finaleProgress * DualStrike.End;
                float lift = Mathf.InverseLerp(DualStrike.Stop, DualStrike.Land, t);
                float arc = 4f * lift * (1f - lift);
                pose *= Quaternion.Euler(-28f * arc, 5f * arc, 8f * arc);
            }
            grunt.rotation = pose;
            if (moving)
            {
                // 칼끼리 맞대기: 보스가 로봇의 검이 어디 있는지 본다.
                if (mechArms != null) bossMotion.SetPlayer(mechArms);
                float poseDt = Application.isPlaying ? Time.deltaTime : 0.02f;
                if (s.Exhibition && finale && st.finale == FinaleStep.Blow && st.finaleProgress * DualStrike.End < DualStrike.Stop)
                    poseDt = 0f;
                bossMotion.Show(st, s, poseDt);
                bool inMovie = st.stage == SceneStage.Entrance && s.IntroVideoTotal > 0f;
                float remaining = s.IntroVideoTotal - st.stageTimer;
                if (inMovie && introPose == null)
                {
                    introPose = bossMotion.gameObject.AddComponent<IntroBossPose>();
                    introPose.Bind(bossMotion);
                }
                if (introPose != null) introPose.Set(s.mechYaw, inMovie ? Mathf.SmoothStep(0f, 1f, remaining / 1.15f) : 0f);
            }
            if (bossPuppet != null)
            {
                bossPuppet.Active = !moving || !bossMotion.DrivesArms;
                if (finale) bossPuppet.Finale(st.finale);
                else bossPuppet.Show(st.gruntStep, st.gruntAttack, st.gruntTimer, s.grunt, st.gruntSide);
            }

            bool telegraph = st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike || st.gruntShell > 0f;
            // 마무리: 칼을 든 동안은 붉게(막아라), 가슴이 터진 뒤에는 희게(기회).
            if (finale) telegraph = st.finale == FinaleStep.Raise || st.finale == FinaleStep.Catch;
            bool exposed = finale && (st.finale == FinaleStep.Together || st.finale == FinaleStep.Blow || st.FistsCharged);
            // 상태를 몸의 테두리 색으로도 알린다(예고 = 붉게, 빈틈 = 희게, 가드 = 노랗게, 쓰러지면 꺼짐).
            gruntRenderers ??= grunt.GetComponentsInChildren<Renderer>(true);
            rimBlock ??= new MaterialPropertyBlock();
            // 시연의 보스 테두리는 흰색과 빨강, 조종석 LED는 주황과 빨강이다. 두 경우 모두 왼팔로 막는다.
            Color warning = s.Exhibition && !st.gruntRed && !finale ? Color.white : gruntRimTelegraph;
            Color opening = s.Exhibition ? new Color(0.2f, 1.1f, 0.55f) : gruntRimStagger;
            rimBlock.SetColor(RimColorId, dead ? Color.black : telegraph ? warning
                : exposed || st.gruntStep == GruntStep.Stagger && !st.bossDriven || st.gruntStep == GruntStep.Frozen ? opening
                : st.gruntStep == GruntStep.Guard ? gruntRimGuard : gruntRim);
            foreach (var r in gruntRenderers) r.SetPropertyBlock(rimBlock);
            // 등 뒤의 불은 자기 색을 쓴다(위의 테두리 색을 덮어쓴다).
            if (bossPuppet != null) bossPuppet.Signals(st.gruntStep, st.gruntAttack, st.gruntSide, st.gruntImpactIn, s.gunnerPost);
            if (gruntTelegraph != null)
            {
                // 빛 덩어리는 기본 두 공격의 것이다. 특별한 공격은 대검의 자세와 등 뒤 불로 알린다.
                bool glow = !finale && telegraph && telegraphGlow && st.gruntAttack <= GruntAttack.Swing;
                // 마무리: 같은 빛 덩어리를 가슴에 쓴다. P2가 맞히는 만큼 달아오르고, 터진 뒤에는 속이 드러나 뛰고, 일격에 크게 번쩍인다.
                bool heat = !s.Exhibition && finale && st.finale >= FinaleStep.Open;
                gruntTelegraph.enabled = glow || heat;
                if (heat)
                {
                    float size = st.finale == FinaleStep.Open ? Mathf.Lerp(1f, 4f, st.finaleProgress)
                        : st.finale == FinaleStep.Together ? 3.5f + 2f * st.finaleProgress + 0.5f * Mathf.Sin(Time.unscaledTime * 9f)
                        : 5f;
                    // 몸이 젖혀지면 가슴을 따라간다.
                    gruntTelegraph.transform.position = grunt.position + grunt.rotation * new Vector3(0f, s.gruntHeight * s.finaleChestHeight, 4f);
                    gruntTelegraph.transform.localScale = Vector3.one * size;
                }
                else if (glow)
                {
                    // 내려치기는 적의 오른팔(로봇이 볼 때 왼쪽 위), 휘두르기는 적의 왼팔(로봇이 볼 때 오른쪽 옆)에서 온다.
                    bool slam = st.gruntAttack == GruntAttack.Slam;
                    var ready = st.gruntPosition + rotation * (slam ? new Vector3(9f, s.gruntHeight + 4f, 2f) : new Vector3(-15f, s.gruntHeight * 0.75f, 0f));
                    var target = SkirmishSession.Chest(st, s) + rotation * (slam ? new Vector3(4f, 5f, 0f) : new Vector3(-6f, 0f, 0f));
                    float k = st.gruntStep == GruntStep.Strike ? 1f - Mathf.Clamp01(st.gruntTimer / Mathf.Max(0.01f, s.grunt.strikeSeconds)) : 0f;
                    float grow = st.gruntStep == GruntStep.Rise ? 1f - Mathf.Clamp01(st.gruntTimer / Mathf.Max(0.01f, s.grunt.riseSeconds)) : 1f;
                    gruntTelegraph.transform.position = Vector3.Lerp(ready, target, k * k);
                    gruntTelegraph.transform.localScale = Vector3.one * Mathf.Lerp(2f, 7f, grow);
                }
            }
            if (gruntGuard != null)
            {
                bool guard = st.gruntStep == GruntStep.Guard;
                gruntGuard.enabled = guard;
                if (guard) gruntGuard.transform.SetPositionAndRotation(st.gruntPosition + rotation * new Vector3(0f, s.gruntHeight * 0.62f, 5.5f), rotation);
            }
        }

        void SyncShells(SkirmishState st)
        {
            stale.Clear();
            foreach (var id in shells.Keys) stale.Add(id);
            foreach (var shell in st.shells)
            {
                stale.Remove(shell.id);
                if (!shells.TryGetValue(shell.id, out var t))
                {
                    if (shell.kind == ShellKind.Shockwave) t = QuakeRing(shell);
                    else if (shell.kind == ShellKind.Wreck) t = ThrownWreck();
                    else if (shell.kind == ShellKind.Pipe) t = ThrownPipe();
                    else if (shell.kind >= ShellKind.CannonShell) t = Streak(shell.kind);
                    else
                    {
                        var template = shell.kind == ShellKind.BigShell ? bigShellTemplate
                            : shell.kind == ShellKind.FurnaceShell ? furnaceShellTemplate : missileTemplate;
                        t = Instantiate(template, transform);
                        t.gameObject.SetActive(true);
                    }
                    shells.Add(shell.id, t);
                }
                t.position = shell.position;
                if (shell.kind == ShellKind.Shockwave) { GrowQuakeRing(shell, t); continue; }
                // 던진 구조물은 날아가며 돈다.
                if (shell.kind == ShellKind.Wreck) { t.Rotate(new Vector3(70f, 25f, 40f) * (Application.isPlaying ? Time.deltaTime : 0.02f), Space.Self); continue; }
                // 던진 파이프는 가로누운 채 빙글빙글 돌며 온다.
                if (shell.kind == ShellKind.Pipe) { t.Rotate(Vector3.up * 420f * (Application.isPlaying ? Time.deltaTime : 0.02f), Space.World); continue; }
                if (shell.velocity.sqrMagnitude > 1e-4f) t.rotation = Quaternion.LookRotation(shell.velocity);
            }
            foreach (var id in stale)
            {
                var go = shells[id].gameObject;
                shells.Remove(id);
                quakeOrigins.Remove(id);
                if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
            }
        }

        // ── 땅 울림과 던지는 구조물(2026-12-05). 먼지·불꽃·소리는 SkirmishEffects와 SkirmishSound가 사건(QuakeStruck, WreckThrown)을 받아 얹는다. ──
        readonly Dictionary<int, Vector3> quakeOrigins = new Dictionary<int, Vector3>();
        const int QuakePoints = 64;
        static readonly Color QuakeColor = new Color(0.82f, 0.76f, 0.65f, 0.85f);
        Transform wreckTemplate, heldWreck, bossLeftHand;
        bool wreckLooked;
        float throwTotal;

        /// <summary>땅 울림의 앞머리: 내리밟은 자리를 가운데로 땅 위에서 퍼져 나가는 고리. 가운데는 처음 본 자리로 기억한다.</summary>
        Transform QuakeRing(SkirmishShell shell)
        {
            var line = new GameObject("Shockwave").AddComponent<LineRenderer>();
            line.gameObject.hideFlags = HideFlags.DontSave;
            line.transform.SetParent(transform, false);
            line.sharedMaterial = Glow();
            line.useWorldSpace = true;
            line.loop = true;
            line.positionCount = QuakePoints;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            quakeOrigins[shell.id] = shell.position;
            return line.transform;
        }

        void GrowQuakeRing(SkirmishShell shell, Transform t)
        {
            if (!quakeOrigins.TryGetValue(shell.id, out var origin) || !t.TryGetComponent(out LineRenderer line)) return;
            var flat = shell.position - origin; flat.y = 0f;
            float radius = Mathf.Max(0.5f, flat.magnitude);
            // 멀리 갈수록 넓고 옅어진다.
            float width = Mathf.Lerp(2.5f, 6f, Mathf.Clamp01(radius / 60f));
            var color = new Color(QuakeColor.r, QuakeColor.g, QuakeColor.b, QuakeColor.a * Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(radius / 100f)));
            line.startWidth = line.endWidth = width;
            line.startColor = line.endColor = color;
            for (int i = 0; i < QuakePoints; i++)
            {
                float angle = i * Mathf.PI * 2f / QuakePoints;
                line.SetPosition(i, origin + new Vector3(Mathf.Cos(angle) * radius, 0.6f, Mathf.Sin(angle) * radius));
            }
        }

        /// <summary>던지는 구조물의 본: 보스 밑에 "Boss thrown template"이 있으면(장면을 만들 때 넣는다) 그것, 없으면 쇳덩이 상자.</summary>
        Transform WreckTemplate()
        {
            if (wreckLooked) return wreckTemplate;
            wreckLooked = true;
            if (grunt != null)
                foreach (var t in grunt.GetComponentsInChildren<Transform>(true)) if (t.name == "Boss thrown template") wreckTemplate = t;
            if (wreckTemplate == null)
            {
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.name = "Boss thrown template";
                box.hideFlags = HideFlags.DontSave;
                var hit = box.GetComponent<Collider>();
                if (hit != null) { if (Application.isPlaying) Destroy(hit); else DestroyImmediate(hit); }
                box.transform.SetParent(transform, false);
                box.transform.localScale = new Vector3(5f, 5f, 12f);
                box.SetActive(false);
                wreckTemplate = box.transform;
            }
            return wreckTemplate;
        }

        Transform ThrownWreck()
        {
            var t = Instantiate(WreckTemplate(), transform);
            t.gameObject.hideFlags = HideFlags.DontSave;
            t.gameObject.SetActive(true);
            return t;
        }

        Transform pipeTemplate;
        /// <summary>던지는 파이프의 본: 보스 밑에 "Boss thrown pipe template"이 있으면 그것, 없으면 긴 쇠기둥(길이 20, 굵기 2.4).</summary>
        Transform PipeTemplate()
        {
            if (pipeTemplate != null) return pipeTemplate;
            if (grunt != null)
                foreach (var t in grunt.GetComponentsInChildren<Transform>(true)) if (t.name == "Boss thrown pipe template") pipeTemplate = t;
            if (pipeTemplate == null)
            {
                var holder = new GameObject("Boss thrown pipe template") { hideFlags = HideFlags.DontSave };
                holder.transform.SetParent(transform, false);
                var rod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                rod.hideFlags = HideFlags.DontSave;
                var hit = rod.GetComponent<Collider>();
                if (hit != null) { if (Application.isPlaying) Destroy(hit); else DestroyImmediate(hit); }
                rod.transform.SetParent(holder.transform, false);
                // 원통은 세로(Y)로 길다. 가로로 눕힌다.
                rod.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                rod.transform.localScale = new Vector3(2.4f, 10f, 2.4f);
                var paint = rod.GetComponent<Renderer>();
                if (paint != null) paint.material.color = new Color(0.36f, 0.30f, 0.26f);
                holder.SetActive(false);
                pipeTemplate = holder.transform;
            }
            return pipeTemplate;
        }

        Transform ThrownPipe()
        {
            var t = Instantiate(PipeTemplate(), transform);
            t.gameObject.hideFlags = HideFlags.DontSave;
            t.gameObject.SetActive(true);
            return t;
        }

        /// <summary>구조물 던지기의 예고: 집어 든 뒤부터 손을 떠날 때까지 구조물이 보스의 왼손에 들려 있다.</summary>
        byte heldKind;
        void ShowHeldWreck(SkirmishState st)
        {
            bool telegraph = st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike;
            bool throwing = st.gruntIndex >= 0 && st.gruntStep != GruntStep.Dead && st.gruntAttack == GruntAttack.Throw && telegraph;
            if (!throwing) throwTotal = 0f; else throwTotal = Mathf.Max(throwTotal, st.gruntImpactIn);
            // 예고의 처음 삼분의 일은 몸을 숙여 집는 동안이다. 그 뒤부터 손에 들려 있다.
            bool held = throwing && throwTotal > 0.01f && 1f - st.gruntImpactIn / throwTotal >= 0.33f;
            // 쇳덩이와 파이프: 든 것이 바뀌면 다시 만든다.
            if (heldWreck != null && held && heldKind != st.gruntKind)
            {
                if (Application.isPlaying) Destroy(heldWreck.gameObject); else DestroyImmediate(heldWreck.gameObject);
                heldWreck = null;
            }
            if (heldWreck == null)
            {
                if (!held) return;
                heldKind = st.gruntKind;
                heldWreck = Instantiate(st.gruntKind == 1 ? PipeTemplate() : WreckTemplate(), transform);
                heldWreck.gameObject.hideFlags = HideFlags.DontSave;
                var animator = grunt != null ? grunt.GetComponentInChildren<Animator>(true) : null;
                bossLeftHand = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftHand) : null;
            }
            if (heldWreck.gameObject.activeSelf != held) heldWreck.gameObject.SetActive(held);
            if (!held) return;
            var at = bossLeftHand != null ? bossLeftHand.position : grunt.position + grunt.rotation * new Vector3(-9f, 30f, 6f);
            heldWreck.SetPositionAndRotation(at, grunt.rotation * Quaternion.Euler(20f, 15f, 0f));
        }

        // ── 보스의 왼팔 포: 조준선, 포탄의 빛줄기, 모으는 동안 달아오르는 포 ──
        LineRenderer aimLine;
        Material glowMaterial;
        Transform bossCannon;
        Renderer[] cannonRenderers;
        bool cannonLooked;
        float aimTotal;
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        static readonly Color ShellColor = new Color(1f, 0.62f, 0.25f, 1f), ChargedColor = new Color(0.55f, 1f, 0.6f, 1f);
        Material Glow() => glowMaterial != null ? glowMaterial : glowMaterial = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.HideAndDontSave };

        /// <summary>포탄은 모양 대신 날아가는 방향으로 늘어진 빛줄기로 그린다(불과 섬광은 SkirmishEffects가 얹는다).</summary>
        Transform Streak(ShellKind kind)
        {
            bool charged = kind != ShellKind.CannonShell;
            var line = new GameObject(charged ? "Charged shell" : "Cannon shell").AddComponent<LineRenderer>();
            line.gameObject.hideFlags = HideFlags.DontSave;
            line.transform.SetParent(transform, false);
            line.sharedMaterial = Glow();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.SetPosition(0, Vector3.zero);
            line.SetPosition(1, Vector3.back * (charged ? 26f : 16f));
            line.numCapVertices = 6;
            line.startWidth = charged ? 3.2f : 1.7f; line.endWidth = 0.1f;
            var color = charged ? ChargedColor : ShellColor;
            line.startColor = Color.Lerp(color, Color.white, 0.6f);
            line.endColor = new Color(color.r, color.g, color.b, 0f);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line.transform;
        }

        /// <summary>포구의 자리: 포 모델이 달려 있으면 그 끝, 없으면 규칙이 쓰는 어림 자리.</summary>
        Vector3 Muzzle(SkirmishState st) => bossMotion != null && bossMotion.CannonMuzzle.HasValue ? bossMotion.CannonMuzzle.Value : st.gruntMuzzle;

        void ShowCannon(SkirmishState st, SkirmishSettings s, float now)
        {
            bool present = st.gruntIndex >= 0 && st.gruntStep != GruntStep.Dead;
            bool telegraph = st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike;
            bool aiming = present && st.gruntAiming && telegraph && GruntDuel.IsShot(st.gruntAttack);
            bool charged = st.gruntAttack == GruntAttack.ChargedShot;
            bool locked = st.gruntStep == GruntStep.Strike;
            // 예고가 얼마나 지났나(0~1). 모아 쏘기는 이것으로 세 단계를 보여 준다.
            if (!aiming) aimTotal = 0f; else aimTotal = Mathf.Max(aimTotal, st.gruntImpactIn);
            float progress = aiming && aimTotal > 0.01f ? 1f - Mathf.Clamp01(st.gruntImpactIn / aimTotal) : 0f;
            int stage = !aiming || !charged ? 0 : Mathf.Min(3, 1 + Mathf.FloorToInt(progress * 3f));

            if (aimLine == null && aiming)
            {
                aimLine = new GameObject("Boss aim line").AddComponent<LineRenderer>();
                aimLine.gameObject.hideFlags = HideFlags.DontSave;
                aimLine.transform.SetParent(transform, false);
                aimLine.sharedMaterial = Glow();
                aimLine.useWorldSpace = true;
                aimLine.positionCount = 2;
                aimLine.numCapVertices = 4;
                aimLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (aimLine != null)
            {
                if (aimLine.gameObject.activeSelf != aiming) aimLine.gameObject.SetActive(aiming);
                if (aiming)
                {
                    var from = Muzzle(st);
                    var direction = (st.gruntAim - from).normalized;
                    // 멈춘 순간(곧 나간다)에는 희게 번쩍인다. 그 전에는 붉고, 닿을 때가 가까울수록 진해진다.
                    float pulse = 0.75f + 0.25f * Mathf.Sin(now * (charged ? 22f : 14f));
                    var color = locked ? new Color(1f, 0.95f, 0.85f, 1f) : new Color(1f, 0.12f, 0.06f, Mathf.Lerp(0.45f, 0.9f, progress) * pulse);
                    // 선은 겨눈 자리에서 끝난다. 조종석 가까이에서는 가늘고 흐리다(눈앞을 붉은 띠가 가로지르지 않게).
                    float width = (charged ? Mathf.Lerp(0.35f, 1.1f, progress) : 0.3f) * (locked ? 1.8f : 1f);
                    aimLine.startColor = color; aimLine.endColor = new Color(color.r, color.g, color.b, color.a * 0.25f);
                    aimLine.startWidth = width; aimLine.endWidth = width * 0.3f;
                    aimLine.SetPosition(0, from);
                    aimLine.SetPosition(1, st.gruntAim - direction * 2f);
                }
            }

            // 포의 빛: 겨누면 밝아지고, 모으는 동안 세 단계로 달아오른다.
            if (!cannonLooked && grunt != null)
            {
                cannonLooked = true;
                foreach (var t in grunt.GetComponentsInChildren<Transform>(true)) if (t.name == "Boss cannon") bossCannon = t;
                if (bossCannon != null) cannonRenderers = bossCannon.GetComponentsInChildren<Renderer>(true);
            }
            if (cannonRenderers != null)
            {
                float glow = !aiming ? 2.5f : !charged ? 4f : stage == 1 ? 4f : stage == 2 ? 7f : 11f;
                if (aiming && charged) glow *= 0.85f + 0.15f * Mathf.Sin(now * 30f);
                block ??= new MaterialPropertyBlock();
                foreach (var r in cannonRenderers)
                {
                    r.GetPropertyBlock(block);
                    block.SetColor(EmissionColorId, Color.white * glow);
                    r.SetPropertyBlock(block);
                }
            }
        }

        void ShowTracers(IReadOnlyList<SkirmishEvent> events, float now)
        {
            for (int i = 0; events != null && i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind == SkirmishEventKind.CannonShot && cannonTracer != null)
                {
                    // 눈앞에서 나가는 선이 화면을 가리지 않게 조종석 아래 포구에서 시작한다.
                    cannonTracer.SetPosition(0, e.From + Vector3.down * 3f);
                    cannonTracer.SetPosition(1, e.To);
                    cannonTracerUntil = now + tracerSeconds;
                }
                else if (e.Kind == SkirmishEventKind.MechGunShot && mechTracer != null)
                {
                    mechTracer.SetPosition(0, e.From);
                    mechTracer.SetPosition(1, e.To);
                    mechTracerUntil = now + tracerSeconds;
                }
            }
            if (cannonTracer != null) cannonTracer.enabled = now < cannonTracerUntil;
            if (mechTracer != null) mechTracer.enabled = now < mechTracerUntil;
        }
    }
}
