# Forest 부두목 '볼트' 등장 컷씬 + 배경음악 + 다크 효과음 — CLI 구현 계획

> **Claude Code CLI가 그대로 따라 구현하기 위한 계획서다.** 세 작업(A 컷씬, B 음악, C 효과음)을 담았다.
> 기준: 브랜치 JungHO, `origin/JungHO` = `abe70fe`. Unity **6000.3.23f1 고정**.
> 컷씬 스토리보드(실제 스프라이트로 만든 시안): `Docs/ForestVoltEntrance/storyboard.png`
> 작성 시점에 Unity로 실행하거나 소리를 들어 본 것은 없다. 수치와 소리 설계는 출발점이다.

---

## 0. 작업 규칙 (반드시 지킬 것)

- `AGENTS.md`, `CLAUDE.local.md`를 먼저 읽고 따른다.
  - 브랜치 변경, pull, merge, commit, push는 사용자가 요청할 때만 한다.
  - 기존 파일을 고치기 전에 백업한다 (`.superpowers/sdd/<날짜>-volt-entrance/backup/`).
  - 팀원 코드는 최소한으로 고치고, 고친 곳을 마지막 보고에 파일·줄 단위로 적는다.
  - 패키지와 Project Settings는 바꾸지 않는다. 에디터를 두 개 띄우거나 Library를 지우지 않는다.
- 응답과 진행 보고는 한국어로 한다.
- **마일스톤마다 멈추고 사용자 확인을 받는다** (§4). 특히 B·C의 소리는 사용자가 직접 들어 보고 승인한 뒤에 게임에 연결한다.
- **예전에 보관해 둔 효과음은 쓰지 않는다.** (이전에 합성한 캐주얼 효과음 세트, `_claude_backup/` 등 저장소 밖 보관본 포함.) 분위기가 맞지 않는다는 사용자 결정이다. 전부 새로 만든다.

---

## A. 부두목 '볼트' 등장 컷씬 — "총을 강조한 정체 공개"

### A.1 바뀌는 흐름

| 지금 | 바뀐 뒤 |
|---|---|
| 볼트가 컷씬 전부터 갱단 뒤에 서 있다가 갱단과 함께 싸운다 (`StorySceneFlow.Forest()` 226–234행 `SpawnBehindGang`) | 처음에는 볼트가 보이지 않는다. **갱단과 살쾡이를 모두 잡으면** 컷씬이 나오고, 볼트가 숲에서 걸어 나와 정체를 밝힌 뒤 1:1로 싸운다 |
| 스토리 몬스터(갱단+볼트)만 다 죽으면 `FinishForestCombat()` (독백 → 포털) | 갱단 전멸 → 살쾡이 전멸 → 1초 대기(드롭 착지) → **볼트 등장 컷씬** → 볼트 전투 → 볼트 처치 → `FinishForestCombat()` |

- 살쾡이는 스토리 몬스터가 아니라서 지금은 기다리지 않는다. 살아 있는 앰비언트 몬스터(`IsAmbientSpawn`, 개발 소환 제외, 체력 > 0, 활성)를 셀 수 있는 정적 조회를 `MonsterFollowController`에 추가한다 (`activeMonsters` 레지스트리 활용).
- **볼트를 만드는 시점 주의**: `GangLieutenantSpawner.Spawn`은 살아 있는 갱단을 복제 원본으로 쓴다. 갱단이 다 죽은 뒤에는 원본이 없다.
  - 방법: Forest 시작 시(지금 `SpawnBehindGang` 자리) 볼트를 미리 만들되 **비활성(SetActive false)으로 숨겨** 두고, `monsters` 배열에 넣지 않는다. 컷씬에서 활성화한다.
  - `InScene<T>()`는 비활성 오브젝트도 찾는다(`FindObjectsInactive.Include`). 숨긴 볼트가 필드 저장(`CaptureFieldState`)이나 "모두 처치" 판정에 잡히지 않게 반드시 제외한다.

### A.2 이미 있는 재료 (새로 만들지 않는다)

