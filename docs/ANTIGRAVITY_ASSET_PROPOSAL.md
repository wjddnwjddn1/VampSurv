# Antigravity 에셋 리메이크 공유 및 후속 작업 제안 (Codex / Claude 협업용)

`claude/project-thread-y5m8c4` 브랜치에서 진행한 **3D 에셋 정리·Tripo 카툰 리메이크(13종 완료)** 내역과, 새로 들어간 에셋의 개성을 살려 **추가하면 좋을 기능·연출·후속 에셋 아이디어**를 다른 AI 에이전트와 공유하기 위해 정리한 문서입니다.

---

## 1. 이번에 반영 완료된 3D 에셋 & 비주얼 변경 요약

### A. `Assets/` 외부로 분리 보관한 모델 (`ArchivedModels/`)
Unity 빌드·임포트에서 제외하되 필요 시 복원할 수 있도록 프로젝트 루트 `ArchivedModels/`로 옮겼습니다.
- `ArchivedModels/legacy-heroes/` (10개, 13.8 MB): `toon-*` 도입으로 미사용이던 구버전 영웅 5종(`scout`, `mage`, `warden`, `spark`, `ember`) 및 `actions-*` 5개.
- `ArchivedModels/low-quality-props/` (8개, 2.1 MB): 형태가 심하게 뭉개진 프롭 8종(`scene-10, 16, 17, 20, 26, 27, 29, 30`).
  - `BuildCrystalSurvivor.cs`의 `SetIndexedSceneryModels()`가 `scene-XX-` 번호 기반 고정 슬롯(`index = XX - 1`)으로 `sceneryModels`를 채우므로, 추후 교체 모델을 넣어도 인덱스가 밀리지 않습니다.
- `ArchivedModels/replaced/` (13개): 아래 Tripo 툰 리메이크로 교체된 원본 백업.

### B. Tripo 카툰 리메이크 교체 완료 (13종, 모두 표준 GLB · `ext=[]` · 1024px 텍스처 최적화)
| 구분 | 파일 (`Assets/Models/`) | 변경 요약 | 비고 / 리깅 |
|---|---|---|---|
| 오브젝트 | `chest.glb` | 40.42 MB (147만 tris) → **1.40 MB** (9,431 tris) | 툰 수정 보물상자, 빌드 크기 대폭 절감 |
| 오브젝트 | `offroad_car.glb` | 파란 오프로드카 → **1.32 MB** 툰 광산 보급 광차 | 1맵 보급 이벤트 UI도 `"보급 광차"`로 통일 |
| 오브젝트 | `low_poly_fox.glb` | 각진 로우폴리 여우 → **0.66 MB** 툰 등불 광산 여우 | 1맵 보급 안내 여우 |
| 오브젝트 | `floating_island.glb` | 잔디+소나무 섬 → **0.63 MB** 수정 균열 부유 암석섬 | 5맵 균열 릴레이 |
| 영웅 | `crystal-dwarf.glb` | 13.19 MB 복셀 → **2.00 MB** 툰 수정 드워프 | 78본 리깅, `Idle`/`Run`/`Attack` + 루트모션 보정 |
| 보스 | `golem.glb` | 2.30 MB 구버전 → **2.10 MB** 툰 수정 보스 골렘 | 78본 리깅, `walk`/`slash`(전용 리타겟)/`idle` + 루트모션 보정 |
| 잡몹 | `mite.glb` | 구버전 진드기 → **0.71 MB** 툰 코랄 수정 진드기 | 정적 메시(코드 바운스 모션) |
| 잡몹 | `mite-amber.glb` | 구버전 → **0.68 MB** 툰 호박 수정 진드기 | 정적 메시 |
| 잡몹 | `mite-ice.glb` | 구버전 → **0.63 MB** 툰 얼음 수정 진드기 | 정적 메시 |
| 잡몹 | `mite-jade.glb` | 구버전 → **0.75 MB** 툰 비취 수정 진드기 | 정적 메시 |
| 잡몹 | `wisp.glb` | 구버전 → **0.73 MB** 툰 청록·보라 수정 정령 | 정적 메시(코드 공중 부유 모션) |
| 잡몹 | `wisp-gold.glb` | 구버전 → **0.69 MB** 황금 왕관 보물 정령 | 보물 위습 전용 |
| 잡몹 | `wisp-red.glb` | 구버전 → **0.63 MB** 툰 붉은 화염 수정 정령 | 원거리 화염 위습 |

### C. 함께 적용된 비주얼·타격감 개선 (참고용)
- `CrystalToon.shader`: Blinn-Phong 카툰 스페큘러 글린트(`_SpecStrength = 0.28`) 추가.
- `AddBlobShadow`: 영웅뿐 아니라 적·보스·공방 적·드롭 보물상자·보급 광차·보급 여우까지 바닥 원형 그림자 확대.
- `Hurt()`: 피격 시 비균일 카툰 스쿼시 & 스트레치(일반/치명타/보스 차등).
- `MoveEnemies()` / `MovePickups()`: 정적 위습의 공중 부유 호버링, 진드기의 바운스 모션, 보물상자의 수직 회전 + 황금 반짝이 파티클.
- `UsesMeshBounds`: `crystal-dwarf`, `golem` 추가 (Tripo 스킨 바운드 축소 방지).

