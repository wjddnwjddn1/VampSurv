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

## `replaced/` (13개)
Tripo Studio MCP 툰 리메이크 및 경량화 모델로 교체된 원본 파일 백업입니다.
- `chest.glb` (40.42 MB, 147만 폴리곤 → 1.40 MB, 9,431 폴리곤으로 교체)
- `crystal-dwarf.glb` (13.19 MB 복셀 → 2.0 MB 툰 수정 드워프 + Idle/Run/Attack 리깅 교체)
- `golem.glb` (2.30 MB 구버전 보스 → 2.1 MB 툰 수정 보스 골렘 + walk/slash/idle 리깅 교체)
- `offroad_car.glb` (파란 자동차 → 1.32 MB 툰 광산 보급 광차 교체)
- `low_poly_fox.glb` (각진 로우폴리 여우 → 0.66 MB 툰 광산 보급 여우 교체)
- `floating_island.glb` (잔디 섬 → 0.63 MB 수정 균열 부유 암석섬 교체)
- `mite.glb`, `mite-amber.glb`, `mite-ice.glb`, `mite-jade.glb` (구버전 진드기 4종 → 툰 수정 진드기 630~749 KB 교체)
- `wisp.glb`, `wisp-gold.glb`, `wisp-red.glb` (구버전 위습 3종 → 툰 수정 정령 위습 628~732 KB 교체)