- **볼트 스프라이트·애니메이션**: `Assets/!Animation/GangLieutenant/` (Idle 3, Walk 2, Aim 1, Fire 2, Reload 2, Guard, Attack, Damaged, Dead). 왼쪽을 본다.
- **효과**: `Resources/Monsters/GangLieutenantFx/` — Reticle(조준경 5프레임), Glint(총구 반짝임 2), Impact(착탄 3). 조준선은 `MonsterPixelLine`.
- **볼트 소리**: `Resources/Audio/Lieutenant/` — Aim, Lock, Shot, Bolt, Impact, Guard.
- **연출 코드 (제거된 골리앗 백업 커밋)**: `git show 68a91d0^:<경로>`로 꺼낸다. 그대로 복원하지 말고 필요한 것만 새 이름으로 옮긴다.

| 백업 파일 | 쓸 부분 | 새 이름 (`Assets/Monster/Cinematic/`) |
|---|---|---|
| `Assets/Monster/Boss/BossTitleCard.cs` | 레터박스(화면 9%), 타이틀 카드(윗줄 + 큰 이름 + 가운데서 펼쳐지는 붉은 밑줄), 흰 섬광 1프레임. 실시간(unscaled) 동작 | `CinematicOverlay` |
| `Assets/Monster/Boss/BossCameraDirector.cs` | 카메라 넘겨받기 `Hold(x, 초)`, `ZoomTo(배율, 초)`, `Shake(세기, 초)`, `Release()` | `CinematicCamera` |
| `Assets/Monster/Boss/BossHealthBarUI.cs` | 화면 아래 보스 체력바(이름·잔상·등장 슬라이드) | `EncounterHealthBarUI` |
| `Assets/Monster/Boss/ForestBossEncounter.cs` | 흐름 구조: 모든 몬스터 대기, `Engaged/Defeated` 진행 상태, 사망 후 재도전(`MarkRetry/ConsumeRetry`), 축약 등장, 조작 잠금 `try/finally`, `Interruptible` 스킵 | `ForestVoltEncounter` |
| `c6fda4f`의 `StorySceneFlow`·`FieldReturnState` 변경 | 전투 완료 후 호출 방식, 저장 필드 `bossEngaged/bossDefeated` | 필드 이름만 `voltEngaged/voltDefeated` |

### A.3 컷씬 타임라인 (약 12초, 스토리보드 ①~⑥)

