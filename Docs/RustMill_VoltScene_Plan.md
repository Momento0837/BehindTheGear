# 새 씬 '녹슨 제재소(RustMill)' — 부두목 볼트 전투를 Forest에서 옮기기 — CLI 구현 계획

> **Claude Code CLI가 그대로 따라 구현하기 위한 계획서다.**
> 기준: 브랜치 JungHO, `origin/JungHO` = `d76d9d3`. Unity **6000.3.23f1 고정**.
> 작성 시점에 Unity로 실행해 본 것은 없다. 위치·수치는 출발점이다.

---

## 0. 작업 규칙 (반드시 지킬 것)

- `AGENTS.md`, `CLAUDE.local.md`를 먼저 읽고 따른다.
  - 브랜치 변경, pull, merge, commit, push는 사용자가 요청할 때만 한다.
  - 기존 파일을 고치기 전에 백업한다 (`.superpowers/sdd/<날짜>-rustmill/backup/`).
  - 팀원 코드는 최소한으로 고치고, 고친 곳을 마지막 보고에 파일·줄 단위로 적는다.
  - 패키지는 바꾸지 않는다. Project Settings는 **Build Settings에 새 씬 추가만** 한다. 에디터를 두 개 띄우거나 Library를 지우지 않는다.
- 응답과 진행 보고는 한국어로 한다.
- **볼트 시스템 기능은 절대 바꾸지 않는다.** 볼트 AI·사격 패턴·등장 컷씬 연출·체력바·음악·효과음·재도전·저장 동작은 그대로 두고 **장소만 옮긴다.** 장소가 바뀌어서 꼭 필요한 부분(대사, 위치, 아레나 범위, 씬 이름 검사)만 고친다.
- 기존 씬·맵 파일은 이동하지 않는다 (코드에 `Assets/Scenes/Main/Forest.unity` 같은 경로가 박혀 있다). 새로 만드는 것만 새 폴더 구조로 만든다.
- **마일스톤마다 멈추고 사용자 확인을 받는다** (§7). 배경 아트는 사용자가 승인한 뒤에 씬에 넣는다.

---

## 1. 바뀌는 흐름

