# 갱단 부두목 '볼트' 외형 교체 계획 (A안, 2026-12-04)

사용자가 고른 안: `Docs/RustMill/v7_lieutenant/lt7_ready_A_taller.png` (비교 `lt7_candidates.png`의 A).
지금 볼트는 옛 갱단(48px 계열, PPU 11, 72x56 프레임) 바탕이다. 갱단이 `GangB_96px_Upscale`(PPU 22, 96x96 프레임)로 바뀌었으니
볼트도 새 갱단 뼈대로 다시 그린다. **게임 로직(AI, 저격, 체력바, 컷씬, 저장)은 바꾸지 않는다. 그림과 그림에 묶인 좌표만 바꾼다.**

## 1. A안의 규칙 (모든 프레임에 똑같이)
생성 코드: `Docs/RustMill/v7_lieutenant/lt6.py`(옷·장비·총), `lt7.py`(키 늘리기), `lt7b.py`(총 든 대기 자세). A안 = `lt7b.make([])`.
- **뼈대·머리·얼굴·손·자세는 디자이너 픽셀 그대로.** 새로 그리지 않는다.
- **떡대**: 몸통과 다리의 픽셀 *열*을 통째로 복제해 6px 넓힌다(리샘플링 금지). Idle 프레임 기준 열은 `lt6.dups()`.
  다른 동작은 프레임마다 몸통·다리 위치가 달라지므로, 그 프레임의 몸통 영역을 기준으로 같은 비율의 열을 고른다.
- **키 +4px**: 픽셀 *행*을 통째로 복제(몸통 2줄, 다리 2줄, `lt7.ROWDUP`). 머리·얼굴·발 행은 복제하지 않는다.
- **옷은 다시 칠하기**: 셔츠의 원래 명암(w/s/d)을 가죽 조끼 명암으로 바꾼다(주름 유지). 황동 여밈 끈, 밑단 황동 징,
  뒤쪽 어깨 겹판 강철 견갑(황동 리벳), 붉은 완장 유지, 징 박힌 가죽 팔 보호대, 검은 허리띠와 황동 버클, 허리 단검(황동 장식 칼집),
  접힌 목 긴 장화, 가슴 멜빵. 조끼 색은 갈색 가죽(`JERKIN['leather']`).
- 팔레트는 갱단 것과 `lt6.P`만. 외곽선 없음. 2~3톤 평면 명암.
- **모신나강풍 소총**(`lt7b.rifle`): 개머리판·손목·노리쇠 몸통+탄창 돌출·긴 총몸과 총열 고리·총열·가늠쇠. 대검 없음.

## 2. 동작별 총 자세
지금 컨트롤러(`Assets/!Animation/GangLieutenant/GangLieutenant.controller`)의 상태 이름과 개수는 그대로 쓴다.
| 상태 | 바탕 갱단 시트 | 총 |
|---|---|---|
| Idle | 96px_Idle (3) | 두 손 낮은 자세: 개머리판은 뒤 팔 아래 허리, 가까운 손이 손목, 먼 손이 총몸 아래, 총구는 앞 아래 (`lt7b`) |
| Walk | 96px_Walk (2) | Idle과 같은 낮은 자세, 손 위치를 따라 총이 1px씩 흔들림 |
| Attack | 96px_Attack (3) | 지금처럼 단검 찌르기. 총은 먼 손으로 낮게 든 채 |
| Damaged | 96px_Damaged (3) | 낮은 자세 그대로 몸과 함께 젖혀짐 |
| Dead | 96px_Dead (6) | 쓰러지며 총을 놓친다. 마지막 프레임에 총이 바닥에 따로 놓임 |
| Aim | 새로 (지금 프레임 수) | 어깨 견착: 개머리판 어깨, 총 수평, 얼굴을 총에 댐 |
| Fire | 새로 | 견착 + 총구 반동 1~2px |
| Reload | 새로 | 견착 내리고 노리쇠 당김 |
| Guard | 새로 | 총을 몸 앞에 가로로 들어 막음 |
| Holster (FX, 4) | 새로 | 견착 → 낮은 자세로 내림 (예전엔 등에 메었다. 이제 대기 자세가 손에 든 총이라 내리는 동작) |

Aim, Fire, Reload, Guard, Holster는 갱단 시트에 없는 자세다. Idle 프레임을 바탕으로 팔 부분만 디자이너 손 픽셀을 옮겨 붙여 만든다.

## 3. 파일과 좌표 (그림이 바뀌면 같이 바뀌는 것)
- 시트: `Assets/!Animation/GangLieutenant/SpriteSheet/GangLieutenant_<State>.png` + `SpriteSheet/Mask/<..>_Mask.png`,
  FX `Assets/Resources/Monsters/GangLieutenantFx/GangLieutenant_Holster.png` + `Mask/`.
  **파일 이름과 .meta GUID는 유지**한다(컨트롤러, .anim, Resources 로드가 이름·GUID로 찾는다).
  스프라이트 ID는 `Tools/GangLieutenantArt/lieutenant_import.py`의 고정 규칙을 그대로 쓴다.
- 해상도: 갱단 96px와 같은 **PPU 22**, Point, 압축 없음. 발 위치(피벗)는 `96px_Idle.png.meta`의 피벗과 같은 발바닥 높이.
  총이 앞으로 나와서 프레임은 갱단보다 넓어도 된다(모든 상태 같은 크기).
- `.anim` 파일: 프레임 수나 스프라이트 ID가 바뀌면 다시 만든다(기존 생성 도구 `Tools/Monster/Build Gang Lieutenant Assets`를 먼저 확인).
- `Assets/Resources/Monsters/GangLieutenantRifle.asset`의 `muzzlePixel`, `scopePixel`: 새 Aim 프레임의 총구·조준 위치.
- `Assets/Resources/Monsters/GangLieutenant.asset`의 `bodySize`·`attackRangeSize`: PPU가 11→22로 바뀌어도 월드 크기가 비슷한지 확인.
  키가 4px(=0.18유닛) 커졌으니 bodySize.y를 그만큼만 키운다.
- `ForestVoltEncounter`의 얼굴 자르기(대사 초상화, `face` 부분)와 `MonsterRifleTactics`가 총구 위치를 쓰는 곳.
- 마스크(`*_Mask.png`): 갱단 96px Mask와 같은 규칙(빛 받는 가장자리만 빨강)으로 새로 만든다. 기존 `lieutenant_masks.py` 참고.

## 4. 검수
1. 시트를 설치하기 전에 `Docs/RustMill/v7_lieutenant/review/`에 상태별 시트 + 갱단과 나란히 놓은 비교 이미지를 저장한다.
2. `Tools/GangLieutenantArt/style_lint.py` 같은 기준(팔레트, 외곽선 없음, 프레임 크기 일정)으로 검사한다.
3. 설치 후 Unity: 콘솔 에러 0, RustMill에서 F4(볼트 등장 다시)로 등장 컷씬, 저격 조준선이 총구에서 나가는지, 단검, 피격, 사망을 확인한다.