| 시간 | 장면 | 화면 | 소리 |
|---|---|---|---|
| 0.0 | ① **정적** | 조작 잠금, 인벤토리 닫기. 레터박스 0.6초에 들어옴. 화면 채도 살짝 낮춤(가능하면 기존 화면 효과로, 없으면 생략). 낙엽 몇 개가 떨어짐 | 숲 음악 1.2초 페이드아웃 → 환경음만. 바람 |
| 1.4 | ② **철컥** | 화면 오른쪽 숲 어둠 속에서 총구 반짝임(Glint). 이든이 그쪽을 돌아봄(flipX). 이든 가슴에 붉은 조준경(Reticle)이 흔들리다 고정되고, 어둠 쪽에서 붉은 점선 조준선이 이든까지 이어짐 | 노리쇠 `Lieutenant_Bolt` → 0.5초 뒤 `Lieutenant_Aim`, 고정 순간 `Lieutenant_Lock` |
| 2.6 | 대사 (화자 `???`) | 대사창. 조준경은 그대로 이든에게 | "거기까지." / "꽤 시끄럽게 굴었더군, 꼬마." |
| — | 대사 (Ethan, 짜증) | | "……누구냐." |
| +0.3 | ③ **경고 사격** | 총구 섬광 + 흰 탄환 궤적(1px 선, 0.08초)이 이든 **발밑**에 꽂힘. 착탄(Impact) + 흙먼지, 카메라 흔들림 0.12, 흰 섬광 1프레임. 이든은 움찔(Damaged 1프레임, **피해 없음**) | `Lieutenant_Shot` + `Lieutenant_Impact`, 탄 튕기는 소리(C에서 새로 만듦) |
| +1.0 | ④ **실루엣** | 카메라가 이든에서 오른쪽 숲으로 1초 이징 이동. 검은 실루엣(색 ×0.18)의 볼트가 Walk로 숲에서 걸어 나옴(속도 1.6유닛/초, 약 2.5초). 이든과 약 7유닛 떨어진 곳에 멈춤. 빛 속으로 들어오며 0.4초 동안 색이 돌아옴 | 무거운 발소리 2~3번, 가죽 코트 스치는 소리 |
| +3.0 | ⑤ **총 클로즈업** | 카메라가 소총 쪽으로 줌인(직교 크기 ×0.6, 0.35초). `Time.timeScale` 0.35 슬로모션으로 Reload 2프레임 재생. 황동 탄피가 튀어 올라 회전하며 떨어짐(3×1 픽셀 스프라이트, 런타임 생성). 1.2초(실시간) 뒤 슬로모션 해제, 줌 복귀 | 슬로모션 동안 노리쇠 `Lieutenant_Bolt` 2번을 피치 0.8로 크게, 탄피가 바닥에 떨어지는 "팅" (C에서 새로 만듦) |
| +1.4 | ⑥ **정체 공개** | 볼트가 Aim 자세로 이든을 겨눔(총구 반짝임). 타이틀 카드: 윗줄 "붉은 완장 갱단의 부두목", 큰 이름 "볼 트". **밑줄은 왼쪽에서 오른쪽으로 날아가는 탄환 궤적처럼 그어진다** (총 강조, 원래 가운데서 펼쳐지는 방식 대신). 1.4초 유지 | 짧은 다크 스팅(B에서 만듦) + 밑줄과 함께 총성 메아리 |
| +0.3 | 대사 (볼트) | | "내 애들 몫까지, 값은 치르고 가야지." |
| 끝 | 전투 시작 | 레터박스 0.5초에 나감. 화면 아래 체력바 "붉은 완장 갱단의 부두목 · 볼트"가 올라옴. 볼트 머리 위 체력바는 이 전투에서는 숨김. 조작 해제, 볼트 AI 켬, 0.6초 뒤부터 공격 | 볼트 전투 음악 시작(B) |

- 대사 파일: `Resources/Dialogue/Forest/forest_volt_reveal_1.json` (???·Ethan 3줄), `forest_volt_reveal_2.json` (볼트 1줄). 형식은 기존 `forest_combat_monologue.json`과 같다 (`speaker`, `표정`, `text`). 화자 `"???"`는 기존에 쓰인다. **화자 `"볼트"`가 대사창에서 어떻게 보이는지(초상화 없음 처리)** 확인하고, 문제 있으면 기존 처리 방식에 맞춘다.
- 대사 중에는 기존처럼 Ctrl 꾹 눌러 스킵이 된다. 컷씬 전체 스킵은 넣지 않는다 (재도전 때는 축약판).
- 연출 중 플레이어는 무적이고 볼트는 공격하지 않는다. 연출 도중 플레이어가 죽거나 씬이 바뀌면 `Time.timeScale`, 카메라, 조작 잠금, 음악이 `finally`에서 반드시 복구된다.
- 개발용: 기존 `GangLieutenantDevShortcut`(에디터) 옆에 "Forest 볼트 등장 컷씬 바로 보기" 단축키(필드의 몬스터를 정리하고 바로 컷씬). 기존 키와 겹치지 않게.

### A.4 재도전·저장

| 상황 | 동작 |
|---|---|
| 볼트에게 죽음 | 다시 Forest로 돌아오면 갱단·살쾡이 없이 **축약 등장**(약 2.5초: 레터박스 → 볼트가 노리쇠를 당기며 Aim → 체력바)으로 바로 재대결. 지금의 `RestartAtCombat`(Forest 전투 전체 재시작)보다 우선한다 |
| 볼트 등장 후 저장·종료 → 이어하기 | 축약 등장으로 재대결 (`voltEngaged = true`, `voltDefeated = false`) |
| 볼트 처치 후 저장 → 이어하기 | 볼트 없음. 바로 독백·포털 상태 (`voltDefeated = true`) |
| 새 게임 | 진행 상태 초기화 |

