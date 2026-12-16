"""Encode the Unity cockpit performance at its recorded speed with a Korean cue strip."""

import csv
import itertools
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
WORK = ROOT / "Game/Logs/Foundry"
OUT = ROOT / "SourceAssets/BossMotion/Foundry"
FPS = 30
WHITE, DIM, GREEN, AMBER = "F4F6F5", "9DB1BA", "CCF67A", "FFBB76"


def cue(row):
    clip, t, act, hp, text = row[1], float(row[2]), row[3], row[4], row[9]
    intro = len(row) > 12 and row[12] == "True"
    take = row[14] if len(row) > 14 else clip
    tag = "1막    검" if act == "1" else "2막    주먹"
    highlight = GREEN
    if intro:
        tag = "등장"
        text = {"arrival":"기동    /    시선 고정", "boost":"추진 접근"}.get(clip,"착지    /    간격 좁히기")
    elif take == "clash":
        tag, highlight = "막 전환", AMBER
        if 8.0 <= t < 9.4:
            text = "검을 맞대고 파고드는 보스"
        elif 9.4 <= t < 10.75:
            text = "양팔로 받아내고 밀어내기"
        elif 10.75 <= t < 12.2:
            text = "다시 눌리는 검"
    elif text in ("양손 반격 기회", "양팔 충전", "양손 펀치", "양손 펀치 적중"):
        tag = "결전"
        text = {
            "양손 반격 기회": "마지막 방어 성공    /    반격 기회",
            "양팔 충전": "두 주먹을 당겨 충전",
            "양손 펀치": "두 주먹을 동시에 뻗기",
            "양손 펀치 적중": "양손 펀치    /    마지막 일격",
        }[text]
    elif take == "collapse":
        tag = "결전"
        if text == "완료":
            text = "기체 정지"
    elif clip == "break":
        tag = "막 전환"
        highlight = AMBER
        if t < 0.94:
            text = "반격에 밀려난 보스"
        elif t < 2.85:
            text = "충격과 자세 회복"
        elif t < 4.65:
            text = "추진기 재점화"
        elif act == "1":
            text = "힘겨루기"
        elif t < 6.9:
            text = "플레이어의 검 파손"
        else:
            text = "서쪽 야드로 밀려나는 기체"
    elif clip == "fall":
        tag = "결전"
        if t < 1.5:
            text = "마지막 일격"
        elif t < 2.9:
            text = "검을 놓치고 무릎이 꺾인다"
        elif t < 4.6:
            text = "앞으로 쓰러지는 보스"
        else:
            text = "기체 정지"
    elif clip == "ranged":
        highlight = AMBER
        text = (
            "왼팔 충전    /    조준 고정"
            if t < 1.6
            else (
                "원거리 한 발    /    옆으로 회피"
                if act == "1"
                else "원거리 한 발    /    방패 방어"
            )
        )
    elif text in ("검 반격", "주먹 반격", "한 걸음 전진"):
        text = "한 걸음 전진 후 반격" if clip == "shoulder" else "반격 기회"
    elif text == "전체 방어 성공":
        text = "전부 막기    /    보스가 균형을 잃는다"
    elif text == "첫 방어와 연결":
        if clip == "cross":
            text = "첫 타 방어    /    왼손으로 다시 잡기" if t < 3.5 else "양손 내려찍기"
        else:
            text = "첫 타 방어    /    이어지는 올려베기"
    elif clip == "boost":
        text = "추진 이동    /    간격 좁히기" if text == "추진 접근" else "추진 이동    /    거리 벌리기"
        if act == "2" and row[13] == "1":
            text = "고로 옆 야드    /    추진기로 추격"
    elif clip == "jump":
        text = "도약 준비" if t < 1.5 else "도약 내려찍기"
    elif clip == "lunge":
        text = "두 손으로 검 낮추기" if t < 1.35 else "돌진 베기"
    elif clip == "arrival":
        text = "보스 기동"
    elif clip == "walk" and text == "거리 조절":
        text = "공격 거리 확보"
    return tag, text, hp, highlight


