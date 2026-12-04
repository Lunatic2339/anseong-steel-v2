# 설치된 Cascadeur가 스크립트에 내놓는 것(모듈, 클래스, 함수, 도구)을 통째로 적는다. 문서가 아니라 설치본에서 읽는다.
#   bash Tools/cascadeur/run.sh Tools/cascadeur/probe_api.py OUT=<결과.json>
import json, sys, inspect, traceback
import csc

A = dict(globals().get('ARGS', {}))
out = {'python': sys.version, 'modules': {}, 'tools': {}, 'errors': []}
seen = set()


def describe(obj, name, depth):
    if id(obj) in seen or depth > 4:
        return None
    seen.add(id(obj))
    info = {}
    for attr in dir(obj):
        if attr.startswith('_'):
            continue
        try:
            value = getattr(obj, attr)
        except Exception as e:
            info[attr] = 'ERR ' + str(e)[:80]
            continue
        if inspect.ismodule(value) or inspect.isclass(value):
            child = describe(value, name + '.' + attr, depth + 1)
            info[attr] = child if child is not None else '(seen)'
        else:
            doc = (getattr(value, '__doc__', '') or '').strip().split('\n')[0][:200]
            info[attr] = doc or type(value).__name__
    return info


try:
    out['modules']['csc'] = describe(csc, 'csc', 0)
except Exception:
    out['errors'].append(traceback.format_exc())

try:
    app = csc.app.get_application()
    out['app'] = [a for a in dir(app) if not a.startswith('_')]
    tm = app.get_tools_manager()
    out['tools_manager'] = [a for a in dir(tm) if not a.startswith('_')]
    names = ['FbxSceneLoader', 'RiggingToolWindowTool', 'AutoPosingTool', 'AutoPhysicTool', 'AutoPhysicsTool', 'AnimationUnbakingTool',
             'AttractorTool', 'InbetweeningTool', 'MirrorTool', 'JointsFromMeshTool', 'RenderToFile', 'ControlPickerTool', 'SelectionGroups',
             'RetargetingTool', 'RetargetTool', 'MocapTool', 'VideoMocapTool', 'MotionGenerationTool', 'RootMotionTool', 'TrajectoryTool',
             'CopyPasteTool', 'CopierTool', 'FulcrumTool', 'FixFootTool', 'CleaningTool', 'MocapCleaningTool', 'RagdollTool', 'SecondaryMotionTool',
             'AiCloudTool', 'TextToMotionTool', 'GhostTool', 'KinematicsTool', 'PhysicsTool', 'CollisionTool', 'GltfSceneLoader', 'UsdSceneLoader',
             'BvhLoader', 'DaeSceneLoader', 'AnimationLayersTool', 'AdditiveLayersTool', 'TweenMachineTool', 'IntervalEditTool', 'TimelineTool']
    for n in names:
        try:
            tool = tm.get_tool(n)
            out['tools'][n] = [a for a in dir(tool) if not a.startswith('_')] if tool is not None else None
        except Exception as e:
            out['tools'][n] = 'ERR ' + str(e)[:120]
    am = app.get_action_manager()
    out['action_manager'] = [a for a in dir(am) if not a.startswith('_')]
except Exception:
    out['errors'].append(traceback.format_exc())

open(A['OUT'], 'w', encoding='utf-8').write(json.dumps(out, ensure_ascii=False, indent=1, default=str))
