# Jeongmonster — 리썰 컴퍼니 괴물 모드

플레이어와 같은 키의 사람처럼 생긴, 사진 속 얼굴을 한 괴물 다섯을 추가하는 모드입니다.
- **Jeongmonster**: 폐품 도둑 / 사람 먹는 괴물, 다른 괴물을 먹고 번식
- **Yangmonster**: 활을 든 궁수 괴물 (체력 1), 죽으면 플레이어가 쓸 수 있는 활과 화살 3개를 떨어뜨림
- **Pigmonster**: 안경 쓴 고도비만 괴물, 바닥의 폐품을 주워 먹고 커지며 배로 돌진, 죽으면 먹은 폐품을 다 토해 냄
- **Chichimonster**: 두 손을 항복하듯 뒷머리에 올리고 게다리춤을 추며 쫓아옴, 잡히면 춤이 옮아 물건을 떨구고 어지러워짐
- **Jwmonster**: 절대 일어서지 않고 거미처럼 손발로 기어 다님, 안 보면 빠르게 기어 와서 덮치고 발목을 잡고 묾

썬더스토어용 설명(영문)은 [`Thunderstore/README.md`](Thunderstore/README.md) 에 있습니다.

**R.E.P.O. 판**: 같은 괴물 다섯을 같은 행동 규칙으로 옮긴 R.E.P.O. 모드는 [`REPO/`](REPO/README.md) 에 있습니다 (`./build_repo.sh` 로 빌드).

| Jeongmonster | Yangmonster | Yangmonster 조준 | Pigmonster | Pigmonster 얼굴 |
|---|---|---|---|---|
| ![jeong](Blender/output/preview_face_front.jpg) | ![yang](Blender/output/preview_yang_face_front.jpg) | ![archer](Blender/output/archer_full_side.jpg) | ![pig](Blender/output/preview_pig_front.jpg) | ![pigface](Blender/output/preview_pig_face_front.jpg) |

| Chichimonster | 게다리춤 (손은 뒷머리) | Jwmonster | 거미 기어가기 | 발목 잡기 |
|---|---|---|---|---|
| ![chichi](Blender/output/preview_chichi_face_front.jpg) | ![dance](Blender/output/chichi_pose_open.jpg) | ![jw](Blender/output/preview_jw_face_front.jpg) | ![crawl](Blender/output/jw_pose_front.jpg) | ![grab](Blender/output/jw_pose_grab.jpg) |

Jeongmonster 와 Yangmonster 는 티셔츠 앞뒤에 보내주신 사진이 인쇄되어 있습니다 (Jeongmonster: 검은 티셔츠에 입술 내민 사진,
Yangmonster: 흰 티셔츠에 혀 내민 사진). Pigmonster 는 사진과 같은 그림 없는 검은 티셔츠입니다.
Chichimonster 는 사진처럼 검은 긴팔(왼쪽 가슴에 사진에서 따온 "C'EST LA VIE" 글자), Jwmonster 는 회색 긴팔에
지퍼와 남색 목둘레(사진 속 회색 집업 후드티)입니다. 두 괴물 모두 사진처럼 동그란 금속테 안경을 씁니다 (3D, 검은 테 + 금색 다리).

## Jeongmonster 행동

| 플레이어 상태 | 괴물 행동 |
|---|---|
| **폐품(scrap)을 들고 있음** | 비명을 지르며 **뛰어와서** 20 피해 + 밀쳐내고, 들고 있던 폐품을 빼앗아 **플레이어 앞에서 먹어치움** (폐품은 사라짐) |
| **폐품이 없음** | **걸어와서** 공주님 안기로 들어 올린 뒤, 위에서 내려다보며 노려보다가 얼굴 앞에서 비명 → **잡아먹음** (즉사, 시체 없음). 안긴 동안 **시점이 괴물 얼굴에 고정**됨 |

- 처음 플레이어를 발견하면 잠깐 멈춰서 고개를 꺾고 빤히 쳐다본 뒤 다가옵니다.
- 다가오는 도중에 폐품을 들거나 내려놓으면 즉시 뛰기 ↔ 걷기가 바뀝니다.
- 안겨 있는 동안 다른 플레이어가 **기절**(스턴 수류탄, 테이저)시키거나 **죽이면** 풀려납니다.
- **매 판 처음에는 딱 1마리만** 나옵니다 (착륙 후 10~90초 사이에 시설 안 환풍구에서 기어 나옴, 회사 건물 제외).
  게임의 랜덤 스폰으로는 나오지 않고, **그 뒤로는 다른 괴물을 잡아먹고 번식해야만** 늘어납니다.
- **다른 괴물 사냥 & 번식**: 근처에 플레이어가 안 보이면 시설 안의 다른 괴물을 쫓아가 잡아먹습니다
  (기본은 죽일 수 있는 괴물만; 코일헤드·광대 같은 불사 괴물은 `EatUnkillableMonsters` 로 허용).
  괴물을 먹으면 **똥 싸는 자세로 쪼그려 앉아 힘을 주다가 새끼를 낳고**, 새끼는 아주 작게 태어나
  **3초 동안 기본 크기까지 자란 뒤** 일반 Jeongmonster 와 똑같이 행동합니다 (새끼 목소리도 점점 굵어짐).
  한 번에 살아 있는 Jeongmonster 는 최대 8마리 (`MaxJeongmonsters`).
