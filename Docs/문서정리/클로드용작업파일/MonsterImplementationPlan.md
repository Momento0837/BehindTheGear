# 몬스터 구현 계획 — 살쾡이 1종 (BehindTheGear)

> 작성일: 2026-11-26 · 브랜치 `JungHO` (HEAD `5c05012`) 기준
> 이전 8종 계획(살쾡이·갱단A/B·두목·산짐승·군인)은 폐기하고, **살쾡이 잡몹 1종**부터 다시 시작한다.
> 상태 구분: **[사실]** 코드/씬에서 확인 · **[결정]** 사용자와 합의 · **[미검증]** Unity Play Mode 확인 전

---

## 1. 기존 구조 [사실]

- 몬스터 로직은 `Assets/Monster/Scen/MonsterFollowController.cs` 하나가 전부 담당한다 (순찰·추적·공격·피격·넉백·사망·드롭).
- 근접 공격, 수류탄, 충격파, 독 단검이 모두 `MonsterFollowController`를 직접 찾으므로 **새 몬스터도 이 컴포넌트를 유지**한다.
- 애니메이션은 상태 이름 `Idle / Walk / Attack / Damaged / Dead`로 재생하고, 클립 길이도 클립 이름으로 찾는다. 공격 판정은 `Attack` 클립의 `ApplyAttackHit` 이벤트에서 일어난다.
- 스프라이트 기본 방향은 **왼쪽**(오른쪽으로 갈 때 `flipX`). 기존 몬스터 스프라이트 규격: 48×48, PPU 11, Point 필터.
- Forest의 `Monster_1`: 루트에 BoxCollider2D 3개(몸통 4×4, 인식 12×8, 공격 6×4), Rigidbody2D(중력 3), 스케일 0.9.
- 플레이어 기준값: 달리기 7 / 걷기 5.25 / 공격력 10 / HP 10 / 방어 11. 받는 피해 = `max(1, 공격력 − 방어)`.

## 2. 살쾡이 컨셉 [결정]

- 아키타입: **돌진 맹수형(사족보행)**. 폐허 숲(쓰러진 가로등·고사목)에서 떼로 다니는 굶주린 살쾡이.
- 실루엣: 낮게 웅크린 네발, 마른 몸, 스라소니 귀 깃털, 빛나는 노란 눈, 공격 시 발톱 잔상(스미어).
- 털 색: **녹슨 주황**(무채색 숲 배경에서 잘 보이도록 채도를 높임). 처음 흙갈색은 배경에 묻혀 교체.
- 성격: **빠르고, 약하고, 체력이 낮고, 공격이 잦고, 무리로 나온다.**

## 3. 수치 (`Assets/Resources/Monsters/Wildcat.asset`, Inspector에서 조절)

| 항목 | 값 | 참고 |
|---|---|---|
| HP | 10 | 기본 공격 10 → **한 대에 사망** (단검 4는 3번) |
| 공격력 | 8 | 현재 공식으로 1 피해 |
| 이동속도 | 5.5 | 걷는 플레이어보다 빠르고, 달리는 플레이어보다 느림 |
| 공격 후 휴식 | 0.6초 | 공격 클립 0.4초 + 0.6초 = 약 1초 주기 (갱단B 약 1.57초) |
| 돌진 | 4.5칸 안에서 전조 없이 속도 12로 0.22초, 쿨타임 2.5초 | 피격 시 즉시 취소 |
| 배치 | Forest에 **4마리** 랜덤 배치 (`fieldCount`) | 갱단과 함께 컷신 전에 미리 서 있고, 갱단 AI가 켜질 때 같이 켜짐. 갱단 주변 ±3칸(`fieldSpread`), 플레이어와 최소 10칸(`fieldMinPlayerDistance`), 서로 1.6칸 이상. 개체별 속도 ±10% |
| 크기 | 0.7배 (`visualScale`) | Forest 몬스터(0.9) 기준이라 실제 0.63. 콜라이더도 함께 줄어듦 |
| 그리기 순서 | `sortingOrder` 10 | 갱단B(1)보다 앞. 작은 몬스터일수록 큰 값을 줘서 앞에 보이게 |
| 간격 유지 | `keepSpacing`, 간격 1.6 | 플레이어 쪽 앞에 동료가 1.6 안에 있으면 멈춰 줄을 섬. 몬스터끼리 몸통 충돌 무시(밀치기·엉킴 방지) |
| 체력바 | 머리 위 12×1 픽셀 + 1px 테두리, 조명 영향 없음 (`showHealthBar`) | 맞으면 밝은 잔상이 0.35초 남았다가 줄어듦, 컷신 중(AI 꺼짐)·사망 시 숨김 |
| 몸통 / 공격 범위 | 2.6×1.8 (오프셋 y −1.1) / 4×3 (오프셋 y −0.6) | 바닥 높이는 갱단B와 동일 |

