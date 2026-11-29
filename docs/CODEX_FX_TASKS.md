# 코드 기반 이펙트 강화 작업 지침 (Codex 담당)

> **상태 (2026-11-29): FX-0~FX-5 완료.** Codex가 로컬 브랜치 `codex/combat-fx`에 만든 작업을 `claude/project-thread-3985ld`로 옮겼습니다.
> - 벤치마크 코루틴만 빼고 모두 반영했습니다.
> - 그 위에 이펙트 조합 키트(`Assets/CrystalSurvivor.FxKit.cs`)를 더했습니다. 섬광, 불덩이, 연기, 먼지, 얇은 충격파, 글로우 번개, 내파, 동전, 반짝이가 들어 있습니다.
> - `codex/combat-fx` 브랜치는 더 쓰지 말고, 새 작업은 최신 `claude/project-thread-3985ld`(머지 후에는 `main`)에서 시작하세요.
> - 아래 목록은 기록용으로 남겨 둡니다. 이펙트를 더 손볼 때는 FxKit의 `Fx*` 함수를 조합하세요.

이 문서는 Codex가 그대로 따라 구현할 수 있도록 작성한 작업 지시서입니다. 그림 파일(PNG) 작업은 [ART_REQUESTS.md](ART_REQUESTS.md)를 따르고, 이 문서는 **Unity 코드로 만드는 이펙트**만 다룹니다.

## 0. 먼저 알아야 할 프로젝트 구조

- Unity 6000.6.7f1, Built-in 렌더 파이프라인입니다. URP와 HDRP가 아니므로 Volume과 URP Post-processing은 쓸 수 없습니다.
- 게임 코드는 `Assets/CrystalSurvivor*.cs`의 `partial class CrystalSurvivor` 하나입니다.
  - 씬(`CrystalCavern.unity`)에는 부트스트랩만 있고, 카메라, 조명, 적, 투사체는 모두 코드로 생성됩니다.
  - **프리팹을 만들지 말고**, 새 기능은 새 partial 파일에 코드로 만드세요.
- 줄 번호는 바뀌므로 함수 이름으로 찾으세요. 괄호 안 줄 번호는 커밋 128db49 기준입니다.
- 이펙트 진입점
  - `PlayEffect(name, position, size, fallback)`는 `CrystalSurvivor.PixelFx.cs`에 있습니다.
  - `Resources/Effects/`에 같은 이름의 PixelFX PNG가 있으면 그 시트를 재생하고, 없으면 `fallback`을 실행합니다.
- 기존 도형 이펙트
  - `Spark`, `PixelBurst`, `Ring`, `Beam`은 `CrystalSurvivor.cs`에 있습니다.
  - `SpawnImpact`는 `CrystalSurvivor.Impacts.cs`에 있습니다.
  - 모두 `Rent`/`Release` 풀(`CrystalSurvivor.Feedback.cs`)을 씁니다.
- 시간
  - 히트 스톱 중에는 `Time.timeScale = .06`이고, 레벨업과 일시정지 중에는 `0`입니다.
  - 파티클은 기본(scaled time)으로 두세요. 히트 스톱 때 같이 멈칫해야 손맛이 납니다.
- UI는 OnGUI로 그려서 이미지 후처리 뒤에 그려집니다. 블룸이 UI에 번지지 않습니다.
- 작업 브랜치: `claude/project-thread-3985ld`를 기준으로 새 브랜치를 만드세요. PR #1이 머지된 뒤라면 `main`을 기준으로 합니다.
  - 작업마다 커밋을 따로 만드세요.
  - 사용자 PC의 `C:\VampSurv`에 커밋되지 않은 변경이 있으면 덮어쓰지 마세요.

## 1. 우선순위 규칙 (모든 작업 공통)

1. **PixelFX PNG가 있으면 PNG가 우선입니다.**
   - 피격, 처치, 레벨업처럼 이름이 있는 이펙트의 코드 파티클은 `PlayEffect`의 `fallback` 안에서만 나오게 합니다.
   - PNG를 넣으면 코드 파티클은 자동으로 꺼져야 합니다.