- 먹고 나면 15초 동안 배가 불러서 플레이어를 무시합니다. 체력 4 (삽 4방).
- 괴성은 보내주신 소리 파일(`Sounds/source/monster_voice.m4a`)을 **원본의 2배 음량**으로, 살아 있는 동안
  **끊김 없이 반복**합니다 (끝나면 바로 처음부터 다시). 발견/돌진, 안고 얼굴 앞, 맞을 때, 죽을 때는
  같은 소리에서 잘라낸 비명이 추가로 나오고, 그동안은 반복 소리를 살짝 줄여서 비명이 잘 들리게 합니다.
  물어뜯는 소리는 게임 안의 바닐라 적 소리를 빌려 씁니다.
- 출산할 때 보내주신 출산 소리(`Sounds/source/birth.m4a`)가 나옵니다 (가장 큰 부분이 새끼가 나오는 순간에 맞춰짐).
- **Yangmonster, Pigmonster, Chichimonster, Jwmonster 는 절대 공격하거나 먹지 않습니다.**

## Yangmonster 행동

- **체력 1**: 삽이든 화살이든 한 대만 맞으면 죽습니다.
- 플레이어만 노립니다 (Jeongmonster 도 Yangmonster 를 공격하지 않음). 다만 쏜 화살은 날아가는 길에 있는
  모든 것에 맞습니다: 플레이어와 Yangmonster 사이에 Jeongmonster 나 Pigmonster 가 서 있으면 그 괴물이 대신 맞아서
  다치거나 죽을 수 있습니다 (의도된 동작).
- 늘 활을 들고 다니다가 플레이어를 보면 사거리(기본 22)까지 걸어와서 멈춰 서고, **시위를 당겨(1초) 쏩니다** (2.6초마다).
  가슴을 노리고, 움직이는 방향을 약간 예측하며, 조금씩 빗나갑니다 (`AimSpread`).
- 대사: 보내주신 소리 3개(무음 부분 제거)를 **무작위로 하나씩, 끝나면 2초 쉬고 또 하나**, 살아 있는 동안 계속.
  음량은 Jeongmonster 와 같게 맞췄습니다 (같은 2배 음량 설정을 따름).
- **매 판 1마리** (착륙 후 20~100초 사이, 시설 안 환풍구). 게임 랜덤 스폰으로는 나오지 않습니다.
- 죽으면 **활 1개 + 화살 3개**를 떨어뜨립니다.

## Pigmonster 행동

- **매 판 1마리** (착륙 후 30~110초 사이, 시설 안 환풍구). 게임 랜덤 스폰으로는 나오지 않습니다.
- 소리: 보내주신 소리(`Sounds/source/pig_voice.m4a`, 앞뒤 무음 제거)를 **한 번 재생하고 2초 쉬고 다시**, 살아 있는 동안 계속.
  음량은 Jeongmonster/Yangmonster 와 같게 맞췄습니다 (같은 `VoiceVolume` 2배 설정을 따름).
- **폐품 먹기**: 뒤뚱뒤뚱 돌아다니다 시설 바닥에 떨어진 폐품을 찾아가(20m 안) 허리를 숙여 줍고, 입에 넣어 우적우적 먹습니다.
  먹은 폐품은 사라집니다 (장치(Apparatus)·시체는 안 먹음). 먹을 때마다 **6%씩 커지고**(최대 1.4배) **체력 +1**.
- **돌진(배치기)**: 플레이어를 보면 뒤뚱뒤뚱 쫓아오고(걷는 플레이어보다 느림), 11m 안으로 가까워지고 앞이 트여 있으면
  **몸을 뒤로 젖히고 콧김을 뿜으며 발로 바닥을 긁은 뒤(0.9초 예고)** 배를 내밀고 돌진합니다 (속도 13).
  맞으면 **40 피해 + 멀리 튕겨 나감**. 쫓아오다 몸에 닿기만 해도 배치기(10 피해 + 밀침).
- 돌진 뒤에는 **무릎을 짚고 2.2초 동안 숨을 헐떡입니다** → 때릴 기회. 돌진은 4초에 한 번까지.
- 체력 8. 활은 다른 괴물과 같은 규칙 (머리 즉사, 몸 두 방). 맞으면 먹던 것을 떨어뜨리고 때린 사람을 쫓아갑니다.
- **죽으면 그때까지 먹은 폐품이 같은 값으로 전부 쏟아져 나옵니다** (돼지 저금통).
- Jeongmonster 는 Pigmonster 를 공격하지/먹지 않습니다. Yangmonster 화살은 길을 막고 서 있으면 Pigmonster 도 맞습니다.

## Chichimonster 행동

- **매 판 1마리** (착륙 후 40~140초 사이, 시설 안 환풍구). 게임 랜덤 스폰으로는 나오지 않습니다.
- 두 손바닥을 **항복하듯 뒷머리에 올린 채**(팔꿈치는 양옆으로) 늘 **게다리춤**을 춥니다: 무릎을 굽혀 다리를 넓게 벌리고,
  박자(초당 2.2박)에 맞춰 두 무릎을 벌렸다 오므리며 엉덩이를 들썩입니다. 돌아다닐 때는 게처럼 옆으로 걷습니다.
