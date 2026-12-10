# -*- coding: utf-8 -*-
"""
보스 찍기(CaptureBossAct1OnMap -motionStrips)가 남긴 조종석 연속 사진을 장면마다 이름표를 붙여 영상 하나로 묶는다.

쓰는 법:
  python Tools/boss-strip-reel.py <목록.txt> <나올 영상.mp4> [--since <파일>] [--fps 25] [--view p1|front|side]

목록.txt: 한 줄에 "찍기 이름<TAB>제목<TAB>설명". 빈 줄과 #으로 시작하는 줄은 건너뛴다.
  찍기 이름은 strips/<이름>-p1-000.png 의 <이름>이다(BOSS_STRIP에 준 이름, doc1o 처럼).
--since: 이 파일보다 나중에 찍힌 사진만 쓴다(예전 찍기의 사진이 섞이지 않게).
--view: 어느 사진을 묶는가. p1 = 조종석(기본), front = 보스 정면 몸 전체(BOSS_FRONT=1로 찍은 것), side = 옆.
장면마다 1.2초 제목 화면을 앞에 두고, 사진 위에 작은 이름표를 붙인다. 사진이 없는 장면은 건너뛰고 알린다.
"""
import os
import subprocess
import sys
import tempfile

STRIPS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Game", "Logs", "BossAct1CaptureOnMap", "strips")
FONT = "C\\:/Windows/Fonts/malgunbd.ttf" if os.path.exists("C:/Windows/Fonts/malgunbd.ttf") else "C\\:/Windows/Fonts/malgun.ttf"
W, H = 1280, 800


def frames_of(name, since, view="p1"):
    out = []
    i = 0
    while True:
        p = os.path.join(STRIPS, f"{name}-{view}-{i:03d}.png")
        if not os.path.exists(p) or (since and os.path.getmtime(p) < since):
            break
        out.append(p)
        i += 1
    return out


def text_file(folder, text):
    fd, path = tempfile.mkstemp(suffix=".txt", dir=folder)
    with os.fdopen(fd, "w", encoding="utf-8") as fh:
        fh.write(text)
    return path.replace("\\", "/").replace(":", "\\:")


def run(args):
    r = subprocess.run(args, capture_output=True, text=True, encoding="utf-8", errors="replace")
    if r.returncode != 0:
        print(r.stderr[-2000:])
        raise SystemExit(f"ffmpeg 실패: {' '.join(args[:6])} …")


def main():
    # 창(cp949)에 —(줄표) 같은 글자를 찍다가 멈추지 않게.
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    if len(sys.argv) < 3:
        print(__doc__)
        return 2
    listing, output = sys.argv[1], sys.argv[2]
    since = None
    fps = 25
    view = "p1"
    if "--since" in sys.argv:
        since = os.path.getmtime(sys.argv[sys.argv.index("--since") + 1])
    if "--fps" in sys.argv:
        fps = int(sys.argv[sys.argv.index("--fps") + 1])
    if "--view" in sys.argv:
        view = sys.argv[sys.argv.index("--view") + 1]
    rows = []
    with open(listing, encoding="utf-8") as fh:
        for line in fh:
            line = line.rstrip("\n")
            if not line.strip() or line.lstrip().startswith("#"):
                continue
            parts = line.split("\t")
            rows.append((parts[0].strip(), parts[1].strip() if len(parts) > 1 else parts[0], parts[2].strip() if len(parts) > 2 else ""))
    work = tempfile.mkdtemp(prefix="reel-")
    segments = []
    for n, (name, title, note) in enumerate(rows):
        frames = frames_of(name, since, view)
        if not frames:
            print(f"사진 없음, 건너뜀: {name}")
            continue
        title_txt = text_file(work, title)
        note_txt = text_file(work, note or " ")
        label_txt = text_file(work, f"{title}")
        # 제목 화면(1.2초)
        card = os.path.join(work, f"{n:02d}-card.mp4")
        run(["ffmpeg", "-v", "error", "-y", "-f", "lavfi", "-i", f"color=c=0x101418:s={W}x{H}:r={fps}:d=1.2",
             "-vf", f"drawtext=fontfile='{FONT}':textfile='{title_txt}':fontcolor=white:fontsize=46:x=(w-text_w)/2:y=h/2-60,"
                    f"drawtext=fontfile='{FONT}':textfile='{note_txt}':fontcolor=0xb0c4cc:fontsize=26:x=(w-text_w)/2:y=h/2+10",
             "-c:v", "libx264", "-pix_fmt", "yuv420p", "-r", str(fps), card])
        # 사진들
        listfile = os.path.join(work, f"{n:02d}-frames.txt")
        with open(listfile, "w", encoding="utf-8") as fh:
            for p in frames:
                fh.write(f"file '{os.path.abspath(p).replace(chr(92), '/')}'\nduration {1.0 / fps:.5f}\n")
            fh.write(f"file '{os.path.abspath(frames[-1]).replace(chr(92), '/')}'\n")
        clip = os.path.join(work, f"{n:02d}-clip.mp4")
        run(["ffmpeg", "-v", "error", "-y", "-f", "concat", "-safe", "0", "-i", listfile,
             "-vf", f"scale={W}:{H},drawtext=fontfile='{FONT}':textfile='{label_txt}':fontcolor=white:fontsize=24:x=18:y=14:box=1:boxcolor=black@0.45:boxborderw=8",
             "-c:v", "libx264", "-pix_fmt", "yuv420p", "-r", str(fps), clip])
        segments += [card, clip]
        print(f"{name}: {len(frames)}장 ({len(frames) / fps:.1f}초) {title}")
    if not segments:
        raise SystemExit("묶을 사진이 하나도 없다")
    joined = os.path.join(work, "all.txt")
    with open(joined, "w", encoding="utf-8") as fh:
        for s in segments:
            fh.write(f"file '{s.replace(chr(92), '/')}'\n")
    os.makedirs(os.path.dirname(os.path.abspath(output)), exist_ok=True)
    run(["ffmpeg", "-v", "error", "-y", "-f", "concat", "-safe", "0", "-i", joined, "-c", "copy", output])
    print("영상:", output)
    return 0


if __name__ == "__main__":
    sys.exit(main())