2. 트레일과 블룸은 PNG와 상관없이 항상 켜지는 층입니다.
3. 파티클 시스템은 **종류별로 하나만** 만들고, `ParticleSystem.Emit(EmitParams, count)`로 쏩니다. 피격마다 GameObject를 만들거나 Instantiate하지 마세요.
4. 색은 기존 상수를 씁니다. `Mint`, `Sky`, `Gold`, `Coral`, `Warning`, `Accent`, 그리고 적 색 `(.92,.43,.44)` 마이트와 `(.63,.40,.94)` 위습입니다.
5. 스모크 테스트(`--crystal-smoke-test`)에서도 예외 없이 돌아야 하고, `-batchmode -nographics`에서도 null 참조가 나면 안 됩니다.

## 2. 작업 목록

### FX-0. 준비

- `Packages/manifest.json`의 dependencies에 `"com.unity.modules.particlesystem": "1.0.0"`을 추가합니다. 지금은 빠져 있어서 `ParticleSystem`을 쓸 수 없습니다.
- 새 파일 `Assets/CrystalSurvivor.Particles.cs`를 만듭니다(`public sealed partial class CrystalSurvivor`).
- 셰이더 `Assets/Resources/Shaders/CrystalParticle.shader`를 만듭니다.
  - 이름은 `Crystal/Particle`입니다.
  - Unlit이고 정점 색을 곱합니다.
  - `_SrcBlend`/`_DstBlend` 프로퍼티로 알파 합성과 가산 합성을 둘 다 지원하게 합니다. 기존 `PixelFxSprite.shader`와 같은 방식입니다.
  - ZWrite는 Off, Cull은 Off로 둡니다.
  - `Resources` 아래에 두면 빌드에 포함되므로 `Shader.Find("Crystal/Particle")`로 찾을 수 있습니다.
- 초기화는 `Awake`에서 `LoadEffectSheets()`를 부른 바로 뒤에 `CreateParticleSystems()`를 호출합니다.

### FX-1. 피격 불꽃

- 위치: `ReactToHit` 안의 `PlayEffect(critical ? "crit" : "hit", ...)` 호출(Feedback.cs 101행). 세 번째 인자 뒤에 fallback으로 `() => EmitHitSparks(position, critical, enemyColor)`를 넘깁니다.
- 수치

| | 일반 | 치명타 |
|---|---|---|
| 개수 | 6~8 | 12~16 |
| 속도 | 3~6 m/s, 피격 방향 반대쪽 120° 부채꼴 | 4~8 m/s |
| 수명 | 0.12~0.2초 | 0.18~0.28초 |
| 크기 | 0.08~0.14m, 수명 동안 0까지 줄어듦 | ×1.4 |
| 색 | 흰색에서 적 색으로 변함 | `Gold`에서 흰색으로 변함 |
| 합성 | 가산 | 가산 |

- 시스템 설정: `maxParticles 400`, `simulationSpace World`, 중력 0, 렌더 모드 `Stretch`(속도 스케일 0.04)로 섬광 줄처럼 보이게 합니다.

### FX-2. 처치 파편

- 위치: `Hurt`에서 처치가 확정된 뒤 `PlayEffect(enemy.Kind == 2 ? "boss_kill" : "kill", ...)` 호출(CrystalSurvivor.cs 1060행 부근). 기존 fallback `Spark(...)`는 유지하고, 그 뒤에 `EmitKillShards(origin, kind, elite)`를 추가합니다.
- 수치

| | 일반 | 엘리트 | 보스 |
|---|---|---|---|
| 개수 | 10~14 | 20 | 40 |
| 초기 속도 | 위쪽 60° 원뿔, 4~7 m/s | 같음 | 6~10 m/s |
| 중력 | 9 m/s² | 같음 | 같음 |
| 수명 | 0.35~0.5초 | 0.5초 | 0.8초 |
| 크기 | 0.1~0.18m, 회전 ±360°/초 | ×1.3 | ×1.8 |
| 색 | 적 색(마이트 빨강, 위습 보라), 30%는 흰색 섞음 | 금색 섞음 | `Gold` |
| 합성 | 알파 | 알파 | 알파 + 가산 섬광 1회 |

- 바닥(y=0) 아래로 떨어지면 안 됩니다. `collision`은 비싸므로 쓰지 말고, 수명이 짧아 바닥에 닿기 전에 사라지게 수치를 맞추세요.
- `maxParticles 600`.

### FX-3. 무기 궤적 트레일

