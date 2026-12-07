# Crystal Survivor (`c:\VampSurv` v1.3.0) → `ng` 프로젝트 기술 인수인계서

이 문서는 **수정 광산 · Crystal Survivor (`c:\VampSurv`, Unity 6 / WebGL / Android / PC)** 에서 구현·검증·실서버 배포까지 마친 **이펙트(VFX)·셰이더·파티클·프로시저럴 오디오·조작감/UX·용량 최적화·온라인 랭킹 기술**을 `ng` 프로젝트(Unity Spark **《막차 잡화점》** 등 3D 탑다운 Unity 게임)에서 즉시 재사용할 수 있도록 정리한 실전 레시피입니다.

> **참고**: 같은 PC에 모든 원본 코드가 있으므로 상세 구현이 필요하면 아래 명시된 `c:\VampSurv\...` 경로의 원본 C# / Shader / Python 파일을 직접 `read_file`로 열람해 그대로 이식하거나 Unity Spark 프롬프트에 녹여 쓰세요.

---

## 1. 외부 에셋 0개로 구현하는 11종 실전 VFX & 카메라 셰이더

원본 파일:
- 카메라 포스트프로세싱 셰이더: `c:\VampSurv\Assets\Resources\Shaders\CrystalBloom.shader`
- 카메라 컨트롤러: `c:\VampSurv\Assets\CrystalBloom.cs`
- 런타임 3D/데칼/잔상/충격파 이펙트: `c:\VampSurv\Assets\CrystalSurvivor.VfxPlus.cs`
- Unity 6 C++ 파티클 모듈 설정: `c:\VampSurv\Assets\CrystalSurvivor.Particles.cs`, `c:\VampSurv\Assets\CrystalSurvivor.FxKit.cs`
- 상태이상 연출: `c:\VampSurv\Assets\CrystalSurvivor.Status.cs`

### 1-1. 카메라 포스트프로세싱 3종 (`CrystalBloom.shader` & `CrystalBloom.cs`)
1. **위기 시 시야 외곽 블러 & 붉은 채도 그레이딩 (`#09`)**
   - **원리**: 체력이 35% 이하이거나 **막차 출발 15초 전 같은 긴박한 순간**에도 화면 중앙 플레이어와 발밑 함정은 100% 선명하게 유지(`smoothstep(0.24, 0.78, radialDist)`)하고, 화면 가장자리만 5-tap 십자 블러 + 붉은 비네팅 그레이딩을 맥동(`sin(t * 5.2)`)시킵니다.
   - **장점**: 전체 화면을 붉게 덮지 않아 플레이 가독성을 해치지 않으면서 심박수 연출을 극대화합니다.
2. **0.09초 명암 대비 임팩트 프레임 (`#05`)**
   - **원리**: 전설 유물 획득, 막차 아슬아슬 탑승 성공, 골렘 강타 순간에 흑백 반전 대신 **원본 색조(Hue)를 유지한 채 명도만 대각선 스트릭과 함께 하이콘트라스트로 0.09초 튀기는** 연출입니다(`TriggerImpactFrame(accentColor, 0.9f)`).
3. **추가 `GrabPass` 없는 방사형 충격파 UV 굴절 (`_ShockwaveWarp`)**
   - **원리**: 월드 좌표를 뷰포트 UV(`Camera.WorldToViewportPoint`)로 변환해 포스트프로세싱 패스 하나로 고리 형태의 굴절 왜곡(`ringMask * dir * amp`)을 만듭니다. 증기 폭발이나 골렘 발구르기에 최적입니다.

### 1-2. 런타임 3D & 프로시저럴 데칼 VFX (`CrystalSurvivor.VfxPlus.cs`)
4. **무채색 3D 메쉬 가속 잔상 (`#08`, `SpawnDashAfterimage`)**
   - 부츠 가속이나 긴급 회피 시 `SkinnedMeshRenderer.BakeMesh`(또는 기본 도형 `MeshFilter.sharedMesh`)를 오브젝트 풀(8~10개)에 복제하고, **본체보다 채도를 뺀 반투명 쿨톤 컬러**로 0.24초 동안 페이드아웃시켜 본체 실루엣과 겹쳐도 지저분하지 않게 만듭니다.
5. **외부 PNG 없는 런타임 `64×64` Perlin 노이즈 바닥 데칼 & 디졸브 (`#06`, `#10`, `BuildProceduralDecalTexture`)**
   - `Mathf.PerlinNoise`로 가장자리가 자연스럽게 찢어진 크레이터·그을음·증기 습기·서리 `Texture2D(64, 64, RGBA32)`를 런타임에 1회 생성해 캐싱합니다.
   - 생성 시 살짝 커지며 찍히고, 사라질 때는 외곽 알파부터 타들어 가듯 디졸브되며 소멸합니다.
