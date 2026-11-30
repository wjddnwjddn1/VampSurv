# Antigravity 코드 리뷰 (Crystal Survivor)

프로젝트 전체 코드(`Assets/CrystalSurvivor.cs`, `Assets/CrystalSurvivor.Skills.cs`, `Assets/CrystalSurvivor.Terrain.cs`, `Assets/CrystalSurvivor.Workshop.cs`, `Assets/Editor/BuildCrystalSurvivor.cs`)에 대한 정적 분석 및 코드 리뷰 문서입니다.

현재 스모크 테스트(`SmokeTest`)가 커버하는 기본 흐름은 안정적으로 구성되어 있으나, 몇 가지 **잠재적 버그, 엣지 케이스, 리소스 및 성능 개선점**이 확인되었습니다.

---

## 1. 버그 및 로직 문제 (우선 수정 권장)

### 1.1 다중 레벨업(초과 경험치) 누락
- **위치**: `Assets/CrystalSurvivor.cs` (`MovePickups` L1239–1244, `ChooseUpgrade` L1288–1304)
- **내용**:
  - `MovePickups`에서 수정을 획득하는 순간에만 `experience >= nextExperience`를 검사하고, `ChooseUpgrade`에서는 `experience -= nextExperience` 후 바로 `Phase.Playing`으로 복귀합니다.
  - 보스 처치(경험치 8)나 `수정 흡인` 스킬 등으로 한 번에 많은 경험치를 획득하여 **강화 선택 후에도 남은 경험치가 다음 요구량(`nextExperience`) 이상인 경우**, 다음 수정을 추가로 줍기 전까지 레벨업 창이 뜨지 않고 경험치 바가 100% 상태로 멈춰 있게 됩니다.
- **개선안**:
  - `ChooseUpgrade`에서 경험치 차감 및 `nextExperience` 증가 후에도 `experience >= nextExperience`라면 즉시 다음 `RollSkillUpgrade()`를 호출해 연속 레벨업이 가능하도록 처리합니다.

### 1.2 특수 몬스터(돌진충·감시기·골렘) 상태 갱신 누락
- **위치**: `Assets/CrystalSurvivor.cs` (`MoveEnemies` L1106–1135), `Assets/CrystalSurvivor.Workshop.cs` (`UpdateWorkshopEnemy` L119–182)
- **내용**:
  - `MoveEnemies`에서 `UpdateBossSlam` 또는 `UpdateWorkshopEnemy`가 `true`를 반환하면 `continue`로 루프 하단의 공통 업데이트 로직을 건너뜁니다.
  - 이로 인해 몬스터가 공격 준비(`Windup`) 중이거나 감시기가 사거리(`1.3m ~ 6.2m`) 내에 멈춰 있을 때 피격되면:
    1. 피격 시 축소된 크기(`enemy.Visual.localScale = Vector3.one * .91f`)가 원래 크기(`Vector3.one`)로 복구되지 않음
    2. 둔화 시간(`enemy.SlowTime`)이 감소하지 않음
    3. 감시기가 정지 상태에서 플레이어 방향을 바라보도록 회전하지 않음
- **개선안**:
  - `SlowTime` 감소 및 `Visual.localScale` 보간(`Vector3.Lerp`)을 특수 행동 분기(`UpdateBossSlam`, `UpdateWorkshopEnemy`) 이전에 수행하거나 공통 처리로 분리합니다.

### 1.3 5맵 두 번째 보스 소환 및 원거리 재배치 시 지형 충돌 미검사
- **위치**: `Assets/CrystalSurvivor.cs` (`RemoveDistantEnemies` L869–874, `Hurt` L1096)
- **내용**:
  - 첫 보스 소환 시에는 `FindObjectiveSpace(...)`를 통해 장애물을 피해 소환하지만(L704), 5맵에서 첫 골렘 처치 후 **두 번째 골렘을 소환할 때**(L1096)는 `FindObjectiveSpace` 없이 `actor.position + Vector3.forward * 10f`에 바로 소환되어 구조물(비콘/바위) 내부에 겹쳐 스폰될 수 있습니다.
  - `RemoveDistantEnemies`(L869)에서 보스가 멀어져 재배치될 때도 `enemy.WarningRing = null` 참조 초기화가 누락되어 있습니다.
