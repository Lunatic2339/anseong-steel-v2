using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Anseong.Pilot;
using Anseong.Skirmish;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 게임이 실제로 쓰는 보스 동작의 목록(docs/동작-쓰는-목록.md)을 만든다(2026-12-09, 선우: 실제로 쓰는 모션을 따로 관리).
    /// 손으로 적지 않는다: 장면을 만들 때 꽂힌 BossMotion을 읽고(공격마다 실제로 트는 동작과 지점, 패턴 파일의 일격 토막, 그 밖의 동작),
    /// 패턴마다 나오는 공격은 보스 규칙(GruntDuel)을 패턴마다 돌려서 모은다. 동작 폴더에 있는데 안 쓰는 파일도 적는다.
    /// 보스 장면을 만들 때마다(SkirmishSandboxMenu.Motion의 끝) 다시 쓴다. 따로 만들 때:
    /// -executeMethod Anseong.EditorTools.BossMotionList.Run
    /// </summary>
    public static class BossMotionList
    {
        /// <summary>목록 파일(저장소의 docs).</summary>
        public static string FilePath => Path.GetFullPath(Path.Combine(Application.dataPath, "../../docs/동작-쓰는-목록.md"));

        static readonly Dictionary<BossLine, string> LineNames = new Dictionary<BossLine, string>
        {
            [BossLine.LeftRight] = "1 좌우 베기", [BossLine.PushCut] = "2 밀어내고 베기", [BossLine.Offbeat] = "3 엇박 베기",
            [BossLine.ShieldBreak] = "4 방패 깨기", [BossLine.SweepEnd] = "5 쓸어 마무리", [BossLine.Flurry] = "6 난무",
            [BossLine.Barrage] = "7 포격", [BossLine.Wreck] = "8 구조물 던지기", [BossLine.Quake] = "9 땅 울림", [BossLine.Rush] = "10 모아 돌진",
            [BossLine.ShootIn] = "11 쏘고 들어오기", [BossLine.CutShoot] = "12 베고 빠지며 쏘기", [BossLine.ShootRush] = "13 포로 몰아넣고 돌진",
        };

        static readonly Dictionary<GruntAttack, string> AttackNames = new Dictionary<GruntAttack, string>
        {
            [GruntAttack.Slam] = "내려치기", [GruntAttack.Swing] = "가로 베기", [GruntAttack.Feint] = "속임 베기", [GruntAttack.AimHeli] = "헬기 노림",
            [GruntAttack.CallSwarm] = "자폭 떼 부르기", [GruntAttack.BigSlam] = "모아 베기", [GruntAttack.Thrust] = "찌르며 돌진", [GruntAttack.Kick] = "발차기",
            [GruntAttack.Sweep] = "회전 베기", [GruntAttack.JumpSlam] = "뛰어 내려찍기", [GruntAttack.Slide] = "미끄러져 베기", [GruntAttack.Shot] = "포 한 발",
            [GruntAttack.ChargedShot] = "모아 쏘기", [GruntAttack.Rush] = "모아 돌진", [GruntAttack.Quake] = "땅 울림(발 구르기)", [GruntAttack.Throw] = "구조물 던지기",
            [GruntAttack.LowCut] = "낮은 자세 베기", [GruntAttack.Backhand] = "반대쪽 가로 베기", [GruntAttack.TurnCut] = "돌아서며 가로 베기",
        };

        /// <summary>공격이 아닌 동작 칸의 이름(BossMotion의 필드). 여기 없는 새 칸은 필드 이름 그대로 나온다.</summary>
        static readonly Dictionary<string, string> ClipNames = new Dictionary<string, string>
        {
            ["idle"] = "서 있기", ["walk"] = "앞으로 걷기", ["walkBack"] = "뒤로 걷기", ["strafeLeft"] = "왼쪽 옆걸음", ["strafeRight"] = "오른쪽 옆걸음",
            ["run"] = "앞으로 달리기", ["runBack"] = "빠른 뒷걸음", ["turnLeft"] = "제자리 돌기(왼쪽)", ["turnRight"] = "제자리 돌기(오른쪽)",
            ["stagger"] = "막혀 튕겨남", ["block"] = "틈 밖에서 맞아 막아 냄", ["kneel"] = "자세 무너짐: 무릎 꿇기", ["kneelHold"] = "자세 무너짐: 꿇고 버티기",
            ["kneelRise"] = "자세 무너짐: 일어서기", ["hitStand"] = "틈에 서서 맞기", ["hitKneel"] = "꿇은 채 맞기", ["death"] = "쓰러짐",
            ["roar"] = "포효", ["clash"] = "힘겨루기(맞댄 칼 밀기)", ["burstHit"] = "포가 터져 휘청임", ["shed"] = "막 전환: 포 떨쳐 내던지기",
        };

        /// <summary>장면을 만들고 목록을 쓴다(배치 모드).</summary>
        public static void Run()
        {
            try
            {
                SkirmishSandboxMenu.Build(SkirmishSettings.BossAct1(), out _, out _);
                var motion = Object.FindAnyObjectByType<BossMotion>(FindObjectsInactive.Include);
                if (motion == null) throw new System.Exception("보스 동작이 꽂히지 않았다(동작 폴더가 없나?)");
                Write(motion);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>목록을 쓴다. 내용이 같으면 파일을 건드리지 않는다.</summary>
        public static void Write(BossMotion motion)
        {
            if (motion == null) return;
            try
            {
                string text = Describe(motion);
                string path = FilePath;
                if (File.Exists(path) && File.ReadAllText(path) == text) return;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, text, new UTF8Encoding(false));
                Debug.Log($"BOSS_MOTION 쓰는 동작 목록을 새로 씀: {path}");
            }
            catch (System.Exception e)
            {
                // 목록을 못 써도 장면은 만든다.
                Debug.LogWarning($"BOSS_MOTION 쓰는 동작 목록을 못 씀: {e.Message}");
            }
        }

        static string Source(string clip)
        {
            if (clip.StartsWith("AN_") || clip.StartsWith("ST_")) return "팀원";
            if (clip.StartsWith("GS_") || clip.StartsWith("MX_") || clip.StartsWith("draw_") || clip.StartsWith("spell_")) return "Mixamo";
            if (clip.StartsWith("MS_")) return "Meshy";
            if (clip.StartsWith("AC_")) return "Cascadeur AI Cloud";
            if (clip.StartsWith("KM_")) return "Kimodo";
            return "";
        }

        // 프레임은 팀원 표처럼 1부터 센다(첫 장 = 1, 시간 = (번호 - 1) / 초당 장수).
        static string Frame(AnimationClip clip, float at) => $"{Mathf.RoundToInt(at * clip.length * clip.frameRate) + 1}({at:0.###})";

        static string Points(BossMotion.Move m)
        {
            var parts = new List<string>();
            if (m.start > 0f) parts.Add("시작 " + Frame(m.clip, m.start));
            parts.Add("다 듦 " + Frame(m.clip, m.ready));
            if (m.holdUntil > m.ready) parts.Add("버팀 끝 " + Frame(m.clip, m.holdUntil));
            parts.Add("닿음 " + Frame(m.clip, m.hit));
            if (m.end < 0.999f) parts.Add("끝 " + Frame(m.clip, m.end));
            return string.Join(", ", parts);
        }

        /// <summary>패턴마다 보스 규칙이 실제로 내는 공격들(차례대로). 2막의 갈림이나 무작위로 바뀌어 나오는 것은 따로.</summary>
        static Dictionary<BossLine, (List<GruntAttack> first, HashSet<GruntAttack> act2)> Patterns()
        {
            var result = new Dictionary<BossLine, (List<GruntAttack>, HashSet<GruntAttack>)>();
            var robot = new Vector3(0f, 0f, 65f);
            foreach (BossLine line in System.Enum.GetValues(typeof(BossLine)))
            {
                if (line == BossLine.None) continue;
                List<GruntAttack> first = null;
                var all = new HashSet<GruntAttack>();
                var act2 = new HashSet<GruntAttack>();
                foreach (bool variants in new[] { false, true })
                    for (int run = 0; run < 6; run++)
                    {
                        var spec = SkirmishSettings.BossAct1().grunts[0].spec;
                        spec.firstTimeScale = 1f; spec.recoil = 0f; spec.evade = 0f; spec.brainSeed += run * 7919 + (variants ? 1 : 0);
                        var g = new GruntDuel(robot + Vector3.forward * 22f, spec, null, true);
                        g.Tick(0.02f, robot, false, PilotSide.Left);
                        g.ForceLine(line, variants);
                        int patterns = g.Patterns;
                        var seen = new List<GruntAttack>();
                        for (float t = 0f; t < 90f && g.Patterns == patterns; t += 0.02f)
                        {
                            g.Tick(0.02f, robot, true, g.Side);
                            foreach (var e in g.Events)
                                if (e.Kind == GruntEventKind.TelegraphStarted && g.Patterns == patterns) seen.Add(e.Attack);
                        }
                        if (first == null && !variants) first = seen;
                        foreach (var a in seen) all.Add(a);
                    }
                first = first ?? new List<GruntAttack>();
                foreach (var a in all) if (!first.Contains(a)) act2.Add(a);
                result[line] = (first, act2);
            }
            return result;
        }

        static string Describe(BossMotion motion)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# 게임이 실제로 쓰는 보스 동작");
            sb.AppendLine();
            sb.AppendLine("> 손으로 고치지 않는다. 보스 장면을 만들 때마다 `Editor/BossMotionList.cs`가 꽂힌 동작을 읽어 다시 쓴다(따로 만들 때: `-executeMethod Anseong.EditorTools.BossMotionList.Run`).");
            sb.AppendLine("> 무엇을 어디에 쓸지 정하는 곳은 `Editor/SkirmishSandboxMenu.Boss.cs`의 `Motion()`, 패턴 파일의 일격 자리는 동작 폴더의 `프레임-표.csv`다. 기획상의 전체 목록과 할 일은 `docs/동작-목록-보스.md`.");
            sb.AppendLine("> 지점은 `프레임(비율)`. 프레임은 팀원 프레임 표처럼 1부터 센 장 번호다(시간 = (번호 - 1) / 초당 장수).");
            sb.AppendLine();

            var used = new HashSet<AnimationClip>();
            var forMethod = typeof(BossMotion).GetMethod("For", BindingFlags.Instance | BindingFlags.NonPublic);
            BossMotion.Move MoveFor(GruntAttack a) => forMethod != null
                ? forMethod.Invoke(motion, new object[] { a, GruntStep.Strike, PilotSide.Left, 0f, true }) as BossMotion.Move : null;

            // ── 패턴 ──
            var patterns = Patterns();
            var inPattern = new Dictionary<GruntAttack, List<string>>();
            sb.AppendLine("## 패턴과 공격");
            sb.AppendLine();
            sb.AppendLine("| 패턴 | 공격 차례 | 바뀌어 나오기도 하는 것(2막 갈림, 무작위) | 패턴 파일 |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var pair in patterns)
            {
                string name = LineNames.TryGetValue(pair.Key, out var n) ? n : pair.Key.ToString();
                var chain = motion.chains?.FirstOrDefault(c => c != null && c.line == pair.Key && c.clip != null);
                string order = string.Join(" → ", pair.Value.first.Select(a => AttackNames.TryGetValue(a, out var an) ? an : a.ToString()));
                string act2 = string.Join(", ", pair.Value.act2.Select(a => AttackNames.TryGetValue(a, out var an) ? an : a.ToString()));
                sb.AppendLine($"| {name} | {order} | {(act2.Length > 0 ? act2 : "-")} | {(chain != null ? $"`{chain.clip.name}`" : "-")} |");
                foreach (var a in pair.Value.first.Concat(pair.Value.act2))
                {
                    if (!inPattern.TryGetValue(a, out var list)) inPattern[a] = list = new List<string>();
                    string num = name.Split(' ')[0];
                    if (!list.Contains(num)) list.Add(num);
                }
            }
            sb.AppendLine();

            // ── 공격마다 트는 동작 ──
            sb.AppendLine("## 공격마다 트는 동작");
            sb.AppendLine();
            sb.AppendLine("패턴 파일이 있는 패턴에서 표와 같은 차례의 일격은 아래 \"패턴 파일\"의 토막을 쓰고, 그 밖에는 이 동작을 쓴다.");
            sb.AppendLine();
            sb.AppendLine("| 공격 | 나오는 패턴 | 동작 파일 | 출처 | 길이 | 지점 |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (GruntAttack a in System.Enum.GetValues(typeof(GruntAttack)))
            {
                var m = MoveFor(a);
                string pats = inPattern.TryGetValue(a, out var ps) ? string.Join(", ", ps.OrderBy(x => int.TryParse(x, out var v) ? v : 99)) : "나오지 않음";
                string name = AttackNames.TryGetValue(a, out var an) ? an : a.ToString();
                if (m == null || m.clip == null) { sb.AppendLine($"| {name} | {pats} | 없음(팔 자세만) | | | |"); continue; }
                // 패턴에 나오지 않는 공격(둘이 하던 때의 것)의 동작은 쓰는 것으로 치지 않는다.
                if (inPattern.ContainsKey(a)) used.Add(m.clip);
                sb.AppendLine($"| {name} | {pats} | `{m.clip.name}` | {Source(m.clip.name)} | {m.clip.length:0.00}초 {Mathf.RoundToInt(m.clip.length * m.clip.frameRate)}장 | {Points(m)} |");
            }
            if (motion.cannon != null && motion.cannon.clip != null && (inPattern.ContainsKey(GruntAttack.Shot) || inPattern.ContainsKey(GruntAttack.ChargedShot)))
                sb.AppendLine($"\n포의 반동: `{motion.cannon.clip.name}`의 {Frame(motion.cannon.clip, motion.recoilFrom)} ~ {Frame(motion.cannon.clip, motion.recoilUntil)}.");
            sb.AppendLine();

            // ── 패턴 파일 ──
            sb.AppendLine("## 패턴 파일 (일격 사이에 서 있기로 돌아가지 않고 이어 튼다)");
            sb.AppendLine();
            var chains = (motion.chains ?? new BossMotion.Chain[0]).Where(c => c != null && c.clip != null).ToArray();
            if (chains.Length == 0) sb.AppendLine("없음.");
            else
            {
                sb.AppendLine("| 패턴 | 파일 | 일격 | 공격 | 시작 | 다 듦 | 버팀 끝 | 닿음 | 끝 |");
                sb.AppendLine("|---|---|---|---|---|---|---|---|---|");
                foreach (var c in chains)
                {
                    used.Add(c.clip);
                    string name = LineNames.TryGetValue(c.line, out var n) ? n : c.line.ToString();
                    for (int b = 0; b < c.beats.Length; b++)
                    {
                        var beat = c.beats[b];
                        if (beat == null) { sb.AppendLine($"| {name} | `{c.clip.name}` | {b + 1} | (표에 닿는 순간이 없어 낱 동작) | | | | | |"); continue; }
                        string attack = AttackNames.TryGetValue(beat.attack, out var an) ? an : beat.attack.ToString();
                        sb.AppendLine($"| {name} | `{c.clip.name}` | {b + 1} | {attack} | {Frame(c.clip, beat.start)} | {Frame(c.clip, beat.ready)} | {(beat.holdUntil > beat.ready ? Frame(c.clip, beat.holdUntil) : "-")} | {Frame(c.clip, beat.hit)} | {Frame(c.clip, beat.end)} |");
                    }
                }
            }
            sb.AppendLine();

            // ── 그 밖의 동작 ──
            sb.AppendLine("## 그 밖의 동작");
            sb.AppendLine();
            sb.AppendLine("| 칸 | 동작 파일 | 출처 | 길이 |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var f in typeof(BossMotion).GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                var clips = new List<AnimationClip>();
                if (f.FieldType == typeof(AnimationClip)) clips.Add(f.GetValue(motion) as AnimationClip);
                else if (f.FieldType == typeof(AnimationClip[])) clips.AddRange((f.GetValue(motion) as AnimationClip[]) ?? new AnimationClip[0]);
                else continue;
                // 한 손 판의 왼팔은 아래에서 구간과 함께 따로 적는다.
                if (f.Name == nameof(BossMotion.freeArm)) continue;
                string slot = ClipNames.TryGetValue(f.Name, out var cn) ? cn : f.Name;
                foreach (var clip in clips)
                {
                    if (clip == null) { if (clips.Count == 1) sb.AppendLine($"| {slot} | 없음 | | |"); continue; }
                    used.Add(clip);
                    sb.AppendLine($"| {slot} | `{clip.name}` | {Source(clip.name)} | {clip.length:0.00}초 |");
                }
            }
            foreach (var p in motion.parries ?? new BossMotion.Parry[0])
            {
                if (p == null || p.clip == null) continue;
                used.Add(p.clip);
                sb.AppendLine($"| 쳐내짐(튕겨 나가는 쪽 오른쪽 {p.toward.x:0}, 위 {p.toward.y:0}) | `{p.clip.name}` {Frame(p.clip, p.from)}~{Frame(p.clip, p.end)} | {Source(p.clip.name)} | {p.clip.length:0.00}초 |");
            }
            // 줄의 시작 자세(하단 = 방패 깨기, 상단 = 난무, 몸을 틂 = 쓸어 마무리), 모아 돌진의 모으기, 헛침.
            foreach (var (slot, m) in new[] { ("시작 자세: 하단(패턴 4)", motion.stanceLow), ("시작 자세: 상단(패턴 6)", motion.stanceHigh), ("시작 자세: 몸을 틂(패턴 5)", motion.stanceTwist),
                                             ("모아 돌진: 몸 낮춰 모으기", motion.rushCharge) })
            {
                if (m == null || m.clip == null) { sb.AppendLine($"| {slot} | 없음 | | |"); continue; }
                used.Add(m.clip);
                sb.AppendLine($"| {slot} | `{m.clip.name}` 자세 {Frame(m.clip, m.ready)}, 버팀 끝 {Frame(m.clip, Mathf.Max(m.ready, m.holdUntil))} | {Source(m.clip.name)} | {m.clip.length:0.00}초 |");
            }
            if (motion.whiffStuck != null && motion.whiffStuck.clip != null)
            {
                var w = motion.whiffStuck;
                used.Add(w.clip);
                sb.AppendLine($"| 헛침: 박힌 대검을 뽑기(회전 베기·뛰어 내려찍기를 헛친 틈) | `{w.clip.name}` 박힘 {Frame(w.clip, w.start)}, 주저앉음 {Frame(w.clip, w.ready)}, 뽑기 {Frame(w.clip, w.holdUntil)}, 일어섬 {Frame(w.clip, w.end)} | {Source(w.clip.name)} | {w.clip.length:0.00}초 |");
            }
            else sb.AppendLine("| 헛침: 박힌 대검을 뽑기 | 없음(튕겨남 동작) | | |");
            if (motion.freeArm != null)
            {
                used.Add(motion.freeArm);
                sb.AppendLine($"| 한 손 판의 왼팔({(motion.freeLeftArm ? "켬" : "끔, 지금은 두 손 판")}): 대기 | `{motion.freeArm.name}` {Frame(motion.freeArm, motion.freeArmFrom)}~{Frame(motion.freeArm, motion.freeArmTo)}의 왼팔만 | {Source(motion.freeArm.name)} | {motion.freeArm.length:0.00}초 |");
                // 박자마다 검과 반대로(2026-12-11): 들 때 내밀고, 나갈 때 접거나 당긴다.
                foreach (var (slot, p) in new[] { ("한 손 판의 왼팔: 들 때·발차기에 앞으로 내밂", motion.armReach), ("한 손 판의 왼팔: 가로 베기가 나갈 때 가슴 옆으로 접음", motion.armTuck),
                                                 ("한 손 판의 왼팔: 내려치기·반대쪽 가로 베기·찌르기가 나갈 때 엉덩이 뒤로 당김", motion.armPull) })
                {
                    if (!motion.armCounter || p == null || p.clip == null) continue;
                    used.Add(p.clip);
                    sb.AppendLine($"| {slot} | `{p.clip.name}` {Frame(p.clip, p.from)}~{Frame(p.clip, p.to)}의 왼팔만, {p.weight * 100f:0}% | {Source(p.clip.name)} | {p.clip.length:0.00}초 |");
                }
            }
            sb.AppendLine();

            // ── 안 쓰는 파일 ──
            var usedNames = new HashSet<string>(used.Select(c => c.name));
            var unused = Directory.Exists(BossMotionImport.Folder)
                ? Directory.GetFiles(BossMotionImport.Folder, "*.fbx").Select(Path.GetFileNameWithoutExtension).Where(n => !usedNames.Contains(n)).OrderBy(n => n).ToList()
                : new List<string>();
            int total = Directory.Exists(BossMotionImport.Folder) ? Directory.GetFiles(BossMotionImport.Folder, "*.fbx").Length : 0;
            sb.AppendLine($"## 동작 폴더에 있지만 안 쓰는 파일 ({unused.Count}개, 폴더 전체 {total}개 가운데 쓰는 것 {total - unused.Count}개)");
            sb.AppendLine();
            sb.AppendLine(unused.Count == 0 ? "없음." : string.Join(", ", unused.Select(n => $"`{n}`")));
            return sb.ToString().Replace("\r\n", "\n");
        }
    }
}