- 위치: `Shoot`(CrystalSurvivor.cs 999행)
  - `PooledShape("shot", ...)`로 빌린 투사체에 `TrailRenderer`를 **처음 만들 때 한 번만** 붙입니다. `GetComponent`로 확인하고, 없을 때만 `AddComponent`합니다.
  - 빌릴 때마다 `trail.Clear()`를 호출하고 색을 바꿉니다.
- 풀에 돌려줄 때(`MoveShots`의 `Release("shot", ...)`와 `Begin`의 정리 코드)도 `Clear()`를 호출합니다. 안 그러면 재사용할 때 이전 위치에서 선이 그어집니다.
- 수치
  - `time`: 일반 0.12초, 폭발탄 0.18초
  - 폭: 시작 0.18(폭발탄 0.26)에서 끝 0
  - 색: 투사체 색, 알파 0.9에서 0
  - 재질: `Crystal/Particle` 가산
  - `minVertexDistance 0.1`
  - `shadowCastingMode Off`
- 관통 사격(`Pierce`, CrystalSurvivor.cs 938행)은 투사체가 없습니다. 출발점에서 마지막 타격 지점까지 `LineRenderer`를 0.1초 동안 보여주고 폭을 0으로 줄입니다. LineRenderer도 풀에 넣어 재사용합니다.

### FX-4. 블룸 후처리 (패키지 없이)

- Built-in RP에서 패키지 없이 동작하도록 직접 만듭니다.
  - `Assets/CrystalBloom.cs`: MonoBehaviour이고 `OnRenderImage`를 씁니다.
  - `Assets/Resources/Shaders/CrystalBloom.shader`: prefilter, downsample, upsample, combine 4개 패스로 구성합니다.
  - Post Processing Stack v2 패키지는 쓰지 마세요.
- 붙이는 곳: `MakeArena`에서 카메라를 만든 직후(CrystalSurvivor.cs 265행)에 `view.allowHDR = true;` 다음 `cameraObject.AddComponent<CrystalBloom>()`.
- 수치
  - threshold 1.0, soft knee 0.5, intensity 0.6
  - 4단계 다운샘플, 반해상도에서 시작
- 빛나야 할 것만 빛나게 합니다.
  - 투사체, 트레일, 가산 파티클, 레벨업 빛기둥은 HDR 색(채널 값 ×2~3)을 씁니다.
  - 바닥, 바위, 적 모델은 1.0을 넘지 않게 해서 번지지 않게 합니다.
  - 테스트 기준: 메뉴 화면 배경이 뿌옇게 번지면 threshold가 너무 낮은 것입니다.
- 끄는 방법: 일시정지 패널에 "빛 번짐 켜기/끄기" 버튼을 추가하고, `PlayerPrefs` 키 `crystal-bloom`(기본 1)에 저장합니다. 셰이더를 못 찾거나 `SystemInfo.supportsImageEffects`가 false면 컴포넌트를 스스로 끕니다.
- 성능: 1920×1080에서 GPU 1.5ms 이하.

### FX-5. 레벨업 빛기둥

- 위치: `ChooseUpgrade`의 `PlayEffect("levelup", actor.position, 3f)`(CrystalSurvivor.cs 1340행). fallback으로 `() => LevelUpPillar(actor.position)`을 넘깁니다. `OpenChest`(Moves.cs)의 `PlayEffect("chest", ...)` fallback에도 같은 함수를 금색으로 씁니다.
- 구성
  1. 세로로 늘인 Quad 1장
     - 가산 합성, `Gold` HDR ×2.5
     - 너비 1.2m, 높이 0에서 6m까지 0.15초 동안 올라감
     - 0.6초 동안 알파 1에서 0
     - 카메라를 향해 Y축으로만 회전
  2. 위로 솟는 파티클 30개
     - 속도 4~8 m/s, 수명 0.6~0.9초, 크기 0.12m
     - `Gold`와 흰색을 섞음
  3. 바닥에 퍼지는 링 1개: 기존 `Ring(position, 2.4f, Gold)`
  4. Point Light 1개
     - 범위 6, 강도 3에서 0으로 0.4초 동안 줄어듦
     - 하나만 만들어 재사용
