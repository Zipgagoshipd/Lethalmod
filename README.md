# Jeongmonster — 리썰 컴퍼니 괴물 모드

플레이어와 같은 키의 사람처럼 생긴, 사진 속 웃는 얼굴을 한 괴물을 추가하는 모드입니다.
썬더스토어용 설명(영문)은 [`Thunderstore/README.md`](Thunderstore/README.md) 에 있습니다.

| 정면 | 얼굴 |
|---|---|
| ![front](Blender/output/preview_front.jpg) | ![face](Blender/output/preview_face.jpg) |

## 괴물 행동

| 플레이어 상태 | 괴물 행동 |
|---|---|
| **폐품(scrap)을 들고 있음** | 비명을 지르며 **뛰어와서** 20 피해 + 밀쳐내고, 들고 있던 폐품을 빼앗아 **플레이어 앞에서 먹어치움** (폐품은 사라짐) |
| **폐품이 없음** | **걸어와서** 공주님 안기로 들어 올린 뒤, 위에서 내려다보며 노려보다가 얼굴 앞에서 비명 → **잡아먹음** (즉사, 시체 없음). 안긴 동안 **시점이 괴물 얼굴에 고정**됨 |

- 처음 플레이어를 발견하면 잠깐 멈춰서 고개를 꺾고 빤히 쳐다본 뒤 다가옵니다.
- 다가오는 도중에 폐품을 들거나 내려놓으면 즉시 뛰기 ↔ 걷기가 바뀝니다.
- 안겨 있는 동안 다른 플레이어가 **기절**(스턴 수류탄, 테이저)시키거나 **죽이면** 풀려납니다.
- **매 판 시설 안에 반드시 1마리**가 나옵니다 (착륙 후 10~90초 사이에 환풍구에서 기어 나옴, 회사 건물 제외).
  기본값(`MaxCount=1`)에서는 판마다 정확히 1마리입니다.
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

## 폴더 구조

