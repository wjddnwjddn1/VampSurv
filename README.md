# 수정 광산 · Crystal Survivor

광산에서 몬스터를 피해 움직이고, 자동 공격으로 경험치 수정을 모으는 Unity 생존 게임입니다. 스토리 맵 5개를 진행하면서 캐릭터, 장비, 공용 스킬을 해금합니다. 마지막 맵을 클리어하면 심층 무한 생존을 선택할 수 있습니다.

## Unity에서 실행

1. Unity Hub에서 Unity **6000.6.7f1**과 Windows Build Support를 설치합니다.
2. 이 저장소를 프로젝트로 열고 패키지와 모델 가져오기가 끝날 때까지 기다립니다.
3. `Assets/CrystalCavern.unity`를 열고 Play를 누릅니다.

Windows 실행 파일을 만들려면 Unity 메뉴의 **Crystal Survivor → Build Windows player**를 선택합니다. 실행 파일과 데이터는 `Build` 폴더에 생성됩니다.

## 조작

- 이동은 `WASD` 또는 방향키를 사용합니다.
- 시작 메뉴에서 `R`은 장비, `T`는 공용 스킬 장착입니다.
- 레벨업 화면에서는 `1`~`3`으로 강화 또는 이번 판의 자동 스킬을 고릅니다.
- `Esc`는 일시 정지, `M`은 사운드 켜기 또는 끄기입니다.

스토리 클리어, 해금 및 장비 설정은 로컬에 저장됩니다.

## PixelFX 이펙트 넣기

PixelFX에서 스프라이트 시트(PNG)로 내보내 `Assets/Resources/Effects/`에 넣으면 게임이 자동으로 읽습니다. 가져오기 설정(Point 필터, 압축 없음)은 자동으로 적용됩니다.

- 파일 이름이 이펙트 이름입니다. 한 줄짜리 정사각형 프레임은 `hit.png`처럼 이름만 쓰면 됩니다.
- 여러 줄이면 `explosion_8x2.png`처럼 `_가로x세로`를 붙입니다.
- 빛나는(가산) 이펙트는 `_add`를 붙입니다. 예: `rift_add_6x3.png`
- 재생 속도는 초당 18프레임입니다.

게임이 재생하는 이름: `hit`, `crit`, `kill`, `boss_kill`, `explosion`, `pulse`, `lightning`, `resonance`, `frost`, `rift`, `slam`, `pickup`, `levelup`, `player_hurt`, `heal`, `shield`

시트가 없는 이름은 기존 도형 이펙트로 대신 표시되므로 하나씩 추가해도 됩니다.