- 저장 필드는 `StoryFieldState`(`FieldReturnState.cs`)에 `voltEngaged`, `voltDefeated` 추가. 없는 이전 세이브도 그대로 로드돼야 한다 (기본값 false).
- 볼트가 이미 필드 몬스터로 저장되는 기존 경로(`GangLieutenantSpawner.SaveKind`)와 겹치지 않게 정리한다: 볼트가 등장한 뒤에만 필드 몬스터로 저장한다.

---

## B. 배경음악 — 어두운 "Behind the Gear" 테마

### B.1 지금 상태

- `GameSoundService.UpdateMusic`은 기지(`baseBgm`)와 시장(`marketBgm`)만 튼다. **Forest·쓰레기장에는 음악이 없다** (환경음만).
- `Assets/!Music/Forest_BGM.wav`는 있지만 어디에도 연결돼 있지 않다. 사용자가 "현재 음악이 없다"고 했으므로 **새로 만든다**. 기존 파일은 지우지 않는다.

### B.2 만들 곡 (컨셉: 중세 + 시계태엽 기계, 어둡고 낮은 톤, 캐주얼 금지)

| 파일 (`Assets/!Music/`) | 용도 | 설계 |
|---|---|---|
| `BTG_Forest_Clockwork.wav` | Forest 필드 (루프 약 64초) | D 단조(도리안 느낌), 72 BPM. 낮은 첼로풍 드론(D2·A2, 느린 필터 움직임). 시계태엽 틱-톡 금속 퍼커션(템포에 맞춰, 아주 작게, 가끔 한 박 빠지는 "고장 난 시계" 느낌). 류트·하프풍 뜯는 소리의 단조 선율이 8마디마다 짧게. 16마디마다 먼 곳의 모루 한 번. 톱니 래칫 질감(아주 작게). 밝은 장조 화음·벨 아르페지오 금지 |
| `BTG_Volt_Battle.wav` | 볼트 전투 (루프 약 48초) | D 단조, 132 BPM. 낮은 현 스타카토 오스티나토(D–F–E–D). 큰북·프레임 드럼 리듬. 모루·쇠사슬 금속 타격. 짧은 금관 스탭(단3도 화음). **2마디마다 4박째에 노리쇠 "철컥"을 퍼커션처럼** (총 모티프). 8마디마다 증기 쉭 |
| `BTG_Volt_Reveal_Sting.wav` | 타이틀 카드 스팅 (약 4초, 루프 아님) | 낮은 붐 + 금관 단화음(Dm) 크레센도 + 낮은 종 한 번 + 총성 메아리 꼬리 |

- 만드는 방법: `Tools/Audio/synth_music.py` (Python + numpy, Assets 밖). 가산·FM 합성과 필터를 거친 노이즈로 만든다. 44.1kHz, 16bit, 스테레오.
- **루프 이음매**: 끝 2초를 시작과 크로스페이드해서 이음매가 들리지 않게 한다. 루프 지점에서 파형 불연속(클릭)이 없는지 수치로 검사한다.
- 음량: 피크 -1dBFS, 평균 음량은 기존 `Base_BGM.wav`·`Market_BGM.wav`와 비슷하게 맞춘다 (RMS를 계산해서 비교). 환경음을 덮지 않게 필드 곡은 그보다 약간 작게.
- 다른 게임·외부 음원은 쓰지 않는다. 전부 직접 합성한 원본.

### B.3 연결

- `GameSoundLibrary`에 `forestBgm`, `voltBattleBgm`, `voltRevealSting`, 각 볼륨·페이드 시간 필드 추가. 에셋(`Resources/Audio/GameSoundLibrary.asset`)에 새 파일 연결.
- `UpdateMusic`: Forest 맵(`GameSoundMap` 확인)이고 컷씬 영상이 아닐 때 `forestBgm`. 쓰레기장은 이번 범위 밖(지금처럼 환경음만) — 사용자 확인 후 결정.
- 전투 음악 덮어쓰기용 API: `GameSoundService.PushEncounterMusic(clip)` / `PopEncounterMusic()`. 볼트 전투 시작 때 Push, 처치·사망·씬 변경 때 Pop → 숲 음악으로 페이드 복귀.
- 컷씬 ①에서 숲 음악을 끄는 것도 이 API로 한다 (빈 곡 Push).

---

