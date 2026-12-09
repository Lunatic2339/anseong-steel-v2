using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 줄 파일(팀원이 기획 문서 7절의 줄을 한 동작으로 이어 만든 ST_1~6)의 프레임 표를 일격마다의 토막(<see cref="BossMotion.ChainBeat"/>)으로 바꾼다.
    /// 표는 팀원에게 보낸 프레임-표.csv 그대로다(team-handoff-20261204/동작-다듬기): 파일, 몇째 일격, 들기 시작, 다 든 순간, 닿는 순간, 거두기 끝.
    /// 팀원이 채우는 것은 "다 든 순간"과 "닿는 순간"뿐이고, 빈 칸은 아래처럼 메운다.
    /// 첫 일격은 파일의 처음(서 있기)에서, 마지막 일격은 파일의 끝(서 있기)에서 끝난다.
    /// 일격과 일격 사이의 경계는 앞 일격이 닿는 순간과 다음 일격을 다 든 순간의 가운데다(거두는 움직임이 그대로 드는 움직임이라 따로 정할 자리가 없다).
    /// "다 든 순간"에 15~30처럼 범위를 적었으면 그 구간을 든 채 버티는 것으로 본다(모아 베기, `…`의 멈춤).
    /// </summary>
    public static class BossChainTable
    {
        /// <summary>그 줄의 일격들(<see cref="GruntDuel"/>이 그 줄을 짤 때의 갈리지 않은 차례. 문서 7절의 표).</summary>
        public static GruntAttack[] BeatsOf(BossLine line)
        {
            switch (line)
            {
                case BossLine.LeftRight: return new[] { GruntAttack.Slam, GruntAttack.Swing };
                case BossLine.PushCut: return new[] { GruntAttack.Kick, GruntAttack.Slam };
                case BossLine.Offbeat: return new[] { GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Slam };
                case BossLine.ShieldBreak: return new[] { GruntAttack.Swing, GruntAttack.LowCut, GruntAttack.BigSlam };
                case BossLine.SweepEnd: return new[] { GruntAttack.Swing, GruntAttack.Backhand, GruntAttack.Sweep };
                case BossLine.Flurry: return new[] { GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Slam, GruntAttack.Swing, GruntAttack.BigSlam };
                default: return new GruntAttack[0];
            }
        }

        /// <summary>표의 한 줄. 프레임 번호, 비어 있으면 -1.</summary>
        public struct Row
        {
            public string file;
            public int beat;
            public float start, ready, holdUntil, hit, end;
        }

        /// <summary>파일 이름(ST_3.fbx, ST_3, st3)에서 줄 번호를 읽는다. 줄 파일이 아니면 None.</summary>
        public static BossLine LineOf(string file)
        {
            if (string.IsNullOrEmpty(file)) return BossLine.None;
            string name = System.IO.Path.GetFileNameWithoutExtension(file.Trim()).ToUpperInvariant();
            if (!name.StartsWith("ST")) return BossLine.None;
            int n = LeadingInt(name.Substring(2).TrimStart('_', '-', ' '));
            return n >= 1 && n <= 6 ? (BossLine)n : BossLine.None;
        }

        /// <summary>프레임 표(CSV 글)에서 줄 파일의 줄만 읽는다. 머리줄의 이름으로 칸을 찾는다(칸의 차례가 바뀌어도 된다).</summary>
        public static List<Row> Read(string csv)
        {
            var rows = new List<Row>();
            var table = Parse(csv);
            if (table.Count == 0) return rows;
            var head = table[0];
            int Col(string name) { for (int i = 0; i < head.Count; i++) if (head[i].Trim().TrimStart('﻿') == name) return i; return -1; }
            int file = Col("파일"), beat = Col("몇째 일격"), start = Col("들기 시작"), ready = Col("다 든 순간"), hit = Col("닿는 순간"), end = Col("거두기 끝");
            if (file < 0 || beat < 0 || ready < 0 || hit < 0) return rows;
            string Cell(List<string> r, int i) => i >= 0 && i < r.Count ? r[i] : "";
            for (int i = 1; i < table.Count; i++)
            {
                var r = table[i];
                if (LineOf(Cell(r, file)) == BossLine.None) continue;
                Span(Cell(r, ready), out float readyAt, out float holdAt);
                Span(Cell(r, hit), out float hitFrom, out float hitTo);
                Span(Cell(r, start), out float startAt, out _);
                Span(Cell(r, end), out float endAt, out _);
                rows.Add(new Row
                {
                    file = Cell(r, file).Trim(), beat = LeadingInt(Cell(r, beat)),
                    start = startAt, ready = readyAt, holdUntil = holdAt > readyAt ? holdAt : -1f,
                    // 닿는 순간을 범위로 적었으면 그 가운데.
                    hit = hitTo > hitFrom ? (hitFrom + hitTo) * 0.5f : hitFrom, end = endAt,
                });
            }
            return rows;
        }

        /// <summary>
        /// 줄 파일 하나의 토막들을 만든다. frames는 그 동작의 프레임 수(길이 × 초당 장수). rows는 그 파일의 줄들(몇째 일격 차례가 아니어도 된다).
        /// 닿는 순간이 빈 일격은 토막을 만들지 않는다(그 일격부터는 낱 동작을 쓴다).
        /// </summary>
        public static BossMotion.Chain Build(BossLine line, AnimationClip clip, float frames, IList<Row> rows)
        {
            var attacks = BeatsOf(line);
            var chain = new BossMotion.Chain { line = line, clip = clip, beats = new BossMotion.ChainBeat[attacks.Length] };
            if (frames <= 0f) return chain;
            var by = new Row?[attacks.Length];
            foreach (var r in rows)
                if (r.beat >= 1 && r.beat <= attacks.Length) by[r.beat - 1] = r;
            float F(float frame) => Mathf.Clamp01(frame / frames);
            for (int b = 0; b < attacks.Length; b++)
            {
                if (by[b] == null || by[b].Value.hit < 0f) break;
                var r = by[b].Value;
                float hit = F(r.hit);
                float start = r.start >= 0f ? F(r.start) : b == 0 ? 0f : chain.beats[b - 1].end;
                float ready = r.ready >= 0f ? F(r.ready) : Mathf.Lerp(start, hit, 0.6f);
                float end = 1f;
                var next = b + 1 < attacks.Length ? by[b + 1] : null;
                if (r.end >= 0f) end = F(r.end);
                else if (next != null && next.Value.start >= 0f) end = F(next.Value.start);
                else if (next != null && next.Value.hit >= 0f)
                {
                    float nextReady = next.Value.ready >= 0f ? F(next.Value.ready) : Mathf.Lerp(hit, F(next.Value.hit), 0.6f);
                    end = (hit + nextReady) * 0.5f;
                }
                ready = Mathf.Clamp(ready, start, hit);
                end = Mathf.Max(end, hit);
                chain.beats[b] = new BossMotion.ChainBeat
                {
                    attack = attacks[b], start = start, ready = ready, hit = hit, end = end,
                    holdUntil = r.holdUntil >= 0f ? Mathf.Clamp(F(r.holdUntil), ready, hit) : 0f,
                    // 모아 베기는 오래 버틴다: 버티는 구간을 더 천천히 늘여 튼다.
                    holdSpeed = attacks[b] == GruntAttack.BigSlam ? 0.25f : 0.4f,
                };
            }
            return chain;
        }

        /// <summary>"12", "15~30 (버티는 구간)", "0.45~0.55" 같은 칸에서 앞 숫자와 뒤 숫자를 읽는다. 없으면 -1.</summary>
        static void Span(string cell, out float from, out float to)
        {
            from = -1f; to = -1f;
            if (string.IsNullOrWhiteSpace(cell)) return;
            var numbers = new List<float>();
            var sb = new StringBuilder();
            foreach (char c in cell + " ")
            {
                if (char.IsDigit(c) || c == '.') { sb.Append(c); continue; }
                if (sb.Length > 0 && float.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) numbers.Add(v);
                sb.Clear();
                // 괄호 뒤는 메모다.
                if (c == '(' || numbers.Count >= 2) break;
            }
            if (numbers.Count > 0) from = numbers[0];
            if (numbers.Count > 1) to = numbers[1];
        }

        static int LeadingInt(string s)
        {
            int n = 0, digits = 0;
            foreach (char c in s.Trim())
            {
                if (!char.IsDigit(c)) break;
                n = n * 10 + (c - '0'); digits++;
            }
            return digits > 0 ? n : -1;
        }

        /// <summary>CSV를 칸으로 나눈다(큰따옴표로 묶은 칸 안의 쉼표와 줄바꿈, 두 겹 큰따옴표).</summary>
        static List<List<string>> Parse(string csv)
        {
            var table = new List<List<string>>();
            if (string.IsNullOrEmpty(csv)) return table;
            var row = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < csv.Length; i++)
            {
                char c = csv[i];
                if (quoted)
                {
                    if (c == '"' && i + 1 < csv.Length && csv[i + 1] == '"') { cell.Append('"'); i++; }
                    else if (c == '"') quoted = false;
                    else cell.Append(c);
                    continue;
                }
                if (c == '"') quoted = true;
                else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
                else if (c == '\n' || c == '\r')
                {
                    if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++;
                    row.Add(cell.ToString()); cell.Clear();
                    if (row.Count > 1 || row[0].Length > 0) table.Add(row);
                    row = new List<string>();
                }
                else cell.Append(c);
            }
            row.Add(cell.ToString());
            if (row.Count > 1 || row[0].Length > 0) table.Add(row);
            return table;
        }
    }
}