6. **6레이어 헤비 슬램 & 주변 기물 공진 떨림 (`#06`, `#07`, `PlayBossSlamVfx`, `ShudderNearbyProps`)**
   - 골렘 착지나 무거운 유물 낙하 시: ① 코어 플래시 → ② 이중 충격파 링 → ③ 화면 UV 굴절 → ④ 바닥 크레이터 데칼 → ⑤ 중력 가속도로 2회 통통 튀는 3D 돌 파편 → ⑥ 시야를 안 가리는 무릎 높이(`y = 0.08~0.25`) 먼지 안개 + 반경 내 선반/상자/수정의 미세 회전 떨림(`HitWobble`)을 동시 구동합니다.
7. **상태/속성 가독성 강화 (`#01`~`#04`)**
   - **둔화/빙결 (`#02`, `#04`)**: 캐릭터 전신을 덮는 대신 **하체에만 반투명 결정 클러스터**를 붙이고, 풀리기 직전 `0.45초` 동안 부르르 떨다가 해제 시 회전하는 3D 파편 + 가루로 산산조각 냅니다.
   - **화상/열기 (`#03`)**: 작은 불꽃 여러 개 대신 발밑의 응집된 단일 화염 기둥 + 몸체 머티리얼의 따뜻한 채도 일렁임을 조합합니다.
   - **스윙 호 + 접선 불티 박리 (`#01`)**: 휘두르는 궤적의 곡선 트레일 끝에서 접선 방향(`tangent`)으로 불티 파티클이 떨어져 나가게 합니다.

### 1-3. Unity 내장 C++ `ParticleSystem` 고성능 모듈 4종 (`CrystalSurvivor.Particles.cs`)
별도 `Update()` 루프 없이 Unity C++ 네이티브 파티클 모듈만 켜서 타격감과 성능을 동시에 잡는 설정입니다:
- **바닥 물리 바운스 (`collision`)**: 동전·보석·파편 파티클에 `CollisionType.Planes` (바닥 `y = 0.03f` 평면), `bounce = 0.42f`, `dampen = 0.28f`, `lifetimeLoss = 0.12f`를 켜면 동전과 파편이 바닥에 찰지게 튀어 오릅니다.
- **GPU 인스턴싱 3D 메쉬 파편 (`ParticleSystemRenderMode.Mesh`)**: 스프라이트 대신 가벼운 3D 보석/돌 메쉬 + `enableGPUInstancing = true` + `rotationOverLifetime` 3축 각속도를 주면 진짜 3D 조각이 흩어집니다.
- **Curl 노이즈 난류 (`noise`)**: 증기 함정 연기·불티·반짝임 파티클에 `noise.enabled = true`, `strength = 0.35~0.55f`, `frequency = 0.6f`, `scrollSpeed = 0.4f`를 켜면 직선 이동 대신 살아있는 유체 궤적이 나옵니다.
- **불꽃 마이크로 꼬리 (`trails`)**: 스파크 파티클에 `trails.enabled = true`, `ratio = 0.45f`, `lifetime = 0.12f`, `dieWithParticles = true`를 켜면 타격 불꽃의 속도감이 2배 살아납니다.

---

## 2. 외부 사운드 파일 0개! 멀티레이어 프로시저럴 폴리(Foley) SFX & 마이크로 햅틱

원본 파일:
- 멀티레이어 폴리 합성기 & 안드로이드 햅틱: `c:\VampSurv\Assets\CrystalSurvivor.Tactile.cs`
- 기본 효과음 관리: `c:\VampSurv\Assets\CrystalSurvivor.Sounds.cs`
- 테마별/페이즈별 실시간 합성 BGM: `c:\VampSurv\Assets\CrystalSurvivor.Music.cs`

`AudioClip.Create`로 `44100Hz` PCM 샘플 배열을 런타임 합성해 `.wav`/`.ogg` 에셋 용량 0바이트로 고급 사운드를 냅니다. 핵심은 **단순 사인파 1개가 아니라 2~3개 물리 레이어를 더하는 것**입니다:

1. **묵직한 타격·함정 피격음 (`BuildImpactClip`)**
   - `2ms` 화이트노이즈 과도응답(Transient Snap) + 피치가 급강하하는 바디 펀치(`f0 → f0*0.32`) + 로우패스 필터 노이즈 크런치 + `tanh` 소프트 클리핑.
2. **맑은 동전·전리품·상점 정산 차임벨 (`BuildCrystalBellClip`)**
   - 기본음(`1.0x`) 위에 **비정수 배음(`2.41x`, `3.92x`)** 과 초단기 어택 핑(`6.2x`, 감쇠 `exp(-t*95)`)을 얹으면 전자 비프음이 아니라 실제 유리·수정·황동 종소리가 납니다.