- 레벨업 화면이 닫힌 뒤에 보여야 합니다. `ChooseUpgrade`는 `timeScale 0` 상태에서 불리고 바로 Playing으로 바뀝니다. 그래서 빛기둥 애니메이션은 scaled time으로 진행해도 화면이 닫힌 뒤에 재생됩니다.

### FX-6. 선택 작업 (FX-1~5 완료 후)

- 대시 잔상: `Dashing`(Moves.cs)이 true인 동안 플레이어에 붙은 TrailRenderer를 켭니다. `Sky` 색, time 0.15초.
- 보스 결투장: `StartBossFight`(Survival.cs)의 `PlayEffect("arena", ...)` fallback에 바닥 원형 파티클 링을 넣습니다. 반지름 12m, 0.8초.
- 플레이어 피격: `DamagePlayer`의 `PlayEffect("player_hurt", ...)` fallback에 붉은 파편 8개를 넣습니다.

## 3. 테스트 추가 (필수)

- `CrystalSurvivor.Particles.cs`에 `TestParticles()`를 만들고, 스모크 테스트의 `TestMoves();` 다음 줄에서 호출합니다.
- 다음을 확인합니다. 실패하면 `throw new Exception("...")`.
  1. 시스템 생성 확인: 파티클 시스템과 `Crystal/Particle` 셰이더가 null이 아닙니다.
  2. 피격 불꽃 확인: 적 하나를 소환해 `Hurt(enemy, 5f)`를 호출하면 피격 불꽃 시스템의 `particleCount`가 늘어납니다.
  3. PNG 우선 확인: `RegisterEffectSheet(new Texture2D(64, 16) { name = "hit" })`로 가짜 `hit` 시트를 등록하고 다시 `Hurt`합니다. 이번에는 파티클 수가 **늘지 않아야** 합니다. 끝나면 `effectSheets.Clear()`를 호출합니다.
  4. 트레일 확인: `Shoot` 직후 `shots[^1].Root`에 TrailRenderer가 있습니다. `Begin()` 후 다시 `Shoot`해서 재사용된 투사체의 `positionCount`가 0입니다.
  5. 블룸 확인: 카메라에 `CrystalBloom`이 있고, `-nographics`에서도 예외가 나지 않습니다.
- 기존 테스트를 지우거나 건너뛰게 바꾸지 마세요.

## 4. 완료 기준

- [ ] Windows 빌드에서 CS 에러 0개. 빌드 명령은 `Unity.exe -batchmode -quit -projectPath . -executeMethod BuildCrystalSurvivor.Windows -logFile Build.log`이고, 로그에 `CRYSTAL_BUILD_PASS`가 찍혀야 합니다.
- [ ] `Build/CrystalSurvivor.exe -batchmode -nographics --crystal-smoke-test -logFile Smoke.log`에서 `CRYSTAL_SMOKE_PASS`가 찍힙니다.
- [ ] `Build/CrystalSurvivor.exe --crystal-ui-capture`로 저장된 HUD와 레벨업 스크린샷에서 다음을 확인합니다.
  - 블룸이 투사체와 이펙트에만 걸리고 UI 글자는 선명합니다.
  - 메뉴 배경이 뿌옇지 않습니다.
- [ ] 무한 모드 10분 시점(적 150마리)에서 모든 이펙트를 켜고 평균 60fps를 유지합니다(프레임 16.6ms 이하). 방법:
  - 개발 빌드에서 확인합니다.
  - 또는 `elapsed`를 600으로 바꿔 보고 `Time.unscaledDeltaTime` 평균을 로그로 찍어 확인합니다.
- [ ] `Resources/Effects/`에 `hit.png`를 넣으면 코드 불꽃이 사라지고 PNG만 나옵니다(PNG 우선 규칙).
- [ ] README의 "PixelFX 이펙트 넣기" 아래에 "코드 이펙트" 항목을 두세 줄 추가합니다. 블룸 끄는 법과 PNG 우선 규칙을 적습니다.

## 5. 하지 말 것

- 새 3D 모델 생성 또는 외부 에셋 스토어 패키지 추가 (파티클 모듈 추가는 예외)
- URP/HDRP 전환, Post Processing Stack 패키지 설치
- 피격마다 `new GameObject`나 `Instantiate`
- 기존 스모크 테스트 삭제 또는 비활성화
- 원작 게임의 이펙트 모양을 그대로 따라 하기. 캐주얼한 수정 광산 톤을 유지하세요.
