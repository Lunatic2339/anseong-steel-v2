#!/usr/bin/env bash
# 창 없는 Cascadeur에서 Python 스크립트 하나를 돌리고 끝낸다(2026-12-01에 2026.2.3에서 확인).
#
#   bash Tools/cascadeur/run.sh <스크립트.py> [KEY=VALUE ...]
#
# 스크립트 안에서는 scene(빈 새 장면), csc 를 바로 쓸 수 있고, 넘긴 KEY=VALUE 는 ARGS 라는 dict 로 들어온다(값은 전부 글자).
# 앱은 스크립트가 끝나면 스스로 꺼진다. 스크립트가 예외로 죽어도 종료 코드는 0이므로, 결과는 스크립트가 쓰는 보고 파일로 확인한다.
# 이미 창이 떠 있는 Cascadeur가 있으면 따로 뜨지 않을 수 있다. 그때는 그 창의 Scripts → MCP → Start script server 를 쓰는 길(문서 참고)로 간다.
set -euo pipefail
# 판 고르기(2026-12-05): 이 PC에는 둘이 있다.
#   - 2026.2.3: 따로 복사해 둔 것(C:/Users/anthony/cascadeur-2026.2.3). 이 폴더의 스크립트를 확인한 판이라 기본으로 쓴다.
#   - 2026.3.1: 깔려 있는 것(C:/Program Files/Cascadeur). CASCADEUR_VERSION=new 로 고른다. AI Cloud와 새 함수는 이 판에만 있다.
OLD="/c/Users/anthony/cascadeur-2026.2.3/cascadeur.exe"
if [ -z "${CASCADEUR:-}" ]; then
  if [ "${CASCADEUR_VERSION:-old}" != "new" ] && [ -x "$OLD" ]; then CASCADEUR="$OLD"; else CASCADEUR="/c/Program Files/Cascadeur/cascadeur.exe"; fi
fi
[ -x "$CASCADEUR" ] || { echo "Cascadeur가 없다: $CASCADEUR"; exit 1; }
[ $# -ge 1 ] || { echo "쓰는 법: bash Tools/cascadeur/run.sh <스크립트.py> [KEY=VALUE ...]"; exit 1; }
script="$(cygpath -m "$(realpath "$1")")"; shift
args=""
for kv in "$@"; do
  key="${kv%%=*}"; value="${kv#*=}"
  args="$args'$key': r'$value', "
done
# 스크립트가 같은 폴더의 도우미(casc_rig.py)를 import 할 수 있게 그 폴더를 넣어 준다.
here="$(cygpath -m "$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)")"
code="import sys; sys.path.insert(0, r'$here'); ARGS = {$args}; exec(open(r'$script', encoding='utf-8').read())"
log="$(mktemp)"
( cd "$(dirname "$CASCADEUR")" && timeout "${CASCADEUR_TIMEOUT:-600}" ./cascadeur.exe --run-python-code "$code" ) > "$log" 2>&1 || true
grep -E 'Export scene|Saving is completed|Traceback|Error' "$log" | tail -8 || true
rm -f "$log"