## C. 효과음 — 다크 톤으로 새로 만들기

### C.1 지금 상태

- 플레이어가 몬스터를 때리면 `Monster_Hit.ogg`(`GameSoundService.PlayPunchHit`). 몬스터 쪽 목소리는 없다.
- 몬스터가 죽으면 쓰러지는 흙 소리(`PlayDeathLanding`)뿐이다.
- 코인·EXP·AP를 주울 때 소리가 없다 (`RewardPickup.Collect`).

### C.2 톤 원칙

- 금속, 가죽, 증기, 둔탁한 타격. 낮고 짧게, 끝이 빨리 죽는(dampened) 소리.
- **금지**: 밝은 "띠링", 장조 아르페지오, 8비트 게임 코인음, 귀여운 효과음.
- 각 소리 3~4개 변형 + 재생할 때 피치 ±5%·볼륨 ±10% 랜덤, 직전과 같은 변형은 연속으로 안 나오게.
- 피크 -3dBFS, 길이는 대부분 0.5초 이하.

### C.3 만들 소리 (`Assets/Resources/Audio/SFX/Dark/`, 생성 스크립트 `Tools/Audio/synth_sfx_dark.py`)

| 파일 | 언제 | 설계 |
|---|---|---|
| `Wildcat_Hit_01~03` | 살쾡이 피격 | 짧은 쉿(필터 노이즈, 고역 깎음) + 둔탁한 살 타격 |
| `Wildcat_Death_01~02` | 살쾡이 사망 | 아래로 꺾이는 짧은 비명(포먼트 필터, 피치 하강) + 몸 떨어지는 소리 + 낙엽 바스락 |
| `Gang_Hit_01~04` | 갱단 피격 | 낮은 신음(포먼트 노이즈 "읏") + 천 펄럭 + 둔탁한 타격 |
| `Gang_Death_01~02` | 갱단 사망 | 길게 꺼지는 낮은 신음 + 쓰러짐 + 허리띠 쇠붙이 짤그락 |
| `Volt_Hit_01~03` | 볼트 피격 | 갱단보다 낮고 짧은 신음 + 가죽 코트 |
| `Volt_Death` | 볼트 사망 | 낮은 신음 + 쓰러짐 + **소총이 바닥에 떨어지는 쇠·나무 소리** |
| `Bullet_Ricochet_01~02` | 경고 사격 착탄 | 흙 튀는 소리 + 짧은 금속 튕김 |
| `Shell_Casing_01~02` | 탄피 낙하 | 작은 황동 "팅" 2~3번 튕김, 고역은 둔하게 |
| `Coin_Pickup_01~04` | 코인 획득 | 낮은 쇠·황동 동전 부딪힘(짧은 울림, 빨리 감쇠) + 가죽 주머니 |
| `Exp_Pickup_01~03` | EXP 획득 | 낮게 울리는 톱니 "딸깍-위잉" + 아주 옅은 증기 숨 |
| `AP_Pickup_01~02` | AP 획득 | 밸브 쉭 + 금속 딸깍 |
| `Level_Up` | 레벨 업 (있다면) | 낮은 시계탑 종 한 번(단3도 화음) + 태엽 감기는 소리 |

- 연속 획득: 코인·EXP를 빠르게 연달아 주우면 피치가 D 단조 음계(D–E–F–G–A)를 따라 한 칸씩 올라간다 (장조 아님). 0.6초 동안 안 주우면 처음으로.

### C.4 연결

- `MonsterProfile`에 `soundSet` (enum `Gang`, `Wildcat`, `Volt`) 추가. `Wildcat.asset` = Wildcat, `GangLieutenant.asset` = Volt, 기본값 Gang.
- `GameSoundService`에 `PlayMonsterHit(soundSet, position)`, `PlayMonsterDeath(soundSet, position)`, `PlayPickup(kind, position)` 추가. 거리 감쇠는 기존 몬스터 발소리 방식(`PlayMonsterFootstep`의 거리 이득)과 맞춘다.
- 훅 위치 (한 줄씩):
  - `MonsterFollowController.TakeDamage` → `PlayMonsterHit` (죽는 타격에서는 Hit 대신 Death만)
  - `MonsterFollowController.Die` → `PlayMonsterDeath` (기존 `PlayDeathLanding`은 유지)
  - `RewardPickup.Collect` → `PlayPickup`
  - 컷씬의 착탄·탄피는 A에서 직접 재생