- **개선안**:
  - 두 번째 보스 소환 위치에도 `FindObjectiveSpace(actor.position + Vector3.forward * 10f)`를 적용하고, 경고 링 제거 시 `enemy.WarningRing = null`로 명시적으로 초기화합니다.

### 1.4 보스 사망 애니메이션 중 씬 전환 시 오브젝트 잔류
- **위치**: `Assets/CrystalSurvivor.cs` (`Hurt` L1078–1082, `ResetActors` L539–560)
- **내용**:
  - 골렘 사망 시 `enemies.Remove(enemy)`로 리스트에서 즉시 제거한 뒤 `Destroy(enemy.Root.gameObject, .9f)`로 0.9초 지연 삭제합니다.
  - 만약 0.9초 이내에 재시작(`Begin`)이나 메뉴 이동(`ShowMenu`)이 호출되면 `ResetActors()`가 이미 `enemies` 리스트에서 빠진 골렘 오브젝트를 정리하지 못해 새 판이나 메뉴 화면에 골렘이 잠깐 남아있게 됩니다.
- **개선안**:
  - 동적 생성되는 액터/적/투사체/이펙트들을 전용 컨테이너 `Transform` 하위에 두어 `ResetActors()`에서 일괄 정리하거나, 지연 삭제 중인 오브젝트를 별도 추적해 즉시 제거합니다.

---

## 2. 게임플레이 / UI / UX 개선점

### 2.1 5맵 탈출 단계 무전 대사 오타
- **위치**: `Assets/CrystalSurvivor.cs` (`DrawRescueObjective` L1563–1567)
- **내용**:
  - `DrawRescueObjective`의 `RescueStep.Lift` 단계에서 3맵(수정 심장)과 5맵(균열 제어실)이 같은 기본 분기(`_`)를 사용하여, 5맵에서도 `"관제소 | 장치까지 가서 수정 심장을 봉쇄하세요."`라고 출력됩니다.
- **개선안**:
  - 5맵(`chapter == 4`) 분기를 분리하여 `"관제소 | 최종 봉쇄 장치까지 가서 균열을 닫으세요."` 등 맵 맥락에 맞는 문구로 수정합니다.

### 2.2 장착한 공용 스킬의 인게임 강화 불가 구조
- **위치**: `Assets/CrystalSurvivor.Skills.cs` (`RollSkillUpgrade` L114)
- **내용**:
  - `RollSkillUpgrade()`에서 `equippedSkills`에 장착된 스킬은 레벨업 보상 후보에서 아예 제외됩니다.
  - 결과적으로 시작 전 장착하고 간 주력 스킬 2개는 게임이 끝날 때까지 1레벨(기본 쿨타임)에 고정되고, 장착하지 않고 인게임에서 획득한 스킬만 Lv.3(쿨타임 40% 감소)까지 강화할 수 있습니다.
- **개선안**:
  - 의도된 제약이 아니라면 장착 스킬도 인게임 레벨업 시 강화(Lv.2~3) 후보에 포함되도록 개선을 고려할 수 있습니다.

### 2.3 단축키 및 조작 일관성
- **위치**: `Assets/CrystalSurvivor.cs` (`Update` L580–613)
- **내용**:
  - 메인 메뉴에서는 숫자키(`1`~`8`)로 캐릭터를 선택할 수 있지만, **장비 화면(`R`)**에서는 숫자키(`1`~`7`) 선택이 지원되지 않고 마우스 클릭만 가능합니다.
  - 작전 종료 화면(`Phase.RescueComplete`)에서 `Esc` 키로 메뉴(맵 선택)로 돌아가는 단축키가 없습니다(`Briefing`, `Defeat` 화면에서는 `Esc` 지원).

### 2.4 고정 랜덤 시드(`Random.InitState(62167)`)
- **위치**: `Assets/CrystalSurvivor.cs` (`Awake` L205)
- **내용**:
  - `Awake()`에서 스모크 테스트 여부와 무관하게 시드를 `62167`로 고정하고 있어, 게임을 실행할 때마다 첫 판의 적 스폰 방향과 스킬 등장 순서가 항상 동일하게 시작됩니다.