```
Plugin/Jeongmonster/          C# 모드 소스 (BepInEx + LethalLib)
  Assets/                     DLL 에 내장되는 모델(jeongmonster_model.bin), 텍스처(jpg), 괴성(scream.wav)
  JeongmonsterAI*.cs          AI / 행동 / 코드 애니메이션
  JeongmonsterNet.cs          괴물 전용 네트워크 메시지
  JeongmonsterPrefab.cs       적 프리팹을 코드로 조립 (Unity 에디터 불필요)
Thunderstore/                 업로드용 manifest.json, icon.png, README.md, CHANGELOG.md
Blender/
  source/face_crop.jpg        얼굴 사진 (머리 부분만)
  tools/                      모델 생성 스크립트
  output/                     Jeongmonster.blend / Jeongmonster.fbx, 미리보기 렌더
Sounds/source/                받은 괴성 원본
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

처음 실행하면 `BepInEx/config/lethalmod.jeongmonster.cfg` 가 생깁니다. 주요 항목:
`EatMonsters`(다른 괴물 사냥), `BreedAfterEating`(먹으면 출산), `GrowTime`(새끼 성장 시간, 기본 3초),
`MaxJeongmonsters`(최대 마릿수, 기본 8), `EatUnkillableMonsters`(불사 괴물도 먹기), `PreyRange`(사냥 감지 거리),
`GuaranteedSpawn`(매 판 1마리 보장, 기본 켜짐), `GuaranteedSpawnDelayMin`/`Max`(착륙 후 몇 초 사이에 나올지),
`MaxCount`(판마다 최대 마릿수, 기본 1), `SpawnWeight`(추가 자연 출현 빈도, MaxCount 가 2 이상일 때만 의미 있음), `Health`, `WalkSpeed`/`RunSpeed`, `ScrapDamage`(기본 20), `EatScrapTime`,
`SatisfiedTime`, `AnyItemCounts`(손전등/삽 같은 도구도 "폐품"으로 칠지),
`SizeRelativeToPlayer`(플레이어 대비 키, 1.0 = 같은 키, 1.2 = 20% 더 큼),
`VoiceVolume`(괴성 음량, 1.0 = 원본, 기본 2.0 = 2배, 최대 4.0), `ContinuousVoice`(괴성 계속 반복, 기본 켜짐).
AI 는 호스트가 계산하므로 모두 같은 설정을 쓰는 걸 권장합니다.

## 소리 / 얼굴 바꾸기

- **소리만 바꾸기 (빌드 없이)**: 모드 폴더(`Jeongmonster.dll` 옆)에 `scream.ogg` / `scream.wav` / `scream.mp3` 를 넣으면 그걸 씁니다.
- **내장 소리 바꾸기**: 새 파일을 `Plugin/Jeongmonster/Assets/scream.wav` (16bit PCM WAV) 로 바꾸고 다시 빌드.
  m4a 등은 `ffmpeg -i 입력.m4a -ac 1 -ar 44100 -c:a pcm_s16le Plugin/Jeongmonster/Assets/scream.wav` 로 변환.
- **얼굴 바꾸기**: 아래 "모델 다시 만들기" 참고. `Blender/source/face_crop.jpg` 를 바꾸고
  `Blender/tools/make_face_texture.py` 의 `PHOTO_LANDMARKS`(눈/코/입/턱 픽셀 좌표)를 새 사진에 맞게 고칩니다.
  `Blender/output/face_mask_debug.png` 에서 점 위치를 확인할 수 있습니다.

## 모델 다시 만들기 (Blender)

모델은 손으로 만들지 않고 스크립트로 생성합니다 — MakeHuman(CC0) 사람 몸 + 리그 + 옷을 만들고,
사진의 눈·코·입·턱 위치를 3D 머리의 같은 위치에 맞춰(Thin Plate Spline) 얼굴을 투영한 뒤 피부 텍스처에 굽습니다.

준비물:
1. Blender 4.2 이상 (4.5 LTS 에서 테스트)
2. MPFB 확장: Blender → Preferences → Get Extensions 에서 "MPFB" 설치
3. MakeHuman CC0 에셋: <https://files2.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip>
   을 MPFB 의 데이터 폴더(`<Blender 설정>/extensions/.user/user_default/mpfb/data/`)에 압축 해제
4. `pip install opencv-python-headless numpy pillow scipy`

실행: `BLENDER=/path/to/blender ./Blender/build_model.sh`
→ `Plugin/Jeongmonster/Assets/` 의 모델/텍스처가 갱신되고 `Blender/output/` 에 미리보기 렌더가 생깁니다.
체형(키, 나이, 체중), 옷, 머리숱, 턱 벌림 각도 등은 `Blender/tools/build_monster.py` 맨 위 설정값에서 바꿀 수 있습니다.

`Blender/tools/preview_poses.py` 는 C# 코드 애니메이션과 같은 뼈 각도로 자세(안기/먹기/걷기/뛰기)를 렌더링해서
게임 없이 자세를 확인하는 개발용 스크립트입니다 (`Blender/output/pose_*.jpg`).

## 게임에서 테스트하기

- 매 판 1마리가 보장되지만 빨리 여러 번 시험하려면 [Imperium](https://thunderstore.io/c/lethal-company/p/giosuel/Imperium/) 같은 디버그 모드로
  실내에 직접 스폰해서 테스트하는 걸 추천합니다.
- 멀티 테스트: 폐품 든 사람 / 안 든 사람 / 안겨 있을 때 다른 사람이 삽으로 때리거나 스턴 → 풀려나는지 확인.
- 보장 스폰이 동작하면 로그에 `Guaranteed spawn: Jeongmonster at a vent on <달 이름>` 이 찍힙니다
  (그 판에 자연 스폰으로 먼저 나왔으면 이 줄 없이 넘어갑니다).
- 문제가 있으면 `BepInEx/LogOutput.log` 에서 `Jeongmonster` 로 검색해서 로그를 보내주세요.

## 기술 메모

- 에셋번들 없이 런타임에 프리팹을 조립합니다: 스키닝 메쉬(뼈 20개)를 직접 읽어 `SkinnedMeshRenderer` 를 만들고,
  애니메이션은 Animator 없이 코드로 뼈를 돌립니다 (`JeongmonsterAI.Animation.cs`).
- 네트워크: 상태 번호는 바닐라 `SwitchToBehaviourState` RPC, 안기/폐품 먹기 이벤트는 Netcode Named Message
  (`JeongmonsterNet.cs`) 로 동기화합니다. 그래서 NetcodePatcher 가 필요 없습니다.
  플레이어가 괴물에 닿았는지는 그 플레이어 본인 클라이언트가 판단하고, 서버가 검증합니다.

## 크레딧 / 라이선스

- 사람 몸·옷·피부: MakeHuman system assets (CC0), MPFB 로 생성
- LethalLib (Evaisa), BepInEx
