using System.Collections.Generic;
using System.IO;
using System.Linq;
using Anseong.Skirmish;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 줄 파일(팀원이 기획 문서 7절의 줄 1~6을 한 동작으로 이어 만든 ST_1~6.fbx)과 그 프레임 표(프레임-표.csv)를 동작 폴더에서 읽어 보스에 꽂는다.
    /// 받은 날 할 일: ST_*.fbx와 채운 프레임-표.csv를 Art/BossMecha/Motions에 넣고 장면을 다시 만든다. 표에 줄이 없는 일격, 파일이 없는 줄은 낱 동작을 쓴다.
    /// </summary>
    public static class BossMotionChains
    {
        public const string Table = BossMotionImport.Folder + "프레임-표.csv";

        /// <summary>
        /// 시험용(환경 변수 BOSS_CHAIN_TEST=1): 줄 파일이 오기 전에 이어 트는 것을 보려고, 받아 둔 3연속 베기(GS_slash_2, 106프레임)를 3번 줄(엇박 베기:
        /// 내려치기, 가로 베기, 내려치기)의 줄 파일로 쓴다. 지점은 BossMotionBlade로 잰 값(Logs/slash2-blade.txt): 칼끝이 머리 뒤 위에서 가장 느려지는 곳(다 듦)과
        /// 앞으로 가장 빠르게 지나가는 곳(닿음). 사람의 검술이라 발을 옮기고 가로 베기는 보스의 왼쪽에서 온다(문서와 반대). 게임에는 쓰지 않는다.
        /// </summary>
        const string StandIn = "파일,몇째 일격,다 든 순간,닿는 순간\nST_3,1,19,26\nST_3,2,45,53\nST_3,3,69,80\n";

        /// <summary>줄 파일들. clip은 동작 폴더에서 이름(확장자 없이)으로 동작을 찾는다.</summary>
        public static BossMotion.Chain[] Load(System.Func<string, AnimationClip> clip)
        {
            var rows = File.Exists(Table) ? BossChainTable.Read(File.ReadAllText(Table)) : new List<BossChainTable.Row>();
            bool test = System.Environment.GetEnvironmentVariable("BOSS_CHAIN_TEST") == "1";
            if (test)
            {
                rows.RemoveAll(r => BossChainTable.LineOf(r.file) == BossLine.Offbeat);
                rows.AddRange(BossChainTable.Read(StandIn));
            }
            var chains = new List<BossMotion.Chain>();
            foreach (var group in rows.GroupBy(r => BossChainTable.LineOf(r.file)).OrderBy(g => (int)g.Key))
            {
                var line = group.Key;
                string name = "ST_" + (int)line;
                var c = test && line == BossLine.Offbeat ? clip("GS_slash_2") : clip(name);
                if (c == null) { Debug.LogWarning($"BOSS_MOTION 줄 파일 {name}: 프레임 표에는 있는데 동작 폴더에 파일이 없다. 줄 {(int)line}은 낱 동작으로 튼다."); continue; }
                chains.Add(BossChainTable.Build(line, c, c.length * c.frameRate, group.ToList()));
            }
            FindHolds(chains);
            foreach (var chain in chains)
            {
                int usable = chain.beats.TakeWhile(b => b != null).Count();
                string beats = string.Join(", ", chain.beats.Where(b => b != null).Select(b => $"{b.attack} {b.start:0.00}/{b.ready:0.00}{(b.holdUntil > b.ready ? $"~{b.holdUntil:0.00}" : "")}/{b.hit:0.00}/{b.end:0.00}"));
                Debug.Log($"BOSS_MOTION 줄 파일 {chain.clip.name}: 줄 {(int)chain.line}, 일격 {usable}/{chain.beats.Length} (시작/다 듦~버팀/닿음/끝) {beats}");
                if (usable < chain.beats.Length) Debug.LogWarning($"BOSS_MOTION 줄 파일 {chain.clip.name}: {usable + 1}째 일격의 닿는 순간이 표에 없다. 그 일격부터는 낱 동작으로 튼다.");
            }
            // 폴더에 줄 파일이 있는데 표에 없으면 알린다.
            if (Directory.Exists(BossMotionImport.Folder))
                foreach (var file in Directory.GetFiles(BossMotionImport.Folder, "ST_*.fbx"))
                {
                    var line = BossChainTable.LineOf(Path.GetFileName(file));
                    if (line != BossLine.None && !chains.Any(ch => ch.line == line))
                        Debug.LogWarning($"BOSS_MOTION 줄 파일 {Path.GetFileName(file)}: 프레임 표({Table})에 이 파일의 줄이 없어 쓰지 않는다.");
                }
            return chains.ToArray();
        }

        /// <summary>
        /// 줄 파일의 박자를 보스 규칙에 넣는다(<see cref="GruntSpec.chainTimes"/>). 장면을 만들 때, 보스를 만든 뒤 설정을 넘기기 전에 부른다.
        /// 일격마다 앞 일격의 토막 끝(첫 일격은 토막 시작) → 다 든 순간 → 버팀 끝 → 닿는 순간 → 토막 끝을 초로 잰다. 줄 파일 속 쉼(`…`)과 들고 오래 끄는 것은 드는 시간에 들어 있다.
        /// </summary>
        public static void FillTimes(SkirmishSettings settings, BossMotion motion)
        {
            if (settings == null || settings.grunts == null) return;
            var times = new List<ChainBeatTime>();
            if (motion != null && motion.chains != null)
                foreach (var ch in motion.chains)
                {
                    if (ch == null || ch.clip == null || ch.beats == null) continue;
                    float length = ch.clip.length;
                    for (int b = 0; b < ch.beats.Length; b++)
                    {
                        var beat = ch.beats[b];
                        if (beat == null) break;
                        float from = b == 0 ? beat.start : Mathf.Min(ch.beats[b - 1] != null ? ch.beats[b - 1].end : beat.start, beat.ready);
                        float held = Mathf.Max(beat.ready, beat.holdUntil);
                        times.Add(new ChainBeatTime
                        {
                            line = ch.line, beat = b + 1, attack = beat.attack,
                            rise = Mathf.Max(0f, beat.ready - from) * length,
                            hold = Mathf.Max(0f, held - beat.ready) * length,
                            strike = Mathf.Max(0f, beat.hit - held) * length,
                            recover = Mathf.Max(0f, Mathf.Max(beat.hit, beat.end) - beat.hit) * length,
                            side = beat.side,
                        });
                    }
                }
            foreach (var wave in settings.grunts)
                if (wave != null && wave.spec != null) wave.spec.chainTimes = times.ToArray();
            foreach (var t in times)
                Debug.Log($"BOSS_MOTION 줄 박자 줄 {(int)t.line} {t.beat}째 {t.attack}: 들기 {t.rise:0.00}초, 버팀 {t.hold:0.00}, 치기 {t.strike:0.00}, 거두기 {t.recover:0.00}");
        }

        /// <summary>
        /// 버티는 구간: 표에는 "다 든 순간"만 있다. 다 든 뒤 대검 끝이 다시 빨라지기 전까지 0.2초 넘게 멈춰 있으면(`…`의 멈춤, 모아 베기) 그 구간을 든 채 버티는 것으로 튼다.
        /// 보스 모델의 사본에 동작을 입혀 대검 끝을 잰다(BossMotionBlade와 같은 방법).
        /// </summary>
        static void FindHolds(List<BossMotion.Chain> chains)
        {
            if (!chains.Any(ch => ch.beats.Any(b => b != null && b.holdUntil <= b.ready))) return;
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Anseong/Art/BossMecha/BossMecha.fbx");
            if (asset == null) return;
            var model = Object.Instantiate(asset);
            try
            {
                var animator = model.GetComponent<Animator>();
                var hand = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
                var bones = model.GetComponentsInChildren<Transform>(true);
                var middle = bones.FirstOrDefault(t => t.name.StartsWith("middle1_base_r"));
                var pinky = bones.FirstOrDefault(t => t.name.StartsWith("pinky1_base_r"));
                if (hand == null || middle == null || pinky == null) return;
                // 날은 주먹의 엄지 쪽으로 나간다(새끼손가락 뿌리에서 가운뎃손가락 뿌리 쪽).
                var blade = hand.InverseTransformDirection(middle.position - pinky.position).normalized;
                foreach (var chain in chains)
                    foreach (var b in chain.beats)
                    {
                        if (b == null || b.holdUntil > b.ready) continue;
                        float strike = BossChainTable.StrikeStart(model, hand, blade, 20f, chain.clip, b.ready, b.hit);
                        if ((strike - b.ready) * chain.clip.length >= 0.2f) b.holdUntil = strike;
                    }
            }
            finally { Object.DestroyImmediate(model); }
        }
    }
}
