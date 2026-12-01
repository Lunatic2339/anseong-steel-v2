#!/usr/bin/env bash
# 게임 코드의 원본은 이 저장소(anseong-steel-next, map-showcase)다.
# 이 스크립트는 여기에 "커밋된" 게임 코드를 anseong-steel-v2(feat/next-z2-gunship)로 복사한다.
# 커밋 안 된 작업 중인 파일은 가지 않는다. 복사한 파일만 v2에 스테이징해 둔다. v2 쪽 커밋과 푸시는 결과를 보고 따로 한다.
#
# 쓰는 법 (Git Bash):  bash Tools/copy-code-to-v2.sh
# 복사하는 폴더: Game/Assets/_Anseong 의 Runtime, Editor, Tests, Audio  ->  v2 의 Assets/_Anseong
# 복사하지 않는 것: Scenes(두 프로젝트의 장면이 다르다), Art(모델은 압축 파일로 주고받는다)
# v2에만 있는 파일은 지우지 않고 목록만 보여 준다.
set -euo pipefail

NEXT="$(cd "$(dirname "$0")/.." && pwd)"
V2="${1:-$NEXT/../anseong-steel-v2}"
SRC="Game/Assets/_Anseong"
DST="Assets/_Anseong"
DIRS="Runtime Editor Tests Audio"
V2_BRANCH="feat/next-z2-gunship"

[ -d "$V2/.git" ] || { echo "v2 저장소가 없다: $V2"; exit 1; }

branch="$(git -C "$V2" branch --show-current)"
[ "$branch" = "$V2_BRANCH" ] || { echo "v2가 $V2_BRANCH 브랜치가 아니다(지금: $branch). 멈춘다."; exit 1; }

for d in $DIRS; do
  if [ -n "$(git -C "$V2" status --short -- "$DST/$d")" ]; then
    echo "v2의 $DST/$d 에 커밋 안 된 변경이 있다. 먼저 정리한다. 멈춘다."
    git -C "$V2" status --short -- "$DST/$d"
    exit 1
  fi
done

pending="$(git -C "$NEXT" status --short -- $(for d in $DIRS; do echo "$SRC/$d"; done))"
if [ -n "$pending" ]; then
  echo "알림: 이 저장소에 커밋 안 된 코드가 있다. 아래 파일은 이번에 가지 않는다."
  echo "$pending"
  echo
fi

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
git -C "$NEXT" archive HEAD $(for d in $DIRS; do echo "$SRC/$d"; done) | tar -x -C "$tmp"

for d in $DIRS; do
  mkdir -p "$V2/$DST/$d"
  cp -a "$tmp/$SRC/$d/." "$V2/$DST/$d/"
done

echo "== v2에만 있는 파일 (지우지 않았다)"
for d in $DIRS; do
  (cd "$V2/$DST/$d" && git -c core.quotepath=false ls-files) | while IFS= read -r f; do
    [ -e "$tmp/$SRC/$d/$f" ] || echo "  $DST/$d/$f"
  done
done

# 복사해 온 파일만 이름으로 스테이징한다. v2에는 git에 넣지 않는 모델과 동작 파일이 같은 폴더 아래에 있어서,
# 폴더째 git add 하면 그것들이 같이 올라간다(2026-12-01에 실제로 그랬다). 그래서 여기서 정확한 목록으로 올려 둔다.
git -C "$NEXT" -c core.quotepath=false ls-tree -r --name-only HEAD -- $(for d in $DIRS; do echo "$SRC/$d"; done)   | sed "s#^$SRC/#$DST/#" > "$tmp/files.txt"
(cd "$V2" && git add --pathspec-from-file="$tmp/files.txt")

echo "== v2에 스테이징된 것 (원본 커밋: $(git -C "$NEXT" log -1 --format='%h %s'))"
git -C "$V2" -c core.quotepath=false diff --cached --stat | tail -15
echo "끝. v2에서 테스트를 돌려 본 뒤 'git commit'만 한다. 'git add'로 폴더를 더 올리지 않는다."
