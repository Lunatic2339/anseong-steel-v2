# Cascadeur AI Cloud의 남은 크레딧을 읽는다(읽기만 한다. 2026.3 이상).
#   bash Tools/cascadeur/run.sh Tools/cascadeur/ai_credits.py OUT=<결과.json>
# 앱이 가진 WebApi(csc.app.Application.get_web_api)로 GET ai/credits 를 부른다. AI Cloud 화면이 잔액을 읽는 것과 같은 호출이다.
import json
import csc
from PySide6 import QtCore

A = dict(globals().get('ARGS', {}))
out = {}
loop = QtCore.QEventLoop()


def done(reply, error):
    out['error'] = str(error)[:200] if error else None
    try:
        payload = json.loads(reply) if reply else None
    except Exception:
        payload = None
    data = payload.get('data') if isinstance(payload, dict) else None
    # 잔액과 그 밖의 숫자·글자 항목만 적는다(토큰 같은 것은 응답에 없지만, 있더라도 적지 않게 고른다).
    if isinstance(data, dict):
        out['data'] = {k: v for k, v in data.items() if isinstance(v, (int, float, bool)) or (isinstance(v, str) and len(v) < 60 and 'token' not in k.lower())}
    out['status'] = payload.get('status') if isinstance(payload, dict) else None
    loop.quit()


try:
    csc.app.get_application().get_web_api().get('ai/credits', done)
    QtCore.QTimer.singleShot(20000, loop.quit)
    loop.exec()
except Exception as e:
    out['exception'] = str(e)[:300]
open(A['OUT'], 'w', encoding='utf-8').write(json.dumps(out, ensure_ascii=False, indent=1))