- **개선안**:
  - `smokeTesting`일 때만 고정 시드를 사용하도록 분리하면 실제 플레이 시 매번 다른 전개로 즐길 수 있습니다.

---

## 3. 코드 품질 및 리소스 관리

### 3.1 macOS / Windows 폰트 폴백 단순화
- **위치**: `Assets/CrystalSurvivor.cs` (`Awake` L217–221)
- **내용**:
  - 현재 `#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX` 전처리기로 분기되어 있으나, Unity의 `Font.CreateDynamicFontFromOSFont`는 폰트 이름 배열 폴백을 기본 지원합니다.
- **개선안**:
  ```csharp
  uiFont = Font.CreateDynamicFontFromOSFont(new[] { "Apple SD Gothic Neo", "Malgun Gothic", "Arial" }, 22);
  ```
  위와 같이 단일 코드로 통합하면 플랫폼 전처리기 없이 macOS와 Windows 모두에서 깔끔하게 동작합니다.

### 3.2 `OnGUI` 매 프레임 `GUIStyle` 할당 최소화
- **위치**: `Assets/CrystalSurvivor.cs` (`Label` L1704–1716, `Button` L1718–1733)
- **내용**:
  - `Label()`과 `Button()` 호출 시마다 `new GUIStyle(...)`을 새로 생성하여 매 프레임 수십 회의 가비지 컬렉션(GC) 할당이 발생합니다.
- **개선안**:
  - `labelStyle`, `buttonStyle` 필드를 캐싱해 두고 폰트 크기, 색상, 정렬 속성만 변경하여 재사용합니다.

### 3.3 동적 생성 리소스(`Material`, `Mesh`, `AudioClip`) 해제
- **위치**: `Assets/CrystalSurvivor.cs`
- **내용**:
  - 런타임에 생성된 `materials` 딕셔너리의 `Material`, `experienceCrystalMesh`, 절차적 `AudioClip`, 지형 `Mesh` 등이 컴포넌트 파괴 시(`OnDestroy`) 해제되지 않아 Unity 에디터에서 반복 Play 시 메모리에 누적될 수 있습니다.
- **개선안**:
  - `OnDestroy()`를 구현하여 동적 생성된 `Material`, `Mesh`, `AudioClip`을 정리합니다.

---

## 반영 결과 (claude/project-thread-3985ld)

| 항목 | 상태 | 비고 |
|---|---|---|
| 1.1 다중 레벨업 | 이미 수정됨 | `ChooseUpgrade`가 남은 경험치로 바로 다음 선택지를 띄움 |
| 1.2 특수 몬스터 상태 갱신 | 반영 | 크기·둔화는 이미 공통 처리(`UpdateEnemyFeedback`), 감시기가 정지·조준 중에도 플레이어를 바라보게 추가 |
| 1.3 두 번째 보스 소환 위치 | 반영 | 두 번째 골렘과 재배치 보스 모두 `FindObjectiveSpace` 사용, 경고 링 참조 초기화 |
| 1.4 보스 사망 중 재시작 | 반영 | 쓰러지는 보스를 따로 추적해 `ResetActors`에서 즉시 정리 |
| 2.1 5맵 무전 문구 | 이미 수정됨 | 5맵 전용 문구 사용 |
| 2.2 장착 스킬 강화 | 반영 | 장착 스킬도 레벨업 카드로 Lv.3까지 강화 |
| 2.3 단축키 | 반영 | 장비 화면 숫자키, 작전 종료 화면 Esc |
| 2.4 고정 시드 | 이미 수정됨 | 스모크 테스트에서만 고정 |
| 3.1 폰트 폴백 | 반영 | 전처리기 없이 배열 폴백, Apple SD Gothic Neo 추가 |
| 3.2 GUIStyle 할당 | 이미 수정됨 | 스타일 캐싱 |
| 3.3 동적 리소스 해제 | 반영 | 런타임 생성 Material·Mesh·Texture·AudioClip을 `OnDestroy`에서 정리 |
