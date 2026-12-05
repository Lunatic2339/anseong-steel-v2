# AI Cloud 결과가 들어간 지금 탭을 .casc로 저장하고 FBX로 내보낸다.
#   python Tools/cascadeur/server.py run Tools/cascadeur/aicloud_export.py OUT=<결과.fbx> [CASC=<저장.casc>] --timeout 120
ds = view.domain_scene()
out = {'size': ds.data_viewer().get_animation_size()}
if ARGS.get('CASC'):
    view.save(ARGS['CASC'])
app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view).export_all_objects(ARGS['OUT'])
import os
out['fbx_bytes'] = os.path.getsize(ARGS['OUT']) if os.path.exists(ARGS['OUT']) else 0
result = out