def draw(text, x, y, size, color):
    font = r"C\:/Windows/Fonts/malgunbd.ttf"
    return (
        f"drawtext=fontfile='{font}':text='{text}':expansion=none:fontcolor=0x{color}"
        f":fontsize={size}:x={x}:y={y}"
    )


def filters(rows):
    items = [
        "scale=in_range=full:out_range=tv",
        "format=yuv420p",
        "setsar=1",
        "pad=1440:1008:0:0:color=0x10171B",
        "drawbox=x=198:y=932:w=2:h=43:color=0x40515B:t=fill",
        draw("BOSS", 1192, 945, 22, DIM),
    ]
    for field in ("act", "cue", "hp"):

        def stamp(row, field=field):
            tag, text, hp, color = cue(row)
            return {
                "act": draw(tag, 45, 938, 32, color),
                "cue": draw(text, 238, 936, 35, WHITE),
                "hp": draw(f"{hp} %", "1390-text_w", 936, 34, WHITE),
            }[field]

        # Don't flash a second walk cue when the facing passes a threshold mid-step.
        spans = []
        for label, values in itertools.groupby(rows, key=stamp):
            length = sum(1 for _ in values)
            if field == "cue" and length < FPS // 2 and spans:
                label = spans[-1][0]
            spans.append((label, length))
        start = 0
        for label, length in spans:
            stop = start + length
            items.append(label + f":enable='between(n,{start},{stop - 1})'")
            start = stop
    return ",".join(items)


def chapters(rows):
    """Use the recorded transitions for frame-accurate chapter navigation."""
    headings = {
        "등장": "전장 진입",
        "1막    검": "1막 · 검",
        "막 전환": "반격과 힘겨루기",
        "2막    주먹": "2막 · 주먹",
        "결전": "양손 펀치와 엔딩",
    }
    output = [";FFMETADATA1", "title=안성제철 · 보스전"]
    start = 0
    for tag, group in itertools.groupby(rows, key=lambda row: cue(row)[0]):
        stop = start + sum(1 for _ in group)
        output.extend(
            [
                "[CHAPTER]",
                f"TIMEBASE=1/{FPS}",
                f"START={start}",
                f"END={stop}",
                f"title={headings[tag]}",
            ]
        )
        print(f"{start / FPS:6.2f} s  {headings[tag]}")
        start = stop
    return "\n".join(output) + "\n"