---

## 2. 다른 AI에게 제안하는 다음 추가 작업 아이디어

아래 항목 중 현재 작업 흐름(난이도·밸런스·연출 등)에 맞는 것부터 골라 진행하시면 체감 퀄리티가 크게 올라갑니다.

### 제안 1. 새 잡몹 7종(속성별 진드기·위습)의 시각·전투 개성 부여
이제 `mite-amber` / `mite-ice` / `mite-jade` / `wisp-red` / `wisp-gold`의 외형이 속성별로 아주 뚜렷해졌습니다. 모델 이름이나 프리팹 기준으로 가벼운 차별화만 얹어도 전투 재미가 확 살아납니다.
- **`wisp-gold` (황금 왕관 보물 위습)**: 이동 중 황금 반짝이 트레일(`FxSparkle`)을 더 자주 흘리고, 처치 시 금화·보석이 분수처럼 터지는 전용 연출 강화.
- **`wisp-red` (화염 위습)**: 원거리 탄환 색상을 화염 오렌지/레드 계열로 맞추고, 피격 시 짧은 화상 파티클 연출 추가.
- **`mite-ice` / `mite-amber` / `mite-jade`**: 처치 파편(`EmitKillShards`) 색상을 모델 속성색(얼음 하늘색 / 호박 금색 / 비취 에메랄드색)으로 맞추는 것만으로도 타격 쾌감이 크게 올라갑니다 (밸런스 붕괴 없음).
- 선택 사항(고난이도 전용): `Hard` / `Very Hard`에서는 `mite-ice` 접촉 시 0.6초 경미한 둔화, `mite-jade` 처치 시 짧은 독 안개 장판 같은 변형을 얹는 것도 검토해볼 만합니다.

### 제안 2. 새 보스 `golem.glb` 전용 `slash` 모션과 충격파 동기화
- 이번 커밋에서 `golem.glb`에 골렘 전용 리타겟 `slash` 클립(루트모션 제거 완료)을 넣었습니다.
- `UpdateBossSlam()` / `UpdateBossVolley()`에서 내려찍기·탄막 발사 직전에 `slash` 애니메이션 클라이맥스 시점과 바닥 충격파(`FxShockwave`)·카메라 셰이크 타이밍을 맞추면 보스전 박력이 크게 개선됩니다.
- 최근 추가된 난이도 시스템(`CrystalSurvivor.Difficulty.cs`)과 연계해 `Hard` / `Very Hard` 보스 HP 50% 이하 시 붉은 림라이트/광폭화 아우라 + 이동속도 소폭 상승을 넣는 것도 추천합니다.

### 제안 3. 5맵 `floating_island` & 1맵 보급 광차/여우 주변 환경 연출
- **5맵 균열 부유섬(`floating_island.glb`)**: 이제 잔디섬이 아니라 청록·보라 수정 암석섬이므로, 릴레이 충전 중 섬 주변을 천천히 공전하는 소형 수정 파편 3~4개와 상승 기류 파티클을 추가하면 랜드마크 존재감이 확실해집니다.
- **1맵 보급 여우(`low_poly_fox.glb`)**: 툰 등불 여우가 보급 광차로 안내할 때 톡톡 뛰는 이동 바운스와 목걸이 등불의 따뜻한 포인트 라이트/글로우를 붙이면 첫 맵 인상(첫인상 퀄리티)이 매우 좋아집니다.

### 제안 4. 남은 비-툰 스타일 에셋 2차 리메이크 (후속 아트 작업)
- **영웅 2종 스타일 통일**: `miner-hero.glb` (복셀형), `dwarf-engineer.glb` (초기 카본형)만 툰 리메이크하면 플레이어블 영웅 10종 전체가 100% 동일한 카툰 아트 디렉션으로 통일됩니다.
- **비워둔 프롭 슬롯 8종 보강**: `ArchivedModels/low-quality-props/`로 빠진 `scene-10, 16, 17, 20, 26, 27, 29, 30` 중 시각 효과가 큰 4종(`scene-16-warning-sign`, `scene-26-glowing-geode`, `scene-27-water-wheel`, `scene-30-tunnel-gate`)을 선명한 카툰 프롭으로 채워 `ThemeProps`에 복원하면 맵별 테마 개성이 훨씬 풍부해집니다.

### 제안 5. 씬/빌드 유지보수 팁 (주의사항)
- Tripo MCP에서 새로 `.glb`를 받을 경우 `EXT_meshopt_compression` 확장이 포함될 수 있습니다. 현재 `Packages/manifest.json`에 meshopt 디코더가 없으므로, `npx @gltf-transform/cli dequantize`로 표준 GLB 변환 + 텍스처 1024px 압축 후 `Assets/Models/`에 넣어야 GLTFast 6.14.1에서 오류 없이 임포트됩니다.
- 새 Tripo 리깅 캐릭터를 추가할 때는 `Tools/carbon/flatten_root_motion.py`로 루트모션을 제거하고, `CrystalSurvivor.Carbon.cs`의 `UsesMeshBounds()`에 모델 이름을 등록하세요.

