# 작업 지침 (Codex 등 AI 에이전트용)

- 사용자는 한국인입니다. 설명과 보고는 한국어로 합니다.
- 일러스트, 아이콘, 이펙트 같은 아트 에셋 작업은 [docs/ART_REQUESTS.md](docs/ART_REQUESTS.md)를 따릅니다. 파일 이름과 경로, 규격이 정해져 있습니다.
- 코드로 만드는 이펙트(파티클 피격 불꽃, 처치 파편, 무기 트레일, 블룸, 레벨업 빛기둥)는 [docs/CODEX_FX_TASKS.md](docs/CODEX_FX_TASKS.md)의 FX-0부터 FX-5까지 순서대로 진행합니다. 작업 위치, 수치, 테스트, 완료 기준이 모두 적혀 있습니다.
- 새 3D 에셋은 만들 수 없습니다. 기존 모델을 재활용합니다.
- 이펙트는 PixelFX로 만든 스프라이트 시트를 `Assets/Resources/Effects/`에 넣는 방식입니다(README 참고).
- UI는 원작을 따라 하지 않고, 요즘 감성의 캐주얼한 스타일을 유지합니다.
- 게임 코드는 `Assets/CrystalSurvivor*.cs`의 partial class 하나입니다. 파일별 역할은 다음과 같습니다.
  - `Feedback`: 타격감
  - `PixelFx`: 스프라이트 이펙트
  - `Arsenal`: 무기, 장신구, 웨이브
  - `Moves`: 대시, 상자, 배너
  - `Survival`: 15분 런과 보스
  - `Ui`: HUD와 카드
- 수정한 뒤에는 빌드하고 `--crystal-smoke-test`를 실행해 `CRYSTAL_SMOKE_PASS`를 확인합니다.
