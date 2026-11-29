# 중간 몹 구현 계획 — 갱단 부두목 '볼트' (가칭)

> **Claude Code CLI가 그대로 따라 구현하기 위한 계획서다.**
> 기준: 브랜치 JungHO, `origin/JungHO` = `6e1f9b7` (Forest 보스 골리앗 구현 이후). Unity **6000.3.23f1 고정**.
> 승인된 디자인 초안: `Docs/GangLieutenantArt/` (미리보기 캔버스: https://claude.ai/artifact/8X1H92qCVFxsjAdSWtHrka)
> 작성 시점에 Unity로 실행해 본 것은 없다. 수치는 출발점이고, 플레이하며 조정한다.

---

## 0. 작업 규칙 (반드시 지킬 것)

- `AGENTS.md`, `CLAUDE.local.md`를 먼저 읽고 따른다.
  - 브랜치 변경, pull, merge, commit, push는 사용자가 요청할 때만 한다.
  - 기존 파일을 고치기 전에 백업한다 (`.superpowers/sdd/<날짜>-lieutenant/backup/`).
  - 팀원 코드는 최소한으로 고치고, 고친 곳을 마지막 보고에 파일·줄 단위로 적는다.
  - 패키지와 Project Settings는 바꾸지 않는다. 에디터를 두 개 띄우거나 Library를 지우지 않는다.
- 응답과 진행 보고는 한국어로 한다.
- **마일스톤마다 멈추고 사용자 확인을 받는다** (§7). M1 아트 승인 전에는 코드 작업을 하지 않는다.

---

## 1. 컨셉 (승인됨)

| 항목 | 내용 |
|---|---|
| 이름 | 갱단 부두목 '볼트' (가칭, 볼트액션 소총에서 따옴) |
| 역할 | 붉은 완장 갱단의 실질적인 두목. 멀리서 소총으로 노리고, 붙으면 단검을 꺼낸다 |
| 등급 | `MonsterRank.Elite` (중간 몹). 보상은 `RewardTable`의 Elite 줄 그대로 |
| 외형 | 갱단 체형 그대로 + 붉은 머리띠(뒤로 매듭 꼬리), 소매 없는 긴 가죽 코트, 황동 탄띠, 붉은 허리띠, 등에 멘 볼트액션 소총, 허리춤 단검. 다리 3px 길어 갱단보다 살짝 큼 |
| 체력바 | 24×2픽셀 (갱단 12×1의 두 배 길이·두께) + 앞쪽 황동 계급 표시(마름모 5px) |

---

## 2. 아트 — 디자이너 도트 결 유지 (가장 중요)

### 2.1 원칙

**새로 그리지 않는다.** 디자이너가 찍은 GangB 프레임을 그대로 바탕으로 깔고, 그 위에 장비만 덧그린다. 이 방식이라 체형·피부·바지·명암이 디자이너 손맛 그대로다.

- 외곽선 없음. 재질당 밝은 면 + 그림자 2톤. 얼굴 없음. 반투명·안티에일리어싱 없음.
- 새 색은 가죽(`#533b2d` / `#3c291e`, 이든 머리색), 황동(`#b0893f` / `#8a6a2e`), 철(`#5c5854` / `#2f2d2c` / `#21201f`), 총구 화염(`#f5f0ed` `#cbc4c7` `#f0c27a` `#d0632a`)뿐.
- 강조색은 갱단 완장 빨강 `#9e0000` + 그림자 `#760000` 하나.
- `BlackMarker_*.png`는 62색으로 손도트 결이 아니다. 참고하지 않는다.

### 2.2 승인된 시안과 도구 (`Docs/GangLieutenantArt/`)

| 파일 | 내용 |
|---|---|
| `lieutenant_base.py` | GangB 시트에서 프레임을 읽어 다리 +3px 늘린 픽셀 맵으로 만든다. `F(frame, sheet)` 클래스, 팔레트 `C` |
| `lieutenant_frames.py` | 승인된 덧그림: `coat()`, `gear()`, `slung_rifle()`, `idle()`, `aim()`, `stab()`. `python lieutenant_frames.py <출력폴더>` |
| `approved_frames_1x.png` / `_6x.png` | 승인된 5프레임 (대기 2, 조준, 발사, 단검) — 결과 비교 기준 |
| `preview_scene.png`, `preview_hpbars.png`, `preview_anim.gif` | 크기·체력바·움직임 미리보기 |

- 프레임 크기 **72×56**. GangB 48×48 프레임이 (12, 8)에 놓인다 (소총·총구 여유 공간).
- 좌표는 GangB 프레임 기준(다리 늘린 뒤). 머리 x17–26 / y0–10, 몸통 x20–36, 뒤팔(완장) x32–37, 앞팔 x18–21 / y14–22, 허리띠 y19–21, 반바지 y22–35, 다리 y36–45.
- 원본처럼 **왼쪽을 보고 있다** (오른쪽 이동 시 flipX, 기존 몬스터와 동일).

### 2.3 만들 프레임

`Tools/GangLieutenantArt/` 아래로 스크립트를 옮겨 확장하고(Assets 밖), 시트를 `Assets/!Animation/GangLieutenant/SpriteSheet/`에 생성한다.

| 상태 | 프레임 | 바탕 | 비고 |
|---|---|---|---|
| Idle | 3 | GangB_Idle 0–2 | 승인된 `idle()`. 머리띠 꼬리·코트 끝이 프레임마다 1px 흔들림 |
| Walk | 2 | GangB_Walk 0–1 | 코트 뒷자락이 걸음 반대로 1px 펄럭임 |
| Attack (단검) | 3 | GangB_Attack 0–2 | 원본 팔 휘두름을 단검 찌르기로. 승인된 `stab()`의 칼날 모양 재사용. 칼집은 비움 |
| Aim | 1 | Idle 0 | 승인된 `aim()` |
| Fire | 2 | Aim | 1: 승인된 총구 화염 / 2: 반동 (몸 1px 뒤로, 연기 2px) |
| Reload | 2 | Aim | 뒤팔이 노리쇠(`B` 픽셀 위치)를 당겼다 미는 2장 |
| Damaged | 원본 수와 같게 | GangB_Damaged | 장비 덧그림 |
| Dead | 원본 수와 같게 | GangB_Dead | 누운 자세라 좌표가 다르다. 머리띠·코트·소총을 손으로 다시 배치하고, 소총은 몸 옆 바닥에 떨어진 모양 |

- 원본 프레임마다 몸 위치가 다를 수 있다. **덧그림 좌표를 프레임별로 확인**하고(바탕 맵을 문자로 출력해 비교), 어긋나면 프레임별 오프셋을 둔다.
- 각 시트 임포트 설정은 `GangB_Idle.png.meta`를 본뜬다.
  - PPU 11, Point, 압축 없음, 72×56 그리드 슬라이스
  - **pivot (0.5, 0.48554)**: GangB pivot (0.5, 0.56645833)을 72×56 프레임으로 옮긴 값. 발 위치가 갱단과 같다
  - 새 GUID는 무작위로 만들고 충돌을 검사한다

### 2.4 결 자동 검사 (`Tools/GangLieutenantArt/style_lint.py`)

- 알파가 0/255 이외인 픽셀 0개
- 모든 색이 GangB 원본 색 + §2.1 새 색에 포함
- 바탕 GangB 픽셀 중 장비로 덮이지 않은 부분이 원본과 픽셀 단위로 같음 (몸을 다시 그리지 않았는지)
- 고립 픽셀(같은 색 4방향 이웃 없음) 3% 이하

### 2.5 검수 이미지 (`Docs/GangLieutenantArt/review/`)

- `frames.png`: 모든 상태의 모든 프레임, 회색 배경, 6배 확대, 상태 이름 표시
- `lineup.png`: Forest 배경(`Assets/!Map/#1_Forest/#1_Layer5..1.png`를 5→1 순서로 겹침) 위에 이든, 부두목, 갱단, 체력바를 5배 확대
- 걷기·조준·발사·장전 흐름을 보여 주는 GIF 하나
- → 사용자 승인 (M1 게이트)

---

## 3. 게임 동작

### 3.1 구조 — 기존 몬스터 시스템 위에 얹는다

부두목은 **`MonsterFollowController` 그대로**다. 그래야 다음 기능이 전부 그대로 동작한다.
- 근접·수류탄·단검·충격파 피격
- 데미지 숫자, 보상 드롭, 퀘스트 기록, 필드 저장(`CaptureFieldState`)
- 체력바 도구, 사망 처리

원거리 사격만 **새 컴포넌트 `MonsterRifleTactics`**가 맡고, `MonsterFollowController`에는 끼워 넣을 자리만 만든다.

| 파일 | 할 일 |
|---|---|
| `Assets/Monster/Scen/MonsterRifleTactics.cs` (신규) | 조준 → 발사 → 장전 → 거리 유지 상태 머신. `bool Tick(MonsterFollowController owner)`가 true면 이번 프레임 행동을 맡았다는 뜻 |
| `Assets/Monster/Scen/MonsterBullet.cs` (신규) | 일직선 탄. 런타임 생성 3×1 픽셀 스프라이트(`#f5f0ed`, 꼬리 `#cbc4c7`), Ground에 닿거나 화면 밖이면 사라짐, 플레이어에 닿으면 `PlayerHealth.TakeDamage(attackPower)` |
| `MonsterFollowController.cs` (최소 수정) | 추격 분기의 `if (TryLunge()) return;` 바로 다음에 `if (rifle != null && rifle.Tick(this)) return;` 한 줄 + `rifle = GetComponent<MonsterRifleTactics>()` 캐시. 전술이 쓰도록 `PlayAnimation`, `Face`, `Stop`, 현재 플레이어, 행동 중 여부를 internal로 열거나 작은 공개 메서드로 감싼다. 피격·사망 시 `rifle?.Cancel()` |
| `MonsterProfile.cs` | `healthBarWidthPixels`(기본 12), `healthBarHeightPixels`(기본 1), `healthBarRankMark`(기본 false) 추가. `ApplyProfile`이 `MonsterHealthBar`에 전달 |
| `MonsterHealthBar.cs` | 너비·높이·계급 표시를 외부에서 설정하는 `Configure(width, height, rankMark)` 추가. 계급 표시는 바 왼쪽 1px 띄우고 황동 마름모 5px (`#b0893f`) |
| `Assets/Resources/Monsters/GangLieutenant.asset` (신규) | §3.3 수치 |
| `Assets/!Animation/GangLieutenant/GangLieutenant.controller` (신규) | **오버라이드 컨트롤러로는 안 된다** — Aim/Fire/Reload 상태가 GangB.controller에 없다. GangB.controller 구조를 본떠 Idle/Walk/Attack/Damaged/Dead/Aim/Fire/Reload 8상태 컨트롤러를 새로 만든다. 상태 이름은 정확히 이대로 (`PlayAnimation`이 이름으로 재생, `ClipLength`가 클립 이름으로 길이를 찾음) |
| 애니메이션 클립 | 60fps. Attack은 단검이 앞으로 뻗는 프레임 시각에 `ApplyAttackHit` 이벤트 (GangB Attack.anim과 같은 방식). Fire 클립 1프레임째에 `FireRifle` 이벤트 (`MonsterRifleTactics`가 받음) |

### 3.2 행동 (출발점 수치)

| 상황 | 행동 |
|---|---|
| 플레이어가 인식 범위 밖 | 기존 순찰/대기 그대로 |
| 거리 < 2.2 유닛 | **단검**: 기존 근접 `Attack()` 흐름 (Attack 클립 = 찌르기). 찌른 뒤 0.25초 동안 1.2유닛 뒷걸음 |
| 2.2 ≤ 거리 < 4.5 | **거리 벌리기**: 플레이어 반대쪽으로 걷기 속도의 0.8배로 뒷걸음 (얼굴은 플레이어 쪽). 맵 끝·낭떠러지(앞이 비어 있음)면 멈추고 조준 |
| 4.5 ≤ 거리 ≤ 11, 시야 확보 | **조준 사격** |
| 그 외 | 플레이어 쪽으로 접근 (기존 추격) |

**조준 사격 흐름**
1. **조준 1.0초**: Aim 상태로 멈추고 플레이어를 바라본다. 총구에서 바닥과 평행하게 점선 조준선(1px, `#9e0000`, 2px 간격)이 뻗고, 0.25초 간격으로 깜빡인다. 마지막 0.2초는 깜빡임이 빨라지고 총구가 하얗게 번쩍인다 (발사 신호).
   - 조준 방향은 조준 시작 순간 고정한다. 높이는 총구 높이 그대로(수평)다. 그래서 점프로 넘거나 대시로 피할 수 있다.
2. **발사**: Fire 클립 + `FireRifle` 이벤트 → `MonsterBullet` 생성. 속도 16유닛/초, 판정 0.4×0.2. 총성 효과음. 카메라 흔들림 같은 화면 효과는 넣지 않는다 (중간 몹이라 과하지 않게).
3. **장전 1.2초**: Reload 클립. **이때는 방어하지 않는 빈틈**이라 플레이어가 파고들 기회다. 장전 중 맞으면 장전이 0.3초 더 걸린다(경직).
4. 다음 조준까지 쿨다운 1.5초 (그동안은 거리 유지·단검만).

- 은신 중(`PlayerSkills.IsHiddenFromMonsters`)이거나 시야가 막히면(`IsSightBlocked`) 조준하지 않는다. 조준 중에 은신하면 조준을 취소한다.
- 피격 시 기존 Damaged 반응은 그대로 두되, **조준 중 피격은 조준을 끊지 않는다** (부두목다운 버팀). 단 체력 50% 이하로 처음 떨어질 때 한 번은 끊기고 0.6초 비틀거린다.

### 3.3 수치 (`GangLieutenant.asset`)

| 항목 | 값 | 근거 |
|---|---|---|
| rank | Elite | 보상 Elite 줄 |
| maxHealth | 플레이어 기본 공격력 × 8 | 갱단은 `ConfigureOpeningHealth`로 ×2. 부두목은 4배. 같은 방식(`ConfigureOpeningHealth` 오버로드 또는 배율 필드)으로 스토리 진입 시 설정 |
| 단검 attackPower | 13 | 플레이어 방어 11 → 피해 2 |
| 총알 attackPower | 14 | 피해 3 (플레이어 최대 HP 10). 피할 수 있으니 아프게 |
| moveSpeed | 4.2 | 갱단보다 느리고 신중하게 |
| attackRecovery | .8 | |
| lunge | false | |
| keepSpacing | true, spacing 1.6 | 갱단과 엉키지 않게 |
| visualScale | 1 | **비정수 스케일 금지** (픽셀 격자가 깨짐) |
| showHealthBar | true, 24×2, 계급 표시 on | |
| sortingOrder | 갱단과 같거나 1 낮게 (살쾡이 > 갱단 ≥ 부두목) | |
| bodySize / attackRange | 갱단 값을 시작점으로, 72×56 프레임에 맞게 Gizmo로 확인 | |

### 3.4 등장 위치

- **Forest 갱단 무리 뒤쪽(플레이어에게서 먼 쪽)에 1명**. 스토리 몬스터로 취급해, 보스 등장 조건("모두 처치")에 포함된다.
- `StorySceneFlow`가 Forest에서 GangB를 복제해 배치하는 지점(`StorySceneFlow.cs` 192행 부근, `monsters = InScene<MonsterFollowController>()` 이후)에 부두목 1명 추가. GangB 복제본에 `ApplyProfile(GangLieutenant)` + `MonsterRifleTactics` 추가하는 방식이 가장 간단하다 (살쾡이 스포너와 같은 패턴: 비활성 부모 아래에서 복제 → ApplyProfile → 활성화).
- 컷씬 전에 미리 배치하고 AI는 꺼 두었다가 갱단과 같은 순간에 켠다 (살쾡이 때 겪은 "갑자기 뿅" 문제 방지).
- 필드 저장(`CaptureFieldState`/복원)에 부두목이 같이 저장·복원되는지 확인한다. 복원할 때 프로필·전술 컴포넌트가 다시 붙어야 한다.
- 개발용 단축키: 기존 `DevelopmentSceneShortcuts` 방식에 맞춰 "플레이어 앞 8유닛에 부두목 소환" 키 하나 (에디터 전용, `MarkDevelopmentSpawn`으로 보상·저장 제외).

### 3.5 소리

- 기존 효과음 구조(`GameSoundService` / `GameSfx`, `Assets/Resources/Audio/SFX/`)를 먼저 확인해 그 방식으로 넣는다.
- 필요한 소리: 조준(금속 딸깍), 총성, 노리쇠 장전(철컥 2번), 단검 찌르기(갱단 공격음 재사용 가능), 총알 착탄(땅).
- 파일이 없으면 합성 임시음을 만들고 "임시"라고 보고한다.

---

## 4. 열린 질문 (CLI가 시작할 때 사용자에게 확인)

1. 이름을 '볼트'로 갈지, 다른 이름이 있는지
2. 등장 위치: Forest 갱단 무리 뒤 1명(기본)인지, Market이나 다른 곳인지
3. 총알 피해 3이 너무 아픈지 (최대 HP 10 기준)
4. 처치 시 소총을 아이템으로 떨어뜨릴지 (지금은 Elite 보상만)

---

## 5. 하지 않을 것

- 보스(골리앗) 코드와 연출은 건드리지 않는다. 부두목이 "모두 처치" 조건에 들어가는지만 확인한다.
- 일반 갱단·살쾡이 동작을 바꾸지 않는다. `MonsterFollowController` 수정은 전술 훅·체력바 전달만.
- 픽셀 아트를 회전·비정수 스케일하지 않는다.

---

## 6. 검증 체크리스트

- [ ] Unity 6000.3.23f1 컴파일 에러 0 (Editor.log 확인)
- [ ] `style_lint.py` 통과, `review/`를 사용자가 승인
- [ ] Forest 새 게임: 부두목이 컷씬 전부터 갱단 뒤에 서 있고, 갱단과 같은 때 움직인다
- [ ] 체력바가 갱단의 두 배 길이·두께, 계급 표시 보임
- [ ] 4.5 유닛 이상: 조준선 1초 → 발사. 점프로 넘거나 대시로 피할 수 있다
- [ ] 장전 1.2초 동안 파고들어 때릴 수 있다
- [ ] 가까이 붙으면 뒷걸음, 2.2 유닛 안이면 단검
- [ ] 은신 중에는 조준하지 않는다. 시야가 막히면 쏘지 않는다
- [ ] 근접·수류탄·단검·충격파 모두 들어가고, 데미지 숫자가 뜬다
- [ ] 처치 시 Elite 보상, 퀘스트 기록. 갱단·살쾡이·부두목 모두 처치 후 보스 등장
- [ ] 필드 저장 후 복원: 부두목 위치·체력, 사격 동작 유지
- [ ] 일반 갱단·살쾡이 동작 변화 없음
- [ ] 백업 경로와 수정한 팀원 파일 목록 보고

---

## 7. 마일스톤 (단계마다 멈추고 확인)

| 단계 | 내용 | 완료 기준 |
|---|---|---|
| **M1 아트** | §2.3 전체 프레임 생성 → lint 통과 → `review/` 생성 | **사용자 승인** (승인 전 M2 금지) |
| M2 임포트·컨트롤러 | 시트 임포트, 8상태 컨트롤러, 클립·이벤트, 프로필 에셋, 체력바 확장 | 개발 단축키로 소환하면 대기·걷기·단검·피격·사망이 보이고 체력바가 24×2 |
| M3 사격 | `MonsterRifleTactics`, `MonsterBullet`, 조준선, 장전 빈틈, 거리 유지 | §6 사격 항목 통과 |
| M4 배치·연결 | Forest 배치, 스토리 처치 조건, 필드 저장/복원, 효과음 | §6 전체 통과 |

---

## 8. 결정 사항 (2026-11-29, 사용자 확인)

| 질문 | 결정 |
|---|---|
| 이름 | '볼트' 확정 (표시: 갱단 부두목 볼트) |
| 등장 위치 | Forest 갱단 무리 뒤 1명 (기본안) |
| 총알 피해 | 3 유지 (공격력 14) |
| 처치 보상 | Elite 보상만 (소총 드롭 없음) |

### 8.1 추가 요구: 타겟팅 저격 (케이틀린 궁 느낌)

- 거리별 무기: 가까우면 단검(§3.2 그대로), 멀면 볼트액션 수평 사격(§3.2 그대로).
- **별도 필살기 '저격'** (쿨다운 약 9초, 원거리일 때만): 플레이어 위에 픽셀 조준점(완장 빨강 `#9e0000`)이 뜨고
  총구→조준점 점선이 이어진다. 조준점은 약 1.5초 동안 플레이어를 **따라가다가**, 발사 **0.3초 전에 그 자리에 고정**되고
  조여들며 하얗게 번쩍인다. 고정된 지점을 향해 대각선으로 발사 → 그 0.3초 동안 움직이면 피할 수 있다.
- 탄도: 총구→고정 지점 방향 직선(점프 중이면 위로도 겨눔). 피해 4 (공격력 15).
- 은신·시야 차단 규칙은 §3.2와 같다. 조준점·레이저는 런타임 생성 스프라이트(추가 시트 없음), 몸 동작은 Aim/Fire/Reload 재사용.
- 수치(추적 1.5초 / 고정 0.3초 / 쿨 9초 / 피해 15)는 `MonsterRifleTactics` Inspector에서 조정.

### 8.2 M1 아트 진행 메모

- 생성기: `Tools/GangLieutenantArt/lieutenant_sheets.py` (승인 덧그림을 Idle 0 좌표로 두고, 프레임마다 머리·어깨·허리띠 위치를 재서 옮겨 붙임).
  M1에서는 시트를 `Tools/GangLieutenantArt/out/`에만 만든다. `Assets/`로 옮기고 meta를 만드는 것은 M2.
- Attack: 디자이너 원본 팔(뒤로 젖힘 → 앞으로 내리침)은 그대로 두고 주먹에 칼날만 쥐어 줌. 칼날 모양은 승인된 `stab()`.
- style_lint 고립 픽셀 기준: 원안 3%는 승인 시안 Idle 0 자체가 4.8%라 통과 불가 → '승인 시안 비율 + 0.5%p'로 운영 (사용자 확인 필요).

### 8.3 디자인 다듬기 (2026-11-29, 사용자 요청)

- 소총: 현대식 저격총이 아니라 **스코프 달린 옛 볼트액션**(긴 나무 총대 + 총열 밴드, 가늠쇠, 짧은 스코프, 가죽 멜빵). 총구는 GangB 좌표 (-6, 9).
- 단검 → **사시미 칼**(야나기바): 칼날 14px, 끝이 비스듬히 뾰족, 어두운 고리 + 긴 나무 손잡이, 허리에 긴 칼집.
- 저격 연출은 점선이 아니라 전용 스프라이트로 한다 (`Tools/GangLieutenantArt/lieutenant_fx.py`):
  - `GangLieutenant_Reticle.png` 21×21 × 5프레임: 0·1 추적(끊긴 고리가 번갈아 돎) / 2 조여듦 / 3 흰 고리 번쩍 / 4 발사 직전. 고정 0.3초 동안 2→3→4.
  - `GangLieutenant_Glint.png` 7×7 × 2: 고정 순간 스코프 렌즈 반짝임. `GangLieutenant_Impact.png` 9×9 × 3: 착탄 불꽃.
  - 레이저: 총구→조준경을 픽셀 직선으로. 추적 = 어두운 빨강 선 위로 밝은 대시가 목표 쪽으로 흐름, 고정 = 밝은 빨강 + 흰 구슬, 마지막 0.1초 = 흰색. 예광탄은 총구 화염 색.
  - 미리보기: `Docs/GangLieutenantArt/review/snipe.gif`, `snipe_steps.png`.

### 8.4 M2 진행 메모 (2026-11-29)

- 시트: `Tools/GangLieutenantArt/lieutenant_import.py` → `Assets/!Animation/GangLieutenant/SpriteSheet/` (GUID·스프라이트 ID는 이름에서 뽑은 고정값).
- 클립 8개·컨트롤러·프로필: 메뉴 `Tools/Monster/Build Gang Lieutenant Assets` (`Assets/Editor/GangLieutenantAssetBuilder.cs`, 다시 실행해도 안전). 클립 타이밍은 GangB 클립과 같다.
- 프로필 필드 추가: `playerHitsToKill`(0 = maxHealth 사용, 부두목 8), `healthBarWidthPixels`/`healthBarHeightPixels`(0 = 체력바 자체 설정 유지), `healthBarRankMark`.
  계획서의 "기본 12 / 1" 대신 0 = 유지로 둔 이유: 씬의 갱단 체력바 Inspector 값을 프로필이 덮어쓰지 않게 하려고.
- 소환: `GangLieutenantSpawner.Spawn(source, position, player, development)` — 살쾡이와 같은 방식(씬의 갱단을 비활성 부모 아래 복제 → ApplyProfile). 개발 키 **F3** (`Assets/Editor/GangLieutenantDevShortcut.cs`).
- 갱단은 씬에서 이미 0.9 스케일이라 부두목도 0.9다(visualScale 1 = 갱단과 같은 픽셀 밀도).
- 단검 사거리: attackRangeSize 4.9 → 0.9 스케일에서 ±2.2 유닛.

### 8.5 M3 진행 메모 (2026-11-29)

- 코드: `MonsterRifleTactics`(상태 머신), `MonsterBullet`(탄), `MonsterPixelLine`(조준선·레이저·예광탄을 11px 격자에 픽셀로 그림, 회전 없음),
  `MonsterFxPlayer`(착탄 불꽃), `MonsterRifleProfile`(수치) → `Assets/Resources/Monsters/GangLieutenantRifle.asset` 에서 조정.
- 저격 이펙트 시트: `Assets/Resources/Monsters/GangLieutenantFx/` (조준경·반짝임·착탄, lieutenant_import.py 가 생성).
- `MonsterFollowController` 훅: `rifle.Tick()`을 **8유닛 추격 판정 앞**에 둔다(계획서는 TryLunge 뒤였지만 그 자리는 8유닛 밖이면 오지 않아 11유닛 사격이 안 됨).
  그 밖에 은신·충격파·사망 시 `Cancel()`, 피격 시 `AbsorbHit()`(조준 중 경직 없음 / 장전 +0.3초 / 체력 절반 첫 도달만 휘청임), 단검 직후 0.25초 뒷걸음용 `LastAttackEndTime`.
- **계획과 달라진 점 (플레이 확인 결과)**
  - 일반 사격: 총구가 부두목 가슴 높이라 수평으로 쏘면 키 작은 이든 머리 위로 지나감 → **조준 시작 순간 플레이어 몸 중앙을 향해 방향 고정**(이후 안 따라감, 움직이거나 점프하면 피함).
  - 저격: 고정 지점을 지나 계속 날아가면 볼트 반대쪽으로 피해도 맞음 → **조준경 자리에 꽂히는 방식**(탄은 고정 지점까지만, 그 자리 0.9×1.2 안에 있을 때만 피해).
  - 발사는 애니메이션 이벤트(`FireRifle`) 대신 코드에서 Fire 상태 시작과 동시에 한다(이벤트 누락으로 탄이 안 나가는 일을 없앰).
- 효과음은 M4.

### 8.6 M4 진행 메모 (2026-11-29)

- 배치: `StorySceneFlow.Forest()`에서 갱단 체력 설정 직후 `GangLieutenantSpawner.SpawnBehindGang()` — 플레이어에게서 가장 먼 갱단 뒤 4유닛(x=16), AI 꺼 둠 → 갱단과 같은 순간 켜짐. `monsters`에 추가되므로 처치 조건에 포함.
  보스는 68a91d0에서 제거됐으므로 "모두 처치 → 이든 혼잣말 → 포탈 열림"이 현재 조건.
- 저장: `FieldMonsterState.kind`(빈 값 = 갱단, 예전 세이브 호환). `RestoreForestEncounter`가 kind로 부두목을 다시 만들고 HP 복원.
- 효과음(임시, 합성): `Tools/GangLieutenantArt/lieutenant_audio.py` → `Assets/Resources/Audio/Lieutenant/` 조준·저격 고정·총성·노리쇠·착탄. 거리 감쇠는 갱단 발소리와 같은 곡선. 단검은 갱단 공격음 재사용.
- 경고 `Game object with animator is inactive`: 씬을 내릴 때 살아 있는 몬스터의 기존 OnDisable이 Idle을 재생하려 해서 나옴(갱단도 동일, 기능 영향 없음). 수정하지 않음.

### 8.7 중간 보스 압박 추가 (2026-11-30, 사용자 요청)
- 교전 상태: 한 번 보거나 맞으면 은신(Q)·사망 전까지 거리와 무관하게 추격(chaseSpeed 4.2).
- 막기·반격: 교전 중 자유 상태에서 앞쪽 플레이어 근접만 35%(쿨 3.5초) 막고, 0.35초 뒤 3유닛 안이면 칼 반격. 장전·조준 중에는 막지 않음, 수류탄·단검·충격파는 막지 않음.
- Guard 2프레임(덧그림), `Lieutenant_Guard.wav`(임시). 상세: `작업기록/2026-11-30_부두목위치표시_대사스킵.md` §3.
- (2026-11-30 추가) 말풍선은 교전 후에만. 일반 사격 조준선 제거(총구 번쩍임만). 저격은 교전 후 거리 제한 없이 쿨타임마다, 탄은 지형 무시하고 조준경 자리에 꽂힘, 소리는 조준경 자리 기준.