- 플레이어를 보면 **늘 그 플레이어 쪽을 보면서 옆걸음으로, 두 박마다 좌우로 지그재그**하며 다가옵니다 (속도 4.4,
  좌우 폭 1.6m, 가까워지면 곧장). 똑바로 오지 않아서 맞히기 어렵습니다.
- 붙잡히면 **"춤 전염"**: 12 피해, **손을 들어 들고 있던 물건을 떨어뜨리고**(항복), **4초 동안 화면이 흔들리고(취한 효과)
  절반 속도**로 느려집니다 (거미줄과 같은 방식). 괴물은 그 옆에서 1.8초 동안 승리의 춤을 춘 뒤 다시 쫓아옵니다.
- 체력 5. 활은 다른 괴물과 같은 규칙. 맞으면 때린 사람에게 춤추며 다가갑니다.
- **소리는 아직 없습니다** (나중에 보내주시면 넣을 자리: 프리팹의 Voice/VoiceFx 소스).

## Jwmonster 행동

- **매 판 1마리** (착륙 후 40~140초 사이, 시설 안 환풍구). 게임 랜덤 스폰으로는 나오지 않습니다.
- **절대 일어서지 않습니다**: 사용자 요청대로 **거미처럼** 기어 다닙니다 (1.4.1). 손과 까치발로 몸통을 바닥 가까이 띄우고,
  팔꿈치와 무릎이 양옆 위로 솟아 거미 다리처럼 보입니다. 대각선 손발을 번갈아 높이 들며 종종걸음으로 움직이고,
  **멈칫 섰다가 확 튀어나오는** 식으로 끊어서 다가오며, 불규칙하게 **고개를 홱 꺾거나 다리 하나를 툭 드는 경련**을 합니다.
  몸이 낮아서(충돌 상자 높이 약 0.8m) 가구 뒤에 있으면 잘 안 보입니다.
- **수줍음**: 누군가 쳐다보고 있으면 천천히(1.8) 다가오고, **아무도 안 보면 엄청 빠르게(5.5)** 기어 옵니다 (등 뒤로 다가옴).
  3m 안으로 들어오면 멈칫 없이 **확 덮칩니다**(9, `LungeSpeed`).
- 죽으면 뒤집혀서 팔다리를 오그립니다 (죽은 거미).
- 가까이 오면 **발목을 붙잡습니다**: 2.4초 동안 걸어서 벗어날 수 없고 3번 뭅니다 (한 번에 12). **때리면 바로 놓습니다.**
- 놓은 뒤에는 4초 동안 멀리 기어서 도망갔다가 다시 사냥합니다 (다음 잡기까지 6초).
- 체력 4. 활은 다른 괴물과 같은 규칙 (머리는 바닥 가까이 낮게).
- **소리는 아직 없습니다** (나중에 넣을 수 있게 Voice/VoiceFx 소스는 준비돼 있음).

## 활과 화살

| | 머리 | 몸 |
|---|---|---|
| 괴물 (모든 괴물) | **즉사** (원래 못 죽는 코일헤드 등도 사라짐) | 최대 체력의 **절반** → 두 대면 사망 |
| 플레이어 | **즉사** | **50** (체력 50 이하면 사망) → 두 대면 사망 |

- Yangmonster 가 쏜 화살, 플레이어가 쏜 화살 모두 같은 규칙입니다. 플레이어끼리도 맞출 수 있습니다.
- 활: 왼쪽 클릭으로 시선 방향에 발사. 장전된 화살 수가 화면 오른쪽 아래 안내와 스캔에 표시됩니다.
- **장전 모션**: 장전된 활에는 화살이 시위에 걸려 보입니다. 쏘면 시위가 튕겨 떨리고, 아래(허리춤)에서 다음 화살을 꺼내
  손잡이에 얹은 뒤 뒤로 밀어 시위에 "딸깍" 겁니다 (기본 1초, `ShotInterval`). 다 걸기 전에는 쏠 수 없고,
  안내 문구에 `(ready)` / `(nocking...)` / `(empty)` 가 표시됩니다. 활을 꺼낼 때, 빈 활에 화살을 넣을 때도 거는 모션이 나옵니다.
  다른 플레이어 화면에서도 같은 모션이 보입니다.
- 화살: 주우면 **인벤토리의 활에 자동 장전**되고 칸을 차지하지 않습니다. 활이 없으면 일반 아이템처럼 들고 있다가
  활을 주우면 그때 장전됩니다. 쏜 화살은 회수할 수 없습니다.
- 활/화살은 **바닥 폐품이나 상점에서는 절대 나오지 않고** Yangmonster 가 죽을 때만 떨어집니다. 우주선에 두면 저장됩니다.
- 판정: 플레이어가 맞았는지는 **맞은 사람 화면 기준**, 괴물 명중은 **쏜 사람 화면 기준**(괴물이 쏜 건 호스트)으로 판단합니다.

## 폴더 구조

