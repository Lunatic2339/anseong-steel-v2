"""Make the clean Unity preview and a half-speed reference from matched frames."""

import subprocess
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
work = root / "Game/Logs/BossNew01"
art = root / "SourceAssets/BossMotion/01"
seat = work / "seat/seat-%03d.jpg"
studio = work / "studio/body-%03d.jpg"


def encode(name, sources, fps, filters):
    cmd = ["ffmpeg", "-nostdin", "-hide_banner", "-loglevel", "error", "-xerror", "-y"]
    for pattern in sources:
        assert all(Path(str(pattern) % i).is_file() for i in range(1, 601)), pattern
        cmd += ["-threads", "2", "-framerate", str(fps), "-start_number", "1", "-i", str(pattern)]
    dst = art / (name + ".mp4")
    cmd += [
        "-filter_complex_threads",
        "4",
        "-filter_complex",
        filters,
        "-an",
        "-r",
        str(fps),
        "-frames:v",
        "600",
        "-threads",
        "6",
        "-c:v",
        "libx264",
        "-pix_fmt",
        "yuv420p",
        "-preset",
        "veryfast",
        "-crf",
        "15",
        "-movflags",
        "+faststart",
        str(dst),
    ]
    subprocess.run(cmd, check=True)
    frames = subprocess.check_output(
        ["ffprobe", "-v", "error", "-show_entries", "stream=nb_frames", "-of", "csv=p=0", str(dst)]
    )
    assert int(frames) == 600


def label(s, x, y, size, color):
    font = r"C\:/Windows/Fonts/malgunbd.ttf"
    return f"drawtext=fontfile='{font}':text='{s}':expansion=none:fontcolor=0x{color}:fontsize={size}:x={x}:y={y}"


def bar(x, y, w, h, color):
    return f"drawbox=x={x}:y={y}:w={w}:h={h}:color=0x{color}:t=fill"


if "cockpit" in sys.argv:
    encode("Pattern01_Cockpit", [seat], 60, "scale=in_range=full:out_range=tv,format=yuv420p,setsar=1")

if "review" in sys.argv:
    # The shot and the reference use one frame per sample, with no synthetic in-betweens.
    fx = (
        "[0:v]scale=1072:670:in_range=full:out_range=tv:flags=lanczos,setsar=1[a];"
        "[1:v]scale=840:672:in_range=full:out_range=tv:flags=lanczos,setsar=1[b];"
        "[a]pad=1080:672:0:1:color=0x10171B[l];[l][b]hstack,"
        "pad=1920:896:0:94:color=0x10171B,format=rgb24,"
    )
    ink, muted, white, accent = "10171B", "8B9CA4", "EFF4F2", "D4F78B"
    items = [
        label("01", 36, 25, 37, accent),
        label("사선 베기와 내려찍기", 108, 24, 36, white),
        label("조종석    /    Unity", 794, 33, 25, "B5C5CA"),
        label("전신    /    Blender", 1110, 33, 25, "B5C5CA"),
        label("0.5×", 1784, 24, 38, accent),
    ]
    stages = [
        (0, "몸 돌리기"),
        (113, "사선 베기"),
        (132, "첫 막기"),
        (173, "다음 준비"),
        (215, "한 걸음"),
        (280, "내려찍기"),
        (300, "전부 막기"),
        (309, "튕김"),
        (377, "반격 기회"),
        (490, "자세 회복"),
    ]
    for i, (start, title) in enumerate(stages):
        end = stages[i + 1][0] if i + 1 < len(stages) else 600
        if start == 300:
            # Mark both the instant of contact and the recoil for readability.
            end = 376
        gate = f"between(n,{start},{end - 1})"
        x = 35 + i * 186
        col = "FFBA8B" if i in (2, 6, 7) else accent
        items.extend(
            [
                bar(x, 793, 172, 4, "35434B"),
                bar(x, 793, 172, 5, col) + f":enable='{gate}'",
                label(title, x, 821, 27, muted) + f":enable='not({gate})'",
                label(title, x, 821, 27, col) + f":enable='{gate}'",
            ]
        )
    encode("Pattern01_Review", [seat, studio], 30, fx + ",".join(items) + ",format=yuv420p")
