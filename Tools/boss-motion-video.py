# 받아 둔 보스 동작을 한 편의 영상으로 묶는다(동작마다 이름, 내용, 지금 게임에서 쓰는 곳을 화면에 적는다).
# 먼저 Unity에서 프레임을 찍는다:
#   Unity -batchmode -projectPath Game -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureBossMotionVideo
# 그다음:
#   python Tools/boss-motion-video.py Game/Logs/BossMotions/frames Game/Logs/BossMotions/boss-motions.mp4
# ffmpeg가 PATH에 있어야 한다.
import io, os, shutil, subprocess, sys, tempfile
from PIL import Image, ImageDraw, ImageFont

FPS = 24
W, H, BAR = 960, 480, 84

# (파일 이름, 한글 이름, 내용, 지금 게임에서 쓰는 곳)
GROUPS = [
    ("1. 서 있는 자세", [
        ("GS_idle_1", "서 있기", "대검을 몸 앞에 비스듬히 들고 선다. 거의 안 움직인다", "서 있을 때"),
        ("GS_idle_2", "서 있기 2", "무게를 좌우로 조금 옮긴다", "안 씀"),
        ("GS_idle_3", "서 있기 3", "대검을 세워 살펴보고 다시 든다", "안 씀"),
        ("GS_idle_4", "서 있기 4", "대검을 곧게 세워 들었다가 내린다", "안 씀"),
        ("GS_idle_5", "쉬기", "대검을 땅으로 내려 짚고 쉬다가 다시 든다(7.5초)", "안 씀"),
        ("GS_power_up_1", "기합", "대검을 몸 앞에 곧게 세우고 힘을 모은다", "안 씀(예전 속임 베기의 예고)"),
        ("draw_a_GS_1_1", "대검 넣기", "대검을 등 뒤로 넘겨 넣는다", "안 씀"),
        ("draw_a_GS_2_1", "대검 뽑기", "등에서 대검을 뽑아 아래로 내려 잡는다", "안 씀"),
    ]),
    ("2. 이동", [
        ("GS_walk_1", "앞으로 걷기", "대검을 든 채 걷는다", "앞으로 걸을 때"),
        ("GS_walk_2", "뒤로 걷기", "보는 방향 그대로 뒷걸음", "뒤로 물러날 때"),
        ("GS_run_2", "앞으로 달리기", "대검을 어깨에 메고 달린다", "안 씀"),
        ("GS_run_1", "뒤로 달리기", "보는 방향 그대로 빠르게 뒷걸음", "안 씀"),
        ("GS_strafe_1", "옆걸음 (느림)", "옆으로 걷는다", "옆으로 돌 때"),
        ("GS_strafe_2", "옆걸음 (느림, 반대)", "반대쪽으로 걷는다", "옆으로 돌 때"),
        ("GS_strafe_3", "옆걸음 (빠름)", "뛰듯이 옆으로", "안 씀"),
        ("GS_strafe_4", "옆걸음 (빠름, 반대)", "뛰듯이 반대쪽으로", "안 씀"),
        ("GS_turn_1", "90도 돌기", "제자리에서 옆으로 돈다", "안 씀"),
        ("GS_turn_2", "90도 돌기 (반대)", "제자리에서 반대쪽으로 돈다", "안 씀"),
        ("GS_180_turn_1", "뒤돌기", "대검을 휘돌리며 뒤로 돈다", "안 씀"),
        ("GS_180_turn_2", "뒤돌기 2", "발을 옮겨 뒤로 돈다", "안 씀"),
        ("GS_jump_1", "앞으로 뛰기", "앞으로 크게 뛰어 건넌다", "안 씀"),
        ("GS_jump_2", "제자리 뛰기", "제자리에서 뛰어올랐다 내려온다", "안 씀"),
        ("KM_walk_heavy", "Kimodo 걷기 (시험)", "글로 만들어 넣어 본 걸음. 몸이 옆으로 돌아가 있고 대검이 맞지 않는다", "안 씀"),
    ]),
    ("3. 공격", [
        ("GS_slash_4", "돌려 베기", "몸을 한 바퀴 돌리며 베고 대검을 위로 든다", "내려치기(왼쪽으로 막는 공격)"),
        ("GS_slash_1", "가로 베기", "대검을 옆 뒤로 뺐다가 수평으로 크게 벤다", "가로 베기(오른쪽으로 막는 공격)"),
        ("GS_slash_3", "넓게 쓸어 베기", "높이 들었다가 몸을 낮추며 넓게 쓴다", "회전 베기"),
        ("GS_slash_2", "3연속 베기", "나아가며 내려치고, 가로로 베고, 다시 내려친다(3.5초)", "안 씀"),
        ("GS_slash_5", "낮은 자세 베기", "낮춘 자세에서 베고 낮춘 자세로 돌아간다", "안 씀"),
        ("GS_attack_1", "빠른 내려치기", "대검을 세워 들었다가 앞으로 짧게 내려친다", "찌르며 돌진"),
        ("GS_casting_1", "크게 내리찍기", "머리 위로 높이 치켜들고 버티다가 땅까지 내리찍는다(4.8초)", "큰 내려베기, 마무리"),
        ("GS_kick_1", "앞차기", "대검을 세우고 오른발을 머리 높이까지 찬다", "발차기"),
        ("GS_kick_2", "돌려차기", "몸을 돌리며 왼발로 옆을 찬다", "안 씀"),
        ("GS_high_spin_attack_1", "뛰어 돌며 베기", "나아가며 뛰어올라 한 바퀴 돌고 벤다", "안 씀"),
        ("GS_jump_attack_1", "뛰어 내려찍기", "달려와 뛰어올라 내려오며 벤다", "뛰어 내려찍기"),
        ("GS_slide_attack_1", "미끄러져 베기", "무릎으로 미끄러져 들어와 일어서며 벤다", "미끄러져 베기"),
        ("spell_cast_1", "왼손 내밀기", "대검은 그대로 두고 왼손을 앞으로 내민다", "안 씀(예전 자폭 떼 부르기)"),
    ]),
    ("4. 막는 자세와 낮은 자세", [
        ("GS_blocking_1", "막는 자세 잡기", "몸을 옆으로 틀고 대검을 앞에 세운다", "틈 밖에서 맞았을 때"),
        ("GS_blocking_2", "막는 자세로 버티기", "막는 자세 그대로", "안 씀"),
        ("GS_blocking_3", "막는 자세 풀기", "막는 자세에서 일어선다", "안 씀"),
        ("GS_crouching_1", "낮은 자세 잡기", "몸을 낮추고 대검을 어깨 위에서 앞으로 겨눈다", "안 씀"),
        ("GS_crouching_3", "낮은 자세로 버티기", "낮은 자세 그대로", "안 씀"),
        ("GS_crouching_2", "낮은 자세 풀기", "낮은 자세에서 일어선다", "안 씀"),
        ("GS_crouching_4", "무릎 꿇기", "낮은 자세에서 대검을 땅에 짚으며 무릎을 꿇는다", "안 씀"),
        ("GS_crouching_5", "무릎 꿇고 버티기", "대검을 땅에 짚고 한쪽 무릎을 꿇은 채 버틴다", "안 씀"),
        ("GS_crouching_6", "무릎에서 일어서기", "무릎을 꿇었다가 낮은 자세로 돌아온다", "안 씀"),
    ]),
    ("5. 맞음과 쓰러짐", [
        ("GS_impact_2", "서서 맞기", "배를 맞은 듯 앞으로 굽혔다 편다", "안 씀"),
        ("GS_impact_3", "서서 맞기 2", "가슴을 맞은 듯 팔이 벌어졌다 돌아온다", "안 씀"),
        ("GS_impact_1", "막는 자세에서 맞기", "막는 자세로 움찔한다", "안 씀"),
        ("GS_impact_5", "낮은 자세에서 맞기", "낮은 자세로 움찔한다", "튕겨났을 때(틈)"),
        ("GS_impact_4", "무릎 꿇은 채 맞기", "대검을 짚고 꿇은 채 움찔한다", "안 씀"),
        ("GS_death_1", "쓰러짐", "비틀거리다 앞으로 엎어진다", "쓰러질 때"),
        ("GS_death_2", "쓰러짐 2", "대검을 짚고 무릎을 꿇었다가 쓰러진다", "안 씀"),
    ]),
    ("6. Meshy로 만든 것 (2026-12-05, 글로 적어 만든 동작)", [
        ("MS_cannon_fire", "포 쏘기", "왼팔을 들어 앞을 겨누고, 반동을 받고, 다시 겨눈 뒤 내린다", "포 겨누기와 쏘기"),
        ("MS_thrust", "찌르기", "길게 내디디며 두 팔을 앞으로 뻗는다. 대검이 위를 향하던 것을 Cascadeur로 손목을 돌려 앞을 향하게 고쳤다", "안 씀(모아 돌진에 쓸 것)"),
        ("MS_parried_up", "쳐내짐 (위로)", "내려치던 대검이 위로 튕겨 올라가고 뒤로 비틀거린다", "안 씀(쳐내기에 쓸 것)"),
        ("MS_parried_side2", "쳐내짐 (옆으로, 애매함)", "팔이 옆으로 크게 벌어지며 비틀거린다. 끝에 몸이 옆으로 돌아가서 앞부분만 쓸 수 있다", "안 씀"),
        ("MS_upslash2", "올려베기", "몸을 낮췄다가 일어서며 오른팔을 아래에서 머리 위로 올려 벤다. 든 채로 오래 있어서 앞부분만 쓴다", "안 씀(방패 깨기에 쓸 것)"),
        ("MS_throw", "던지기", "왼쪽 땅에서 집어 올려 앞으로 나가며 던진다", "안 씀(구조물 던지기에 쓸 것)"),
        ("MS_roar", "포효", "두 팔을 벌렸다가 몸을 앞으로 숙이며 온몸을 떤다", "안 씀(난무의 시작, 막 전환에 쓸 것)"),
        ("MS_clash_press", "힘겨루기 누르기", "넓게 버티고 서서 대검을 몸 앞에서 아래로 여러 번 눌러 댄다", "안 씀(막 전환에 쓸 것)"),
    ]),
]


