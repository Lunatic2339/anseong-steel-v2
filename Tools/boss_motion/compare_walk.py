"""Compare two Foundry approaches in real time. Requires FFmpeg, ffprobe and Malgun Gothic.

python Tools/boss_motion/compare_walk.py before/Foundry_Full.mp4 after/Foundry_Full.mp4 -o walk.mp4
python Tools/boss_motion/compare_walk.py before/eye after/eye -o walk.mp4
python Tools/boss_motion/compare_walk.py before.mp4 after.mp4 --old-tsv before.tsv --new-tsv after.tsv -o walk.mp4

For another approach use --old-range START END and --new-range START END in seconds.
The two end frames are the poses to hold. The inputs are read-only.
"""

import argparse
import csv
import json
import subprocess
import tempfile
from fractions import Fraction
from pathlib import Path

FPS = 30
ROOT = Path(__file__).resolve().parents[2]
FONT = r"C\:/Windows/Fonts/malgunbd.ttf"


def walk_frames(path):
    """Start on the first post-arrival movement (walk or boost), hold at cross."""
    start = None
    intro = False
    with path.open(encoding="utf-8-sig") as src:
        for row in csv.reader(src, delimiter="\t"):
            if len(row) < 2:
                continue
            if start is None:
                if row[1] in ("arrival", "wake"):
                    continue
                start = int(row[0])
                intro = len(row) > 12 and row[12] == "True"
            elif row[1] == "cross" or (intro and len(row) > 12 and row[12] == "False"):
                return start, int(row[0])
    raise ValueError(f"{path} has no complete opening walk. Supply a range in seconds.")


def video(path):
    data = subprocess.check_output([
        "ffprobe", "-v", "error", "-select_streams", "v:0", "-of", "json",
        "-show_entries", "stream=width,height,avg_frame_rate,nb_frames", str(path),
    ])
    info = json.loads(data)["streams"][0]
    if Fraction(info["avg_frame_rate"]) != FPS:
        raise ValueError(f"Expected a {FPS} fps Foundry recording: {path}")
    return info


def source(path, table, span):
    """Accept the reel, a folder containing eye/ or the frame folder itself."""
    path = path.resolve(strict=True)
    if path.is_dir() and (path / "eye").is_dir():
        path /= "eye"
    if span:
        start, stop = (round(t * FPS) for t in span)
    else:
        if table is None:
            table = path.parent / "short.tsv" if path.name == "Foundry_Duel.mp4" else path.with_suffix(".tsv")
            if not table.exists():
                table = path.parent / "eye.tsv"
            if not table.exists() and path == ROOT / "SourceAssets/BossMotion/Foundry/Foundry_Full.mp4":
                table = ROOT / "Game/Logs/Foundry/long/eye.tsv"
        start, stop = walk_frames(table)
    if start < 0 or stop <= start:
        raise ValueError(f"Invalid frames {start} to {stop} for {path}")

    frames = stop - start
    print(f"{path}  {start} -> {stop}  ({frames / FPS:.2f} s)")
    if path.is_dir():
        for i in range(start, stop + 1):
            if not (path / f"f{i:04d}.jpg").is_file():
                raise ValueError(f"Missing f{i:04d}.jpg in {path}. Use the full MP4 for sparse captures.")
        args = ["-framerate", str(FPS), "-start_number", str(start), "-i", str(path / "f%04d.jpg")]
        return args, f"trim=end_frame={frames + 1}", frames

    info = video(path)
    if stop >= int(info["nb_frames"]):
        raise ValueError(f"End frame {stop} outside {path}")
    trim = f"trim=start_frame={start}:end_frame={stop + 1}"
    # Remove only reel.py's subtitle strip. Keep the complete 16:10 cockpit view.
    if (info["width"], info["height"]) == (1440, 1008):
        trim += ",crop=1440:900:0:0"
    elif info["width"] * 10 != info["height"] * 16:
        raise ValueError(f"Expected a Foundry reel or 16:10 capture: {path}")
    return ["-i", str(path)], trim, frames