## 4. 구현 내용 [결정]

| 파일 | 내용 |
|---|---|
| `Assets/Monster/Scen/MonsterProfile.cs` | 몬스터별 수치·돌진·애니메이터·충돌 크기·무리 설정을 담는 ScriptableObject |
| `Assets/Resources/Monsters/Wildcat.asset` | 살쾡이 프로필 |
| `Assets/!Animation/Wildcat/` | 임시 도트 스프라이트 5종(Idle 4f·Walk 4f·Attack 3f·Damaged 2f·Dead 3f), 클립 5개, `Wildcat.overrideController`(갱단B 상태머신 재사용) |
| `MonsterFollowController.cs` | 돌진 옵션 추가(**기본 꺼짐** → 기존 몬스터 영향 없음), `ApplyProfile()` 추가 |
| `Assets/Monster/Scen/MonsterHealthBar.cs` | 몬스터 머리 위 체력바 (프로필에서 켠 몬스터에만 추가) |
| `Assets/Editor/MonsterHealthBarTools.cs` | **Tools > Behind The Gear > Monster > Add / Remove Health Bars** — 프리팹·씬·프로필의 모든 몬스터에 체력바 일괄 추가/제거 (새 몬스터 추가 후 다시 누르면 됨) |
| `MonsterDamageNumbers.cs` / `DamageNumberStyle.cs` | 모든 몬스터 피격 시 머리 위 가로 중앙에 피해 숫자 표시. 피해가 클수록 크림→노랑→주황→빨강, 크기·튀어오름도 커짐 (4/10/18/30 기준, `Resources/Monsters/DamageNumberStyle.asset`에서 조절). 독 도트는 작은 연두색. 표시 전용, 전투 수치 변화 없음 |
| `WildcatFieldSpawner.cs` | Forest 로드 3번째 프레임(스토리가 몬스터 목록을 만든 직후)에 살쾡이를 AI 꺼진 채 배치, 스토리 몬스터가 켜지면 같이 켬. 포탈 조건·필드 저장에서는 제외(매 방문마다 새로 배치), 챕터 4처럼 몬스터가 꺼진 Forest에는 배치 안 함 |
| ~~`MonsterTestSpawner.cs`~~ | 7키 테스트 소환 — **삭제** |
| ~~`Assets/Editor/MonsterTestSpawnerChecks.cs`~~ | 7키 테스트 소환 자동 검사 — **삭제** |

테스트 소환 몬스터는 퀘스트 처치 수·드롭·필드 저장에서 제외된다.

## 5. 처치 보상 — 코인 · 기지 부품 · AP [결정, 미검증]

몬스터 등급(`MonsterRank`)별로 `Assets/Resources/Monsters/RewardTable.asset`의 줄을 굴린다. 기존 붉은 천 + 1% 장비 드롭은 그대로 두고 그 위에 추가.

| 등급 | 코인 | 기지 부품 | AP |
|---|---|---|---|
| 물량 잡몹 (Swarm) — 살쾡이 | 10% · 1 | 1% · 1개 | 1% · 1 |
| 잡몹 (Common) — 갱단 | 1~2 | 3% · 1개 | 25% · 1 |
| 중간 몹 (Elite) | 4~7 | 30% · 1개 | 15% · 1~2 |
| 중간 보스 (MiniBoss) | 12~20 | 100% · 1~2개 | 50% · 2~3 |
| 보스 (Boss) | 30~50 | 100% · 3~5개 | 100% · 3~5 |

