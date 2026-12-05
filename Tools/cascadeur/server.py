# 켜져 있는 Cascadeur 2026.3.1의 스크립트 서버(Scripts → MCP → Start script server, 127.0.0.1:8765)에 스크립트를 보낸다.
#
#   python Tools/cascadeur/server.py health
#   python Tools/cascadeur/server.py run <스크립트.py> [KEY=VALUE ...] [--session 이름] [--timeout 초]
#
# 스크립트 안에서는 scene, view, ps(pycsc.wrap(scene)), app, csc, np, ARGS(KEY=VALUE, 값은 전부 글자)를 쓴다.
# 스크립트가 result 에 넣은 값이 JSON으로 돌아온다. 확인 창(모달)이 떠 있는 동안에는 스크립트가 돌지 않는다(health의 modal_dialog).
import sys, json, urllib.request

URL = 'http://127.0.0.1:8765'


def health():
    d = json.loads(urllib.request.urlopen(URL + '/health', timeout=5).read().decode('utf-8'))
    d.pop('guide', None)
    return d


def run(path, args=None, session=None, timeout=60):
    body = {'code': open(path, encoding='utf-8').read(), 'args': args or {}, 'timeout': timeout}
    if session:
        body['session'] = session
    req = urllib.request.Request(URL + '/run', data=json.dumps(body).encode('utf-8'), headers={'Content-Type': 'application/json'})
    return json.loads(urllib.request.urlopen(req, timeout=timeout + 30).read().decode('utf-8'))


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    if len(sys.argv) < 2 or sys.argv[1] not in ('health', 'run'):
        raise SystemExit(__doc__ or '쓰는 법: server.py health | run <스크립트.py> [KEY=VALUE ...]')
    if sys.argv[1] == 'health':
        print(json.dumps(health(), ensure_ascii=False, indent=1))
    else:
        args = {}; session = None; timeout = 60; path = None
        it = iter(sys.argv[2:])
        for a in it:
            if a == '--session': session = next(it)
            elif a == '--timeout': timeout = int(next(it))
            elif path is None: path = a
            else:
                k, v = a.split('=', 1); args[k] = v
        r = run(path, args, session, timeout)
        r.pop('messages', None) if r.get('ok') and '_MESSAGES' not in args else None
        print(json.dumps(r, ensure_ascii=False, indent=1))