3. **골렘 발구르기·막차 기적·문 닫힘 저역 붐 (`BuildSeismicBoomClip`)**
   - `95Hz → 30Hz` 서브베이스 스윕 + 디튠 고조파(`1.48x`) + 2단 캐스케이드 로우패스 그릿 노이즈.
4. **경보·전기 스파크 (`BuildElectricZapClip`)**
   - 사각파 하모닉 스냅 + 고주파 FM 변조 + 랜덤 아크 크래클 게이팅.
5. **부츠 가속·무거운 짐 내려놓기 바람 소리 (`BuildAirWhooshClip`)**
   - 화이트노이즈에 중심 주파수가 스윕되는 밴드패스 필터를 걸어 자연스러운 공기 가르는 소리를 합성합니다.
6. **재생 품질 규칙**
   - 동일 효과음이 한 프레임에 여러 번 터질 때 귀가 아프지 않도록 **`35~45ms` 최소 재생 간격(Rate Limit)** 과 **`Random.Range(0.93f, 1.08f)` 피치 변주**를 반드시 함께 적용합니다.
7. **모바일 마이크로 햅틱 (`TriggerHaptic` in `CrystalSurvivor.Tactile.cs`)**
   - `Handheld.Vibrate()`(0.5초짜리 투박한 진동) 대신 Android API 26+ JNI `VibrationEffect.createOneShot(ms, amplitude)`로 아이템 획득 `14ms(강도 70)`, 함정 충격 `32ms(강도 150)`, 막차 마감 경보 `45ms(강도 220)`의 짧은 촉각 피드백을 줍니다.

---

## 3. 조작감·가독성·편의성(UX) & 세이브/온라인 랭킹 패턴

원본 파일:
- 애니메이션 루프 즉각 복귀 & 스마트 픽업: `c:\VampSurv\Assets\CrystalSurvivor.cs`
- 세이브 코드 압축/검증 & 결과 대시보드: `c:\VampSurv\Assets\CrystalSurvivor.Polish.cs`
- 풀스크린 플로팅 터치 조이스틱: `c:\VampSurv\Assets\CrystalSurvivor.Mobile.cs`
- 초경량 온라인 리더보드: `c:\VampSurv\Assets\CrystalSurvivor.Leaderboard.cs`, `C:\퍼블리싱\htdocs\application\models\Crystal_survivor_ranking_model.php`

1. **짧은 이동 탭(`<0.12s`) 시 걷기 모션 잔류 버그 방지 (`activeLoopClip`)**
   - 이동 키를 살짝 톡 쳤을 때 `CrossFade("walk", 0.12f)` 도중 `IsPlaying("idle")`이 아직 `true`를 반환해 걷기 모션이 계속 재생되는 함정이 있습니다. 반드시 현재 목표 루프 클립 이름(`activeLoopClip`)을 별도 변수/딕셔너리로 추적해 정지 즉시 `"idle"`로 되돌립니다.
2. **위험 신호는 보존하는 이펙트 투명도 옵션**
   - 화면이 화려해질수록 플레이어가 피로해지지 않도록 아군/획득 이펙트 투명도(`100% / 60% / 35%`) 토글을 두되, **함정 증기 분출 전조·골렘 시야각 경고는 항상 100% 불투명**하게 유지합니다.
3. **풀스크린 플로팅 가상 조이스틱 (`CrystalSurvivor.Mobile.cs`)**
   - 모바일/태블릿 대응 시 조이스틱을 좌하단 구석에만 가두지 않고, 상단 HUD·우하단 액션 버튼을 제외한 **화면 어디를 처음 터치하든 그 지점이 조이스틱 기준점**이 되게 하면 한 손 엄지 플레이가 매우 편해집니다.
4. **서버 DB 없이 기기 간 이어하기 (`CS1:...` 세이브 코드)**
   - JSON 직렬화 → UTF-8 → `DeflateStream` 압축 → `FNV-1a` 32비트 무결성 체크섬 부착 → Base64 문자열(`CS1:...`)로 클립보드 내보내기/불러오기를 지원하면 웹·PC·모바일 간 세이브 이동이 즉시 해결됩니다.
5. **DB 테이블 없는 원자적(`flock`) 온라인 랭킹 (`Crystal_survivor_ranking_model.php`)**
   - 추후 웹 퍼블리싱 시 별도 DB 스키마 없이도 PHP `flock(LOCK_EX)` + 임시 파일 `rename()` 원자적 교체로 동시 접속 레이스 컨디션 없는 TOP 20 일일/최고 점수 리더보드를 150줄 이내로 붙일 수 있습니다.

---

## 4. 3D 에셋 용량 -57% 다이어트 & WebGL Gzip 네이티브 스트리밍