- 등급: `MonsterProfile.rank` 또는 몬스터 Inspector의 `Drops > Rank`. 기본값은 잡몹, 살쾡이는 물량 잡몹.
- 코인·AP: 튀어올라 땅(Ground 레이어)에만 떨어지고, 세로축으로 빙글빙글 돈다. 자석 없음 — 플레이어가 닿아야 획득. 60초 뒤 깜빡이다 사라짐. 코인이 많으면 최대 8개로 나눠 떨어짐. 획득 시 "+N" / "AP +N" 표시.
- 기지 부품: 기존 아이템 픽업(`WorldItemPickup`)으로 인벤토리에 들어감 (`hideout_scrap`, 시설 강화 재료).
- 코인·AP는 플레이어의 `PlayerFieldWallet`에 모였다가 기지 데이터(`HideOutPlayerBridge`)에 바로 더해진다. 아직 기지에 한 번도 안 간 챕터 1 초반엔 지갑에 보관됐다가 첫 기지 진입 시 합산. 새 게임/메뉴 복귀 시 미반영분은 사라짐.
- 테스트 소환 몬스터는 보상 없음.

| 파일 | 역할 |
|---|---|
| `MonsterRewardTable.cs` + `RewardTable.asset` | 등급 enum과 등급별 보상표 |
| `MonsterRewards.cs` | 사망 시 굴려서 픽업 생성 |
| `RewardPickup.cs` | 코인/AP 픽업 (도트 스프라이트는 코드로 생성) |
| `PlayerFieldWallet.cs` | 필드에서 주운 코인/AP → 기지 데이터 |

아직 없음: 필드 화면의 코인 HUD, 정식 코인/AP 아이콘 아트, 중간 몹·보스 몬스터 자체.

## 6. 남은 일

1. **[미검증]** Unity 6000.3.23f1에서 컴파일, Forest 전투 시작 시 5마리 배치, 돌진·공격·피격·사망 애니메이션, 수류탄·독 단검·충격파 피격 확인.
2. 임시 도트를 정식 아트로 교체 (같은 파일 이름·48×48 프레임 유지 시 클립 수정 불필요).
3. 밸런스: 피해 최소값 1 + 플레이어 HP 10이라 3마리에게 둘러싸이면 초당 약 3 피해. 체감 후 휴식 시간·무리 수 조정.
4. Forest 외 다른 맵 배치, 살쾡이 처치를 Forest 클리어 조건에 넣을지는 다음 단계에서 결정.

## 7. 갱단 부두목 '볼트' (중간 몹, Elite) — 2026-11-29

계획·결정·진행 기록 전체: `Docs/GangLieutenantPlan.md` (§8 결정 사항, §8.4~8.6 마일스톤 메모).

- 갱단 GangB 프레임 위에 장비만 덧그린 72×56 스프라이트(`Tools/GangLieutenantArt/`, `Assets/!Animation/GangLieutenant/`).
- 기존 `MonsterFollowController` + 프로필 `Resources/Monsters/GangLieutenant` + 원거리 컴포넌트 `MonsterRifleTactics`(수치 `Resources/Monsters/GangLieutenantRifle`).
- 2026-12-03부터 전투 장소는 녹슨 제재소(RustMill). Forest 에서는 나오지 않는다.
- 효과음은 합성 임시음(`Resources/Audio/Lieutenant/`, `Tools/GangLieutenantArt/lieutenant_audio*.py`).