def panel(i, trim, frames, total):
    label, accent = [("이전", "BCD1E3"), ("수정", "8BE6BF")][i]

    def text(title, x, size, color, when="1"):
        return (f"drawtext=fontfile='{FONT}':text='{title}':x={x}:y=765:y_align=baseline"
                f":fontsize={size}:fontcolor=0x{color}:enable='{when}'")

    clock = r"%{eif\:floor(n/30)\:d}.%{eif\:mod(round(n*100/30)\,100)\:d\:2}초"
    # One output frame per input frame. Only the arrival pose is repeated.
    filters = [
        trim, "setpts=PTS-STARTPTS", "scale=1120:700:flags=lanczos:out_range=tv",
        "format=yuv420p", "setsar=1", f"tpad=stop_mode=clone:stop={total - frames - 1}",
        "pad=1136:792:8:8:color=0x10171B",
        "drawbox=x=8:y=708:w=1120:h=4:color=0x33434C:t=fill",
        text(label, 34, 37, accent),
        text("이동 중", 871, 26, "ABC0CC", f"lt(n,{frames})"),
        text(clock, "w-34-text_w", 34, "EDF3F6", f"lt(n,{frames})"),
        text("도착", 899, 26, accent, f"gte(n,{frames})"),
        text(f"{frames / FPS:.2f}초", "w-34-text_w", 34, accent, f"gte(n,{frames})"),
    ]
    return (f"[{i}:v:0]" + ",".join(filters) + f"[pane{i}];\n"
            f"color=c=0x{accent}:s=1120x4:r={FPS}[line{i}];\n"
            f"[pane{i}][line{i}]overlay=x='8-w*(1-min(t*{FPS}/{frames},1))':y=708:shortest=1,"
            f"drawbox=x=0:y=708:w=8:h=4:color=0x10171B:t=fill[v{i}];\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    for side in ("old", "new"):
        parser.add_argument(side, type=Path, help="Foundry_Full.mp4 or a capture directory")
        group = parser.add_mutually_exclusive_group()
        group.add_argument(f"--{side}-tsv", type=Path, help="matching eye.tsv (default: beside the input)")
        group.add_argument(f"--{side}-range", nargs=2, type=float, metavar=("START", "END"))
    parser.add_argument("-o", "--output", type=Path, required=True, help="new MP4 path")
    parser.add_argument("--hold", type=float, default=1, help="seconds to show the final comparison")
    opts = parser.parse_args()
    out = opts.output.resolve()
    if out.exists() or out.suffix.lower() != ".mp4" or opts.hold < 0:
        parser.error("Choose a new .mp4 path and a nonnegative hold time.")
    try:
        a, b = (source(getattr(opts, k), getattr(opts, k + "_tsv"), getattr(opts, k + "_range"))
                for k in ("old", "new"))
    except (ValueError, OSError) as exc:
        parser.error(str(exc))
    total = max(a[2], b[2]) + max(1, round(opts.hold * FPS))
    filters = panel(0, a[1], a[2], total) + panel(1, b[1], b[2], total) + "[v0][v1]hstack=inputs=2[out]"
    out.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=out.parent) as scratch:
        script = Path(scratch) / "compare.txt"
        script.write_text(filters, encoding="utf-8")
        movie = Path(scratch) / "compare.mp4"
        subprocess.run([
            "ffmpeg", "-nostdin", "-loglevel", "error", "-xerror", "-n",
            "-threads", "3", *a[0], "-threads", "3", *b[0],
            "-filter_complex_threads", "3", "-filter_complex_script", str(script),
            "-map", "[out]", "-an", "-map_chapters", "-1", "-map_metadata", "-1",
            "-frames:v", str(total), "-pix_fmt", "yuv420p", "-c:v", "libx264", "-threads", "4",
            "-preset", "veryfast", "-crf", "16", "-movflags", "+faststart", str(movie),
        ], check=True)
        if int(video(movie)["nb_frames"]) != total:
            raise ValueError("Unexpected output frame count")
        movie.rename(out)
    print(f"{out}  {total} frames / {FPS} fps")


if __name__ == "__main__":
    main()