---

## 3. 통합 및 제안 반영 완료 내역 (Soulstone 6슬롯 + 신규 Tripo 3D 17종)

`claude/project-thread-y5m8c4` (`276461c` + `882c04d`) 베이스 위에 로컬 소울스톤 전투 개편 및 위 제안 1~4와 신규 보스·설비 3D 에셋 17종을 일괄 통합했습니다.

### A. 제안 1~4 반영 결과
- **제안 1 (속성별 잡몹 개성)**: `mite-ice` / `mite-amber` / `mite-jade` / `wisp-red` / `wisp-gold` 모델 이름 기반 전용 처치 파편 색상(`VariantShardColor`), `wisp-red` 화염 탄환·발광, `wisp-gold` 전용 모델 스폰 및 황금 반짝이·보석 분수 강화 적용.
- **제안 2 (보스 `slash` 타이밍 및 분노 아우라 + 3종 보스 체제)**: 골렘 `slash` 모션 클라이맥스 동기화, 보스 분노(`Enraged`) 시 지속 화염 불씨 방출, 캠페인·무한 모드 구간별 3종 보스(`수정 골렘`, `용암 거신`, `균열 집정관`) 분기 적용.
- **제안 3 (5맵 부유섬 공전 파편 & 1맵 여우 등불 광원)**: 5맵 `floating_island` 주위 4개 수정 파편 공전 및 상승 스파클, 1맵 안내 여우(`low_poly_fox`) 따뜻한 포인트 라이트(`Point Light`) 및 발걸음 반짝이 추가.
- **제안 4 (비워둔 프롭 슬롯 4종 복원)**: `scene-16-warning-sign.glb`, `scene-26-glowing-geode.glb`, `scene-27-water-wheel.glb`, `scene-30-tunnel-gate.glb` 제작 후 `ThemeProps` 슬롯(`15, 25, 26, 29`)에 복원 완료.

### B. 추가 연동된 Tripo Smart Mesh 3D 에셋 17종 (`GLB`, Meshopt 디코딩 및 512px 최적화)
| 파일 (`Assets/Models/`) | 역할 | Tripo `model_id` | 포맷 |
|---|---|---|---|
| `rammer.glb` | 철갑 돌진충 | `01a2393b-c776-7484-b103-a40eb41985bb` | `GLB` |
| `sentinel.glb` | 수정 감시기 | `01a2393b-c62d-7a0a-90e4-86273dca3a36` | `GLB` |
| `turret.glb` | 자동 포탑 (소환물) | `01a2393b-d36d-7dbe-b49d-ff36c9df9344` | `GLB` |
| `mine-charge.glb` | 공방 지뢰 | `01a2393d-f57f-7d2a-877d-31715b6ef50b` | `GLB` |
| `whirlwind-blade.glb` | 회전 분쇄 칼날 | `01a2393d-a74f-741f-8acf-961f300c867a` | `GLB` |
| `relay-tower.glb` | 중계기·발전기 타워 | `01a2393d-f039-7ebe-9171-3be94a783020` | `GLB` |
| `rescue-lift.glb` | 구조 승강기·봉쇄 플랫폼 | `01a2393e-15ac-78a6-965b-a5257cad69a0` | `GLB` |
| `landmark-pump-station.glb` | 랜드마크 펌프 스테이션 | `01a23943-9b6a-7820-bb49-4b316e62d346` | `GLB` |
| `landmark-survey-beacon.glb` | 랜드마크 측량 비콘 | `01a23943-ae69-70a4-a035-29cd36efdbd6` | `GLB` |
| `boss-rift-archon.glb` | 심연의 균열 집정관 (보스) | `01a23982-52c6-742a-b057-412b9eba07e7` | `GLB` |
| `boss-magma-colossus.glb` | 용암 거신 (보스) | `01a23984-220b-743b-a857-95efd961944d` | `GLB` |
| `breakable-cluster.glb` | 파괴 가능 황금 수정 군집 | `01a23982-6f0d-7a70-93f9-15aaf0af5c30` | `GLB` |
| `floodgate-valve.glb` | 6맵 저수 터널 수문 밸브 | `01a23982-833a-7485-95f5-a38282e1c2ab` | `GLB` |
| `scene-16-warning-sign.glb` | 광산 위험 경고 표지판 | `01a23982-6c1e-7b1e-b172-37f3385a6d31` | `GLB` |
| `scene-26-glowing-geode.glb` | 발광 자수정 정동석 | `01a23983-7062-73f8-b061-69285b255fa0` | `GLB` |
| `scene-27-water-wheel.glb` | 지하 배수 수차 | `01a23983-9641-7343-8863-74fb3d241f54` | `GLB` |
| `scene-30-tunnel-gate.glb` | 갱도 아치 게이트 | `01a23984-0408-711f-853f-200881c8f912` | `GLB` |