원본 파일:
- GLB 애니메이션 루프 정리 & 텍스처 일괄 축소: `c:\VampSurv\Tools\optimize_glbs.py`
- Unity WebGL Gzip 빌드 스크립트: `c:\VampSurv\Assets\Editor\BuildCrystalSurvivor.cs`
- Apache Gzip 서빙 헤더: `C:\퍼블리싱\htdocs\static\ai\crystal-survivor\.htaccess`

1. **AI 생성 3D `.glb` 모델 최적화 (`optimize_glbs.py`)**
   - Tripo 등 AI 3D 생성 모델의 `Idle` 클립에 섞인 배회 동작(15초, 461프레임)을 앞쪽 정지 호흡 구간(3.17초, 96프레임)으로 자르고 마지막 16프레임을 첫 프레임과 `Slerp`/`Lerp` 블렌딩해 완벽한 제자리 루프로 교정합니다.
   - 탑다운 카메라에서는 `2048×2048` 내장 텍스처가 불필요하므로 `512×512`로 일괄 리샘플링하면 시각 차이 없이 **빌드 용량이 57% 감소(`315MB → 133MB`)** 합니다.
2. **WebGL Gzip 네이티브 압축 배포 (`BuildCrystalSurvivor.cs` + `.htaccess`)**
   - `PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;` + `decompressionFallback = false;` (JS 해제가 아니라 브라우저 C++ 네이티브 스트리밍 해제 사용 → `Web.wasm` **`20.8MB → 5.99MB`**).
   - Apache 배포 시 `.htaccess`는 **반드시 UTF-8 BOM 없는 순수 ASCII**로 저장하고 `AddEncoding gzip .gz` + `.wasm.gz`에 `application/wasm` MIME을 지정해야 `500 Internal Server Error` 없이 즉시 스트리밍됩니다.

---

## 5. Unity Spark AI (`《막차 잡화점》`)에 바로 붙여넣을 수 있는 폴리싱 프롬프트 예시

Unity Spark 에디터 채팅창에 다음 단계 업그레이드를 지시할 때 아래 항목을 그대로 활용하거나 조합해 보낼 수 있습니다:

```text
《막차 잡화점》의 타격감·긴박감·사운드·비주얼 디테일을 한 단계 더 끌어올리는 폴리싱 패스를 적용해 줘(외부 에셋 추가 없이 런타임 C# 프로시저럴 방식으로 구현):

1. 막차 마감 긴박감 연출 (마지막 15초):
   - 화면 중앙 플레이어와 발밑 함정은 선명하게 유지하고, 화면 가장자리만 붉은 비네팅이 심장박동 주기로 맥동하며 기차 경적/선로 진동 저역 사운드가 점점 빨라지게 해 줘.
   - 아슬아슬하게 막차 승강장 탈출에 성공하거나 최고 등급 심연 유물을 주웠을 때 0.08초 동안 짧은 하이콘트라스트 임팩트 플래시와 슬로우모션(히트스톱 0.06초)을 넣어 줘.

2. C++ ParticleSystem & 프로시저럴 데칼 디테일:
   - 전리품(동전·보석) 획득 및 상점 정산 시 ParticleSystem의 Plane Collision(바닥 바운스 0.42)과 3축 회전 메쉬 파티클, 짧은 스파크 Trails를 켜서 동전/보석 조각이 바닥에 통통 튀는 손맛을 살려 줘.
   - 증기 함정 분출구와 순찰 골렘 발구르기 지점에는 런타임 PerlinNoise로 만든 64x64 원형 바닥 데칼(습기/그을음/크레이터)이 찍혔다가 외곽부터 서서히 디졸브되며 사라지게 하고, 주변 선반/상자가 0.2초간 미세하게 흔들리게 해 줘.
   - 부츠 가속이나 긴급 이동 시 채도를 낮춘 반투명 3D 메쉬 잔상(오브젝트 풀 재사용)이 0.22초간 남게 해 줘.

3. 멀티레이어 프로시저럴 폴리(Foley) 사운드 (AudioClip.Create):
   - 단순 사인파 비프음 대신 다중 레이어 합성음을 사용해 줘:
     * 동전/유물 획득 & 상점 판매: 기본음 + 2.41x / 3.92x 비정수 배음 FM 크리스탈 차임벨
     * 증기 함정 & 무거운 유물 내려놓기(Q): 밴드패스 스윕 노이즈(바람/증기) + 피치 하강 로우 펀치
     * 순찰 골렘 발소리 & 막차 출발 기적: 95Hz→30Hz 서브베이스 스윕 + 로우패스 그릿
   - 모든 효과음에 40ms 중복 재생 방지(Rate Limit)와 ±7% 랜덤 피치 변주를 걸어 귀가 피로하지 않게 해 줘.
```
