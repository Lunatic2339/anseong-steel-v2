# AI Cloud의 지금 상태를 읽는다(읽기만 한다): 단계, 상태 글, 잔액, 이번 작업의 값, 진행률, 마지막 결과 파일.
#   python Tools/cascadeur/server.py run Tools/cascadeur/aicloud_state.py
import gc
out = []
for m in [o for o in gc.get_objects() if type(o).__name__ == 'AICloudModel']:
    out.append({'current_tab': m.view_scene() is view, 'phase': m._phase.value, 'status': m._status, 'kind': m._status_kind,
                'details': m._status_details, 'balance': m._balance, 'job': m._job_id, 'credits': [m._credits_amount, m._credits_state],
                'progress': m._progress, 'server_status': m._run.last_status, 'jobs_ahead': m._jobs_ahead, 'wait_s': m._estimated_wait_seconds,
                'last_result': m._state.get('last_motion_result_path', ''), 'targets': m._target_namespaces})
result = out
