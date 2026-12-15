"""Encode the Unity cockpit performance at its recorded speed with a Korean cue strip."""

import csv
import itertools
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
WORK = ROOT / "Game/Logs/Foundry"
OUT = ROOT / "SourceAssets/BossMotion/Foundry"
FPS = 30
WHITE, DIM, GREEN, AMBER = "F4F6F5", "9DB1BA", "CCF67A", "FFBB76"


def cue(row):
    clip, t, act, hp, text = row[1], float(row[2]), row[3], row[4], row[9]
    tag = "1막    검" if act == "1" else "2막    주먹"
    highlight = GREEN
    if clip == "break":
        tag = "막 전환"
        highlight = AMBER
        if t < 0.94:
            text = "반격에 밀려난 보스"
        elif t < 2.85:
            text = "조립동 외벽 붕괴"
        elif t < 4.65:
            text = "추진기 재점화"
        elif act == "1":
            text = "힘겨루기"
        else:
            text = "플레이어의 검 파손"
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
            else "원거리 한 발    /    옆으로 회피"
        )
    elif text in ("검 반격", "주먹 반격", "한 걸음 전진"):
        text = "한 걸음 전진 후 반격" if clip == "shoulder" else "반격 기회"
    elif text == "전체 방어 성공":
        text = "전부 막기    /    보스가 균형을 잃는다"
    elif text == "첫 방어와 연결":
        text = "첫 타 방어    /    이어지는 " + (
            "내려찍기" if clip == "cross" else "올려베기"
        )
    elif clip == "boost":
        text = "추진 이동    /    거리 벌리기"
    elif clip == "jump":
        text = "도약 준비" if t < 1.5 else "도약 내려찍기"
    elif clip == "lunge":
        text = "자세 낮추기" if t < 1.35 else "돌진 베기"
    elif clip == "arrival":
        text = "보스 기동"
    elif clip == "walk":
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

        start = 0
        for label, values in itertools.groupby(rows, key=stamp):
            stop = start + sum(1 for _ in values)
            items.append(label + f":enable='between(n,{start},{stop - 1})'")
            start = stop
    return ",".join(items)


def main():
    with (WORK / "eye.tsv").open(encoding="utf-8-sig") as file:
        rows = list(csv.reader(file, delimiter="\t"))
    assert rows[-1][9] == "완료"
    for i, row in enumerate(rows):
        assert i == int(row[0]) and (WORK / f"eye/f{i:04}.jpg").is_file(), i
    OUT.mkdir(parents=True, exist_ok=True)
    path = OUT / "Foundry_Duel.mp4"
    # Keep Unicode and long drawtext expressions out of the Windows command line.
    graph = WORK / "titles.txt"
    graph.write_text(filters(rows), encoding="utf-8")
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
            str(WORK / "eye/f%04d.jpg"),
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
            "16",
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
