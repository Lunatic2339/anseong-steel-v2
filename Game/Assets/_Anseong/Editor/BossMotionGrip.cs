using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Anseong.Skirmish;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 두 손 쥐기(BossMotion.PoseGrip)를 끄고 켠 채 게임이 쓰는 보스 동작을 장마다 틀어, 팔(위팔·아래팔·손, 왼팔뚝의 포)이 몸 안으로 얼마나 들어가는지 잰다(읽기만 한다).
    /// 보스는 게임 장면(BossAct1_OnMap)의 것을 그대로 쓰고, 동작은 게임과 같은 재생 그래프로 튼다. 두 손 쥐기는 게임과 같은 BossMotion.PoseGrip으로 건다.
    /// 깊이: 판정 겉모양(HitBody의 볼록 껍질)끼리 겹친 깊이(m, 키 35m 기준). 모델의 처음 자세(바인드 자세)에서 이미 겹쳐 있던 만큼은 뺀다(어깨 관절의 위팔과 가슴).
    /// 가장 깊은 장면은 끈 것(왼쪽)과 켠 것(오른쪽)을 세 방향(조종석, 왼쪽 앞, 위)에서 찍는다.
    /// -executeMethod Anseong.EditorTools.BossMotionGrip.Run → Logs/BossGrip/summary.txt, samples.tsv, *.png
    /// </summary>
    public static class BossMotionGrip
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string Out = "Logs/BossGrip";
        const int Cell = 420;

        enum G { LUpper, LLower, LHand, Cannon, RUpper, RLower, RHand, LShoulder, RShoulder, Torso, Head, Legs }
        static readonly G[] Arms = { G.LUpper, G.LLower, G.LHand, G.Cannon, G.RUpper, G.RLower, G.RHand };
        static readonly string[] Names = { "왼위팔", "왼아래팔", "왼손", "포", "오른위팔", "오른아래팔", "오른손", "왼어깨", "오른어깨", "몸통", "머리", "다리" };
        static bool Left(G g) => g == G.LUpper || g == G.LLower || g == G.LHand || g == G.Cannon;
        static G[] BodyFor(G arm) => Left(arm) ? new[] { G.Torso, G.Head, G.Legs, G.RShoulder } : new[] { G.Torso, G.Head, G.Legs, G.LShoulder };

        static object Field(object o, string name) => o.GetType().GetField(name, Any).GetValue(o);

        class Sample
        {
            public string clip; public int frame; public bool busy;
            public float[] off = new float[7], on = new float[7];
            public G[] offBody = new G[7], onBody = new G[7];
            public float pull, reach, handGap, handAlong, grip, shift, fit; public bool targetInside;
            public Vector3 target, rightHand;
        }

        public static void Run()
        {
            try
            {
                EditorSceneManager.OpenScene(SkirmishSandboxMenu.MapBossAct1ScenePath, OpenSceneMode.Single);
                // 보스는 장면에 꺼진 채 저장돼 있다(게임이 켠다). 꺼진 것까지 찾아 켠다.
                var motion = Object.FindFirstObjectByType<BossMotion>(FindObjectsInactive.Include);
                if (motion == null) throw new System.Exception("장면에 BossMotion이 없다");
                for (var t = motion.transform; t != null; t = t.parent) t.gameObject.SetActive(true);
                motion.enabled = false;
                var animator = (Animator)Field(motion, "animator");
                var solve = typeof(BossMotion).GetMethod("GripSolve", Any);
                typeof(BossMotion).GetMethod("GripLook", Any).Invoke(motion, null);
                var hand = (Transform)Field(motion, "hand");
                var bladeAxis = (Vector3)Field(motion, "bladeAxis");
                var sword = (Transform)Field(motion, "sword");
                float swordLength = (float)Field(motion, "swordLength");
                Transform Bone(HumanBodyBones b) => animator.GetBoneTransform(b);
                Transform lUpper = Bone(HumanBodyBones.LeftUpperArm), lLower = Bone(HumanBodyBones.LeftLowerArm), lHand = Bone(HumanBodyBones.LeftHand);
                Transform cannonRoot = animator.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Boss cannon");
                var log = new StringBuilder();
                log.AppendLine($"보스 {motion.name}, 오른손(대검) {hand.name} = 사람 뼈 오른손 {Bone(HumanBodyBones.RightHand)?.name}, 왼손 {lHand.name}, 왼아래팔 {lLower.name}, 왼위팔 {lUpper.name}, 포 {(cannonRoot != null ? cannonRoot.name : "없음")}");
                log.AppendLine($"gripGap {motion.gripGap}m, 대검 길이 {swordLength}m, 날 방향(손 기준) {bladeAxis.ToString("0.00")}");
                float upperLen = (lLower.position - lUpper.position).magnitude, lowerLen = (lHand.position - lLower.position).magnitude;
                log.AppendLine($"왼팔 길이: 위팔 {upperLen:0.00}m + 아래팔 {lowerLen:0.00}m = {upperLen + lowerLen:0.00}m");

                // 바인드 자세로 돌려 판정 겉모양을 만들고, 그 자세에서 이미 겹쳐 있는 깊이를 잰다.
                BindPose(animator);
                typeof(BossMotion).GetMethod("BuildBossHits", Any).Invoke(motion, null);
                var hits = (HitBody)Field(motion, "bossHits");
                if (hits == null) throw new System.Exception("판정 겉모양을 만들지 못했다");
                var groups = new Dictionary<G, List<MeshCollider>>();
                foreach (G g in System.Enum.GetValues(typeof(G))) groups[g] = new List<MeshCollider>();
                var keyOf = new Dictionary<Transform, G>();
                void Key(HumanBodyBones b, G g) { var t = Bone(b); if (t != null) keyOf[t] = g; }
                Key(HumanBodyBones.LeftUpperArm, G.LUpper); Key(HumanBodyBones.LeftLowerArm, G.LLower); Key(HumanBodyBones.LeftHand, G.LHand);
                Key(HumanBodyBones.RightUpperArm, G.RUpper); Key(HumanBodyBones.RightLowerArm, G.RLower); Key(HumanBodyBones.RightHand, G.RHand);
                Key(HumanBodyBones.LeftShoulder, G.LShoulder); Key(HumanBodyBones.RightShoulder, G.RShoulder);
                Key(HumanBodyBones.Neck, G.Head); Key(HumanBodyBones.Head, G.Head);
                Key(HumanBodyBones.LeftUpperLeg, G.Legs); Key(HumanBodyBones.RightUpperLeg, G.Legs);
                Key(HumanBodyBones.Hips, G.Torso);
                if (cannonRoot != null) keyOf[cannonRoot] = G.Cannon;
                foreach (var part in hits.Parts)
                {
                    if (part.kind != HitBody.Kind.Body || part.bone == null) continue;
                    G g = G.Torso;
                    for (var t = part.bone; t != null; t = t.parent) if (keyOf.TryGetValue(t, out g)) break;
                    groups[g].AddRange(part.hulls);
                }
                log.AppendLine("겉모양 수: " + string.Join(", ", groups.Select(p => $"{Names[(int)p.Key]} {p.Value.Count}")));
                Physics.SyncTransforms();
                {
                    // 몸의 비례(바인드 자세): 어깨 관절 사이, 팔 길이, 가슴 앞면이 어깨 관절보다 얼마나 앞에 있나.
                    var front = Front(animator, motion.transform);
                    var side = Vector3.Cross(Vector3.up, front);
                    var rUpper = Bone(HumanBodyBones.RightUpperArm);
                    float shoulders = Vector3.Dot(rUpper.position - lUpper.position, side);
                    float bindArm = (lLower.position - lUpper.position).magnitude + (lHand.position - lLower.position).magnitude;
                    float shoulderFront = Vector3.Dot((lUpper.position + rUpper.position) * 0.5f - motion.transform.position, front);
                    float chestFront = float.MinValue;
                    foreach (var c in groups[G.Torso])
                        foreach (var v in c.sharedMesh.vertices) chestFront = Mathf.Max(chestFront, Vector3.Dot(c.transform.TransformPoint(v) - motion.transform.position, front));
                    float shoulderY = lUpper.position.y - motion.transform.position.y;
                    log.AppendLine($"몸의 비례(키 35m): 어깨 관절 사이 {shoulders:0.0}m(키의 {shoulders / 35f:0.00}), 팔 길이 {bindArm:0.0}m(키의 {bindArm / 35f:0.00}), 어깨 높이 {shoulderY:0.0}m, 몸통 겉모양의 가장 앞 {chestFront:0.0}m, 어깨 관절 {shoulderFront:0.0}m → 가슴이 어깨 관절보다 {chestFront - shoulderFront:0.0}m 앞으로 나와 있다");
                    log.AppendLine("  (사람: 어깨 관절 사이 키의 약 0.21, 팔 길이 키의 약 0.31)");
                    // 높이마다: 몸통 앞면(그 높이 ±1.5m), 두 손목이 몸 한가운데에서 만날 수 있는 가장 앞(두 팔을 곧게 폈을 때), 그 차이.
                    float FrontAt(float y)
                    {
                        float best = float.MinValue;
                        foreach (var c in groups[G.Torso])
                            foreach (var v in c.sharedMesh.vertices)
                            {
                                var p = c.transform.TransformPoint(v) - motion.transform.position;
                                if (Mathf.Abs(p.y - y) <= 1.5f) best = Mathf.Max(best, Vector3.Dot(p, front));
                            }
                        return best;
                    }
                    log.AppendLine($"  위팔({upperLen:0.0}m)을 똑바로 앞으로 뻗으면 팔꿈치는 {shoulderFront + upperLen:0.0}m, 그 높이의 몸통 앞면은 {FrontAt(shoulderY):0.0}m");
                    for (float dy = 6f; dy >= -12f; dy -= 3f)
                    {
                        float y = shoulderY + dy, f = FrontAt(y);
                        float r2 = bindArm * bindArm - shoulders * shoulders * 0.25f - dy * dy;
                        string meet = r2 > 0f ? $"{shoulderFront + Mathf.Sqrt(r2):0.0}m(몸통 앞면보다 {shoulderFront + Mathf.Sqrt(r2) - f:+0.0;-0.0}m)" : "닿지 않음";
                        log.AppendLine($"  높이 {y:0}m(어깨 {dy:+0;-0}): 몸통 앞면 {(f > float.MinValue ? f.ToString("0.0") + "m" : "-")}, 두 손목이 한가운데에서 만나는 가장 앞 {meet}");
                    }
                    if (System.Environment.GetEnvironmentVariable("BOSS_GRIP_BODY_ONLY") == "1")
                    {
                        Directory.CreateDirectory(Out);
                        File.WriteAllText(Path.Combine(Out, "body.txt"), log.ToString());
                        EditorApplication.Exit(0);
                        return;
                    }
                }
                var rest = new float[7, 12];
                foreach (var arm in Arms) foreach (var body in BodyFor(arm)) rest[(int)arm, (int)body] = Depth(groups[arm], groups[body]);
                log.AppendLine("바인드 자세에서 이미 겹친 깊이(뺀다): " + string.Join(", ", Arms.SelectMany(a => BodyFor(a).Where(b => rest[(int)a, (int)b] > 0.01f).Select(b => $"{Names[(int)a]}-{Names[(int)b]} {rest[(int)a, (int)b]:0.00}"))));

                // 게임과 같은 재생 그래프.
                typeof(BossMotion).GetMethod("Build", Any).Invoke(motion, null);
                var graph = (PlayableGraph)Field(motion, "graph");
                var mixer = (AnimationMixerPlayable)Field(motion, "mixer");
                var players = (List<AnimationClipPlayable>)Field(motion, "players");
                var clips = (List<AnimationClip>)Field(motion, "clips");

                // 동작마다 어디에 쓰이는지(안 쓰는 칸만 쓰는 동작은 뺀다: 문서의 "나오지 않음").
                var uses = new Dictionary<AnimationClip, List<string>>();
                void Use(AnimationClip c, string n) { if (c == null) return; if (!uses.TryGetValue(c, out var l)) uses[c] = l = new List<string>(); if (!l.Contains(n)) l.Add(n); }
                foreach (var f in typeof(BossMotion).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    var v = f.GetValue(motion);
                    if (v is AnimationClip c) Use(c, f.Name);
                    else if (v is BossMotion.Move m) Use(m.clip, f.Name);
                    else if (v is System.Array arr)
                        foreach (var e in arr)
                        {
                            if (e is AnimationClip ec) Use(ec, f.Name);
                            else if (e != null) { var cf = e.GetType().GetField("clip", Any); if (cf != null && cf.GetValue(e) is AnimationClip cc) Use(cc, f.Name); }
                        }
                }
                var unused = new HashSet<string> { "feint", "aimHeli", "callSwarm", "thrust" };
                var busyClips = new HashSet<AnimationClip> { motion.cannon.clip, motion.hurl.clip, motion.shed, motion.burstHit, motion.roar };
                busyClips.Remove(null);

                var torso = groups[G.Torso];
                var samples = new List<Sample>();
                var done = new HashSet<AnimationClip>();
                for (int slot = 0; slot < clips.Count; slot++)
                {
                    var clip = clips[slot];
                    if (clip == null || !done.Add(clip)) continue;
                    if (!uses.TryGetValue(clip, out var used) || used.All(unused.Contains)) continue;
                    int frames = Mathf.Max(1, Mathf.RoundToInt(clip.length * clip.frameRate));
                    for (int j = 0; j < players.Count; j++) mixer.SetInputWeight(j, j == slot ? 1f : 0f);
                    for (int fr = 0; fr <= frames; fr++)
                    {
                        players[slot].SetTime(Mathf.Min(clip.length, fr / clip.frameRate));
                        graph.Evaluate(0f);
                        PlaceSword(sword, hand, bladeAxis, swordLength);
                        Physics.SyncTransforms();
                        var s = new Sample { clip = clip.name, frame = fr, busy = busyClips.Contains(clip) };
                        Measure(groups, rest, s.off, s.offBody);
                        var along = hand.TransformDirection(bladeAxis).normalized;
                        var target = hand.position - along * motion.gripGap;
                        var toLeft = lHand.position - hand.position;
                        s.handGap = toLeft.magnitude;
                        s.handAlong = -Vector3.Dot(toLeft, along);
                        s.pull = (target - lHand.position).magnitude;
                        s.reach = (target - lUpper.position).magnitude / (upperLen + lowerLen);
                        s.targetInside = torso.Any(c => (Physics.ClosestPoint(target, c, c.transform.position, c.transform.rotation) - target).sqrMagnitude < 1e-6f);
                        s.target = motion.transform.InverseTransformPoint(target);
                        s.rightHand = motion.transform.InverseTransformPoint(hand.position);
                        var rightBefore = hand.position;
                        var solveArgs = new object[] { null, null, null };
                        s.fit = (float)solve.Invoke(motion, solveArgs);
                        s.grip = motion.PoseGrip(1f);
                        s.shift = (hand.position - rightBefore).magnitude;
                        PlaceSword(sword, hand, bladeAxis, swordLength);
                        Physics.SyncTransforms();
                        Measure(groups, rest, s.on, s.onBody);
                        samples.Add(s);
                    }
                }

                // 동작마다 모아 적는다.
                Directory.CreateDirectory(Out);
                foreach (var old in Directory.GetFiles(Out, "*.png")) File.Delete(old);
                var tsv = new StringBuilder("clip\tframe\tbusy\tpull\treach\thandGap\thandAlong\ttargetInside\ttarget_x\ttarget_y\ttarget_z\thand_x\thand_y\thand_z");
                foreach (var a in Arms) tsv.Append($"\toff_{a}\ton_{a}");
                tsv.AppendLine();
                foreach (var s in samples)
                {
                    tsv.Append($"{s.clip}\t{s.frame}\t{(s.busy ? 1 : 0)}\t{s.pull:0.00}\t{s.reach:0.00}\t{s.handGap:0.00}\t{s.handAlong:0.00}\t{(s.targetInside ? 1 : 0)}\t{s.target.x:0.0}\t{s.target.y:0.0}\t{s.target.z:0.0}\t{s.rightHand.x:0.0}\t{s.rightHand.y:0.0}\t{s.rightHand.z:0.0}");
                    for (int i = 0; i < 7; i++) tsv.Append($"\t{s.off[i]:0.00}\t{s.on[i]:0.00}");
                    tsv.AppendLine();
                }
                File.WriteAllText(Path.Combine(Out, "samples.tsv"), tsv.ToString());

                float LeftMax(float[] d) => Mathf.Max(d[0], d[1], d[2], d[3]);
                float RightMax(float[] d) => Mathf.Max(d[4], d[5], d[6]);
                float Both(float[] d) => Mathf.Max(LeftMax(d), RightMax(d));
                string Worst(float[] d, G[] body, bool left)
                {
                    int from = left ? 0 : 4, to = left ? 4 : 7, best = from;
                    for (int i = from; i < to; i++) if (d[i] > d[best]) best = i;
                    return d[best] > 0.01f ? $"{Names[best]}→{Names[(int)body[best]]} {d[best]:0.00}" : "-";
                }
                // 두 손 쥐기가 쓰는 몸통 기둥(어깨 틀, 몸 한가운데 x = 0 칸과 x = ±5 칸)과 포 크기.
                if (Field(motion, "gripFrontZ") is float[,] columnFront && Field(motion, "gripBackZ") is float[,] columnBack)
                {
                    log.AppendLine($"두 손 쥐기의 몸통 기둥(높이: x=-5 / x=0 / x=+5 칸의 앞~뒤 z, m). 포 굵기 반 {(float)Field(motion, "gripCannonRadius"):0.0}, 포 긴 축 반 {((Vector3)Field(motion, "gripCannonAxis")).magnitude:0.0}");
                    for (int j = columnFront.GetLength(1) - 1; j >= 0; j -= 2)
                    {
                        string Cell(int i) => columnFront[i, j] > float.NegativeInfinity ? $"{columnFront[i, j]:0.0}~{columnBack[i, j]:0.0}" : "-";
                        log.AppendLine($"  {j - 22:+0;-0}: {Cell(9)} / {Cell(14)} / {Cell(19)}");
                    }
                }
                log.AppendLine();
                log.AppendLine("동작별(깊이 m, 바인드 자세에서 겹친 만큼 뺌). 끔 = 한 손(동작 그대로), 켬 = 두 손 쥐기. '깊은 장' = 왼팔 깊이 1m 넘는 장 수. 당김 = 왼손을 자루로 옮긴 거리");
                log.AppendLine("동작\t장\t쓰임\t왼팔 끔 최대\t왼팔 켬 최대\t깊은 장 끔/켬\t오른팔 끔 최대\t오른팔 켬 최대\t두 손 장(쥔 몫 0.5 넘음)\t대검 옮김 평균/최대\t자세로는 쥘 수 있는 장(들어맞음 0.5 넘음)");
                var byClip = samples.GroupBy(x => x.clip).ToList();
                var ranked = new List<(string clip, Sample s, float d, Sample most)>();
                foreach (var grp in byClip)
                {
                    var list = grp.ToList();
                    var offTop = list.OrderByDescending(x => LeftMax(x.off)).First();
                    var onTop = list.OrderByDescending(x => LeftMax(x.on)).First();
                    var rTop = list.OrderByDescending(x => RightMax(x.off)).First();
                    var rOnTop = list.OrderByDescending(x => RightMax(x.on)).First();
                    var clipObj = clips.First(c => c != null && c.name == grp.Key);
                    log.AppendLine($"{grp.Key}{(list[0].busy ? "(왼팔 바쁨: 게임에서는 두 손 쥐기 안 함)" : "")}\t{list.Count}\t{string.Join(",", uses[clipObj])}" +
                        $"\t{Worst(offTop.off, offTop.offBody, true)} @{offTop.frame}\t{Worst(onTop.on, onTop.onBody, true)} @{onTop.frame}" +
                        $"\t{list.Count(x => LeftMax(x.off) > 1f)}/{list.Count(x => LeftMax(x.on) > 1f)}" +
                        $"\t{Worst(rTop.off, rTop.offBody, false)} @{rTop.frame}" +
                        $"\t{Worst(rOnTop.on, rOnTop.onBody, false)} @{rOnTop.frame}\t{list.Count(x => x.grip > 0.5f)}\t{list.Average(x => x.shift):0.0}/{list.Max(x => x.shift):0.0}\t{list.Count(x => x.fit > 0.5f)}");
                    if (!list[0].busy)
                    {
                        var held = list.Where(x => x.grip > 0.01f).ToList();
                        if (held.Count > 0)
                        {
                            var worse = held.OrderByDescending(x => Both(x.on) - Both(x.off)).First();
                            var most = held.OrderByDescending(x => x.grip).ThenByDescending(x => x.frame).First();
                            ranked.Add((grp.Key, worse, Both(worse.on) - Both(worse.off), most));
                        }
                    }
                }
                var notBusy = samples.Where(x => !x.busy).ToList();
                var heldAll = notBusy.Where(x => x.grip > 0.01f).ToList();
                log.AppendLine();
                log.AppendLine($"모두(왼팔이 바쁜 동작 빼고) {notBusy.Count}장: 두 손으로 쥔 장(쥔 몫 0.5 넘음) {notBusy.Count(x => x.grip > 0.5f)}, 조금이라도 쥔 장 {heldAll.Count}");
                log.AppendLine($"팔(양쪽)이 몸에 1m 넘게 들어간 장: 끔 {notBusy.Count(x => Both(x.off) > 1f)}, 켬 {notBusy.Count(x => Both(x.on) > 1f)}; 0.3m 넘게 끔 {notBusy.Count(x => Both(x.off) > 0.3f)}, 켬 {notBusy.Count(x => Both(x.on) > 0.3f)}");
                log.AppendLine($"두 손 쥐기로 0.3m 넘게 더 깊어진 장 {heldAll.Count(x => Both(x.on) - Both(x.off) > 0.3f)}, 1m 넘게 {heldAll.Count(x => Both(x.on) - Both(x.off) > 1f)}; 쥔 장에서 대검을 옮긴 거리 평균 {(heldAll.Count > 0 ? heldAll.Average(x => x.shift) : 0f):0.0}m, 최대 {(heldAll.Count > 0 ? heldAll.Max(x => x.shift) : 0f):0.0}m");
                foreach (var arm in Arms)
                    log.AppendLine($"  {Names[(int)arm]}: 1m 넘는 장 끔 {notBusy.Count(x => x.off[(int)arm] > 1f)}, 켬 {notBusy.Count(x => x.on[(int)arm] > 1f)}");

                // 늘 나오는 동작(서 있기, 근접 공격, 걷기, 패턴 파일)은 가장 두 손으로 쥔 장을, 그 밖에는 두 손 쥐기로 가장 깊어진 장을 찍는다.
                var common = new[] { "GS_idle_1", "AN_slam", "AN_swing", "AN_kick", "GS_walk_1", "ST_1", "ST_3", "GS_casting_1" };
                var shots = common.Select(c => ranked.FirstOrDefault(r => r.clip == c)).Where(r => r.most != null).Select(r => r.most)
                    .Concat(ranked.Where(r => r.d > 0.3f).OrderByDescending(r => r.d).Take(6).Select(r => r.s)).ToList();
                log.AppendLine();
                log.AppendLine("찍은 장면(왼쪽 끔, 오른쪽 켬; 위에서부터 조종석, 보스의 왼쪽, 오른쪽 앞 윗몸, 위. 왼팔과 포는 빨갛게, 오른팔은 파랗게):");
                int n = 0;
                foreach (var shot in shots)
                {
                    var clip = clips.First(c => c != null && c.name == shot.clip);
                    int slot = clips.IndexOf(clip);
                    string file = $"{n++:00}_{shot.clip}_f{shot.frame}.png";
                    Render(motion, animator, graph, mixer, players, slot, clip, shot.frame, sword, hand, bladeAxis, swordLength, lUpper, Path.Combine(Out, file));
                    log.AppendLine($"{file}: 쥔 몫 {shot.grip:0.00}, 대검 옮김 {shot.shift:0.0}m, 왼팔 끔 {Worst(shot.off, shot.offBody, true)} 켬 {Worst(shot.on, shot.onBody, true)}, 오른팔 끔 {Worst(shot.off, shot.offBody, false)} 켬 {Worst(shot.on, shot.onBody, false)}");
                }
                File.WriteAllText(Path.Combine(Out, "summary.txt"), log.ToString());
                Debug.Log("BOSS_GRIP done\n" + log);
                if (graph.IsValid()) graph.Destroy();
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>red 아래의 뼈를 가장 크게 따르는 삼각형을 마지막 칸(하나 더 붙인 하위 메시)으로 옮긴다(그 칸에 색 재질을 끼운다). 옮긴 것이 있으면 true.</summary>
        static bool Split(Mesh mesh, SkinnedMeshRenderer skin, Transform red)
        {
            if (mesh == null || red == null) return false;
            var bones = skin.bones; var weights = skin.sharedMesh.boneWeights;
            if (weights.Length != mesh.vertexCount) return false;
            var isRed = new bool[bones.Length];
            for (int b = 0; b < bones.Length; b++) isRed[b] = bones[b] != null && bones[b].IsChildOf(red);
            var redTris = new List<int>();
            int count = mesh.subMeshCount;
            var kept = new List<int>[count];
            for (int s = 0; s < count; s++)
            {
                var tris = mesh.GetTriangles(s);
                kept[s] = new List<int>(tris.Length);
                for (int t = 0; t < tris.Length; t += 3)
                {
                    bool r = true;
                    for (int k = 0; k < 3 && r; k++) { int bi = weights[tris[t + k]].boneIndex0; r = bi >= 0 && bi < isRed.Length && isRed[bi]; }
                    (r ? redTris : kept[s]).AddRange(new[] { tris[t], tris[t + 1], tris[t + 2] });
                }
            }
            if (redTris.Count == 0) return false;
            mesh.subMeshCount = count + 1;
            for (int s = 0; s < count; s++) mesh.SetTriangles(kept[s], s);
            mesh.SetTriangles(redTris, count);
            return true;
        }

        /// <summary>피부 렌더러의 지금 자세를 뼈 무게대로 직접 계산한 월드 좌표 메시(읽을 수 없는 메시면 null).</summary>
        static Mesh Skin(SkinnedMeshRenderer skin)
        {
            var src = skin.sharedMesh;
            if (src == null || !src.isReadable) return null;
            var bones = skin.bones; var binds = src.bindposes; var weights = src.boneWeights;
            var verts = src.vertices; var normals = src.normals;
            var m = new Matrix4x4[bones.Length];
            for (int b = 0; b < bones.Length; b++) m[b] = bones[b] != null && b < binds.Length ? bones[b].localToWorldMatrix * binds[b] : skin.transform.localToWorldMatrix;
            var outV = new Vector3[verts.Length]; var outN = new Vector3[verts.Length];
            bool hasN = normals != null && normals.Length == verts.Length;
            if (weights.Length != verts.Length)
            {
                var whole = skin.transform.localToWorldMatrix;
                for (int i = 0; i < verts.Length; i++) { outV[i] = whole.MultiplyPoint3x4(verts[i]); if (hasN) outN[i] = whole.MultiplyVector(normals[i]).normalized; }
            }
            else
                for (int i = 0; i < verts.Length; i++)
                {
                    var w = weights[i];
                    Vector3 p = Vector3.zero, n = Vector3.zero;
                    void Add(int b, float k) { if (k <= 0f || b < 0 || b >= m.Length) return; p += m[b].MultiplyPoint3x4(verts[i]) * k; if (hasN) n += m[b].MultiplyVector(normals[i]) * k; }
                    Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                    float sum = w.weight0 + w.weight1 + w.weight2 + w.weight3;
                    outV[i] = sum > 1e-5f ? p / sum : p;
                    outN[i] = n.normalized;
                }
            var mesh = new Mesh { indexFormat = verts.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.vertices = outV;
            if (hasN) mesh.normals = outN;
            mesh.uv = src.uv;
            mesh.subMeshCount = src.subMeshCount;
            for (int s = 0; s < src.subMeshCount; s++) mesh.SetTriangles(src.GetTriangles(s), s);
            if (!hasN) mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>보스의 앞(땅에 눕힌 방향): 두 발에서 발끝 쪽. 못 재면 뿌리의 앞.</summary>
        static Vector3 Front(Animator animator, Transform root)
        {
            var lf = animator.GetBoneTransform(HumanBodyBones.LeftFoot); var rf = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            var lt = animator.GetBoneTransform(HumanBodyBones.LeftToes); var rt = animator.GetBoneTransform(HumanBodyBones.RightToes);
            if (lf != null && rf != null && lt != null && rt != null)
            {
                var d = lt.position + rt.position - lf.position - rf.position; d.y = 0f;
                if (d.sqrMagnitude > 0.01f) return d.normalized;
            }
            var f = root.forward; f.y = 0f;
            return f.normalized;
        }

        static void PlaceSword(Transform sword, Transform hand, Vector3 bladeAxis, float length)
        {
            if (sword == null) return;
            var along = hand.TransformDirection(bladeAxis).normalized;
            sword.SetPositionAndRotation(hand.position + along * (length * 0.5f), Quaternion.LookRotation(along, Vector3.up));
        }

        /// <summary>팔 부분마다 몸(몸통, 머리, 다리, 반대쪽 어깨)에 들어간 가장 깊은 깊이(바인드 자세에서 겹친 만큼 뺌)와 그 상대.</summary>
        static void Measure(Dictionary<G, List<MeshCollider>> groups, float[,] rest, float[] depth, G[] body)
        {
            foreach (var arm in Arms)
            {
                int i = (int)arm;
                depth[i] = 0f; body[i] = G.Torso;
                foreach (var b in BodyFor(arm))
                {
                    float d = Depth(groups[arm], groups[b]) - rest[i, (int)b];
                    if (d > depth[i]) { depth[i] = d; body[i] = b; }
                }
            }
        }

        static float Depth(List<MeshCollider> a, List<MeshCollider> b)
        {
            float best = 0f;
            foreach (var x in a)
            {
                if (x == null || !x.gameObject.activeInHierarchy) continue;
                var bx = x.bounds;
                foreach (var y in b)
                {
                    if (y == null || !y.gameObject.activeInHierarchy || !y.bounds.Intersects(bx)) continue;
                    if (Physics.ComputePenetration(x, x.transform.position, x.transform.rotation, y, y.transform.position, y.transform.rotation, out _, out float d) && d > best) best = d;
                }
            }
            return best;
        }

        /// <summary>피부 렌더러의 바인드 자세(모델의 처음 자세)로 뼈를 되돌린다. 부모부터.</summary>
        static void BindPose(Animator animator)
        {
            var pose = new Dictionary<Transform, Matrix4x4>();
            foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var bones = skin.bones; var binds = skin.sharedMesh != null ? skin.sharedMesh.bindposes : null;
                if (bones == null || binds == null) continue;
                for (int b = 0; b < bones.Length && b < binds.Length; b++)
                    if (bones[b] != null && !pose.ContainsKey(bones[b])) pose[bones[b]] = skin.transform.localToWorldMatrix * binds[b].inverse;
            }
            int DepthOf(Transform t) { int d = 0; for (var c = t; c != null; c = c.parent) d++; return d; }
            foreach (var pair in pose.OrderBy(p => DepthOf(p.Key)))
            {
                var m = pair.Value;
                pair.Key.SetPositionAndRotation(m.GetColumn(3), m.rotation);
            }
        }

        static void Pose(PlayableGraph graph, AnimationMixerPlayable mixer, List<AnimationClipPlayable> players, int slot, AnimationClip clip, int frame)
        {
            for (int j = 0; j < players.Count; j++) mixer.SetInputWeight(j, j == slot ? 1f : 0f);
            players[slot].SetTime(Mathf.Min(clip.length, frame / clip.frameRate));
            graph.Evaluate(0f);
        }

        static void Render(BossMotion motion, Animator animator, PlayableGraph graph, AnimationMixerPlayable mixer, List<AnimationClipPlayable> players, int slot, AnimationClip clip, int frame,
            Transform sword, Transform hand, Vector3 bladeAxis, float swordLength, Transform lUpper, string path)
        {
            var root = motion.transform;
            // 보스 밖의 것은 감추고, 조명과 바탕을 단순하게.
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (!r.transform.IsChildOf(root) || r.name.StartsWith("[hit]")) r.enabled = false;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) l.enabled = false;
            var lightObject = new GameObject("Grip light");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.3f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.45f, 0.48f);
            RenderSettings.fog = false;
            var cameraObject = new GameObject("Grip camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.55f, 0.6f, 0.65f);
            camera.nearClipPlane = 0.3f; camera.farClipPlane = 1000f;
            var rt = new RenderTexture(Cell, Cell, 24);
            camera.targetTexture = rt;

            var fwd = Front(animator, root);
            var right = Vector3.Cross(Vector3.up, fwd);
            var o = root.position;
            var views = new (Vector3 eye, Vector3 look, float fov)[]
            {
                (o + fwd * 24f + Vector3.up * 30f, o + Vector3.up * 20f, 80f),
                (o - right * 45f + fwd * 6f + Vector3.up * 24f, o + Vector3.up * 22f, 50f),
                (o + right * 22f + fwd * 22f + Vector3.up * 34f, o + Vector3.up * 30f, 50f),
                (o + Vector3.up * 75f + fwd * 4f, o + Vector3.up * 20f, 40f),
            };
            // 왼팔과 포를 빨갛게 칠한다(바탕 재질을 복사해 무늬를 빼고 색만).
            var anyMat = root.GetComponentsInChildren<SkinnedMeshRenderer>(false).SelectMany(s => s.sharedMaterials).FirstOrDefault(m => m != null);
            var red = anyMat != null ? new Material(anyMat) : new Material(Shader.Find("Standard"));
            foreach (var tex in new[] { "_MainTex", "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_EmissionMap", "_OcclusionMap" }) if (red.HasProperty(tex)) red.SetTexture(tex, null);
            foreach (var col in new[] { "_Color", "_BaseColor" }) if (red.HasProperty(col)) red.SetColor(col, new Color(0.9f, 0.12f, 0.1f));
            if (red.HasProperty("_EmissionColor")) red.SetColor("_EmissionColor", Color.black);
            red.DisableKeyword("_EMISSION");
            var blue = new Material(red);
            foreach (var col in new[] { "_Color", "_BaseColor" }) if (blue.HasProperty(col)) blue.SetColor(col, new Color(0.15f, 0.35f, 0.95f));
            var rUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var cannon = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Boss cannon");
            var cannonRenderers = cannon != null ? cannon.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
            var cannonMats = cannonRenderers.Select(r => r.sharedMaterials).ToArray();
            foreach (var r in cannonRenderers) r.sharedMaterials = Enumerable.Repeat(red, r.sharedMaterials.Length).ToArray();
            light.transform.rotation = Quaternion.LookRotation(-fwd * 0.6f + right * 0.3f + Vector3.down * 0.7f);
            var sheet = new Texture2D(Cell * 2, Cell * views.Length, TextureFormat.RGB24, false);
            for (int col = 0; col < 2; col++)
            {
                Pose(graph, mixer, players, slot, clip, frame);
                if (col == 1) motion.PoseGrip(1f);
                PlaceSword(sword, hand, bladeAxis, swordLength);
                var frozen = new List<GameObject>();
                var skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(false).Where(s => s.enabled).ToList();
                foreach (var skin in skins)
                {
                    // 창 없는 Unity에서는 피부가 다시 계산되지 않는다. 뼈대로 직접 꼭짓점을 옮겨 월드 좌표의 굳은 메시를 만든다(BakeMesh는 보스의 배율이 두 번 들어갔다).
                    var mesh = Skin(skin);
                    if (mesh == null) continue;
                    int own = mesh.subMeshCount;
                    bool hasRed = Split(mesh, skin, lUpper);
                    bool hasBlue = Split(mesh, skin, rUpper);
                    var copy = new GameObject("Frozen");
                    copy.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mats = skin.sharedMaterials.ToList();
                    while (mats.Count < own) mats.Add(mats.Count > 0 ? mats[mats.Count - 1] : red);
                    if (mats.Count > own) mats.RemoveRange(own, mats.Count - own);
                    if (hasRed) mats.Add(red);
                    if (hasBlue) mats.Add(blue);
                    copy.AddComponent<MeshRenderer>().sharedMaterials = mats.ToArray();
                    skin.enabled = false;
                    frozen.Add(copy);
                }
                for (int row = 0; row < views.Length; row++)
                {
                    var v = views[row];
                    camera.fieldOfView = v.fov;
                    camera.transform.SetPositionAndRotation(v.eye, Quaternion.LookRotation(v.look - v.eye));
                    camera.Render();
                    RenderTexture.active = rt;
                    sheet.ReadPixels(new Rect(0, 0, Cell, Cell), col * Cell, (views.Length - 1 - row) * Cell);
                }
                foreach (var copy in frozen) { Object.DestroyImmediate(copy.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(copy); }
                foreach (var skin in skins) skin.enabled = true;
            }
            // 가운데 세로줄(끔 | 켬).
            for (int y = 0; y < sheet.height; y++) for (int x = Cell - 2; x < Cell + 2; x++) sheet.SetPixel(x, y, Color.black);
            sheet.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            camera.targetTexture = null;
            for (int i = 0; i < cannonRenderers.Length; i++) cannonRenderers[i].sharedMaterials = cannonMats[i];
            Object.DestroyImmediate(red);
            Object.DestroyImmediate(blue);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(cameraObject);
            Object.DestroyImmediate(lightObject);
        }
    }
}
