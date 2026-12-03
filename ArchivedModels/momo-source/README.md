# 모모 (오리지널 토끼 영웅) 원본

Tripo3D(MCP)로 만든 오리지널 캐릭터 원본 파일입니다. 특정 기존 캐릭터를 본뜨지 않은 디자인(라벤더 털, 크림색 배, 한쪽 접힌 귀, 주황 목도리)입니다.

- `momo_model.glb`: 생성 모델 (HD v3.5, 2K 텍스처)
- `momo_rigged.glb`: biped 리깅 모델
- `momo_anim_*.glb`: 프리셋 리타깃 (idle, walk, run, jump, dance_01, cheer, slash). 메시 없이 뼈대와 클립만 있음

게임용 `Assets/Models/toon-momo.glb`는 `Tools/carbon/merge_tripo_anims.mjs`로 클립을 합치고 meshopt 압축을 푼 뒤 `flatten_root_motion.py`로 루트 이동을 뺀 파일입니다. 클립 이름: Idle, Walk, Run, jump, Attack, cheer, dance.
