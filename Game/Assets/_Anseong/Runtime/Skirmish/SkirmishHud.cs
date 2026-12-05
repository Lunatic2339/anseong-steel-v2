using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 조종석 아래쪽에 뜨는 임시 계기판(글자). 헤드셋과 모니터 양쪽에서 보인다.
    /// 화면은 시작할 때 코드로 만든다(씬·프리팹에 UI를 저장하지 않음). 아트가 오면 이 컴포넌트만 바꾼다.
    /// </summary>
    public class SkirmishHud : MonoBehaviour
    {
        [SerializeField, Tooltip("XR Origin 루트(헤드셋일 때 계기판 기준).")] Transform rig;
        [SerializeField, Tooltip("머리(모니터 확인일 때 계기판 기준).")] Transform head;
        [SerializeField, Tooltip("한글이 나오는 OS 글꼴(앞에서부터 있는 것).")] string[] osFontNames = { "Malgun Gothic", "맑은 고딕", "Arial" };
        [SerializeField, Tooltip("헤드셋: XR Origin 기준 계기판 위치(m).")] Vector3 vrLocalPosition = new Vector3(0f, 0.85f, 0.9f);
        [SerializeField, Tooltip("모니터: 머리 기준 계기판 위치(m).")] Vector3 desktopLocalPosition = new Vector3(0f, -0.42f, 1f);
        [SerializeField, Range(0f, 80f), Tooltip("계기판을 위로 젖히는 각도(°).")] float tilt = 35f;

        [SerializeField, Tooltip("P1 조종석의 계기판 자리. 헤드셋으로 P1일 때는 여기에 붙는다.")] Transform cockpitMount;

        Text text;
        Transform panel;

        /// <summary>조절 메뉴가 열려 있는 동안 계기를 숨긴다.</summary>
        public bool HideForMenu { get; set; }
        string lastEvent = "";

        public void Bind(Transform rigRoot, Transform headTransform) { rig = rigRoot; head = headTransform; }
        public void BindCockpit(Transform mount) => cockpitMount = mount;
        [SerializeField, Tooltip("P1 조종석의 홀로그램 HUD(있으면 같이 갱신한다).")] MechHoloHud holo;
        public void BindHolo(MechHoloHud value) => holo = value;
        [SerializeField, Tooltip("보스전의 간결한 화면 표시(있으면 보스전에서는 글자 계기와 홀로그램 대신 이것만 보인다).")] BossFightHud bossHud;
        public void BindBossHud(BossFightHud value) => bossHud = value;
        /// <summary>운영자가 착용자 정면을 다시 맞췄을 때 화면 표시도 다시 놓는다.</summary>
        public void Replace() { if (bossHud != null) bossHud.Replace(); }
        /// <summary>P2가 겨누는 방향(보스전 화면 표시의 조준점 자리).</summary>
        public Vector3 GunnerAim { set { if (bossHud != null) bossHud.Aim = value; } }

        void Build()
        {
            var canvasObject = new GameObject("Skirmish HUD");
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            // Canvas를 붙이면 Transform이 RectTransform으로 바뀌므로 그 뒤에 잡는다.
            panel = canvasObject.transform;
            var rect = (RectTransform)panel;
            rect.sizeDelta = new Vector2(900f, 360f);
            panel.localScale = Vector3.one * 0.001f;

            var textObject = new GameObject("Text");
            textObject.transform.SetParent(panel, false);
            text = textObject.AddComponent<Text>();
            text.font = Font.CreateDynamicFontFromOSFont(osFontNames, 40);
            text.fontSize = 40;
            text.alignment = TextAnchor.UpperCenter;
            text.color = new Color(0.85f, 1f, 0.95f);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var textRect = (RectTransform)textObject.transform;
            textRect.anchorMin = Vector2.zero; textRect.anchorMax = Vector2.one;
            textRect.offsetMin = textRect.offsetMax = Vector2.zero;
        }

        /// <param name="waiting">교전 시작 전에 띄울 안내(없으면 빈 문자열).</param>
        public void Show(SkirmishState st, SkirmishSettings s, IReadOnlyList<SkirmishEvent> events, SkirmishSeat seat, bool vr, string waiting)
        {
            if (text == null) Build();
            if (bossHud != null && SkirmishSettings.IsBoss(s, 0))
            {
                // 보스전: 얇은 줄 몇 개만 보인다. 글자 계기와 홀로그램의 패널은 숨기고, 보스 둘레의 표시(딱 맞춰 막을 때)만 켠다.
                if (holo != null) holo.Show(st, s, events, holo.CuesOnly && seat == SkirmishSeat.Mech && !HideForMenu, Time.time);
                if (panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
                // 싸우는 중에 한 줄이 오면(잠시 멈춤) 그것이 먼저다.
                string note = st.phase == SkirmishPhase.Cleared || st.phase == SkirmishPhase.Failed ? ""
                    : !string.IsNullOrEmpty(waiting) ? waiting
                    : st.phase == SkirmishPhase.Rebooting ? $"기체 재기동 {Mathf.CeilToInt(st.rebootTimer)}" : "";
                bossHud.Show(st, s, seat, vr, HideForMenu, note, Time.deltaTime);
                return;
            }
            if (holo != null) holo.Show(st, s, events, seat == SkirmishSeat.Mech && !HideForMenu, Time.time);
            if (panel.gameObject.activeSelf == HideForMenu) panel.gameObject.SetActive(!HideForMenu);
            // 모니터로 볼 때는 고개를 숙일 수 없으니 계기판을 머리 앞에 그대로 둔다.
            bool onDash = vr && seat == SkirmishSeat.Mech && cockpitMount != null;
            var parent = onDash ? cockpitMount : vr ? rig : head;
            if (parent != null && panel.parent != parent)
            {
                panel.SetParent(parent, false);
                panel.localPosition = onDash ? Vector3.zero : vr ? vrLocalPosition : desktopLocalPosition;
                panel.localRotation = onDash ? Quaternion.identity : Quaternion.Euler(tilt, 0f, 0f);
            }
            for (int i = 0; events != null && i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind != SkirmishEventKind.CannonShot && e.Kind != SkirmishEventKind.MechGunShot) lastEvent = Describe(e);
            }
            if (st.phase == SkirmishPhase.Waiting) lastEvent = waiting;

            string status = seat == SkirmishSeat.Mech
                ? $"메카 내구도 {st.hull:0}    고로 {st.furnace}/{s.furnaceHits}"
                : $"고로 {st.furnace}/{s.furnaceHits}    미사일 {st.missiles}    포열 {st.cannonHeat * 100f:0}%{(st.cannonOverheated ? " 과열" : "")}";
            if (st.gruntIndex >= 0) status += $"    적 {st.gruntIndex + 1} 체력 {st.gruntHp:0}{(st.gruntStep == GruntStep.Guard ? " 가드" : "")}";
            string lockLine = seat == SkirmishSeat.Gunner && st.weakTimer > 0f
                ? $"약점 표시 {st.weakTimer:0.0}초 — 약점을 겨누고 놓으면 강한 탄"
                : seat == SkirmishSeat.Gunner && st.lockTarget == SkirmishSession.GruntTarget
                ? $"스캔 {st.lockProgress * 100f:0}% — 조준을 보스에 두고 버튼을 누르고 있어라"
                : seat == SkirmishSeat.Gunner && st.lockTarget >= 0
                ? $"잠금 {(st.lockTarget == SkirmishSession.GruntTarget ? "보스" : st.lockTarget == SkirmishSession.G3 ? "정면 적" : "동쪽 적")} {st.lockProgress * 100f:0}%" + (st.lockProgress >= 1f ? " — 놓으면 발사" : "")
                : "";
            string result = st.phase == SkirmishPhase.Cleared ? (s.rangedEnemies ? "적치장 확보" : SkirmishSettings.IsBoss(s, st.gruntIndex) ? "1막 끝 — 보스가 물러선다" : "첫 상대 격파")
                : st.phase == SkirmishPhase.Failed ? "실패 — 운영자가 R로 재시작"
                : st.phase == SkirmishPhase.Rebooting ? $"기체 재기동 {Mathf.CeilToInt(st.rebootTimer)}" : "";
            text.text = $"{status}\n{lockLine}\n{lastEvent}\n{result}";
        }

        static string Describe(SkirmishEvent e)
        {
            string who = e.Id == SkirmishSession.G4 ? "동쪽 적" : "정면 적";
            switch (e.Kind)
            {
                case SkirmishEventKind.WindupStarted: return e.Id == SkirmishSession.G4 ? "동쪽 적이 고로를 겨눈다!" : "정면 적 큰 탄 예고!";
                case SkirmishEventKind.ShellFired: return "탄 발사";
                case SkirmishEventKind.ShellIntercepted: return "큰 탄 요격";
                case SkirmishEventKind.ShellBlocked: return "메카가 막았다";
                case SkirmishEventKind.ShellMissed: return "큰 탄 빗나감";
                case SkirmishEventKind.MechHit: return "메카 피격!";
                case SkirmishEventKind.GruntTelegraph: return e.Id > (int)GruntAttack.Swing ? "특별한 공격!" : GruntDuel.IncomingSide((GruntAttack)e.Id) == Anseong.Pilot.PilotSide.Left ? "왼쪽에서 온다! 왼쪽으로 막아!" : "오른쪽에서 온다! 오른쪽으로 막아!";
                case SkirmishEventKind.GruntBlocked: return "막았다 — 지금 쳐라!";
                case SkirmishEventKind.GruntPerfectBlock: return "딱 맞춰 막았다 — 지금 쳐라!";
                case SkirmishEventKind.PunchHit: return "주먹 명중";
                case SkirmishEventKind.PunchBounced: return "주먹이 튕겼다";
                case SkirmishEventKind.GuardClosed: return "가드가 단단하다. 지원, 열어 줘라!";
                case SkirmishEventKind.GuardBroken: return "열렸다!";
                case SkirmishEventKind.GruntDown: return "격파";
                case SkirmishEventKind.GruntShellWindup: return "큰 탄이 온다. 막거나 피해라.";
                case SkirmishEventKind.Rebooting: return "기체 재기동";
                case SkirmishEventKind.MissileFired: return "미사일 발사";
                case SkirmishEventKind.MissileHit: return who + " 미사일 명중";
                case SkirmishEventKind.MissileLost: return "미사일 표적 없음";
                case SkirmishEventKind.EnemyStaggered: return who + " 멈칫 — 예고 끊김";
                case SkirmishEventKind.EnemyDown: return who + " 격파";
                case SkirmishEventKind.FurnaceHit: return "고로 피격! 동쪽 화력을 끊어!";
                default: return "";
            }
        }
    }
}
