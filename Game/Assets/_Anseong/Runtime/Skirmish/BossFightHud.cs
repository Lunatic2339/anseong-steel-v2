using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 보스전 화면 표시. 조종사 전투에서는 SteelGlassHud가 네 장의 유리에 계기를 그린다.
    /// 유리 계기가 꺼져 있으면 기존 보스 머리 위 체력 표시, 상태판, 후퇴 준비등을 사용한다.
    /// 막을 쪽 기둥의 표시등은 일반 공격이면 주황색, 강공격이면 붉은색이다.
    /// P2(2인 기획 때)의 조준점·약점·헬기 경고도 아직 남아 있다(1인 게임에서는 안 나온다).
    /// 화면은 시작할 때 코드로 만든다. 얼굴에 붙어 따라오는 것은 없다(헤드셋).
    /// </summary>
    public class BossFightHud : MonoBehaviour
    {
        [SerializeField, Tooltip("XR Origin 루트(헤드셋일 때 여기에 붙여 자리에 고정한다).")] Transform rig;
        [SerializeField, Tooltip("머리(모니터 확인일 때는 머리에 붙인다).")] Transform head;
        [SerializeField, Tooltip("P1 조종석(원점 = 조종사 발밑). 헤드셋의 P1이면 화면 판을 여기에 붙인다: 로봇이 보스 쪽으로 몸을 돌리면 조종석과 같이 돈다. 비면 XR Origin에 붙인다.")] Transform cockpit;
        [SerializeField, Tooltip("조종석 왼쪽 기둥. 왼쪽을 막을 때 표시등이 켜진다.")] Renderer[] leftPost = new Renderer[0];
        [SerializeField, Tooltip("조종석 오른쪽 기둥.")] Renderer[] rightPost = new Renderer[0];
        [SerializeField, Tooltip("뒤로 빠지기 준비등 자리(조종석 앞 낮은 벽의 안쪽 면). 비면 등을 그리지 않는다.")] Transform dashMount;
        [SerializeField, Min(0.3f), Tooltip("헤드셋: 조종석에 붙일 때 눈앞 이 거리(m). 앞 유리(눈높이에서 약 1m) 바로 안쪽이라 표시가 유리에 비친 것처럼 보인다.")] float cockpitDistance = 0.95f;
        [SerializeField, Min(0.0001f), Tooltip("보스 머리 위 표시의 크기(거리 1m마다 캔버스 1칸의 m). 거리가 달라도 같은 각도로 보인다. 0.0006이면 체력 줄이 가로 약 20도.")] float bossTagSize = 0.0006f;
        [SerializeField, Tooltip("보스 머리 위 표시를 보스 키보다 이만큼(m) 위에 띄운다.")] float bossTagRaise = 3f;
        [SerializeField, Tooltip("한글이 나오는 OS 글꼴(앞에서부터 있는 것).")] string[] osFontNames = { "Malgun Gothic", "맑은 고딕", "Arial" };
        [SerializeField, Min(0.5f), Tooltip("헤드셋: 눈앞 이 거리에 띄운다(m).")] float distance = 2.5f;
        [SerializeField, Range(0.2f, 1f), Tooltip("전체 비침(1 = 불투명).")] float opacity = 0.85f;
        [SerializeField, Range(0.1f, 1f), Tooltip("보스 체력 줄이 평소에 흐린 정도. 값이 바뀌면 잠깐 밝아진다.")] float idleAlpha = 0.7f;
        [SerializeField, Min(0f), Tooltip("막이 바뀔 때 보스 체력 줄이 희게 번쩍이고 막 숫자가 커졌다 돌아오는 시간(초).")] float actFlashSeconds = 1.2f;
        [SerializeField, Min(0f), Tooltip("값이 바뀐 뒤 밝게 남아 있는 시간(초).")] float brightSeconds = 1.5f;
        [SerializeField, Min(0f), Tooltip("깎인 만큼이 밝게 남아 있는 시간(초).")] float ghostHold = 0.5f;
        [SerializeField, Min(0.1f), Tooltip("남아 있던 부분이 줄어드는 빠르기(1초에 줄 전체의 몇 배).")] float ghostSpeed = 1.2f;
        [SerializeField, Tooltip("보스 체력 줄의 높이(캔버스 칸, 1칸은 약 0.057도). P1은 아래로, P2는 위로 이만큼.")] float bossBarOffset = 300f;
        [SerializeField, Tooltip("P1 자막의 높이(캔버스 칸, 아래가 음수, 300칸이 약 17도). P2는 보스 체력 줄 위.")] float subtitleY = -300f;
        [SerializeField, Tooltip("로봇 내구도가 이 비율 아래면 상태판이 노란색.")] float warnBelow = 0.6f;
        [SerializeField, Tooltip("로봇 내구도가 이 비율 아래면 상태판이 붉게 깜빡인다.")] float dangerBelow = 0.3f;
        [SerializeField, Min(0f), Tooltip("맞은 부위가 번쩍이는 시간(초).")] float flashSeconds = 0.3f;
        [SerializeField, Min(0f), Tooltip("잃은 방패와 검이 붉게 남아 있다가 꺼지는 시간(초).")] float gearOffSeconds = 1.5f;
        [SerializeField, Min(0f), Tooltip("맞았을 때 화면 표시가 흔들리는 폭(캔버스 칸). 시야는 흔들지 않는다.")] float shake = 10f;
        [SerializeField, Range(15f, 60f), Tooltip("헤드셋: 시선에서 이 각도(°) 안에 있으면 보이는 것으로 친다. 밖이면 보스 쪽 화살표를 띄운다.")] float seenAngle = 40f;
        [SerializeField] Color redColor = new Color(0.86f, 0.12f, 0.08f);
        [SerializeField] Color yellowColor = new Color(1f, 0.8f, 0.15f);
        [SerializeField] Color greenColor = new Color(0.3f, 0.95f, 0.45f);
        [SerializeField] Color whiteColor = new Color(0.92f, 0.9f, 0.84f);
        [SerializeField] Color ghostColor = new Color(1f, 0.82f, 0.6f);
        [SerializeField] Color backColor = new Color(0f, 0f, 0f, 0.55f);

        // 캔버스는 1600×900 칸. 1m 앞에서 가로 1.6m로 보이게 줄여 쓴다. 가운데에서 300칸이 약 17도.
        const float Width = 1600f, Height = 900f, BossWidth = 600f;

        enum Part { Head, Body, LeftArm, RightArm, Legs }

        RectTransform canvas, root, reticle, weak;
        CanvasGroup group, bossAlpha;
        Image bossFill, bossGhost, openFill, postureFill, heatRing, scanRing, shakeRing, weakRing;
        Image[] shots;
        readonly List<Image>[] partLines = new List<Image>[5];
        readonly Image[] partFlash = new Image[5];
        readonly float[] flash = new float[5];
        GameObject bossGroup, statusPanel;
        Text message, subtitle, actLabel;
        Image subtitleBack, bossFlash;
        readonly Image[] actMarks = new Image[3];
        float actFlash;
        Sprite white, ringSprite;
        float ghost = 1f, ghostWait, maxHp, lastFraction = 1f, bright, openMax, lastHull = -1f, shakeLeft, subtitleLeft;
        int epoch = -1;
        SkirmishSeat placedSeat;
        bool placed, placedVr;

        /// <summary>P2가 겨누는 방향(월드). 조준점을 여기에 그린다.</summary>
        public Vector3 Aim { get; set; }

        public void Bind(Transform rigRoot, Transform headTransform) { rig = rigRoot; head = headTransform; }

        /// <summary>장면을 만드는 메뉴가 P1 조종석과 그 부품을 넘긴다(화면 판, 기둥 빛줄, 빠지기 준비등).</summary>
        public void BindCockpit(Transform cockpitRoot, Renderer[] left, Renderer[] right, Transform dashLampMount)
        {
            cockpit = cockpitRoot; leftPost = left ?? new Renderer[0]; rightPost = right ?? new Renderer[0]; dashMount = dashLampMount;
        }

        RectTransform bossTag;
        [SerializeField, Tooltip("조종사 전투 중 유리창에 A안 계기를 표시한다.")] bool glassInstruments = true;
        internal bool UsesGlass => glassInstruments && cockpit;
        SteelGlassHud glass;
        bool glassUnavailable;

        void OnDestroy() => glass?.Dispose();
        CanvasGroup tagGroup;
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        static readonly Color GuardAmber = new Color(1.5f, 0.39f, 0.015f);
        static readonly Color GuardRed = new Color(1.65f, 0.025f, 0.002f);
        MaterialPropertyBlock postProperties;
        Color? leftGlow, rightGlow;
        Image[] dashLamps;
        float dashFlash;
        bool dashWasReady = true;
        static readonly Color LampCyan = new Color(0.35f, 0.9f, 1f);

        // 원래 발광 맵의 가느다란 LED만 쓴다. 좌우가 공유하는 재질과 장갑판의 바탕색은 그대로 둔다.
        void PostGlow(ref Color? previous, Renderer[] post, Color? color)
        {
            if (previous == color || post == null) return;
            previous = color;
            postProperties ??= new MaterialPropertyBlock();
            foreach (var r in post)
            {
                if (r == null || r.sharedMaterial == null || !r.sharedMaterial.HasProperty(EmissionColor)) continue;
                r.GetPropertyBlock(postProperties);
                postProperties.SetColor(EmissionColor, color ?? r.sharedMaterial.GetColor(EmissionColor));
                r.SetPropertyBlock(postProperties);
            }
        }

        void OnDisable()
        {
            glass?.Hide();
            PostGlow(ref leftGlow, leftPost, null);
            PostGlow(ref rightGlow, rightPost, null);
        }

        /// <summary>사령관 대사 한 줄을 두 사람 모두에게 띄운다.</summary>
        public void Say(string line, float seconds = 3f) { pendingLine = line; subtitleLeft = seconds; }
        string pendingLine = "";
        bool saidGuard, saidOpen, saidDrone, saidBroken;
        int saidAttacks;    // 처음 나올 때 대사를 한 특별한 공격(비트)
        GameObject stepArrows, heliWarn;
        int saidAct;
        readonly List<Image> shieldLines = new List<Image>(), swordLines = new List<Image>();
        bool gearLost;
        float gearOffIn;
        // 마무리: 지금 할 일을 크게 띄운다.
        GameObject prompt, promptBar, promptLamps;
        Text promptText, promptSub;
        Image calibrationBack, messageBack;
        Image promptFill, lampMech, lampGunner;
        Text lampMechName, lampGunnerName, resultMechName, resultGunnerName, resultGrade, resultGradeName, resultNotice;
        string titleNote = "";
        FinaleStep saidFinale;
        // 결과 화면.
        [SerializeField, Min(0f), Tooltip("싸움이 끝난 뒤 결과 화면이 뜰 때까지의 정적(초).")] float resultDelay = 3f;
        [SerializeField, Tooltip("결과 화면 맨 아래의 출처 한 줄.")] string credit = "보스 모델: OSCAR CREATIVO (Sketchfab, CC BY-NC 4.0)";
        [SerializeField, Min(0f), Tooltip("결과가 뜬 뒤 이만큼 지나면 '헤드셋을 벗어 주세요'를 같이 띄운다(초).")] float resultNoticeAfter = 6f;
        // 앞 장면: 등장 영상 동안의 어둠과 영상이 뜰 자리.
        Image curtain;
        GameObject entranceCard;
        float dark;
        SceneStage saidStage;
        bool saidBounce, saidBack, saidOverran, helped, saidShake, saidCover;
        RectTransform droneArrow;
        bool saidFast, saidDown;
        GameObject result;
        Text resultTitle, resultTime, resultMech, resultGunner;
        float resultWait;

        /// <summary>1막에서 이미 일어나는 일에 붙는 사령관 대사(기획안 대사 표 1-1, 3-1, 3-2). 상태만 보고 띄우므로 두 PC에서 같이 나온다.</summary>
        /// <summary>1인 게임이다(헬기와 P2가 없다). P2에게 하는 말을 하지 않는다.</summary>
        bool single, exhibition;
        int hitsAtBreak;
        string DemoCue(SkirmishState st, bool useGlass)
        {
            if (st.stage != SceneStage.Fight || st.finale != FinaleStep.None || st.gruntIndex < 0) return "";
            if (st.bossDriven) return "";
            if (st.gruntStep == GruntStep.Stagger)
            {
                // 첫 성공까지만 조작을 붙인다. 검이 부러진 뒤에는 같은 오른손으로 한 번 더 알려 준다.
                if (st.statHits == (st.swordBroken ? hitsAtBreak : 0))
                    return st.swordBroken
                        ? (Headset ? "그립을 놓고 칠 손의 트리거를 쥐며 펀치!" : "왼손 F  ·  오른손 왼쪽 클릭")
                        : (Headset ? "오른손 트리거를 쥐고 베어라!" : "왼쪽 클릭으로 베어라!");
                if (useGlass && st.gruntTimer > 0f) return ""; // 유리창의 '반격' 표시로 충분하다.
                return st.swordBroken ? "지금! 어느 손이든 펀치!" : "지금! 오른팔로 베어라";
            }
            bool teachBlock = st.statBlocks == 0;
            string block = teachBlock ? (Headset ? "왼손 옆 그립을 쥐고 막아라" : "Q나 E로 막아라") : "왼팔로 막아라";
            if (st.shells.Exists(x => x.kind == ShellKind.CannonShell || x.kind == ShellKind.ChargedShell
                || x.kind == ShellKind.Pipe || x.kind == ShellKind.Wreck || x.kind == ShellKind.Shockwave))
                return block;
            if (st.pursuit != 0 && Vector3.Distance(st.mech, st.gruntPosition) > 28f && st.gruntStep != GruntStep.Rise && st.gruntStep != GruntStep.Hold && st.gruntStep != GruntStep.Strike)
                return Headset ? "추격하려면 왼손 스틱 앞으로" : "추격하려면 W";
            if (st.gruntStep != GruntStep.Rise && st.gruntStep != GruntStep.Hold && st.gruntStep != GruntStep.Strike) return "";
            bool directional = GruntDuel.DirectionalCut(st.gruntAttack);
            if (useGlass && !teachBlock && st.guarding && (!directional || st.guardSide == st.gruntSide)) return "";
            if (!directional) return block;
            if (teachBlock && !Headset)
                return st.gruntSide == Anseong.Pilot.PilotSide.Left ? "Q로 왼쪽을 막아라" : "E로 오른쪽을 막아라";
            if (teachBlock)
                return st.gruntSide == Anseong.Pilot.PilotSide.Left ? "왼손 그립을 쥐고 왼쪽으로" : "왼손 그립을 쥐고 오른쪽으로";
            if (st.gruntAttack == GruntAttack.Slam && st.gruntSide == Anseong.Pilot.PilotSide.Right) return "방패를 오른쪽 위로";
            if (st.gruntAttack == GruntAttack.Backhand && st.gruntSide == Anseong.Pilot.PilotSide.Right) return "방패를 오른쪽 아래로";
            return st.gruntSide == Anseong.Pilot.PilotSide.Left ? "방패를 왼쪽으로" : "방패를 오른쪽으로";
        }
        /// <summary>1인 게임의 마무리에서 로봇이 보스에게 닿을 만큼 다가가 있다.</summary>
        bool finaleNear = true;

        void Lines(SkirmishState st, bool useGlass)
        {
            if (st.phase != SkirmishPhase.Fighting) return;
            if (exhibition)
            {
                // 한 번에 한 동작만. 준비와 마무리는 각 장면의 큰 안내를 쓴다.
                if (st.finale != FinaleStep.None)
                {
                    subtitleLeft = 0f;
                    return;
                }
                if (st.swordBroken && !saidBroken) hitsAtBreak = st.statHits;
                string cue = DemoCue(st, useGlass);
                if (cue.Length > 0) Say(cue, 0.25f);
                else if (st.stage == SceneStage.Entrance && saidStage != st.stage) Say("전방에 적 기체 출현!", 2f);
                else if (st.swordBroken && !saidBroken) Say(Headset ? "검 파손  /  양손 트리거로 펀치" : "검 파손  /  F와 왼쪽 클릭으로 펀치", 2f);
                saidStage = st.stage;
                saidBroken = st.swordBroken;
                return;
            }
            if (!saidGuard && st.gruntIndex >= 0 && st.gruntStep == GruntStep.Rise)
            { saidGuard = true; Say(st.gruntAttack == GruntAttack.Slam ? "내려친다! 방패를 머리 위로!" : "칼이 오는 쪽으로 방패를 들어라!"); }
            if (!saidOpen && st.gruntIndex >= 0 && st.gruntStep == GruntStep.Stagger)
            { saidOpen = true; Say(st.swordBroken ? "열렸다. 오른 주먹으로 쳐라!" : single ? "열렸다. 지금 베어라!" : "열렸다. 지원, 지금이다! 기체, 베어라!"); }
            if (!single && !saidDrone)
                foreach (var shell in st.shells)
                    if (shell.kind == ShellKind.BigShell) { saidDrone = true; Say("동쪽에서 자폭 드론. 지원, 쏴서 떨어뜨려라."); break; }
            // 막이 바뀔 때(대사 표 3-12, 3-13). 체력 줄도 같이 밝힌다.
            if (st.act != saidAct)
            {
                if (st.act > saidAct) { bright = brightSeconds + actFlashSeconds; actFlash = actFlashSeconds; }
                if (st.act == 1 && saidAct == 0 && !single) Say("지원, 보스를 스캔해라. 약점이 뜨면 강한 탄을 꽂아라. 기체, 그동안 드론을 막아 줘라.", 4f);
                saidAct = st.act;
            }
            // 둘이 주고받은 것은 둘 다 알게 한다.
            if (st.gruntShake >= 1f && !saidShake) Say("지원이 흔들었다! 기체, 지금 막으면 크게 열린다!", 2.5f);
            // 보스가 포를 가리는 동안(막는 자세가 길게 이어진다)에는 P1 쪽이 빈다.
            bool covering = st.gruntStep == GruntStep.Idle && st.gruntBlock > 1f;
            if (covering && !saidCover) Say("포를 가린다. 기체, 지금 쳐라! 두 배로 흔들린다!", 2.5f);
            saidCover = covering;
            saidShake = st.gruntShake >= 1f;
            // 특별한 공격이 처음 나올 때 답을 말해 준다(대사 표 3-3 ~ 3-7).
            bool special = st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike;
            if (st.gruntIndex >= 0 && special && st.gruntAttack > GruntAttack.Swing && (saidAttacks & (1 << (int)st.gruntAttack)) == 0)
            {
                saidAttacks |= 1 << (int)st.gruntAttack;
                switch (st.gruntAttack)
                {
                    case GruntAttack.Feint: Say(single ? "속임수다. 드는 쪽을 믿지 마라. 칼이 넘어가는 쪽을 막아라!" : "속임수다. 앞에서는 안 보인다. 지원, 등 뒤의 불이다. 붉으면 왼쪽, 희면 오른쪽!", 4f); break;
                    case GruntAttack.Kick: Say("발이 온다. 어느 쪽이든 막아라!", 3f); break;
                    case GruntAttack.Sweep: Say("크게 쓸어 온다. 막아도 들어온다. 뒤로 빠져라!", 4f); break;
                    case GruntAttack.JumpSlam: Say("뛴다. 서 있던 자리를 벗어나라!", 4f); break;
                    case GruntAttack.Slide: Say(st.gruntSide == Anseong.Pilot.PilotSide.Left ? "쫓아 들어온다. 왼쪽으로 막아라!" : "쫓아 들어온다. 오른쪽으로 막아라!", 4f); break;
                    case GruntAttack.Shot: Say("포를 겨눈다. 방패를 들어라. 계속 걸으면 빗나간다!", 4f); break;
                    case GruntAttack.ChargedShot: Say("모아 쏜다. 닿는 순간에 방패를 들어 되돌려 보내라!", 4f); break;
                    case GruntAttack.AimHeli: Say("지원이 노려진다. 기체, 오른쪽으로 막아 줘라!", 4f); break;
                    case GruntAttack.CallSwarm: Say("드론을 부른다. 넷이다!", 4f); break;
                    case GruntAttack.BigSlam: Say(single ? "큰 게 온다. 미리 막지 마라. 떨어지는 순간에 막아라!" : "큰 게 온다. 지원, 등 뒤의 불 셋이다. 세어 줘라!", 4f); break;
                    case GruntAttack.Thrust: Say(single ? "저건 못 막는다. 옆으로 비켜라!" : "저건 못 막는다. 기체, 옆으로 비켜라!", 4f); break;
                    case GruntAttack.Quake: Say("발을 구른다. 땅을 타고 온다. 걸어도 못 피한다. 방패를 들어 버텨라!", 4f); break;
                    case GruntAttack.Throw: Say("구조물을 던진다. 떨어지는 자리에서 벗어나라. 가까이 오면 쳐서 떨어뜨려도 된다!", 5f); break;
                    case GruntAttack.Rush: Say("돌진이다! 옆으로 걸어라. 화살표가 뜨면 쳐낼 수 없다!", 5f); break;
                    case GruntAttack.Backhand: Say("반대쪽에서 온다! 방패를 낮춰라!", 2f); break;
                }
            }
            // 앞 장면의 대사(대사 표 0-1 ~ 2-1)와 끝의 대사(4-1).
            if (st.stage != saidStage)
            {
                if (!exhibition && st.stage == SceneStage.Setup) Say("안성제철 비상 방어. 고로는 넘겨줄 수 없다. 여기서 막는다.", 4f);
                else if (st.stage == SceneStage.Entrance) Say("정면, 큰 놈이다. 적 기체다.", 4f);
                saidStage = st.stage;
            }
            if (!exhibition && st.stage == SceneStage.Setup && subtitleLeft <= 0f && st.stageTimer > 4f && st.stageTimer < 4.5f)
                Say(single ? "방패를 들어 봐라. 왼쪽, 오른쪽. 검을 휘둘러 봐라." : "지원, 떠올라라. 자리에 닿으면 포를 잡아라. 기체, 방패를 들어 봐라. 왼쪽, 오른쪽. 검을 휘둘러 봐라.", 6f);
            if (!saidFast && st.stage == SceneStage.Drones)
                foreach (var shell in st.shells)
                    if (shell.kind == ShellKind.BigShell && shell.velocity.magnitude > 24f)
                    { saidFast = true; Say(single ? "빠른 놈이 온다. 그쪽으로 막아라." : "하나 샜다. 지원, 어느 쪽인지 말해 줘라. 기체, 그쪽으로 막아라.", 4f); break; }
            // 포가 처음 튕겼을 때(2-2), 돌진을 처음 피했을 때(3-8).
            if (st.cannonBounced && !saidBounce && st.act == 0) Say("포가 튕긴다. 열릴 때까지 기다려라.");
            saidBounce = st.cannonBounced;
            bool back = st.gruntIndex >= 0 && st.gruntAttack == GruntAttack.Thrust && st.gruntStep == GruntStep.Stagger;
            if (back && !saidBack) { saidBack = true; Say(st.swordBroken ? "등을 보였다. 주먹으로 쳐라!" : single ? "등을 보였다. 지금 베어라!" : "등을 보였다. 지금 쏴라!"); }
            bool rushOpening = st.gruntIndex >= 0 && st.gruntAttack == GruntAttack.Rush && st.gruntStep == GruntStep.Stagger;
            if (rushOpening && !saidOverran) { saidOverran = true; Say(st.swordBroken ? "붙어서 오른 주먹으로 쳐라!" : "붙어서 베어라!"); }
            // 말이 안 통할 때(5-1 ~ 5-4): 같은 특별한 공격을 두 번 연속 놓쳤으면 이번에는 사령관이 답을 말한다. 예고 한 번에 한 번만.
            bool winding = st.gruntIndex >= 0 && (st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike);
            if (!winding) helped = false;
            else if (!helped)
            {
                if (st.gruntAttack == GruntAttack.Feint && st.missFeint >= 2 && st.gruntStep != GruntStep.Rise)
                { helped = true; Say(st.gruntSide == Anseong.Pilot.PilotSide.Left ? "왼쪽이다, 막아!" : "오른쪽이다, 막아!", 2f); }
                else if (st.gruntAttack == GruntAttack.BigSlam && st.missBig >= 2 && st.gruntImpactIn > 0f && st.gruntImpactIn <= 0.6f)
                { helped = true; Say("지금 막아!", 1.5f); }
                else if (st.gruntAttack == GruntAttack.Thrust && st.missThrust >= 2 && st.gruntStep != GruntStep.Rise)
                { helped = true; Say("비켜!", 2f); }
                else if (st.gruntAttack == GruntAttack.Rush && st.missThrust >= 2 && st.gruntStep != GruntStep.Rise)
                { helped = true; Say("옆으로 걸어, 지금!", 2f); }
            }
            // 마무리의 대사.
            if (st.finale != saidFinale)
            {
                if (st.finale == FinaleStep.Raise) Say("거의 다 왔다. 마지막이다. 맞춰 막아라!", 4f);
                else if (st.finale == FinaleStep.Open) Say(single ? "받아 냈다! 가슴을 쳐라!" : "받아 냈다! 지원, 가슴을 쏴라!", 3f);
                else if (st.finale == FinaleStep.Together) Say(single ? "가슴이 터졌다. 지금이다, 꽂아라!" : "가슴이 터졌다. 지금이다, 같이 꽂아라!", 4f);
                else if (st.finale == FinaleStep.Blow) Say("들어갔다!", 3f);
                saidFinale = st.finale;
            }
            if (st.swordBroken && !saidBroken) Say(st.shieldBroken ? "검과 방패가 나갔다. 주먹으로 끝내라!" : "검이 부러졌다! 방패로 쳐내고 오른 주먹으로 쳐라!", 4f);
            saidBroken = st.swordBroken;
        }

        Image Box(string name, Transform parent, Vector2 position, Vector2 size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            var rect = (RectTransform)go.transform;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return image;
        }

        RectTransform Group(string name, Transform parent, Vector2 position)
        {
            var rect = new GameObject(name).AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        /// <summary>네 변만 있는 네모(선 그림).</summary>
        void Frame(List<Image> into, string name, Transform parent, Vector2 center, Vector2 size, float line)
        {
            into.Add(Box(name + " top", parent, center + new Vector2(0f, size.y * 0.5f), new Vector2(size.x + line, line), whiteColor));
            into.Add(Box(name + " bottom", parent, center - new Vector2(0f, size.y * 0.5f), new Vector2(size.x + line, line), whiteColor));
            into.Add(Box(name + " left", parent, center - new Vector2(size.x * 0.5f, 0f), new Vector2(line, size.y), whiteColor));
            into.Add(Box(name + " right", parent, center + new Vector2(size.x * 0.5f, 0f), new Vector2(line, size.y), whiteColor));
        }

        /// <summary>왼쪽 끝에서 차오르는 줄. 뒷판, (있으면) 밝은 잔상, 채움 순서로 겹친다.</summary>
        Image Bar(string name, Transform parent, Vector2 leftCenter, Vector2 size, Color color, out Image ghostImage, bool withGhost, bool withBack = true)
        {
            var center = leftCenter + new Vector2(size.x * 0.5f, 0f);
            if (withBack) Box(name + " back", parent, center, size + new Vector2(4f, 4f), backColor);
            ghostImage = withGhost ? Fill(Box(name + " ghost", parent, center, size, ghostColor)) : null;
            return Fill(Box(name, parent, center, size, color));
        }

        Image Fill(Image image)
        {
            // 채움 방식은 스프라이트가 있어야 먹는다. 흰 1칸짜리를 쓴다.
            image.sprite = white;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = (int)Image.OriginHorizontal.Left;
            return image;
        }

        Image Ring(string name, Transform parent, float size, Sprite sprite, Color color)
        {
            var image = Box(name, parent, Vector2.zero, new Vector2(size, size), color);
            image.sprite = sprite;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Radial360;
            image.fillOrigin = (int)Image.Origin360.Top;
            image.fillClockwise = true;
            return image;
        }

        static Sprite MakeRing(int size, float inner, float outer)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Ring", hideFlags = HideFlags.DontSave };
            float half = size * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = Mathf.Sqrt((x + 0.5f - half) * (x + 0.5f - half) + (y + 0.5f - half) * (y + 0.5f - half)) / half;
                float a = Mathf.Clamp01((r - inner) * half * 0.5f) * Mathf.Clamp01((outer - r) * half * 0.5f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, a);
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        void Build()
        {
            var go = new GameObject("Boss fight HUD");
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            canvas = (RectTransform)go.transform;
            canvas.sizeDelta = new Vector2(Width, Height);
            group = go.AddComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = false;
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { name = "White", hideFlags = HideFlags.DontSave };
            texture.SetPixel(0, 0, Color.white);
            texture.Apply();
            white = Sprite.Create(texture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 100f);
            ringSprite = MakeRing(256, 0.84f, 0.98f);
            var font = Font.CreateDynamicFontFromOSFont(osFontNames, 28);
            // 맞았을 때는 이 묶음만 흔든다.
            root = Group("Root", canvas, Vector2.zero);
            // 맨 뒤에 깔리는 어둠(등장 영상 동안). 판이 눈앞에 있어서 시야를 거의 다 덮는다. 조종석 틀은 그 앞에 남는다.
            curtain = Box("Curtain", root, Vector2.zero, new Vector2(60000f, 60000f), Color.black);
            curtain.enabled = false;

            // 보스 체력: 길고 얇은 붉은 줄, 막이 넘어가는 체력 자리에 가는 눈금(막이 둘이면 40% 하나), 줄 위 왼쪽에 작은 글씨. 밑에 때릴 틈의 초록 줄.
            // 눈금 자리는 장면 수치(막의 체력)에서 온다. Show에서 놓는다.
            // 이 묶음은 보스 머리 위에 뜨는 따로 된 판에 있다(Show가 보스 위에 놓고 눈 쪽으로 돌린다).
            var tagObject = new GameObject("Boss tag (보스 머리 위)");
            tagObject.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            bossTag = (RectTransform)tagObject.transform;
            bossTag.sizeDelta = new Vector2(BossWidth + 200f, 160f);
            tagGroup = tagObject.AddComponent<CanvasGroup>();
            tagGroup.interactable = tagGroup.blocksRaycasts = false;
            var bossRect = Group("Boss", bossTag, Vector2.zero);
            bossGroup = bossRect.gameObject;
            bossAlpha = bossGroup.AddComponent<CanvasGroup>();
            var bossLeft = new Vector2(-BossWidth * 0.5f, 0f);
            // 보스 머리 위에서 멀리 보이므로 줄과 글씨를 굵게 한다(bossTagSize 0.0006이면 줄 높이·글씨 약 1.2도).
            bossFill = Bar("Boss hp", bossRect, bossLeft, new Vector2(BossWidth, 34f), redColor, out bossGhost, true);
            for (int i = 0; i < actMarks.Length; i++)
            {
                actMarks[i] = Box("Act mark", bossRect, bossLeft, new Vector2(6f, 54f), whiteColor);
                actMarks[i].enabled = false;
            }
            // 막이 바뀌는 순간 줄 전체가 희게 번쩍인다.
            bossFlash = Box("Boss flash", bossRect, Vector2.zero, new Vector2(BossWidth + 12f, 46f), Color.white);
            bossFlash.enabled = false;
            var label = Label("Boss name", bossRect, bossLeft + new Vector2(150f, 52f), new Vector2(300f, 48f), font, 36, TextAnchor.MiddleLeft);
            label.text = "적 기체";
            // 지금 몇째 막인지(Ⅰ Ⅱ). 줄의 오른쪽 끝 위. 막이 바뀌면 커졌다가 돌아온다.
            actLabel = Label("Boss act", bossRect, new Vector2(BossWidth * 0.5f - 20f, 54f), new Vector2(90f, 54f), font, 40, TextAnchor.MiddleCenter);
            actLabel.text = "Ⅰ";
            openFill = Bar("Open", bossRect, bossLeft + new Vector2(0f, -32f), new Vector2(BossWidth, 12f), greenColor, out _, false, false);
            // 보스의 자세가 얼마나 흔들렸는지(틈 밖에서 몰아칠 때 차오른다). 다 차면 자세가 무너져 초록 줄(틈)로 바뀐다.
            postureFill = Bar("Posture", bossRect, bossLeft + new Vector2(0f, -32f), new Vector2(BossWidth, 12f), whiteColor, out _, false, false);
            // 보스의 대검이나 팔이 머리 위로 올라와도 가리지 않게 맨 앞에 그린다.
            var onTop = new Material(Canvas.GetDefaultCanvasMaterial()) { name = "Boss tag on top" };
            onTop.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            foreach (var graphic in bossTag.GetComponentsInChildren<Graphic>(true)) graphic.material = onTop;

            // P1: 막을 쪽은 조종석 기둥의 빛줄로 알린다(Show). 찌르며 돌진은 막을 수 없으니 양쪽 기둥이 노랗고, 옆으로 비키라는 화살표.
            var arrows = Group("Step arrows", root, Vector2.zero);
            stepArrows = arrows.gameObject;
            foreach (int sign in new[] { -1, 1 })
            {
                var arrow = Label(sign < 0 ? "Step left" : "Step right", arrows, new Vector2(sign * 540f, 0f), new Vector2(90f, 90f), font, 60, TextAnchor.MiddleCenter);
                arrow.text = sign < 0 ? "◀" : "▶";
                arrow.color = yellowColor;
            }

            // P2: 헬기가 노려질 때. 가장자리가 붉어지고 아래 화살표(숙여라).
            var warn = Group("Heli warning", root, Vector2.zero);
            heliWarn = warn.gameObject;
            // P2: 자폭 드론이 시야 밖에 있으면 오는 쪽을 가리키는 화살표.
            var drone = Label("Drone arrow", root, Vector2.zero, new Vector2(120f, 120f), font, 84, TextAnchor.MiddleCenter);
            drone.text = "▲";
            drone.color = redColor;
            droneArrow = drone.rectTransform;
            droneArrow.gameObject.SetActive(false);
            var warnLines = new List<Image>();
            Frame(warnLines, "Heli edge", warn, Vector2.zero, new Vector2(1180f, 640f), 8f);
            foreach (var line in warnLines) line.color = redColor;
            var down = Label("Duck", warn, new Vector2(0f, -110f), new Vector2(90f, 90f), font, 60, TextAnchor.MiddleCenter);
            down.text = "▼";
            down.color = redColor;

            // P1: 조종석 왼쪽 아래의 로봇 상태판. 뒤에서 본 선 그림이라 왼팔(방패)이 왼쪽이다.
            // 앞 유리의 왼쪽 아래 구석(약 32도 왼쪽, 22도 아래).
            var panel = Group("Robot status", root, new Vector2(-600f, -390f));
            statusPanel = panel.gameObject;
            Box("Panel back", panel, Vector2.zero, new Vector2(170f, 200f), backColor);
            var border = new List<Image>();
            Frame(border, "Panel", panel, Vector2.zero, new Vector2(170f, 200f), 2f);
            foreach (var line in border) line.color = new Color(whiteColor.r, whiteColor.g, whiteColor.b, 0.35f);
            for (int i = 0; i < partLines.Length; i++) partLines[i] = new List<Image>();
            void Piece(Part part, Vector2 center, Vector2 size, bool flashHere = true)
            {
                if (flashHere && partFlash[(int)part] == null)
                {
                    partFlash[(int)part] = Box(part + " flash", panel, center, size, ghostColor);
                    partFlash[(int)part].enabled = false;
                }
                Frame(partLines[(int)part], part.ToString(), panel, center, size, 3f);
            }
            Piece(Part.Head, new Vector2(0f, 72f), new Vector2(24f, 22f));
            Piece(Part.Body, new Vector2(0f, 30f), new Vector2(46f, 52f));
            Piece(Part.LeftArm, new Vector2(-37f, 30f), new Vector2(14f, 52f));
            int before = partLines[(int)Part.LeftArm].Count;
            Piece(Part.LeftArm, new Vector2(-58f, 22f), new Vector2(12f, 66f), false);   // 방패
            shieldLines.AddRange(partLines[(int)Part.LeftArm].GetRange(before, partLines[(int)Part.LeftArm].Count - before));
            Piece(Part.RightArm, new Vector2(37f, 30f), new Vector2(14f, 52f));
            swordLines.Add(Box("Sword", panel, new Vector2(56f, 48f), new Vector2(4f, 84f), whiteColor));   // 검
            partLines[(int)Part.RightArm].AddRange(swordLines);
            Piece(Part.Legs, new Vector2(-12f, -42f), new Vector2(16f, 76f));
            Piece(Part.Legs, new Vector2(12f, -42f), new Vector2(16f, 76f), false);

            // P2: 조준점. 가운데 점, 둘레 고리(과열), 바깥 고리(스캔), 옆 칸 셋(강한 탄).
            reticle = Group("Reticle", root, Vector2.zero);
            Box("Dot", reticle, Vector2.zero, new Vector2(5f, 5f), whiteColor);
            var heatBack = Ring("Heat back", reticle, 84f, ringSprite, new Color(whiteColor.r, whiteColor.g, whiteColor.b, 0.18f));
            heatBack.fillAmount = 1f;
            heatRing = Ring("Heat", reticle, 84f, ringSprite, whiteColor);
            scanRing = Ring("Scan", reticle, 128f, ringSprite, greenColor);
            // 보스가 대검을 든 동안 포를 맞히면 차오른다. 다 차면 예고가 흔들린 것이다.
            shakeRing = Ring("Shake", reticle, 106f, ringSprite, new Color(1f, 0.72f, 0.2f, 1f));
            shots = new Image[3];
            for (int i = 0; i < shots.Length; i++)
            {
                var at = new Vector2(66f + i * 20f, -38f);
                Box("Shot back " + i, reticle, at, new Vector2(16f, 16f), backColor);
                shots[i] = Box("Shot " + i, reticle, at, new Vector2(12f, 12f), whiteColor);
            }

            // P2: 약점. 마름모와 4초 동안 줄어드는 고리.
            weak = Group("Weak point", root, Vector2.zero);
            weakRing = Ring("Weak ring", weak, 96f, ringSprite, greenColor);
            var diamond = Group("Diamond", weak, Vector2.zero);
            diamond.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var diamondLines = new List<Image>();
            Frame(diamondLines, "Diamond", diamond, Vector2.zero, new Vector2(34f, 34f), 4f);
            foreach (var line in diamondLines) line.color = greenColor;

            // 자막: 밝은 바닥이나 하늘 위에서도 읽히게 글자 크기만 한 어두운 판을 깐다.
            subtitleBack = Box("Subtitle back", root, new Vector2(0f, subtitleY), new Vector2(100f, 52f), new Color(0f, 0f, 0f, 0.62f));
            subtitleBack.enabled = false;
            subtitle = Label("Subtitle", root, new Vector2(0f, subtitleY), new Vector2(1200f, 62f), font, exhibition ? 42 : 32, TextAnchor.MiddleCenter);
            var outline = subtitle.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.78f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            messageBack = Box("Pilot notice", root, new Vector2(0f, 150f), new Vector2(100f, 58f), new Color(0.02f, 0.03f, 0.04f, 0.8f));
            messageBack.enabled = false;
            message = Label("Message", root, new Vector2(0f, 150f), new Vector2(1100f, 60f), font, 30, TextAnchor.MiddleCenter);

            // 마무리의 지시: 큰 글씨 한 줄, 작은 글씨 한 줄, 차오르는 줄, "같이 끝내기"의 두 칸(기체, 지원).
            var promptRect = Group("Finale prompt", root, new Vector2(0f, 80f));
            prompt = promptRect.gameObject;
            calibrationBack = Box("Calibration", promptRect, new Vector2(0f, -24f), new Vector2(100f, 146f), new Color(0.02f, 0.03f, 0.04f, 0.82f));
            calibrationBack.enabled = false;
            promptText = Label("Finale text", promptRect, Vector2.zero, new Vector2(1200f, 70f), font, 48, TextAnchor.MiddleCenter);
            promptSub = Label("Finale sub", promptRect, new Vector2(0f, -52f), new Vector2(1200f, 52f), font, exhibition ? 36 : 26, TextAnchor.MiddleCenter);
            if (exhibition)
            {
                foreach (var text in new[] {promptText, promptSub})
                {
                    var edge = text.gameObject.AddComponent<Outline>();
                    edge.effectDistance = new Vector2(1.4f, -1.4f);
                    edge.effectColor = new Color(.045f, .036f, .025f, .9f);
                }
            }
            var barRect = Group("Finale bar", promptRect, new Vector2(0f, -92f));
            promptBar = barRect.gameObject;
            promptFill = Bar("Finale fill", barRect, new Vector2(-170f, 0f), new Vector2(340f, 12f), greenColor, out _, false);
            var lamps = Group("Finale lamps", promptRect, new Vector2(0f, -100f));
            promptLamps = lamps.gameObject;
            Box("Lamp P1 back", lamps, new Vector2(-70f, 0f), new Vector2(40f, 40f), backColor);
            lampMech = Box("Lamp P1", lamps, new Vector2(-70f, 0f), new Vector2(32f, 32f), whiteColor);
            lampMechName = Label("Lamp P1 name", lamps, new Vector2(-70f, -36f), new Vector2(120f, 30f), font, 20, TextAnchor.MiddleCenter);
            lampMechName.text = "기체";
            Box("Lamp P2 back", lamps, new Vector2(70f, 0f), new Vector2(40f, 40f), backColor);
            lampGunner = Box("Lamp P2", lamps, new Vector2(70f, 0f), new Vector2(32f, 32f), whiteColor);
            lampGunnerName = Label("Lamp P2 name", lamps, new Vector2(70f, -36f), new Vector2(120f, 30f), font, 20, TextAnchor.MiddleCenter);
            lampGunnerName.text = "지원";
            prompt.SetActive(false);

            // 등장 영상이 뜰 자리. 영상이 아직 없어서 틀과 안내만 있다.
            var card = Group("Entrance", root, new Vector2(0f, 40f));
            entranceCard = card.gameObject;
            Box("Entrance screen", card, Vector2.zero, new Vector2(1120f, 630f), new Color(0.03f, 0.03f, 0.04f, 1f));
            var screenLines = new List<Image>();
            Frame(screenLines, "Entrance frame", card, Vector2.zero, new Vector2(1120f, 630f), 3f);
            Label("Entrance text", card, new Vector2(0f, 20f), new Vector2(1000f, 60f), font, 40, TextAnchor.MiddleCenter).text = "적 기체 접근";
            var waitText = Label("Entrance sub", card, new Vector2(0f, -40f), new Vector2(1000f, 40f), font, 22, TextAnchor.MiddleCenter);
            waitText.text = "(보스 등장 영상이 들어갈 자리)";
            waitText.color = new Color(whiteColor.r, whiteColor.g, whiteColor.b, 0.5f);
            entranceCard.SetActive(false);
            card.SetSiblingIndex(1);

            // 결과 화면: 제목, 걸린 시간, 두 사람의 기록, 출처.
            var resultRect = Group("Result", root, Vector2.zero);
            result = resultRect.gameObject;
            // 싸움이 끝난 뒤라 가려도 된다. 읽히게 크게, 뒷판은 짙게.
            resultRect.localScale = Vector3.one * 1.35f;
            Box("Result back", resultRect, new Vector2(0f, 10f), new Vector2(900f, 440f), new Color(0f, 0f, 0f, 0.88f));
            resultTitle = Label("Result title", resultRect, new Vector2(0f, 170f), new Vector2(860f, 70f), font, 52, TextAnchor.MiddleCenter);
            resultTime = Label("Result time", resultRect, new Vector2(0f, 105f), new Vector2(860f, 40f), font, 28, TextAnchor.MiddleCenter);
            Box("Result line", resultRect, new Vector2(0f, 70f), new Vector2(800f, 2f), whiteColor);
            resultMechName = Label("Result P1 name", resultRect, new Vector2(-210f, 35f), new Vector2(380f, 36f), font, 26, TextAnchor.MiddleCenter);
            resultMechName.text = "기체 (P1)";
            resultGunnerName = Label("Result P2 name", resultRect, new Vector2(210f, 35f), new Vector2(380f, 36f), font, 26, TextAnchor.MiddleCenter);
            resultGunnerName.text = "지원 (P2)";
            // 1인 게임: 오른쪽 칸은 등급이다. 맨 아래에는 끝났다는 안내가 뜬다.
            resultGradeName = Label("Result grade name", resultRect, new Vector2(210f, 35f), new Vector2(380f, 36f), font, 26, TextAnchor.MiddleCenter);
            resultGradeName.text = "등급";
            resultGrade = Label("Result grade", resultRect, new Vector2(210f, -50f), new Vector2(380f, 130f), font, 110, TextAnchor.MiddleCenter);
            resultNotice = Label("Result notice", resultRect, new Vector2(0f, -140f), new Vector2(860f, 36f), font, 28, TextAnchor.MiddleCenter);
            resultNotice.text = "체험이 끝났습니다. 헤드셋을 벗어 주세요.";
            resultMech = Label("Result P1", resultRect, new Vector2(-210f, -55f), new Vector2(380f, 130f), font, 26, TextAnchor.MiddleCenter);
            resultGunner = Label("Result P2", resultRect, new Vector2(210f, -55f), new Vector2(380f, 130f), font, 26, TextAnchor.MiddleCenter);
            var creditText = Label("Result credit", resultRect, new Vector2(0f, -180f), new Vector2(860f, 30f), font, 22, TextAnchor.MiddleCenter);
            creditText.text = credit;
            creditText.color = new Color(whiteColor.r, whiteColor.g, whiteColor.b, 0.7f);
            result.SetActive(false);

            // 뒤로 빠지기 준비등: 조종석 앞 낮은 벽의 안쪽 면에 등 셋(1칸 = 1mm). 다 차면 청록, 다시 차는 동안은 하나씩 희게.
            if (dashMount != null)
            {
                var lampObject = new GameObject("Dash lamps");
                lampObject.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                var dashRect = (RectTransform)lampObject.transform;
                dashRect.SetParent(dashMount, false);
                // 등 하나 15cm × 4cm. 눈에서 약 1.7m라 하나가 약 5도다.
                dashRect.sizeDelta = new Vector2(560f, 100f);
                dashRect.localScale = Vector3.one * 0.001f;
                dashLamps = new Image[3];
                for (int i = 0; i < dashLamps.Length; i++)
                {
                    var at = new Vector2((i - 1) * 175f, 0f);
                    Box("Dash lamp back " + i, dashRect, at, new Vector2(164f, 52f), new Color(0f, 0f, 0f, 0.75f));
                    dashLamps[i] = Box("Dash lamp " + i, dashRect, at, new Vector2(150f, 38f), LampCyan);
                }
            }
        }

        /// <summary>싸움이 끝나면 정적 뒤에 결과를 띄운다(기획안 "결과 화면"). 두 사람의 기록을 둘 다 보여 주고 자기 쪽을 밝게 한다.</summary>
        void Result(SkirmishState st, bool mech, float dt)
        {
            bool over = st.phase == SkirmishPhase.Cleared || st.phase == SkirmishPhase.Failed;
            resultWait = over ? resultWait + dt : 0f;
            bool on = over && resultWait >= resultDelay;
            Active(result, on);
            if (!on) return;
            // P2의 헬기에서는 아래쪽이 기수와 계기판에 가려서 위로 올린다.
            ((RectTransform)result.transform).anchoredPosition = new Vector2(0f, mech ? 0f : 250f);
            bool won = st.phase == SkirmishPhase.Cleared;
            resultTitle.text = won ? "적 기체 격파" : "고로를 지키지 못했다";
            resultTitle.color = won ? greenColor : redColor;
            int seconds = Mathf.RoundToInt(st.statSeconds);
            resultTime.text = seconds >= 60 ? $"걸린 시간  {seconds / 60}분 {seconds % 60}초" : $"걸린 시간  {seconds}초";
            resultMech.text = $"막은 횟수  {st.statBlocks}\n딱 맞춰 막음  {st.statPerfect}\n받은 피해  {Mathf.RoundToInt(st.statTaken)}";
            resultGunner.text = $"떨어뜨린 드론  {st.statDrones}\n보스에 넣은 피해  {Mathf.RoundToInt(st.statGunnerDamage)}";
            var dim = new Color(whiteColor.r, whiteColor.g, whiteColor.b, 0.6f);
            resultMech.color = mech ? whiteColor : dim;
            resultGunner.color = mech ? dim : whiteColor;
            // 1인 게임: 한 사람의 기록을 왼쪽에, 등급을 오른쪽에. 두 사람 이름 줄은 없다.
            Active(resultMechName.gameObject, !single);
            Active(resultGunnerName.gameObject, !single);
            string grade = single ? Grade(st) : "";
            Active(resultGradeName.gameObject, grade.Length > 0);
            Active(resultGrade.gameObject, grade.Length > 0);
            Active(resultNotice.gameObject, single && resultWait >= resultDelay + resultNoticeAfter);
            if (single)
            {
                resultMech.color = whiteColor;
                resultMech.text = $"막은 횟수  {st.statBlocks}\n딱 맞춰 막음  {st.statPerfect}\n넣은 타격  {st.statHits}\n받은 피해  {Mathf.RoundToInt(st.statTaken)}"
                                  + (st.statReboots > 0 ? $"\n재기동  {st.statReboots}" : "");
                // 등급이 없으면(졌을 때) 기록을 가운데에 둔다.
                resultMech.rectTransform.anchoredPosition = new Vector2(grade.Length > 0 ? -210f : 0f, st.statReboots > 0 ? -35f : -25f);
                resultGrade.text = grade;
                resultGrade.color = grade == "S" ? yellowColor : grade == "A" ? greenColor : whiteColor;
            }
        }

        /// <summary>
        /// 1인 게임의 결과 등급. 격파했을 때만 매긴다. 재기동했으면 C, 아니면 받은 피해로 S(40 이하), A(100 이하), B.
        /// 기준은 자동 플레이로 잡은 첫 값이다(솜씨 80%가 A쯤). 사람으로 재 보고 고친다.
        /// </summary>
        public static string Grade(SkirmishState st)
        {
            if (st.phase != SkirmishPhase.Cleared) return "";
            if (st.statReboots > 0) return "C";
            return st.statTaken <= 40f ? "S" : st.statTaken <= 100f ? "A" : "B";
        }

        static string Mark(SkirmishState st, int bit, string name) => ((st.tried & bit) != 0 ? "■ " : "□ ") + name;

        /// <summary>헤드셋을 쓰고 있는가. 조작 안내의 말을 고른다(헤드셋이 아니면 키보드와 마우스).</summary>
        bool Headset { get; set; }

        /// <summary>준비 장면에서 P1이 아직 안 해 본 것 가운데 첫째의 조작 방법. 방패가 접혀 있으면 펴는 법부터.</summary>
        string HowTo(SkirmishState st)
        {
            bool vr = Headset;
            // 팔 보정이 먼저다(헤드셋의 P1만). 팔 길이와 싸우는 자세를 재서 로봇 팔이 그 사람의 팔처럼 움직이게 한다.
            // 같은 자세에서 포스피드백 장치가 줄을 감아 맞추는 동안은 움직이지 않게 한다.
            if (SkirmishLocalInput.CalibrationDeviceWait) return "그 자세 그대로: 팔 장치가 줄을 맞추는 중";
            if (SkirmishLocalInput.CalibrationRelease) return "양손 트리거를 모두 놓으세요";
            if (SkirmishLocalInput.CalibrationStep == 0)
                return SkirmishLocalInput.CalibrationRetry ? "어깨 높이로 곧게 뻗고 다시 당기세요" : "두 팔을 앞으로 뻗고 양손 트리거를 당기세요";
            if (SkirmishLocalInput.CalibrationStep == 1)
                return SkirmishLocalInput.CalibrationRetry ? "손을 몸 쪽으로 더 당기고 다시 시도하세요" : "두 손을 얼굴 앞에 모으고 양손 트리거를 당기세요";
            if (exhibition) return "팔 보정 완료";
            if (!st.shieldOpen && !st.shieldBroken) return vr ? "오른손 A 버튼으로 방패를 펴라" : "F8로 방패를 펴라";
            if ((st.tried & SkirmishState.TryLeft) == 0) return vr ? "왼손 트리거 + 왼손을 왼쪽으로" : "Q를 눌러 왼쪽으로 막아라";
            if ((st.tried & SkirmishState.TryRight) == 0) return vr ? "왼손 트리거 + 왼손을 오른쪽으로" : "E를 눌러 오른쪽으로 막아라";
            if ((st.tried & SkirmishState.TrySwing) == 0) return vr ? "오른손 트리거를 쥐고 앞으로 내질러라" : "마우스 왼쪽 버튼으로 베어라";
            if ((st.tried & SkirmishState.TryStep) == 0) return vr ? "왼손 스틱으로 걸어 봐라" : "W A S D로 걸어 봐라";
            if ((st.tried & SkirmishState.TryDash) == 0) return vr ? "오른손 B 버튼으로 뒤로 확 빠져 봐라" : "스페이스로 뒤로 확 빠져 봐라";
            return "좋다. 곧 시작한다";
        }

        /// <summary>준비 장면에서 해 볼 것들. 한 것은 채워진 네모로 바뀐다. 큰 글씨는 지금 해 볼 것의 조작 방법이다.</summary>
        bool Setup(SkirmishState st, bool mech)
        {
            if (st.stage != SceneStage.Setup || st.phase != SkirmishPhase.Fighting) return false;
            Active(prompt, true);
            ((RectTransform)prompt.transform).anchoredPosition = new Vector2(0f, 200f);
            Active(promptBar, !mech && st.lift < 1f);
            Active(promptLamps, false);
            promptText.color = whiteColor;
            if (mech)
            {
                promptText.text = HowTo(st);
                promptSub.text = exhibition
                    ? (SkirmishLocalInput.CalibrationStep < 2 ? $"팔 보정  {SkirmishLocalInput.CalibrationStep + 1} / 2" : "등장 영상 준비 중")
                    : Mark(st, SkirmishState.TryLeft, "왼쪽으로 막기") + "    " + Mark(st, SkirmishState.TryRight, "오른쪽으로 막기") + "    "
                    + Mark(st, SkirmishState.TrySwing, "검 휘두르기") + "    " + Mark(st, SkirmishState.TryStep, "걷기")
                    + "    " + Mark(st, SkirmishState.TryDash, "뒤로 빠지기");
            }
            else if (st.lift < 1f)
            {
                promptText.text = "떠오르는 중";
                promptSub.text = "자리에 닿으면 포를 잡는다";
                promptFill.fillAmount = st.lift;
            }
            else
            {
                promptText.text = Headset ? "오른손으로 겨누고 트리거로 쏴라" : "마우스로 겨누고 왼쪽 버튼으로 쏴라";
                promptSub.text = "폐차 셋:    " + Mark(st, SkirmishState.TryWreck, "하나") + "    " + Mark(st, SkirmishState.TryWreck << 1, "둘") + "    " + Mark(st, SkirmishState.TryWreck << 2, "셋");
            }
            return true;
        }

        /// <summary>
        /// 제목 화면: 운영자가 시작하기 전, 헤드셋을 쓴 사람이 처음 보는 것. 자리에 앉아 맵을 둘러보며 기다린다.
        /// 결과 화면 뒤에 처음으로 돌아왔을 때도 이것이 뜬다.
        /// </summary>
        bool Title(SkirmishState st, bool mech)
        {
            if (st.phase != SkirmishPhase.Waiting) return false;
            Active(prompt, true);
            ((RectTransform)prompt.transform).anchoredPosition = new Vector2(0f, 200f);
            Active(promptBar, false);
            Active(promptLamps, false);
            promptText.color = whiteColor;
            promptText.text = "안성제철";
            // 격납고를 불러올 수 없을 때도 같은 버튼으로 시작한다.
            promptSub.text = single ? (titleNote.Length > 0 ? titleNote : exhibition && Headset ? "오른손 A 버튼으로 시작" : "Enter로 시작")
                : mech ? "기체 조종석  ·  두 사람이 준비되면 시작합니다" : "지원 헬기 사수 자리  ·  두 사람이 준비되면 시작합니다";
            return true;
        }

        void DualPrompt(SkirmishState st)
        {
            bool block = st.finale == FinaleStep.Raise || st.finale == FinaleStep.Catch;
            bool armed = st.finale == FinaleStep.Armed;
            bool launched = st.finale == FinaleStep.Blow;
            bool signal = launched && st.finaleProgress * DualStrike.End > DualStrike.Crash + .45f;
            Active(prompt, !launched || signal);
            Active(promptLamps, false);
            Active(promptBar, st.finale == FinaleStep.Charge || armed);
            if (launched && !signal) return;
            ((RectTransform)prompt.transform).anchoredPosition = new Vector2(0f, 184f);
            promptText.color = armed ? new Color(1f, .73f, .35f) : Color.white;
            promptFill.color = armed ? Color.white : new Color(1f, .57f, .18f);
            promptFill.fillAmount = st.finaleProgress;
            if (signal)
            {
                promptText.text = "적 기체 반응 소실";
                promptSub.text = "";
            }
            else if (block)
            {
                promptText.text = "마지막 공격을 막아라";
                promptSub.text = Headset ? "왼손 그립을 쥐고 방패를 들어라" : "Q를 누르고 있어라";
            }
            else if (armed)
            {
                promptText.text = "최대 출력";
                promptSub.text = Headset ? "트리거를 쥔 채 양팔을 함께 뻗어라" : "F와 왼쪽 클릭을 유지하고 스페이스";
            }
            else
            {
                var p = st.finishPose;
                bool left = (p & FinishPose.LeftBack) != 0;
                bool right = (p & FinishPose.RightBack) != 0;
                promptText.text = "양팔 출력 제한 해제";
                promptSub.text = !Headset ? "F와 마우스 왼쪽 버튼을 함께 유지"
                    : p == FinishPose.Lost ? "양손을 시야 안으로 가져와라"
                    : !left && !right ? "두 주먹을 가슴 앞으로 당겨라"
                    : !left ? "왼손을 가슴 앞으로 당겨라" : !right ? "오른손을 가슴 앞으로 당겨라"
                    : (p & FinishPose.Held) == 0 ? "양쪽 트리거를 함께 당겨라" : "그대로 유지";
            }
        }

        /// <summary>마무리에서 이 자리의 사람이 지금 할 일. 자기 차례가 아니면 동료가 무엇을 하는지 작은 글씨로 알린다.</summary>
        void Prompt(SkirmishState st, bool mech)
        {
            if (Title(st, mech)) return;
            if (Setup(st, mech)) return;
            if (exhibition && mech && st.finale != FinaleStep.None && st.phase == SkirmishPhase.Fighting)
            {
                DualPrompt(st);
                return;
            }
            bool on = !exhibition && st.finale >= FinaleStep.Catch
                && st.finale <= FinaleStep.Together && st.phase == SkirmishPhase.Fighting;
            Active(prompt, on);
            if (!on) return;
            // 보스와 가슴의 표시를 가리지 않게 시야 가운데보다 위에 띄운다.
            ((RectTransform)prompt.transform).anchoredPosition = new Vector2(0f, 200f);
            string big = "", small = "";
            bool mine = false, bar = false, lamps = false;
            lampMechName.text = single ? "오른 주먹" : "기체";
            lampGunnerName.text = single ? "왼팔" : "지원";
            // 1인 게임: 세 단계 모두 P1의 일이다. 멀리서 시작됐으면 다가가는 것이 먼저다.
            if (single && !finaleNear)
            {
                mine = true;
                big = "다가가라!";
                small = Headset ? "왼손 스틱을 앞으로" : "W로 걸어 들어가라";
            }
            else if (single)
                switch (st.finale)
                {
                    case FinaleStep.Raise:
                    case FinaleStep.Catch:
                        mine = true; bar = st.finale == FinaleStep.Catch;
                        big = "왼팔을 들어 막아라!"; small = Headset ? "왼손 트리거를 당기고 있어라" : "Q를 누르고 있어라";
                        break;
                    case FinaleStep.Open:
                        mine = true; bar = true;
                        big = "가슴을 쳐라!"; small = Headset ? "오른손 트리거를 쥐고 앞으로 내질러라. 터질 때까지" : "마우스 왼쪽 버튼. 터질 때까지";
                        break;
                    case FinaleStep.Together:
                        mine = true; lamps = true;
                        big = st.finaleGunner ? "오른 주먹을 꽂아라!" : "왼팔로 붙들어라!";
                        small = Headset ? "왼손 트리거를 당긴 채로, 오른 주먹을 앞으로" : "Q를 누른 채로 마우스 왼쪽 버튼";
                        break;
                }
            else
            switch (st.finale)
            {
                case FinaleStep.Catch:
                    mine = mech; bar = mech;
                    if (mech) { big = "왼팔을 들어 막아라!"; small = Headset ? "왼손 트리거를 당기고 있어라" : "Q를 누르고 있어라"; }
                    else small = "기체가 칼을 받는 중";
                    break;
                case FinaleStep.Open:
                    mine = !mech; bar = true;
                    if (mech) small = "지원이 가슴을 쏘는 중. 버텨라";
                    else { big = "가슴의 표시를 쏴라!"; small = "터질 때까지 계속"; }
                    break;
                case FinaleStep.Together:
                    lamps = true;
                    bool done = mech ? st.finaleMech : st.finaleGunner;
                    mine = !done;
                    if (mech) { big = done ? "" : "주먹을 내질러라!"; small = done ? "지원을 기다리는 중" : Headset ? "오른손 트리거를 쥐고 앞으로. 둘이 같이 끝낸다" : "마우스 왼쪽 버튼. 둘이 같이 끝낸다"; }
                    else { big = done ? "" : Headset ? "왼손 트리거를 누르고 있어라!" : "마우스 오른쪽 버튼을 누르고 있어라!"; small = done ? "기체의 주먹을 기다리는 중" : "둘이 같이 끝낸다"; }
                    break;
            }
            promptText.text = big;
            // 자기 차례인 글씨는 살짝 뛴다.
            promptText.color = mine ? Color.Lerp(whiteColor, greenColor, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f)) : whiteColor;
            promptSub.text = small;
            Active(promptBar, bar);
            if (bar) promptFill.fillAmount = st.finaleProgress;
            Active(promptLamps, lamps);
            if (lamps)
            {
                lampMech.color = st.finaleMech ? greenColor : new Color(whiteColor.r, whiteColor.g, whiteColor.b, 0.25f);
                lampGunner.color = st.finaleGunner ? greenColor : new Color(whiteColor.r, whiteColor.g, whiteColor.b, 0.25f);
                // 1인 게임: 왼쪽 등불이 왼팔, 오른쪽 등불이 오른 주먹이다.
                float side = single ? -1f : 1f;
                lampMech.rectTransform.anchoredPosition = new Vector2(-70f * side, 0f);
                lampMechName.rectTransform.anchoredPosition = new Vector2(-70f * side, -36f);
                lampGunner.rectTransform.anchoredPosition = new Vector2(70f * side, 0f);
                lampGunnerName.rectTransform.anchoredPosition = new Vector2(70f * side, -36f);
            }
        }

        Text Label(string name, Transform parent, Vector2 position, Vector2 size, Font font, int fontSize, TextAnchor anchor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font; text.fontSize = fontSize; text.alignment = anchor; text.color = whiteColor;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
            var rect = (RectTransform)go.transform;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return text;
        }

        /// <summary>눈에서 본 그 방향·자리가 화면 판 위에 놓이는 곳. 판 뒤쪽이면 false.</summary>
        bool OnCanvas(Vector3 direction, out Vector2 at)
        {
            at = Vector2.zero;
            if (head == null || direction.sqrMagnitude < 1e-6f) return false;
            var plane = new Plane(canvas.forward, canvas.position);
            var ray = new Ray(head.position, direction);
            if (!plane.Raycast(ray, out float along)) return false;
            var local = canvas.InverseTransformPoint(ray.GetPoint(along));
            at = new Vector2(local.x, local.y);
            return true;
        }

        static void Active(GameObject go, bool on) { if (go.activeSelf != on) go.SetActive(on); }

        /// <param name="hide">조절 메뉴가 열려 있거나 밖에서 찍을 때 숨긴다.</param>
        /// <param name="note">가운데에 띄울 한 줄(접속 대기, 재기동, 결과). 없으면 빈 문자열.</param>
        public void Show(SkirmishState st, SkirmishSettings s, SkirmishSeat seat, bool vr, bool hide, string note, float dt)
        {
            Headset = vr;
            single = s.singlePlayer;
            exhibition = s.Exhibition;
            if (resultGunner != null && resultGunner.gameObject.activeSelf == single) resultGunner.gameObject.SetActive(!single);
            if (canvas == null) Build();
            finaleNear = !single || st.finale == FinaleStep.None || SkirmishSession.FinaleNear(st, s);
            titleNote = st.phase == SkirmishPhase.Waiting ? note ?? "" : "";
            Active(canvas.gameObject, !hide);
            if (hide)
            {
                glass?.Hide();
                Active(bossTag.gameObject, false);
                PostGlow(ref leftGlow, leftPost, null);
                PostGlow(ref rightGlow, rightPost, null);
                return;
            }
            Place(seat, vr, s);
            group.alpha = opacity;
            bool mech = seat == SkirmishSeat.Mech;
            bool useGlass = glassInstruments && mech && cockpit && cockpit.gameObject.activeInHierarchy
                && st.phase == SkirmishPhase.Fighting && (!s.intro || st.stage == SceneStage.Fight) && !glassUnavailable;
            if (useGlass && glass == null)
            {
                glass = SteelGlassHud.Create(cockpit);
                glassUnavailable = glass == null;
                useGlass = !glassUnavailable;
            }
            if (!useGlass) glass?.Hide();
            float now = Time.unscaledTime;

            if (st.epoch != epoch)
            {
                epoch = st.epoch; maxHp = 0f; ghost = lastFraction = 1f; ghostWait = 0f; lastHull = st.hull; openMax = 0f;
                for (int i = 0; i < flash.Length; i++) flash[i] = 0f;
                saidGuard = saidOpen = saidDrone = false; subtitleLeft = 0f;
                hitsAtBreak = 0;
                saidAttacks = 0;
                saidFinale = st.finale; resultWait = 0f; saidStage = SceneStage.None; saidFast = saidDown = false; saidBounce = st.cannonBounced; saidBack = saidOverran = helped = false;
                saidAct = st.act; saidBroken = st.swordBroken; gearLost = st.shieldBroken || st.swordBroken; gearOffIn = 0f;
            }
            Lines(st, useGlass);

            // 보스 체력. 처음 본 체력을 가득 찬 것으로 삼는다(혼자 할 때는 900에서 시작한다).
            bool boss = st.gruntIndex >= 0;
            Active(bossGroup, boss);
            bool open = boss && !st.bossDriven && st.gruntStep == GruntStep.Stagger && st.gruntTimer > 0f;
            if (boss)
            {
                maxHp = Mathf.Max(maxHp, st.gruntHp);
                float fraction = maxHp > 0f ? Mathf.Clamp01(st.gruntHp / maxHp) : 1f;
                if (fraction < lastFraction - 1e-5f) { ghostWait = ghostHold; bright = brightSeconds; }
                lastFraction = fraction;
                ghostWait -= dt;
                if (ghostWait <= 0f) ghost = Mathf.MoveTowards(ghost, fraction, ghostSpeed * dt);
                ghost = Mathf.Max(ghost, fraction);
                bossFill.fillAmount = fraction;
                bossGhost.fillAmount = ghost;
                // 때릴 틈: 튕겨나 있는 동안 줄어드는 초록 줄.
                openMax = open ? Mathf.Max(openMax, st.gruntTimer) : 0f;
                openFill.enabled = open;
                postureFill.enabled = st.finale == FinaleStep.None && !open && st.gruntPosture > 0.01f;
                if (postureFill.enabled) { postureFill.fillAmount = st.gruntPosture; bright = brightSeconds; }
                if (open) { openFill.fillAmount = st.gruntTimer / openMax; bright = brightSeconds; }
                bright -= dt;
                bossAlpha.alpha = Mathf.MoveTowards(bossAlpha.alpha, bright > 0f ? 1f : idleAlpha, dt * 4f);
                // 막이 바뀔 때: 줄이 희게 번쩍이고(빠르게 사그라든다) 막 숫자가 크게 떴다가 제 크기로 돌아온다.
                actFlash = Mathf.Max(0f, actFlash - dt);
                float pulse = actFlashSeconds > 0f ? actFlash / actFlashSeconds : 0f;
                bossFlash.enabled = pulse > 0f;
                bossFlash.color = new Color(1f, 1f, 1f, pulse * pulse);
                // 막이 넘어가는 체력 자리의 눈금. 막의 체력은 혼자 할 때도 같은 비율로 낮아지므로 비율만 쓴다(SkirmishSession.ActHp).
                var wave = s.grunts != null && st.gruntIndex < s.grunts.Length ? s.grunts[st.gruntIndex] : null;
                int marks = wave != null && wave.acts != null && wave.spec != null && wave.spec.hp > 0f ? Mathf.Min(wave.acts.Length, actMarks.Length) : 0;
                for (int i = 0; i < actMarks.Length; i++)
                {
                    actMarks[i].enabled = i < marks;
                    if (i < marks)
                        actMarks[i].rectTransform.anchoredPosition = new Vector2(-BossWidth * 0.5f + BossWidth * Mathf.Clamp01(wave.acts[i].belowHp / wave.spec.hp), 0f);
                }
                actLabel.text = st.act <= 0 ? "Ⅰ" : st.act == 1 ? "Ⅱ" : st.act == 2 ? "Ⅲ" : "Ⅳ";
                actLabel.rectTransform.localScale = Vector3.one * (1f + 2f * pulse * pulse);
                actLabel.color = Color.Lerp(whiteColor, yellowColor, pulse);
            }

            // 맞았으면: 맞은 부위를 번쩍이고 화면 표시만 흔든다.
            if (lastHull >= 0f && st.hull < lastHull - 0.01f)
            {
                bool swordHit = boss && (st.gruntStep == GruntStep.Strike || st.gruntStep == GruntStep.Recover);
                var part = !swordHit ? Part.Body : GruntDuel.IncomingSide(st.gruntAttack) == Anseong.Pilot.PilotSide.Left ? Part.LeftArm : Part.RightArm;
                flash[(int)part] = flashSeconds;
                shakeLeft = 0.25f;
            }
            lastHull = st.hull;
            shakeLeft -= dt;
            root.anchoredPosition = mech && !vr && shakeLeft > 0f
                ? new Vector2(Mathf.Sin(now * 71f), Mathf.Sin(now * 53f)) * (shake * shakeLeft / 0.25f)
                : Vector2.zero;

            // 보스가 칼을 드는 동안 막을 쪽 조종석 기둥이 빛난다.
            // 시연에서는 검이 부러진 뒤에도 같은 안내를 유지한다.
            bool telegraph = mech && boss && (exhibition || st.act == 0) && (st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike);
            // 쪽은 보스가 정한 막는 쪽(GruntDuel.Side)을 따른다: 내려치기는 오른쪽, 가로 베기는 왼쪽(칼이 들어오는 쪽). 줄 파일의 일격은 동작에 맞춘 쪽.
            bool cut = GruntDuel.DirectionalCut(st.gruntAttack);
            bool guardLeft = telegraph && cut && st.gruntSide == Anseong.Pilot.PilotSide.Left;
            bool guardRight = telegraph && cut && st.gruntSide == Anseong.Pilot.PilotSide.Right;

            // 특별한 공격의 표시: P1의 돌진(양쪽 기둥이 노랗게 + 화살표), P2의 헬기 조준(붉은 가장자리와 아래 화살표).
            bool winding = boss && (st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike);
            bool thrust = !exhibition && mech && winding && (st.gruntAttack == GruntAttack.Thrust || st.gruntAttack == GruntAttack.Rush && st.gruntRed);
            Active(stepArrows, thrust);
            Active(heliWarn, !mech && winding && st.gruntAttack == GruntAttack.AimHeli);
            float beat = 0.5f + 0.5f * Mathf.Sin(now * 10f);
            Color? warning = new Color(1f, 0.1f, 0.05f) * Mathf.Lerp(0.45f, 1.1f, beat);
            Color? yellow = new Color(1f, 0.7f, 0.08f) * Mathf.Lerp(0.35f, 0.9f, beat);
            if (exhibition)
            {
                guardLeft |= telegraph && !cut;
                guardRight |= telegraph && !cut;
                warning = st.gruntRed ? GuardRed : GuardAmber;
            }
            PostGlow(ref leftGlow, leftPost, thrust ? yellow : guardLeft ? warning : null);
            PostGlow(ref rightGlow, rightPost, thrust ? yellow : guardRight ? warning : null);

            // P1: 뒤로 빠지기 준비등. 다 차면 청록(차는 순간 희게 번쩍), 다시 차는 동안은 찬 만큼 하나씩 희게.
            if (dashLamps != null)
            {
                bool lampsOn = !useGlass && !exhibition && mech && s.dashDistance > 0f && st.phase == SkirmishPhase.Fighting;
                Active(dashLamps[0].transform.parent.gameObject, lampsOn);
                if (lampsOn)
                {
                    float ready = s.dashCooldown > 0f ? Mathf.Clamp01(1f - st.dashCool / s.dashCooldown) : 1f;
                    bool isReady = ready >= 0.999f;
                    if (isReady && !dashWasReady) dashFlash = 0.35f;
                    dashWasReady = isReady;
                    dashFlash -= dt;
                    for (int i = 0; i < dashLamps.Length; i++)
                        dashLamps[i].color = isReady ? Color.Lerp(LampCyan, Color.white, Mathf.Clamp01(dashFlash / 0.35f))
                            : ready >= (i + 1f) / dashLamps.Length ? new Color(whiteColor.r, whiteColor.g, whiteColor.b, 0.6f)
                            : new Color(1f, 1f, 1f, 0.08f);
                }
            }

            Prompt(st, mech);
            calibrationBack.enabled = exhibition && mech && st.phase == SkirmishPhase.Fighting && st.stage == SceneStage.Setup;
            if (calibrationBack.enabled)
                calibrationBack.rectTransform.sizeDelta = new Vector2(Mathf.Max(promptText.preferredWidth, promptSub.preferredWidth) + 80f, 146f);
            Result(st, mech, dt);
            // 등장 영상: 0.5초에 걸쳐 어두워지고, 끝나면 다시 0.5초에 걸쳐 밝아진다.
            // 보스가 걸어 나오는 등장에서는 가리지 않는다(조종석에서 그대로 본다). 어둠과 틀은 걸어 나오지 않는 장면에만 쓴다.
            bool entrance = st.stage == SceneStage.Entrance && st.phase == SkirmishPhase.Fighting && !s.entranceWalk;
            dark = Mathf.MoveTowards(dark, entrance ? 1f : 0f, dt * 2f);
            curtain.enabled = dark > 0f;
            curtain.color = new Color(0f, 0f, 0f, dark);
            Active(entranceCard, entrance && dark >= 1f);
            group.alpha = Mathf.Lerp(opacity, 1f, dark);
            if (st.phase == SkirmishPhase.Cleared && !saidDown && resultWait > 0.5f)
            { saidDown = true; Say("적 기체 정지. 고로는 무사하다. 수고했다.", 5f); }

            // P1: 로봇 상태판. 선 색이 내구도다.
            Active(statusPanel, mech && !useGlass && !calibrationBack.enabled);
            if (useGlass)
                glass.Show(st, s, head, vr, dt, lastFraction, open ? openFill.fillAmount : 0f,
                    guardLeft && !thrust, guardRight && !thrust, flash[(int)Part.Body] > 0,
                    flash[(int)Part.LeftArm] > 0, flash[(int)Part.RightArm] > 0);
            if (mech)
            {
                float hull = st.hull / Mathf.Max(1f, s.mechHull);
                var color = hull < dangerBelow ? redColor : hull < warnBelow ? yellowColor : whiteColor;
                if (hull < dangerBelow) color.a = 0.4f + 0.6f * Mathf.Abs(Mathf.Sin(now * 6f));
                for (int i = 0; i < partLines.Length; i++)
                {
                    foreach (var line in partLines[i]) line.color = color;
                    flash[i] -= dt;
                    partFlash[i].enabled = flash[i] > 0f;
                }
                // 잃은 방패와 검은 붉게 됐다가 꺼진다.
                bool lost = st.shieldBroken || st.swordBroken;
                if (lost && !gearLost) gearOffIn = gearOffSeconds;
                gearLost = lost;
                gearOffIn -= dt;
                foreach (var line in shieldLines) { line.enabled = !st.shieldBroken || gearOffIn > 0f; if (st.shieldBroken) line.color = redColor; else if (exhibition) line.color = Color.Lerp(yellowColor, whiteColor, st.guardEnergy); }
                foreach (var line in swordLines) { line.enabled = !st.swordBroken || gearOffIn > 0f; if (st.swordBroken) line.color = redColor; }
            }

            // P2: 조준점과 그 둘레.
            Vector2 aimAt = Vector2.zero;
            bool reticleOn = !mech && OnCanvas(Aim, out aimAt);
            Active(reticle.gameObject, reticleOn);
            if (reticleOn)
            {
                reticle.anchoredPosition = aimAt;
                heatRing.fillAmount = Mathf.Clamp01(st.cannonHeat);
                heatRing.color = st.cannonOverheated ? redColor : whiteColor;
                // 보스의 일격을 맞아 포가 멈춘 동안: 고리가 가득 찬 채 붉게 깜박인다.
                if (st.cannonJam > 0f)
                {
                    heatRing.fillAmount = 1f;
                    heatRing.color = new Color(redColor.r, redColor.g, redColor.b, 0.4f + 0.6f * Mathf.Abs(Mathf.Sin(now * 6f)));
                }
                for (int i = 0; i < shots.Length; i++) shots[i].enabled = i < st.missiles;
                bool scanning = boss && st.weakTimer <= 0f && st.lockTarget == SkirmishSession.GruntTarget;
                scanRing.enabled = scanning;
                scanRing.fillAmount = st.lockProgress;
                // 흔들림: 차오르는 동안은 고리가 차고, 다 차면 일격이 올 때까지 깜빡인다.
                shakeRing.enabled = boss && st.gruntShake > 0f;
                shakeRing.fillAmount = st.gruntShake;
                var amber = shakeRing.color;
                amber.a = st.gruntShake >= 1f ? 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(now * 9f)) : 0.9f;
                shakeRing.color = amber;
            }

            // P2: 가장 가까운 자폭 드론이 시야 밖이면 가장자리에 오는 쪽 화살표.
            // P1: P2가 짚어 준 자리가 시야 밖이면 그쪽을, 아니면 시야 밖으로 나간 보스 쪽을 가리킨다(시야는 돌리지 않는다. 고개를 돌리라고 알려 줄 뿐이다).
            bool arrowOn = false;
            if (head != null && st.phase == SkirmishPhase.Fighting)
            {
                bool has = false;
                var target = Vector3.zero;
                if (mech)
                {
                    if (st.markTimer > 0f) { has = true; target = st.gunnerMark + Vector3.up * 8f; }
                    if ((!has || Seen(target)) && boss && st.gruntStep != GruntStep.Dead)
                    {
                        has = true;
                        target = SkirmishSession.GruntCenter(st, s);
                        if (useGlass) target += Vector3.up * (s.gruntHeight * .34f);
                    }
                }
                else
                {
                    float best = float.MaxValue;
                    foreach (var shell in st.shells)
                    {
                        if (shell.kind != ShellKind.BigShell) continue;
                        float d = (shell.position - head.position).sqrMagnitude;
                        if (d < best) { best = d; target = shell.position; has = true; }
                    }
                }
                // 보이는가: 모니터는 판이 머리를 따라오니 판의 가운데 칸 안이면 보인다.
                // 헤드셋은 판이 조종석에 고정돼 있어서 판으로 재면 안 된다(가까운 보스는 눈높이보다 아래라 판 밖으로 나가 늘 화살표가 떴다).
                // 시선에서 seenAngle 안이면 보인다.
                bool Seen(Vector3 at) => vr || useGlass
                    ? Vector3.Angle(head.forward, at - head.position) < seenAngle
                    : OnCanvas(at - head.position, out var where) && Mathf.Abs(where.x) < 520f && Mathf.Abs(where.y) < 280f;
                if (has)
                {
                    // 화면 판 위에서 가운데 쪽에 있으면 보이는 것이다.
                    bool seen = Seen(target);
                    if (!seen)
                    {
                        var toward = canvas.InverseTransformDirection(target - head.position);
                        var flat = new Vector2(toward.x, toward.y);
                        if (flat.sqrMagnitude < 1e-6f) flat = Vector2.up;
                        flat.Normalize();
                        arrowOn = true;
                        droneArrow.anchoredPosition = new Vector2(flat.x * 520f, flat.y * 280f);
                        droneArrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(flat.y, flat.x) * Mathf.Rad2Deg - 90f);
                    }
                }
            }
            Active(droneArrow.gameObject, arrowOn);

            // P2: 약점 표시.
            bool finaleMark = st.finale == FinaleStep.Open;
            bool weakOn = !mech && boss && (st.weakTimer > 0f || finaleMark) && head != null && OnCanvas(st.weakPoint - head.position, out aimAt);
            Active(weak.gameObject, weakOn);
            if (weakOn)
            {
                weak.anchoredPosition = aimAt;
                // 마무리에서는 맞히는 만큼 고리가 차오른다.
                weakRing.fillAmount = finaleMark ? st.finaleProgress : Mathf.Clamp01(st.weakTimer / Mathf.Max(0.01f, s.weakPointSeconds));
            }

            // 자막: P2의 헬기에서는 아래쪽이 기수에 가려서 보스 체력 줄 위에 둔다.
            subtitle.rectTransform.anchoredPosition = new Vector2(0f, mech ? subtitleY : bossBarOffset + 72f);
            // 멈춰 있는 동안(dt 0)에도 자막의 시간은 가지 않는다.
            subtitleLeft -= dt;
            subtitle.text = subtitleLeft > 0f ? pendingLine : "";
            subtitleBack.enabled = !useGlass && subtitle.text.Length > 0;
            if (subtitleBack.enabled)
            {
                subtitleBack.rectTransform.anchoredPosition = subtitle.rectTransform.anchoredPosition;
                subtitleBack.rectTransform.sizeDelta = new Vector2(subtitle.preferredWidth + 48f, 52f);
            }
            // 대기 화면에서는 제목 밑의 한 줄로 띄운다.
            message.text = st.phase == SkirmishPhase.Waiting && single ? "" : note ?? "";
            messageBack.enabled = exhibition && message.text.Length > 0 && !calibrationBack.enabled;
            if (messageBack.enabled) messageBack.rectTransform.sizeDelta = new Vector2(message.preferredWidth + 54f, 58f);
            // 어두운 동안에는 영상 자리와 자막만 남긴다. 영상으로 하는 등장(IntroScreen) 동안에도 로봇 상태판과 조준점을 숨긴다(넘기는 장면의 그림에 끼지 않게).
            bool videoEntrance = st.stage == SceneStage.Entrance && s.IntroVideoTotal > 0f;
            if (dark >= 1f || videoEntrance) { Active(statusPanel, false); Active(reticle.gameObject, false); }

            // 보스 머리 위 표시: 보스 키보다 bossTagRaise 위에서 눈 쪽을 본다. 거리에 맞춰 키워서 늘 같은 각도로 보인다.
            // 등장 영상의 어둠 동안은 숨긴다. 영상으로 하는 등장(IntroScreen)에서는 보스전이 시작될 때 뜬다(영상 끝 장면에 이어지는 그림에 끼지 않게).
            bool tagOn = !useGlass && boss && head != null && dark < 1f && !videoEntrance;
            Active(bossTag.gameObject, tagOn);
            if (tagOn)
            {
                var top = st.gruntPosition + Vector3.up * (s.gruntHeight + bossTagRaise);
                var toward = top - head.position;
                if (toward.sqrMagnitude < 1f) toward = Vector3.forward;
                bossTag.SetPositionAndRotation(top, Quaternion.LookRotation(toward, Vector3.up));
                bossTag.localScale = Vector3.one * (bossTagSize * toward.magnitude);
                tagGroup.alpha = Mathf.Lerp(opacity, 0f, dark);
            }
        }

        /// <summary>
        /// 모니터에서는 머리에, 헤드셋에서는 자리에(머리를 따라오지 않게) 붙인다. 자리가 바뀌면 다시 놓는다.
        /// 헤드셋의 P1은 조종석에 붙인다: 조종석 정면으로 cockpitDistance 앞(앞 유리 바로 안쪽), 눈높이. 로봇이 몸을 돌리면 조종석과 함께 돌아서
        /// 화면 판이 늘 앞 유리의 같은 자리에 있다(XR Origin에 붙이면 처음 정면에 남아 조종석과 어긋난다).
        /// </summary>
        void Place(SkirmishSeat seat, bool vr, SkirmishSettings s)
        {
            if (placed && placedSeat == seat && placedVr == vr && canvas.parent != null) return;
            if (head == null) return;
            if (!vr || rig == null)
            {
                canvas.SetParent(head, false);
                canvas.localPosition = new Vector3(0f, 0f, 1f);
                canvas.localRotation = Quaternion.identity;
                canvas.localScale = Vector3.one * 0.001f;
            }
            else if (seat == SkirmishSeat.Mech && cockpit != null)
            {
                // 눈높이는 지금 머리의 높이(사람마다 다르다). 가로는 조종석 가운데.
                float eye = cockpit.InverseTransformPoint(head.position).y;
                canvas.SetParent(cockpit, false);
                canvas.localPosition = new Vector3(0f, eye, cockpitDistance);
                canvas.localRotation = Quaternion.identity;
                var parentScale = cockpit.lossyScale;
                canvas.localScale = new Vector3(0.001f * cockpitDistance / parentScale.x, 0.001f * cockpitDistance / parentScale.y, 0.001f * cockpitDistance / parentScale.z);
            }
            else
            {
                // 자리의 정면(로봇 방향 또는 P2가 보는 방향) 눈앞에 세워 두고 XR Origin에 붙인다.
                var facing = Quaternion.Euler(0f, seat == SkirmishSeat.Mech ? s.mechYaw : s.gunnerYaw, 0f);
                canvas.SetParent(rig, true);
                canvas.SetPositionAndRotation(head.position + facing * Vector3.forward * distance, facing);
                var scale = Vector3.one * (0.001f * distance);
                var parentScale = rig.lossyScale;
                canvas.localScale = new Vector3(scale.x / parentScale.x, scale.y / parentScale.y, scale.z / parentScale.z);
            }
            placed = true; placedSeat = seat; placedVr = vr;
        }

        /// <summary>운영자가 착용자 정면을 다시 맞췄을 때: 다음에 다시 놓는다.</summary>
        public void Replace() => placed = false;
    }
}