```
Plugin/Jeongmonster/          C# 모드 소스 (BepInEx + LethalLib)
  Assets/                     DLL 에 내장되는 모델(*_model.bin), 텍스처(jpg), 소리(wav), 아이콘(png)
  JeongmonsterAI*.cs          Jeongmonster AI / 행동 / 코드 애니메이션
  YangmonsterAI*.cs           Yangmonster AI / 활 쏘기 / 코드 애니메이션 (팔은 RigIK.cs)
  PigmonsterAI*.cs            Pigmonster AI / 폐품 먹기 / 돌진 / 코드 애니메이션 (손은 RigIK.cs)
  ChichimonsterAI*.cs         Chichimonster AI / 게다리춤 지그재그 / 춤 전염(ChichiDanceFever) / 코드 애니메이션
  JwmonsterAI*.cs             Jwmonster AI / 거미처럼 기어가기(멈칫-돌진, 덮치기) / 발목 잡기 / 코드 애니메이션 (팔다리 IK)
  MonsterPrefabBuilder.cs     괴물 공통 적 프리팹 조립 (Unity 에디터 불필요)
  *Prefab.cs                  각 괴물 전용 부분
  BowItems.cs, BowItem.cs, ArrowItem.cs, BowMeshes.cs   활/화살 아이템 (모양도 코드로 생성)
  ArrowProjectile.cs, ArrowDamage.cs, ArrowNet.cs       날아가는 화살, 피해 규칙, 네트워크 메시지
  JeongmonsterNet.cs          괴물 네트워크 메시지 (Jeongmonster 안기/먹기, Pigmonster 폐품 먹기, Chichimonster 붙잡기, Jwmonster 발목 잡기)
  JeongmonsterSpawner.cs      매 판 다섯 괴물 1마리씩 소환 (호스트)
Thunderstore/                 업로드용 manifest.json, icon.png, README.md, CHANGELOG.md
Blender/
  source/                     얼굴 사진(jeong_face_front.png, yang_face_front.png, pig_face.png, chichi_*.jpg, jw_*.png),
                              티셔츠 인쇄 사진(shirt_*.jpg/png)
  source/landmarks/           사진마다 MediaPipe 얼굴 특징점 478개 (tools/detect_landmarks.py 로 만듦)
  tools/                      모델 생성 / 미리보기 / 아이콘 스크립트
  output/                     괴물별 .blend / .fbx, 미리보기 렌더
Sounds/source/                받은 소리 원본 (괴성, Yangmonster 대사 3개, 출산 소리, Pigmonster 소리)
Sounds/tools/make_bow_sfx.py  활 소리 합성 (시위 튕김, 화살 박힘, 시위 당김, 화살 거는 딸깍)
Sounds/tools/make_pig_sfx.py  Pigmonster 효과음 합성 (돌진 예고 콧김, 몸통 박치기)
build.sh / build.ps1          DLL 빌드 + 썬더스토어 zip 생성
```

## 빌드 & 썬더스토어 업로드