def guard_review():
    """Sync the two cameras by their recorded state before slowing both to half speed."""
    work = WORK / "long"

    def take(camera):
        with (work / f"{camera}.tsv").open(encoding="utf-8-sig") as file:
            return list(csv.reader(file, delimiter="\t"))

    rows = take("eye")
    attack = next(i for i, row in enumerate(rows) if row[1] == "cross")
    hit = next(i for i, row in enumerate(rows) if row[1] == "hurt")
    start, end = attack - 18, hit + 70
    if take("stride")[start:end] != rows[start:end]:
        raise ValueError("Re-record the two cameras with the same Foundry performance")
    cues = [
        (start, "몸을 낮추고 뒤로 크게 빼기"),
        (attack + 46, "사선 베기    /    첫 방어"),
        (attack + 77, "검을 흘리며 왼손 다시 붙이기"),
        (attack + 114, "두 손으로 들어 올려 내려찍기"),
        (attack + 150, "마지막 방어    /    반동과 휘청임"),
        (attack + 208, "반격 기회"),
        (hit, "피격 후 한 발 물러서기"),
        (hit + 40, "자세 회복과 다음 이동"),
    ]
    cmd = ["ffmpeg", "-nostdin", "-y", "-loglevel", "error", "-xerror"]
    layers = []
    for i, name in enumerate(("eye", "stride")):
        cmd += [
            "-threads", "2", "-framerate", str(FPS // 2), "-start_number", str(start),
            "-t", str((end - start) / (FPS / 2)), "-i", str(work / name / "f%04d.jpg"),
        ]
        layers.append(
            f"[{i}:v]scale=960:600:in_range=full:out_range=tv,setsar=1,format=yuv420p[{name}]"
        )
    overlay = [
        "[eye][stride]hstack=inputs=2:shortest=1",
        "pad=1920:784:0:72:color=0x10171B",
        "drawbox=x=959:y=72:w=2:h=600:color=0x10171B:t=fill",
        draw("조종석", 45, 22, 30, WHITE),
        draw("전신", 1005, 22, 30, WHITE),
        draw("0.5 ×", "1875-text_w", 22, 30, GREEN),
    ]
    for n, ((i, text), (j, _)) in enumerate(itertools.pairwise(cues + [(end, "")]), 1):
        enable = f":enable='between(n,{i-start},{j-start-1})'"
        overlay += [draw(f"{n:02}", 48, 705, 34, GREEN) + enable,
                    draw(text, 139, 705, 34, WHITE) + enable]
    graph = work / "guard-split.txt"
    graph.write_text(";".join(layers + [",".join(overlay) + "[v]"]), encoding="utf-8")
    OUT.mkdir(parents=True, exist_ok=True)
    subprocess.run(cmd + [
        "-filter_complex_threads", "4", "-filter_complex_script", str(graph), "-map", "[v]",
        "-frames:v", str(end-start), "-an", "-threads", "6", "-c:v", "libx264", "-crf", "17",
        "-preset", "veryfast", "-movflags", "+faststart", str(OUT / "Foundry_GuardReview.mp4"),
    ], check=True)


def main():
    if "--guard" in sys.argv:
        return guard_review()
    short = "--short" in sys.argv
    work = WORK if short else WORK / "long"
    with (work / "eye.tsv").open(encoding="utf-8-sig") as file:
        rows = list(csv.reader(file, delimiter="\t"))
    assert rows[-1][9] == "완료"
    # A stale capture from the single-arm cut must not replace the new reel.
    charge = next(i for i, row in enumerate(rows) if row[9] == "양팔 충전")
    impact = next(i for i, row in enumerate(rows) if row[9] == "양손 펀치 적중")
    assert abs(impact - charge - 2 * FPS) <= 1
    assert all(row[4] == ("20" if short else "10") for row in rows[charge:impact])
    assert rows[impact][4] == "0"
    if not short:
        assert [int(k) for k, _ in itertools.groupby(row[4] for row in rows)] == [
            100,
            85,
            70,
            55,
            40,
            30,
            20,
            10,
            0,
        ]
        assert 120 * FPS <= len(rows) <= 150 * FPS
    for i, row in enumerate(rows):
        assert i == int(row[0]) and (work / f"eye/f{i:04}.jpg").is_file(), i
    OUT.mkdir(parents=True, exist_ok=True)
    path = OUT / ("Foundry_Duel.mp4" if short else "Foundry_Full.mp4")
    # Keep Unicode and long drawtext expressions out of the Windows command line.
    graph = work / "titles.txt"
    graph.write_text(filters(rows), encoding="utf-8")
    marks = work / "chapters.txt"
    marks.write_text(chapters(rows), encoding="utf-8")
    subprocess.run(
        [
            "ffmpeg",
            "-nostdin",
            "-loglevel",
            "error",
            "-xerror",
            "-y",
            "-framerate",
            str(FPS),
            "-start_number",
            "0",
            "-i",
            str(work / "eye/f%04d.jpg"),
            "-i",
            str(marks),
            "-map",
            "0:v:0",
            "-map_metadata",
            "1",
            "-map_chapters",
            "1",
            "-filter_threads",
            "4",
            "-filter_script:v",
            str(graph),
            "-an",
            "-frames:v",
            str(len(rows)),
            "-c:v",
            "libx264",
            "-threads",
            "6",
            "-preset",
            "veryfast",
            "-crf",
            "18" if not short else "16",
            "-movflags",
            "+faststart",
            str(path),
        ],
        check=True,
    )
    probe = subprocess.check_output(
        [
            "ffprobe",
            "-v",
            "error",
            "-select_streams",
            "v:0",
            "-show_entries",
            "stream=nb_frames",
            "-of",
            "csv=p=0",
            str(path),
        ]
    )
    assert int(probe) == len(rows)
    print(path, len(rows), "frames", len(rows) / FPS, "seconds")


if __name__ == "__main__":
    main()