### 7.1 전투 패턴 (2026-12-04 개편, 수치는 전부 `GangLieutenantRifle` 인스펙터)
- 삭제: 조준선 없는 일반 조준 사격(Phase.Aim), 연타 대응 버티기→밀쳐내기→기절→사격(Brace/Shove).
- **사격은 모두 직선탄**: 고정된 레티클 지점을 지나 같은 방향으로 계속 날아가 플레이어·땅에 맞거나 카메라 밖으로 나가면 사라진다(자기 엄폐물은 통과).
- **1페이즈(체력 50% 초과)**: 가까우면 칼. 4.5 이상이면 조준경 사격(레티클 1.5초 추적 → 0.3초 고정 → 발사, 위력 13 = 20/100) → 장전 1.7초(빈틈) → 바로 다시 조준. 근접 공격을 가끔 방패로 막고(확률 0.45·쿨 2.5초) 가까우면 칼 반격.
- **게이지**: 머리 위 탄 아이콘(3×7 황동 탄, 머리띠 바로 위) + 파란 게이지. 전투 시작부터 15초에 가득(장전·근접 중에도 참) → **3연발**(조준경, 1.2초 간격, 위력 13 = 20/100, `burstShotPower`). 한 발마다 아이콘이 꺼지고 끝나면 0부터.
- **전환(처음 50% 이하, 1회, 슈퍼아머)**: 방패 들고 버팀 0.6초 → 방패 돌진(점프로 넘으면 회피, 맞으면 위력 13 = 20/100 + 넉백) → 통나무 엄폐물.
  - 통나무 더미: 씬 배경(#8_L2)의 왼쪽 통나무 더미(x -24.6). 16 이내면 (화면 밖이어도) 걸어가서 꺼냄, 더 멀면 등진 쪽 화면 밖에서 끌어옴. 배경 더미가 없는 씬은 볼트 뒤 2.5에 소품 더미.
  - 통나무 높이 2.6(29px): 2페이즈엔 통나무 뒤 1.75에 붙어 총열을 통나무 위에 얹고(견착) 연발.
  - 칼 공격 때 '칭/챙' 쇳날 소리(`Lieutenant_Knife`).
  - 어깨에 메고(몸 뒤) 플레이어 쪽으로 몇 걸음 → 들어 올려 45도 기울였다가 세움 → 위에서 내리꽂음(가속, 1px 박힘, 흙먼지, 흔들림).
  - 통나무를 잡는 순간부터 박힐 때까지 게이지가 파랑→불씨색으로 왼쪽부터 번지고 아이콘 3→5.
- **2페이즈**: 단발 조준경 사격 없음, 이동 1.15배. 게이지 4초(연발 끝난 뒤부터) → **5연발**(0.7초 간격, 위력 13 = 20/100, `phaseTwoShotPower`). 한 발마다 레티클이 따라가다 발사 0.2초 전에 고정.
  - 서 있는 플레이어(속도 0.6 미만)는 정조준. 움직이는 플레이어는 한 발마다 60%(`predictChance`) 동선 예측(0.25초 앞 + 0.2~0.8 더), 나머지는 정조준.
  - 총알 속도 24(꼬리 14px)로 화면을 가로지르는 게 보이게.
- **엄폐물(세운 통나무)**: 바닥 레이어라 뛰어넘어야 함. 반대편에서 오는 근접 공격은 엄폐물이 대신 맞고 5~6번에 부서짐(심을 때 정함)(파편·소리, 볼트 0.7초 휘청). 독약병은 엄폐물에 깨지고 피해 없음. 뛰어넘어 뒤에서 치면 볼트가 맞음. 재설치 없음. 부서진 뒤: 가까우면 칼만, 멀면 5연발.
- 체력: `playerHitsToKill` 12 → 14 (받는 피해 감소 필드가 없어서).
- 코드: `MonsterRifleTactics`(패턴), `MonsterVoltGauge`(머리 위 UI), `MonsterVoltCover`(엄폐물). `MonsterFollowController` 는 한 줄(엄폐물이 근접 공격을 대신 맞음).
- 임시 그림(`Resources/Monsters/GangLieutenantFx/`): `GangLieutenant_Shield`, `_Cover`(세운 통나무), `_LogPile`, `_Log`(멘 통나무·기운 통나무), `_Round`, 각 조명 마스크. 생성 `Tools/GangLieutenantArt/lieutenant_phase_fx.py --install`(기존 GUID·마스크 연결 유지). 부두목 B안 외형 교체 때 같은 이름으로 바꾸면 된다. 방패 위치는 `shieldPixel`(막기 프레임의 손).

- 2026-12-05 피해(최대 체력 100, 시작 50): 칼 30→10(`GangLieutenant.attackPower` 12), 조준경 20, 3연발·5연발·방패 돌진 각 20.