- 플레이어 쪽 타격음 `Monster_Hit.ogg`는 그대로 둔다 (가해자 소리 + 피해자 목소리가 겹쳐야 타격감이 산다). 너무 시끄러우면 몬스터 쪽 볼륨을 줄인다.

---

## 1. 열린 질문 (CLI가 시작할 때 사용자에게 확인)

1. 볼트 대사 4줄(§A.3)을 이대로 쓸지
2. 쓰레기장에도 음악을 넣을지 (기본: 이번에는 Forest만)
3. 기존 `Assets/!Music/Forest_BGM.wav`는 어떤 파일인지, 앞으로 쓸 일이 있는지 (기본: 건드리지 않음)
4. 레벨 업 효과음이 지금 게임에 있는지, 있다면 교체할지

---

## 2. 하지 않을 것

- 예전에 보관해 둔 효과음·이전 합성 효과음 세트를 쓰지 않는다.
- 볼트의 전투 패턴(`MonsterRifleTactics`) 자체는 바꾸지 않는다. 컷씬 동안만 멈추고, 끝나면 켠다.
- 기지·시장 음악, 플레이어 발소리·공격음은 바꾸지 않는다.
- 픽셀 아트를 회전·비정수 스케일하지 않는다 (탄피 회전은 프레임 2~3장 또는 좌우 반전으로 표현).

---

## 3. 검증 체크리스트

- [ ] Unity 6000.3.23f1 컴파일 에러 0 (Editor.log)
- [ ] 새 게임 Forest: 처음에 볼트가 보이지 않는다. 갱단을 다 잡아도 살쾡이가 남아 있으면 컷씬이 안 나온다
- [ ] 갱단·살쾡이 전멸 → 1초 뒤 컷씬 ①~⑥이 순서대로, 대사·타이틀·밑줄 탄환 궤적까지 나온다
- [ ] 경고 사격은 이든에게 피해를 주지 않는다. 연출 중 조작이 잠기고, 끝나면 풀린다
- [ ] 슬로모션 뒤 `Time.timeScale`이 1로 돌아온다 (연출 도중 ESC 일시정지·사망·씬 이동 포함)
- [ ] 화면 아래 체력바 → 볼트 처치 → 보상 → 기존 독백·포털
- [ ] 볼트에게 죽으면 축약 등장으로 바로 재대결. 저장·이어하기 3가지 상황(§A.4)
- [ ] Forest 필드 음악이 나오고, 컷씬 ①에서 꺼지고, 볼트 전투 음악 → 처치 후 숲 음악으로 돌아온다. 루프 이음매에서 클릭이 없다
- [ ] 살쾡이·갱단·볼트 피격/사망음, 코인·EXP·AP 획득음이 각각 나온다. 같은 소리가 연속으로 반복되지 않는다
- [ ] 예전 보관 효과음 파일을 참조하는 곳이 없다
- [ ] 백업 경로와 수정한 팀원 파일 목록 보고

---

## 4. 마일스톤 (단계마다 멈추고 확인)

| 단계 | 내용 | 완료 기준 |
|---|---|---|
| M1 컷씬 | §A 전체 (연출 코드 이식, 숨긴 볼트, 대기 조건, 타임라인, 대사, 체력바, 재도전·저장) | 컴파일 0 에러, §3 컷씬 항목 통과. 소리는 기존 볼트 소리만으로 먼저 |
| **M2 소리 시안** | §B 곡 3개 + §C 효과음 전부 생성 → `Docs/ForestVoltEntrance/audio_review/`에 복사, 각 파일 길이·피크·RMS 표와 함께 | **사용자가 직접 들어 보고 승인** (승인 전 M3 금지). 피드백 받으면 다시 생성 |
| M3 소리 연결 | §B.3, §C.4 연결 + 컷씬에 새 소리(스팅·착탄·탄피) 적용 | §3 소리 항목 통과 |