def main():
    frames_dir, out = sys.argv[1], sys.argv[2]
    # 셋째 인자: 묶음 이름의 앞 글자(예: "6."). 주면 그 묶음만 영상으로 만든다.
    only = sys.argv[3] if len(sys.argv) > 3 else None
    groups = [g for g in GROUPS if not only or g[0].startswith(only)]
    bold = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 28)
    text = ImageFont.truetype("C:/Windows/Fonts/malgun.ttf", 20)
    small = ImageFont.truetype("C:/Windows/Fonts/malgun.ttf", 16)
    big = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 44)
    index = {}
    for line in io.open(os.path.join(frames_dir, "index.tsv"), encoding="utf-8").read().split("\n")[1:]:
        if line:
            c = line.split("\t")
            index[c[0]] = c
    tmp = tempfile.mkdtemp(prefix="bossvideo")
    n = 0
    listed = set()

    def put(image, repeat=1):
        nonlocal n
        for _ in range(repeat):
            image.save(os.path.join(tmp, f"{n:06d}.jpg"), quality=90)
            n += 1

    def card(title, sub):
        im = Image.new("RGB", (W, H + BAR), (24, 26, 30))
        d = ImageDraw.Draw(im)
        d.text((60, 200), title, font=big, fill=(255, 255, 255))
        d.text((62, 270), sub, font=text, fill=(190, 195, 205))
        put(im, int(FPS * 1.6))

    total = sum(len(g[1]) for g in groups)
    card("보스 동작 현황", f"받아 둔 동작 {total}개를 게임의 보스 모델에 입힌 것. 왼쪽은 앞에서, 오른쪽은 옆에서 본 모습")
    for group, clips in groups:
        card(group, f"{len(clips)}개")
        for name, korean, what, used in clips:
            listed.add(name)
            folder = os.path.join(frames_dir, name)
            if name not in index or not os.path.isdir(folder):
                print("없음:", name)
                continue
            files = sorted(f for f in os.listdir(folder) if f.endswith(".jpg"))
            seconds = float(index[name][1])
            speed = float(index[name][3])
            # 짧은 동작은 두세 번 되풀이해서 보여 준다.
            times = 3 if seconds < 0.9 else 2 if seconds < 2.2 else 1
            for t in range(times):
                for i, f in enumerate(files):
                    shot = Image.open(os.path.join(folder, f)).convert("RGB")
                    im = Image.new("RGB", (W, H + BAR), (16, 17, 20))
                    im.paste(shot, (0, BAR))
                    d = ImageDraw.Draw(im)
                    d.text((14, 6), korean, font=bold, fill=(255, 255, 255))
                    width = d.textlength(korean, font=bold)
                    d.text((14 + width + 14, 14), f"{name} · {seconds:.1f}초" + (f" · 몸이 초속 {abs(speed):.0f}m로 {'앞' if speed > 0 else '뒤'}으로 감" if abs(speed) > 3 else ""), font=small, fill=(170, 176, 186))
                    d.text((14, 46), what, font=text, fill=(225, 228, 234))
                    tag = "지금 게임에서: " + used
                    color = (150, 156, 166) if used.startswith("안 씀") else (140, 230, 150)
                    d.text((W - 14 - d.textlength(tag, font=text), 46), tag, font=text, fill=color)
                    d.text((10, BAR + 6), "앞에서", font=small, fill=(40, 44, 50))
                    d.text((W // 2 + 10, BAR + 6), "옆에서", font=small, fill=(40, 44, 50))
                    d.line([(W // 2, BAR), (W // 2, H + BAR)], fill=(16, 17, 20), width=2)
                    # 동작의 어디쯤인지
                    k = i / max(1, len(files) - 1)
                    d.rectangle([0, H + BAR - 5, int(W * k), H + BAR], fill=(120, 220, 140))
                    put(im)
                    last = im
                put(last, int(FPS * 0.35))
    extra = sorted(set(index) - listed)
    if extra:
        print("목록에 없는 동작:", extra)
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-framerate", str(FPS), "-i", os.path.join(tmp, "%06d.jpg"),
                    "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "22", "-movflags", "+faststart", out], check=True)
    shutil.rmtree(tmp)
    print("영상", out, f"{n / FPS:.0f}초")


if __name__ == "__main__":
    main()
