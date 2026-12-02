# ArchivedModels (보관용 분리 모델)

`Assets/` 바깥에 두어 Unity 임포트·빌드 용량에서 제외하면서도 필요 시 즉시 복원할 수 있도록 따로 빼둔 모델들입니다.

## `legacy-heroes/` (10개, 약 13.8 MB)
- `scout.glb`, `mage.glb`, `warden.glb`, `spark.glb`, `ember.glb`
- `actions-scout.glb`, `actions-mage.glb`, `actions-warden.glb`, `actions-spark.glb`, `actions-ember.glb`
- 사유: 카툰 리메이크(`toon-*`)가 적용된 이후 `BuildCrystalSurvivor.cs`에서 씬에 전혀 포함되지 않던 완전 미사용 구버전 영웅 모델.

## `low-quality-props/` (8개, 약 2.1 MB)
- `scene-10-fungus-rose.glb` (idx 9)
- `scene-16-warning-sign.glb` (idx 15)
- `scene-17-cave-vines.glb` (idx 16)
- `scene-20-stone-bridge.glb` (idx 19)
- `scene-26-glowing-geode.glb` (idx 25)
- `scene-27-water-wheel.glb` (idx 26)
- `scene-29-load-marker.glb` (idx 28)
- `scene-30-tunnel-gate.glb` (idx 29)
- 사유: 형태가 뭉개져 실루엣 식별이 어려운 구버전 맵 프롭. `ThemeProps`에서 제외했으며, `BuildCrystalSurvivor.cs`가 `scene-XX-` 번호 고정 슬롯으로 매핑하므로 추후 교체 모델을 `Assets/Models/`에 넣으면 바로 다시 연결됩니다.
