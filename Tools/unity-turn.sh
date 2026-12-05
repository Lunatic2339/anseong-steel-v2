#!/usr/bin/env bash
# 여러 세션이 한 Unity 프로젝트를 번갈아 쓰게 하는 도구.
# Unity는 한 프로젝트를 한 번에 하나만 열 수 있다. 이 스크립트는 차례를 기다렸다가 Unity를 돌리고 차례를 넘긴다.
#
# 쓰는 법 (프로젝트 폴더에서. next는 Game, v2는 저장소 뿌리):
#   cd Game && bash ../Tools/unity-turn.sh -batchmode -projectPath . -runTests -testPlatform EditMode -testResults Logs/t.xml -logFile Logs/t.log
#   cd Game && UNITY_WHO=fx-sound bash ../Tools/unity-turn.sh -batchmode -quit -projectPath . -executeMethod ... -logFile Logs/x.log
# UNITY_WHO: 누가 돌리는지(세션 이름). 기다리는 쪽에 보인다.
# UNITY_WAIT: 기다리는 한도(초, 기본 2400). 넘으면 3으로 끝난다. 그때는 누가 쥐고 있는지 적힌 것을 보고 오케스트레이터에게 알린다.
# 종료 코드는 Unity의 것 그대로다.
set -u

UNITY="${UNITY_EXE:-/c/Program Files/Unity/Hub/Editor/6000.3.26f1/Editor/Unity.exe}"
PROJECT="$(pwd -W 2>/dev/null || pwd)"
LOCK="$(git rev-parse --absolute-git-dir)/unity-turn"
WHO="${UNITY_WHO:-이름 없음}"
LIMIT="${UNITY_WAIT:-2400}"

# 이 프로젝트를 연 Unity가 떠 있는가(다른 세션의 배치 실행이든 선우가 연 편집기든)
unity_open() {
  [ -e "Temp/UnityLockfile" ] && tasklist //FI "IMAGENAME eq Unity.exe" 2>/dev/null | grep -qi "Unity.exe"
}

waited=0
while true; do
  if mkdir "$LOCK" 2>/dev/null; then
    if unity_open; then
      rmdir "$LOCK"
      holder="Unity가 이 프로젝트를 열고 있다(차례 표시는 없음: 선우의 편집기이거나 이 도구를 안 쓴 실행)"
    else
      break
    fi
  else
    holder="$(cat "$LOCK/who" 2>/dev/null || echo '?')"
    # 쥔 쪽이 죽어서 남은 표시: 20분 넘게 묵었고 Unity도 안 떠 있으면 치운다
    if [ -n "$(find "$LOCK" -maxdepth 0 -mmin +20 2>/dev/null)" ] && ! unity_open; then
      echo "[unity-turn] 묵은 차례 표시를 치운다 ($holder)"
      rm -rf "$LOCK"
      continue
    fi
  fi
  if [ "$waited" -ge "$LIMIT" ]; then
    echo "[unity-turn] ${LIMIT}초를 기다렸지만 차례가 오지 않았다. 쥐고 있는 쪽: $holder"
    exit 3
  fi
  [ $((waited % 60)) -eq 0 ] && echo "[unity-turn] 기다리는 중 (${waited}초). 쥐고 있는 쪽: $holder"
  sleep 10
  waited=$((waited + 10))
done

echo "$WHO $(date '+%H:%M:%S') $*" > "$LOCK/who"
trap 'rm -rf "$LOCK"' EXIT
"$UNITY" "$@"
code=$?
exit $code