1. [.NET SDK 8](https://dotnet.microsoft.com/download) 설치
2. 빌드
   - Windows: `powershell -ExecutionPolicy Bypass -File build.ps1`
   - Linux/macOS: `./build.sh`
3. `dist/Jeongmonster-<버전>.zip` 이 업로드할 파일입니다 (압축을 풀지 말고 그대로 올립니다).

> 게임 DLL 은 NuGet 의 `LethalCompany.GameLibs.Steam` (v81 기준) 을 참조하므로 게임을 설치하지 않아도 빌드됩니다.
> 게임이 크게 업데이트되면 `Jeongmonster.csproj` 의 버전을 올려서 다시 빌드하면 됩니다.

### 올리기 전에: 게임에서 테스트

썬더스토어 규칙상 **테스트하지 않았거나 동작하지 않는 AI 생성 모드는 삭제될 수 있습니다.**
r2modman(또는 Thunderstore Mod Manager)에서 새 프로필을 만들고 BepInExPack, LethalLib 을 설치한 뒤,
Settings → **Import local mod** 로 zip 을 넣어서 실제로 동작하는지 확인하고 올리세요.
(로컬로 넣은 모드는 의존 모드를 자동 설치하지 않으므로 위 두 개를 먼저 깔아야 합니다.)

### 처음 올릴 때 / 업데이트할 때 (같은 페이지)

1. <https://thunderstore.io/package/create/> 에 로그인 (Discord/GitHub/Overwolf)
2. **Team**: 처음이면 <https://thunderstore.io/teams/> 에서 팀을 만듭니다 (팀 이름은 나중에 못 바꿈).
   업데이트할 때는 **처음 올린 것과 같은 팀**을 골라야 합니다.
3. **Upload file**: `Jeongmonster-<버전>.zip`
4. **Communities**: Lethal Company
5. **Categories**: `Monsters`, `BepInEx`, `Mods`, 그리고 **`AI Generated`** (AI 가 만든 코드/에셋이 들어간 모드는 이 분류를 달도록 규칙에 있음).
   업데이트 때는 비워 두면 처음 고른 분류가 그대로 쓰입니다.
6. **Contains NSFW content**: 아니오 (업로드할 때마다 다시 골라야 함)
7. Submit → 완료 화면의 링크로 바로 확인. 커뮤니티 목록에는 몇 분, 모드 매니저에는 최대 35분 정도 걸려서 보입니다.

업데이트 규칙:
- `manifest.json` 의 `name`(Jeongmonster)은 절대 바꾸지 말 것. 바꾸면 업데이트가 아니라 새 패키지가 됩니다.
- `version_number` 는 이전보다 높아야 합니다 (1.0.3 → 1.0.4 …, 1.0.10 은 1.0.9 보다 높음).
  이 저장소에서는 `Thunderstore/manifest.json`, `Plugin/Jeongmonster/Plugin.cs` 의 `Version`, `Jeongmonster.csproj` 의 `Version`,
  `Thunderstore/CHANGELOG.md` 를 같이 올리면 됩니다.
- 한 번 올린 버전은 수정/교체가 안 됩니다 (README/CHANGELOG 만 사이트에서 수정 가능). 고치려면 새 버전을 올립니다.

## 설정

처음 실행하면 `BepInEx/config/lethalmod.jeongmonster.cfg` 가 생깁니다. Jeongmonster 주요 항목:
`EatMonsters`(다른 괴물 사냥), `BreedAfterEating`(먹으면 출산), `GrowTime`(새끼 성장 시간, 기본 3초),
`MaxJeongmonsters`(최대 마릿수, 기본 8), `EatUnkillableMonsters`(불사 괴물도 먹기), `PreyRange`(사냥 감지 거리),
`GuaranteedSpawn`(매 판 1마리 보장, 기본 켜짐), `GuaranteedSpawnDelayMin`/`Max`(착륙 후 몇 초 사이에 나올지),
`Health`, `WalkSpeed`/`RunSpeed`, `ScrapDamage`(기본 20), `EatScrapTime`,
`SatisfiedTime`, `AnyItemCounts`(손전등/삽 같은 도구도 "폐품"으로 칠지),
`SizeRelativeToPlayer`(플레이어 대비 키, 1.0 = 같은 키, 1.2 = 20% 더 큼),
`VoiceVolume`(괴성 음량, 1.0 = 원본, 기본 2.0 = 2배, 최대 4.0), `ContinuousVoice`(괴성 계속 반복, 기본 켜짐).
Yangmonster(`[Yangmonster]` 섹션): `GuaranteedSpawn`, `SpawnDelayMin`/`Max`, `Health`(기본 1), `ShootRange`(22),
`DrawTime`(시위 당기는 시간 1초), `ShootInterval`(2.6초), `ArrowSpeed`(30), `AimSpread`(빗나감 각도 1.6),
`VoiceGap`(대사 사이 쉬는 시간 2초), `WalkSpeed`, `SightRange`.
Chichimonster(`[Chichimonster]` 섹션): `GuaranteedSpawn`, `SpawnDelayMin`/`Max`(40/140), `Health`(5), `RoamSpeed`(2.3),
`ChaseSpeed`(4.4), `ZigzagWidth`(좌우 폭 1.6m), `DanceDamage`(12), `DropHeldItem`(켜짐), `DizzyTime`(4초), `DizzyStrength`(0.7),
`Slowdown`(2.2 = 절반 이하 속도), `VictoryDanceTime`(1.8초), `Cooldown`(3초), `SightRange`(22), `LoseInterestTime`(8).
Jwmonster(`[Jwmonster]` 섹션): `GuaranteedSpawn`, `SpawnDelayMin`/`Max`(40/140), `Health`(4), `RoamSpeed`(1.6),
`WatchedSpeed`(쳐다볼 때 1.8), `UnwatchedSpeed`(안 볼 때 5.5), `LungeSpeed`(마지막 덮치기 9), `GrabRange`(1.3), `GrabTime`(2.4초), `BiteDamage`(12), `Bites`(3),
`RetreatTime`(4초), `GrabCooldown`(6초), `SightRange`(25), `LoseInterestTime`(10).
Pigmonster(`[Pigmonster]` 섹션): `GuaranteedSpawn`, `SpawnDelayMin`/`Max`(30/110), `Health`(8), `HealthPerMeal`(1),
`ChaseSpeed`(3.4), `ChargeRange`(11), `ChargeWindup`(예고 0.9초), `ChargeSpeed`(13), `ChargeTime`(1.1), `ChargeCooldown`(4),
`RecoverTime`(헐떡임 2.2초), `SlamDamage`(40), `BumpDamage`(10), `Knockback`(22), `EatScrap`(켜짐), `EatTime`(3.5초),
`FoodRange`(20), `GrowthPerMeal`(0.06), `MaxSize`(1.4), `DropEatenScrap`(켜짐), `VoiceGap`(소리 사이 2초).
활(`[Bow]` 섹션): `ArrowSpeed`(플레이어 화살 속도 45), `ShotInterval`(쏜 뒤 다음 화살을 거는 시간 = 연사 간격, 기본 1.0초, 최소 0.65), `ArrowsDropped`(떨어뜨리는 화살 수 3).
AI 는 호스트가 계산하므로 모두 같은 설정을 쓰는 걸 권장합니다.

## 소리 / 얼굴 바꾸기

- **소리만 바꾸기 (빌드 없이)**: 모드 폴더(`Jeongmonster.dll` 옆)에 `scream.ogg` / `scream.wav` / `scream.mp3` 를 넣으면 그걸 씁니다.
- **내장 소리 바꾸기**: 새 파일을 `Plugin/Jeongmonster/Assets/scream.wav` (16bit PCM WAV) 로 바꾸고 다시 빌드.
  m4a 등은 `ffmpeg -i 입력.m4a -ac 1 -ar 44100 -c:a pcm_s16le Plugin/Jeongmonster/Assets/scream.wav` 로 변환.
- **얼굴 바꾸기**: 아래 "모델 다시 만들기" 참고. `Blender/source/` 의 얼굴 사진을 바꾸고
  `python3 Blender/tools/detect_landmarks.py <face_landmarker.task> <사진 이름>` 으로 특징점을 다시 찾은 뒤 모델을 다시 만듭니다.
  `Blender/output/face_mask_debug_<이름>.png` 에서 점/마스크를 확인할 수 있습니다. (Pigmonster 만 예전 방식: `PROFILES["pig"]["landmarks"]` 에 직접 적은 좌표)
- **티셔츠 인쇄 바꾸기**: `Blender/source/shirt_jeong.jpg` / `shirt_yang.jpg` 를 바꾸고 모델을 다시 만듭니다.

## 모델 다시 만들기 (Blender)

모델은 손으로 만들지 않고 스크립트로 생성합니다 — MakeHuman(CC0) 사람 몸 + 리그 + 옷을 만들고,
사진의 눈·코·입·턱 위치를 3D 머리의 같은 위치에 맞춰(Thin Plate Spline) 얼굴을 투영한 뒤 피부 텍스처에 굽습니다.

준비물:
1. Blender 4.2 이상 (4.5 LTS 에서 테스트)
2. MPFB 확장: Blender → Preferences → Get Extensions 에서 "MPFB" 설치
3. MakeHuman CC0 에셋: <https://files2.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip>
   을 MPFB 의 데이터 폴더(`<Blender 설정>/extensions/.user/user_default/mpfb/data/`)에 압축 해제
4. `pip install opencv-python-headless numpy pillow scipy`

실행: `BLENDER=/path/to/blender ./Blender/build_model.sh` (다섯 캐릭터 모두)
→ `Plugin/Jeongmonster/Assets/` 의 모델/텍스처가 갱신되고 `Blender/output/` 에 미리보기 렌더가 생깁니다.
한 캐릭터만: `blender -b -P Blender/tools/build_monster.py -- --character yang --render`.
캐릭터별 체형(키, 나이, 체중), 표정, 티셔츠 색/인쇄, 턱 벌림 각도 등은 `Blender/tools/build_monster.py` 의 `CHARACTERS` 에서 바꿉니다.
얼굴 투영만 몇 초 만에 확인: `blender -b -P Blender/tools/build_monster.py -- --character yang --face-preview <폴더>`.

얼굴 만드는 방식 (1.4.0, Jeongmonster/Yangmonster/Chichimonster/Jwmonster):
- **특징점**: 사진마다 MediaPipe FaceLandmarker 로 찾은 478개 점(`Blender/source/landmarks/*.json`, 개발 때 한 번
  `tools/detect_landmarks.py` 로 만들어 둠 → 빌드에는 MediaPipe 불필요)에서 눈/눈꼬리/눈꺼풀/코끝/입꼬리/입술/턱을 고르고,
  볼/턱선은 MediaPipe 얼굴 윤곽, 관자놀이/정수리는 머리 마스크(머리카락 포함)에서 자동으로 계산합니다.
- **배경**: 배경을 지운 PNG(정/양/jw)는 투명 부분을 그대로, 흰 벽 사진(chichi)은 테두리에 닿은 밝은 벽을 지웁니다.
  턱선 아래(목/옷)는 잘라냅니다.
- **머리 모양을 사진에 맞춤** (`fit_to_photo`): 사진의 특징점·얼굴 윤곽(귀가 튀어나온 줄은 MediaPipe 윤곽 폭)·머리카락 윤곽에
  3D 머리를 맞춥니다. 사진 속 고개가 숙여져/들려 있으면(MediaPipe 가 잰 pitch, Yangmonster 사진은 약 15도 숙임)
  그 절반만큼 바로 세운 위치로 머리 모양을 맞추고(`PROFILES[...]["pitch_fix"]`, 기본 0.5), 사진은 그대로 휘어 입힙니다.
  확인용: `--silhouette <png>` 로 사진과 1:1 로 겹치는 정면 실루엣.
- **옆모습 사진** (Chichimonster/Jwmonster, `CHARACTERS[...]["views"]`): 정면 사진의 MediaPipe 점을 3D 머리 위로 옮기고
  (정면에서 보이는 면만), 옆 사진의 같은 점들 + 손으로 찍은 귀 5점(가운데/위/아래/앞/뒤, `PROFILES[...]["ears"]`)으로
  카메라 위치를 역산해 원근 그대로 투영합니다 (남는 오차는 TPS). 오른쪽 사진은 머리 오른쪽, 왼쪽 사진은 왼쪽에만.
  얼굴 앞은 정면 사진이 덮고, 정면 사진의 귀(옆으로 늘어나 보이는 부분)는 쓰지 않습니다. 옆 사진의 색은 정면 사진에 맞추고,
  귓불 아래(목 뒤 후드)는 잘라냅니다.
- **머리카락**: 정수리/옆/뒤는 사진의 머리카락을 이어 붙인 타일(`hair_tile`, chichi/jw 는 위에서 찍은 사진에서 따옴).
- **안경** (Chichimonster/Jwmonster): 렌즈 테는 사진에서 자동으로 따낸 가운데 선(`PROFILES[...]["glasses"]["rims"]`),
  코 다리/경첩은 손으로 찍은 선. 사진에서 테·금색 테두리·코받침·렌즈 반사를 지우고 렌즈 안쪽 색을 바깥 피부에 맞춘 뒤,
  같은 자리에 3D 금속테(`glasses_metal`: 검은 렌즈 테 `Glasses` + 금색 코 다리/다리 `GlassesGold`)를 씌웁니다.
  옆모습 사진에서도 안경 다리를 지웁니다.
- **얼굴 입체 모양** (1.4.2, Chichimonster/Jwmonster, `PROFILES[...]["ba_views"]`): 정면/오른쪽/왼쪽/위/아래 사진 다섯 장의
  MediaPipe 점 468개로 실제 얼굴의 3D 모양을 계산하고(번들 조정: 사진마다 카메라와 점들의 3D 위치를 함께 맞춤, 정면 카메라 고정),
  고개 기울기만 바로 세워 3D 머리를 그 모양에 맞춥니다(`build_monster.fit_face_shape_to_photos`). 얼굴 안쪽(코, 입술, 턱 끝, 볼,
  눈썹)은 정면 사진 속 같은 점끼리 짝지어 옮기고, 턱선/턱 밑/귀 앞 볼(정면에서 비껴 보이는 윤곽)은 가장 가까운 표면을
  끌어당깁니다(비강체 ICP). 눈, 이마/머리카락, 귀, 뒤통수, 목은 그대로. 정면 사진도 이 점들(수백 개)로 입히고, 옆 사진의
  카메라도 이 3D 점들로 역산합니다. (정면 윤곽만 맞추던 1.4.0/1.4.1 은 깊이가 MakeHuman 머리 그대로라 사진보다 코가
  12~20mm, 입술/턱 끝이 8~14mm 낮고 볼이 꺼져서, 비스듬히 보면 볼이 홀쭉하고 턱만 각진 얼굴이었음)
  확인용: `--face-preview <폴더> --view-renders` 로 옆 사진을 찍은 카메라 그대로 렌더 (`viewpv_<사진>.jpg`, 사진과 나란히 비교),
  `JM_DEBUG=1` 이면 옆 사진 카메라 맞춤 오차를 부위별로 출력, `JM_NO_DEPTH=1` 이면 입체 맞춤을 건너뜀.
- 옷: Chichimonster/Jwmonster 는 긴팔(`male_casualsuit02`)의 줄무늬/로고를 지우고 검정/회색으로, 사진의 가슴 글자
  (`Blender/source/shirt_chichi.png`)나 지퍼를 정해진 자리에 굽습니다 (`CHARACTERS[...]["prints"]`).

Yangmonster 는 예전 요청대로 콧대를 높인 모양 변형을 계속 씁니다 (`CHARACTERS["yang"]["targets"]`, 예: 콧대 높이기
`nose/nose-greek-incr`, `nose/nose-scale-depth-incr`, `nose/nose-hump-incr`). 시험할 때는 빌드 명령 앞에
`JM_TARGETS="nose/nose-greek-incr=0.8,nose/nose-scale-depth-incr=1.0"` 처럼 붙여서 바로 볼 수 있습니다.

Pigmonster 얼굴은 보내주신 정면 사진 한 장(`Blender/source/pig_face.png`, 470px)으로 만듭니다.
- 사진이 작아서 3배로 키워 처리합니다 (`PROFILES["pig"]["upscale"]`, 좌표는 원본 470px 기준).
- **머리를 사진 비율에 맞춤** (`CHARACTERS["pig"]["fit_to_photo"]`): 사진을 MakeHuman 머리에 늘려 붙이기만 하면 눈 사이 거리,
  코/입/턱 높이, 얼굴과 머리카락 윤곽 비율이 달라져서 닮지 않습니다. 그래서 사진의 특징점과 머리 윤곽(귀 줄 제외,
  `ear_rows`)을 머리 높이가 같도록 3D 로 옮기고, 3D 머리 자체를 그 자리에 맞게 변형합니다 (3D TPS, 목 아래는 그대로).
  확인용: `--silhouette <png>` 로 사진과 1:1 로 겹치는 정면 실루엣을 렌더할 수 있습니다.
- **안경**: 사진 속 안경테는 지우고(`PROFILES["pig"]["glasses"]` 의 테 가운데 선, 주변 피부로 메움), 같은 자리에
  **3D 안경**(테 + 코 다리 + 귀까지 가는 다리)을 만들어 머리 뼈에 붙입니다. 모델에 `Glasses` 메쉬가 하나 더 생깁니다.
- 이를 보이며 웃는 입: 살짝 벌린 입 안을 입술 바로 뒤에서 메워(`fill_mouth`, `mouth_depth`) 사진 속 이가 보이게 하고,
  이 부분은 조금 밝게 합니다 (`teeth_box`). 귀가 옆으로 튀어나오게(`ear-flap`), 정수리/옆/뒤 머리카락에는 사진의 곱슬머리
  무늬를 타일로 입힙니다 (`hair_tile`).
- 체형: MakeHuman 체중 최대 + 배/몸통/엉덩이/팔다리/목 두께 변형 (`CHARACTERS["pig"]["targets"]`).

개발용 미리보기 (게임 없이 자세 확인):
- `Blender/tools/preview_poses.py`: Jeongmonster 자세(안기/먹기/걷기/뛰기/출산) → `Blender/output/pose_*.jpg`
- `Blender/tools/preview_archer.py`: Yangmonster 활 쏘는 자세(C# 의 IK 계산과 같음) → `Blender/output/archer_*.jpg`
- `Blender/tools/preview_pig.py`: Pigmonster 자세(걷기/돌진 예고/돌진/헐떡임/줍기/먹기, 손 IK 포함) → `Blender/output/pig_pose_*.jpg`
- `Blender/tools/preview_chichi_jw.py`: Chichimonster 게다리춤(손은 뒷머리 IK)과 Jwmonster 거미 기어가기(팔다리 모두 IK)/경련/발목 잡기/죽음
  → `Blender/output/chichi_pose_*.jpg`, `jw_pose_*.jpg`

아이콘/효과음: `python3 Blender/tools/make_item_icons.py` (활/화살 아이콘), `python3 Sounds/tools/make_bow_sfx.py` (활 소리),
`python3 Sounds/tools/make_pig_sfx.py` (Pigmonster 효과음).

## 게임에서 테스트하기

- 매 판 처음 1마리는 반드시 나오지만 빨리 여러 번 시험하려면 [Imperium](https://thunderstore.io/c/lethal-company/p/giosuel/Imperium/) 같은 디버그 모드로
  실내에 직접 스폰해서 테스트하는 걸 추천합니다.
- 멀티 테스트: 폐품 든 사람 / 안 든 사람 / 안겨 있을 때 다른 사람이 삽으로 때리거나 스턴 → 풀려나는지 확인.
- 첫 1마리가 나오면 로그에 `Guaranteed spawn: Jeongmonster at a vent on <달 이름>` 이 찍힙니다
  (다른 괴물도 `Guaranteed spawn: Yangmonster ...` / `Pigmonster` / `Chichimonster` / `Jwmonster`).
- Pigmonster 테스트: 폐품을 바닥에 두고 먹으러 오는지, 먹으면 커지는지, 콧김 뒤 돌진에 맞으면 날아가는지,
  죽이면 먹은 폐품이 같은 값으로 나오는지 (로그 `Pigmonster died and dropped ...`) 확인.
- Chichimonster 테스트: 지그재그 옆걸음으로 오는지, 잡히면 물건을 떨구고 화면이 흔들리며 느려졌다가 4초 뒤 돌아오는지.
- Jwmonster 테스트: 쳐다보면 느리고 돌아서면 빨라지는지, 발목을 잡으면 못 걷고 물리는지, 삽으로 치면 바로 놓는지.
- 활 테스트: Yangmonster 를 잡고 활/화살 3개 줍기 → 화살이 활에 장전되는지(안내 문구 `Arrows : 3 (ready)`, 활에 화살이 걸려 보임),
  쏘고 나서 다음 화살을 거는 모션이 나오는지,
  괴물 몸 2방/머리 1방에 죽는지, 친구 몸 2방/머리 1방에 죽는지 확인.
- 문제가 있으면 `BepInEx/LogOutput.log` 에서 `Jeongmonster` 로 검색해서 로그를 보내주세요.

## 기술 메모

- 에셋번들 없이 런타임에 프리팹을 조립합니다: 스키닝 메쉬(뼈 20개)를 직접 읽어 `SkinnedMeshRenderer` 를 만들고,
  애니메이션은 Animator 없이 코드로 뼈를 돌립니다 (`JeongmonsterAI.Animation.cs`).
- 네트워크: 상태 번호는 바닐라 `SwitchToBehaviourState` RPC, 안기/폐품 먹기 이벤트와 화살은 Netcode Named Message
  (`JeongmonsterNet.cs`, `ArrowNet.cs`) 로 동기화합니다. 그래서 NetcodePatcher 가 필요 없습니다.
  플레이어가 괴물에 닿았는지는 그 플레이어 본인 클라이언트가 판단하고, 서버가 검증합니다.
- 활/화살 아이템도 에셋번들 없이 코드로 만든 프리팹을 LethalLib `Items.RegisterItem` 으로 등록합니다 (폐품/상점 목록에는 없음).
  화살은 네트워크 오브젝트가 아니라, 쏠 때 출발점·방향·속도만 보내고 모든 클라이언트가 같은 궤적으로 날립니다.

## 크레딧 / 라이선스

- 사람 몸·옷·피부: MakeHuman system assets (CC0), MPFB 로 생성
- LethalLib (Evaisa), BepInEx