| 지금 | 바뀐 뒤 |
|---|---|
| Forest(챕터 1): 갱단·살쾡이 전멸 → 볼트 등장 컷씬 → 볼트 1:1 → 독백 → 포털 | Forest: 갱단·살쾡이 전멸 → **바로** 독백 → 포털 (볼트 없음). 살쾡이까지 기다리는 조건은 그대로 둔다 |
| — | 거주구역(#5 Neighborhood)에서 기지에 처음 들어가 **치료부스 시설을 마치고 나온 뒤**, 오른쪽으로 걸어가 새 포털에서 **W** → 새 씬 **녹슨 제재소** |
| — | 녹슨 제재소: 도착 → 조금 걸어 들어가면 **지금과 똑같은 볼트 등장 컷씬** → 1:1 전투 → 처치 → 짧은 독백 → 들어온 쪽 포털이 열려 거주구역으로 돌아감 |

- "치료부스에서 나온다"의 뜻: 기지(`HideOutSystemScene`)의 치료 시설(`TreatmentScene`) 첫 이용을 마치고 기지를 나가면(`HideOutScene.ExitHideOut` → 필드 복귀) 거주구역의 기지 입구(`HideOutEntrance`) 앞에 선다. 거기서 오른쪽으로 이동해 포털을 탄다. **이 해석이 맞는지 시작할 때 사용자에게 확인한다** (§6 질문 1).
- 새 포털은 첫 치료를 마친 뒤에만 나타난다. 조건은 `HideOutPlayerBridge.State`의 치료 관련 플래그(`baseFirstTreatmentComplete` / `baseTreatmentDialogueComplete`)를 읽어 정한다. 어느 플래그가 맞는지 기지 튜토리얼 코드(`HideOutScene.Tutorial.cs`)를 보고 고른다.
- 포털은 기존 포털과 **같은 기능**을 쓴다: `ScenePortal2D` + `Interactable2D`(W) + `PortalDeparture.Travel` / `PortalArrival` 연출 + `SceneFadeTransition.LoadScene`. 새 포털 시스템을 만들지 않는다.

---

## 2. 새 씬과 폴더 (가독성 있게)

### 2.1 이름

| 항목 | 값 |
|---|---|
| 씬 이름 | `RustMill` |
| 화면 지역 이름 (LocationHUD) | **녹슨 제재소** |
| 맵 번호 | `#6` (기존 #1 Forest, #2 Garbage, #3 Market, #4 Forest, #5 Neighborhood 다음) |
| 설정 | 거주구역 오른쪽 외곽, 물레방아가 멈춘 버려진 제재소. 붉은 완장 갱단의 아지트이자 볼트의 사격장 |

### 2.2 폴더 구조 (새로 만드는 것)

```
Assets/Scenes/RustMill/                      ← 이 씬의 모든 것 (씬·스크립트·설명)
  RustMill.unity                             씬 파일
  README.md                                  이 폴더가 무엇인지, 어디서 들어오고 어디로 나가는지, 관련 파일 목록
  Scripts/
    RustMillSceneFlow.cs                     도착·볼트 전투 진행·복귀 포털 (아래 §4)
    RustMillScene.cs                         씬 경로·이름·아레나 범위 같은 상수 한곳 모음 (다른 코드는 여기 상수를 씀)

Assets/!Map/#6_RustMill/                     ← 배경 도트 (팀의 맵 아트 규칙: Assets/!Map/#번호_이름/)
  #6_L1.png ~ #6_L5.png                      패럴랙스 레이어 5장 (576×108)
  #6_L2_Mask.png, #6_L3_Mask.png             (Forest처럼 조명 마스크가 필요하면)
  #6_RustMill.prefab                         레이어를 묶은 맵 프리팹 (#1_Forest.prefab 구조 그대로)

Assets/Resources/Dialogue/RustMill/          ← 대사 (Resources 로드 경로라 여기 있어야 함)
  rustmill_arrival.json
  rustmill_volt_reveal_1.json
  rustmill_volt_reveal_2.json
  rustmill_after_volt.json

Tools/MapArt/rustmill_layers.py              ← 배경 생성 스크립트 (Assets 밖, Unity가 컴파일하지 않음)
Docs/RustMill/review/                        ← 배경 검수 이미지
```

- **작업이 끝나면 위 목록을 실제로 만든 경로 그대로 사용자에게 보고한다** (어느 씬이 어느 폴더에 있는지). 기존 씬 위치도 함께 표로 적는다:
  - `Assets/Scenes/Main/` — Forest, Market(쓰레기장·마켓·거주구역 맵 포함), Main
  - `Assets/Scenes/Controls/` — 시작 화면(ControlSchemeSelect)
  - `Assets/Scenes/HideOutSystemScene/` — 기지, 그 안의 `TreatmentScene`, `ScareCrowScene`, `BedScene`
  - `Assets/Scenes/RustMill/` — **새 씬**

---

## 3. 배경 도트 — 디자이너 맵의 결 그대로

### 3.1 디자이너 맵 실측 (따라야 할 규칙)

| 맵 | 레이어 | 크기 | 색 |
|---|---|---|---|
| #1 Forest | Layer1~5 (+ L2·L3 Mask, Normal) | 각 576×108 | Layer1 `#171717` 1색, Layer3 `#6b6b6b` 1색, Layer5 `#c8c8c8`+`#ffffff` 2색 |
| #5 Neighborhood | BG, Far, Near, FG, Default | 각 576×108 | FG `#121212` 1색, Near `#5d5d5d`·`#696969` 2색, BG 회색 그라데이션 26색, Far 64색(반투명 안개) |
| #2 Garbage | L1~L5 | 각 576×108 | L1 회색 41색, L3 29색 |

**결의 핵심**
1. **흑백(회색조)만 쓴다.** 색은 씬의 2D 조명이 입힌다. 레이어 PNG에 채도 있는 색을 칠하지 않는다.
2. **레이어마다 회색 한두 가지의 평평한 실루엣.** 가까울수록 어둡고(`#121212`~`#1f1f1f`), 멀수록 밝다(`#5d`~`#6b` → 하늘 `#c8`~`#ff`). 하늘·먼 안개 레이어만 그라데이션이나 반투명을 허용한다.
3. **외곽선 없음.** 나뭇잎·풀은 픽셀이 들쭉날쭉한 덩어리 가장자리로, 건물·기계는 곧은 직선 덩어리로 표현한다.
4. 모든 레이어 576×108, PPU·필터·임포트 설정은 `#1_Layer*.png.meta`를 그대로 본뜬다.
5. 바닥 높이·화면 구도는 Forest와 같게 맞춘다 (캐릭터가 서는 지면 선 위치가 같아야 이질감이 없다).

### 3.2 녹슨 제재소 구성 (볼트와 어울리게)

| 레이어 | 내용 |
|---|---|
| L5 하늘 | 저녁 안개 낀 하늘(밝은 회색 2톤), 낮게 깔린 구름 띠 |
| L4 먼 배경 | 멀리 굴뚝 두세 개와 시계탑 실루엣, 숲 능선 (밝은 회색 1~2톤, 반투명 안개 허용) |
| L3 중경 | **멈춘 거대한 물레방아 바퀴**(살 하나 부러짐)와 제재소 건물, 지붕의 큰 톱니바퀴, 매달린 쇠사슬, 도르래 크레인 |
| L2 근경 | 통나무 더미, 나무 상자·술통, 갱단 깃발 장대(천은 회색 실루엣), 사격 연습용 깡통 표적 줄, 부서진 수레 |
| L1 전경 | 아주 어두운 단색: 기울어진 울타리 기둥, 잡초, 녹슨 톱날 조각 (화면 아래 가장자리만, 캐릭터를 가리지 않게) |

- 아레나(볼트 전투 구간)는 화면 가운데 넓은 평지. 장애물 실루엣이 전투 구간 지면을 가리지 않게 한다.
- 붉은색 강조가 필요하면 PNG에 칠하지 말고, 갱단 깃발 천만 별도 작은 스프라이트(갱단 완장 빨강 `#9e0000`)로 L2 위에 얹는다. 쓸지는 사용자 확인.
- 조명: Forest의 2D 조명 구성(전역광 + 포인트 라이트)을 복사해 시작하고, 저녁 주황·녹 색감으로 조정한다.

### 3.3 만들기·검사·검수

1. `Tools/MapArt/rustmill_layers.py`로 레이어 5장을 생성한다 (Python + Pillow, 도형과 픽셀 덩어리를 쌓아서).
2. 자동 검사: 레이어별 색 수(L1·L2·L3 각 3색 이하, L4·L5는 그라데이션 허용), 채도 0(R=G=B), 크기 576×108, 반투명은 L4·L5만.
3. `Docs/RustMill/review/`에 검수 이미지를 만든다.
   - `layers.png`: 레이어 5장을 따로, 4배 확대
   - `compare.png`: **Forest·Neighborhood 합성 화면과 RustMill 합성 화면을 위아래로 나란히** (같은 배율)
   - `with_characters.png`: RustMill 위에 이든과 볼트(Idle) 스프라이트를 실제 비율로 세운 화면
4. → 사용자 승인 전에는 씬에 넣지 않는다.

---

## 4. 구현

### 4.1 볼트를 Forest에서 빼기 (기능은 그대로)

- `StorySceneFlow.Volt.cs`, `StorySceneFlow.cs`의 Forest 쪽 볼트 호출(`PrepareForestVolt`, `RunVoltEncounter`, 복원용 `RestoreForestVolt`)을 Forest에서 더 이상 실행하지 않는다. `FinishForestCombat()` 앞의 볼트 등장 대기를 빼고, **갱단+살쾡이 전멸을 기다리는 조건만 남긴다**.
- `Assets/Monster/Cinematic/ForestVoltEncounter.cs` 등 연출·전투 코드는 **그대로 재사용**한다. Forest에 묶인 값만 매개변수로 바꾼다.
  - `ForestRange`(아레나 좌우 끝 -25.5~25.5) → `Context`로 받는 아레나 범위
  - 씬 이름 `"Forest"` 검사 → 호출하는 쪽이 넘긴 씬
  - 재도전 후 다시 불러올 씬 → RustMill
  - 클래스 이름은 이번에는 바꾸지 않는다 (참조가 많아 위험). 파일 맨 위 주석에 "지금은 RustMill에서 쓴다"를 적고, 이름 정리는 나중 작업으로 보고에 남긴다.
- 볼트를 복제하는 원본: 지금은 Forest 갱단(`voltTemplate`)을 복제한다. RustMill에는 갱단이 없으므로 **Forest의 `Monster_1`(GangB)을 그대로 복사한 숨긴 템플릿**을 RustMill 씬에 하나 두고(비활성, 저장·처치 판정 제외), 그것으로 `PrepareHidden`을 호출한다.
- 이미 Forest에 볼트 기록이 있는 예전 세이브: Forest 복원 때 볼트 관련 저장값은 무시한다. RustMill의 진행 상태는 새 저장 필드(§4.4)로 따로 관리한다.

### 4.2 RustMill 씬 구성

- Forest 씬을 참고해 같은 구성으로 만든다: 메인 카메라(`PlayerCameraFollow2D`), 2D 조명, 맵 프리팹 `#6_RustMill.prefab`, Ground 레이어 바닥 콜라이더, 플레이어 도착 지점, 대사창·LocationHUD 등 Forest가 씬에 두는 UI 오브젝트.
- 플레이어는 DDOL 플레이어가 그대로 넘어온다 (새로 만들지 않는다). Forest·Market과 같은 방식으로 붙는지 확인한다.
- 배치 (출발점, 씬에서 맞출 것):
  - 도착 지점: 왼쪽 끝 + 2유닛, 들어온 쪽 **복귀 포털**이 바로 뒤(왼쪽)에 있다 (처음에는 비활성)
  - 볼트 등장 트리거: 도착 지점에서 오른쪽 6유닛
  - 볼트가 숲(어둠)에서 걸어 나오는 쪽: 오른쪽 끝 제재소 건물 그늘
  - 아레나 범위: 컷씬 시작 시점의 화면 기준 좌우 ±12유닛, 맵 범위 안으로 잘라서

### 4.3 RustMillSceneFlow (진행)

1. **도착**: `PortalArrival` 연출로 등장. 위치 표시 "녹슨 제재소". 짧은 혼잣말 `rustmill_arrival.json`.
2. 오른쪽으로 걸어 트리거에 닿으면 **지금 Forest에서 쓰는 볼트 등장 컷씬 그대로** (경고 사격, 실루엣, 슬로모션 장전, 이름 카드, 전투 음악, 아래 체력바).
3. 처치 → 보상(Elite) → `rustmill_after_volt.json` → 복귀 포털 활성화 + 기존 포털 안내 표시.
4. 복귀 포털 W → 거주구역, 새 포털 옆에 도착.
5. 볼트에게 죽으면: 기존 재도전 규칙 그대로 → RustMill을 다시 불러 축약 등장. (`PlayerDeathRestart`가 지금 `"Forest"`를 다시 부르는 부분에 RustMill 분기 추가)
6. 다시 방문(처치 후): 볼트 없음, 복귀 포털 바로 활성.

### 4.4 저장·다른 시스템 연결 (씬 이름 검사에 RustMill 추가)

`"Forest"` / `"Market"` / 경로가 박혀 있는 곳마다 RustMill을 추가한다. 상수는 `RustMillScene.cs` 한곳에서 가져다 쓴다.

| 파일 | 할 일 |
|---|---|
| `FieldReturnState.cs` `Validate()` | 허용 씬 경로에 RustMill 추가 (기지에 갔다 돌아오기·저장 복귀가 되게) |
| `FieldReturnState.cs` `StoryFieldState` | `rustMillVoltEngaged`, `rustMillVoltDefeated` 추가 (예전 세이브는 false로 로드) |
| `StorySceneFlow.cs` `Attach` | **StorySceneFlow는 RustMill에 붙이지 않는다** (Forest·Market 전용 흐름이 너무 많다). RustMill은 `RustMillSceneFlow`가 맡는다 |
| `StorySceneFlow.Persistence.cs` | 필드 저장 캡처·복원이 RustMill에서도 되도록, RustMillSceneFlow가 같은 저장 형식(`FieldReturnState`)으로 자기 상태를 기록·복원 |
| `RoomDropCache.cs` | `SceneRoom`/`RoomAt`에 RustMill (떨어진 아이템 유지) |
| `SceneFadeTransition.cs` 191행 | 드롭 저장 대상 씬에 RustMill |
| `GameSoundService.cs` / `GameSoundLibrary.cs` | `GameSoundMap`에 `RustMill` 추가. 평소에는 Forest 숲 음악(`forestBgm`)을 임시로 쓰고, 볼트 전투 음악은 기존 그대로 |
| `WorldMotionEffectsFeature.cs` 57행 | 화면 효과 적용 씬에 RustMill |
| `PlayerDeathRestart.cs` 105행 | RustMill에서 죽으면 RustMill로 |
| `SaveGameSession` / `HideOutScene.ExitHideOutNow` | RustMill에서 기지로 갔다 나오면 RustMill로 돌아오는지 확인 (`fieldReturn` 경로) |
| `LocationHUD` | 지역 이름 "녹슨 제재소" |
| 거주구역 (`StorySceneFlow.LaterChapter.cs`, `#5_Neighborhood`) | 기지 입구 오른쪽에 새 포털 (Market 씬 안). 맵 범위가 입구에서 끝나면 오른쪽으로 걸어갈 여유를 범위 안에서 확보. 첫 치료 전에는 숨김 |
| `ProjectSettings/EditorBuildSettings.asset` | RustMill 씬 추가 |
| 개발용 단축키 | 기존 볼트 컷씬 단축키(`DevPlayVoltCutscene`)가 RustMill에서 동작하게. "RustMill로 바로 이동" 단축키 하나 추가 (에디터 전용) |

### 4.5 대사 (장소가 바뀐 만큼 고칠 것 — 초안, 사용자 확인)

- `rustmill_arrival.json` (Ethan, 의아): "……물레방아가 멈춰 있군. 사람 냄새가 나."
- `rustmill_volt_reveal_1.json`: ??? "거기까지." / ??? "숲에서 내 애들을 눕힌 게 너였군, 꼬마." / Ethan(짜증) "……누구냐."
- `rustmill_volt_reveal_2.json`: 볼트 "여기까지 찾아온 값, 제대로 치르고 가야지."
- `rustmill_after_volt.json` (Ethan, 곤란): "붉은 완장… 이 녀석이 두목은 아닌 것 같은데." / "일단 돌아가자."
- 기존 `Forest/forest_volt_reveal_*.json`은 지우지 않는다. 더 이상 쓰이지 않으면 보고에 적는다.

---

## 5. 하지 않을 것

- 볼트의 AI·사격·막기·추격, 등장 컷씬 타임라인, 음악·효과음, 체력바를 바꾸지 않는다.
- Forest·Market·기지 씬 파일을 이동하거나 이름을 바꾸지 않는다.
- 배경 레이어에 색을 칠하지 않는다 (흑백 + 조명).

---

## 6. 열린 질문 (CLI가 시작할 때 사용자에게 확인)

1. "치료부스에서 나와 오른쪽으로 가서 W" = 기지에서 첫 치료를 마치고 거주구역으로 나온 뒤, 기지 입구 오른쪽 포털이 맞는지
2. 씬 이름 `RustMill`, 지역 이름 "녹슨 제재소"로 갈지
3. 대사 초안(§4.5)을 이대로 쓸지
4. 처치 후: 들어온 포털로 거주구역 복귀(기본)인지, 오른쪽으로 다음 지역이 이어질 예정인지
5. 갱단 깃발만 붉은색으로 얹을지 (기본: 흑백만)

---

## 7. 마일스톤 (단계마다 멈추고 확인)

| 단계 | 내용 | 완료 기준 |
|---|---|---|
| **M1 배경** | §3 레이어 5장 생성 → 자동 검사 → `Docs/RustMill/review/` | **사용자 승인** (승인 전 M2 금지) |
| M2 씬·폴더 | §2 폴더 구조, RustMill 씬, 맵 프리팹·조명·바닥, Build Settings, 위치 표시 | 개발 단축키로 RustMill에 들어가 걸어 다닐 수 있다 |
| M3 이동 | Forest에서 볼트 제거, 거주구역 새 포털, RustMill 도착·복귀 포털 | Forest는 볼트 없이 끝나고, 첫 치료 후 거주구역 → RustMill → 거주구역 왕복 |
| M4 볼트 | 볼트 전투를 RustMill에서 그대로 실행, 대사, 재도전·저장·기지 왕복 | §8 전체 통과 |

---

## 8. 검증 체크리스트

- [ ] 컴파일 에러 0 (Editor.log)
- [ ] 배경: 흑백·레이어당 1~2색 규칙 통과, 사용자 승인
- [ ] 새 게임 Forest: 갱단·살쾡이 전멸 → 볼트 없이 바로 독백 → 포털 (이후 챕터 흐름 변화 없음)
- [ ] 첫 치료 전에는 거주구역 새 포털이 보이지 않는다. 치료 후 기지를 나와 오른쪽으로 가면 포털이 있고 W로 이동
- [ ] RustMill 도착 연출 → 걸어 들어가면 볼트 등장 컷씬이 Forest 때와 똑같이 나온다
- [ ] 볼트 전투·음악·체력바·보상이 그대로
- [ ] 볼트에게 죽으면 RustMill에서 축약 등장으로 재대결
- [ ] 처치 후 복귀 포털 → 거주구역. 다시 가면 볼트 없음
- [ ] RustMill에서 저장·이어하기, 기지 갔다 돌아오기(볼트 전/전투 중/처치 후 3가지)
- [ ] 보고에 **새로 만든 폴더·파일 경로 전체**와 기존 씬 위치 표, 백업 경로, 수정한 팀원 파일 목록
