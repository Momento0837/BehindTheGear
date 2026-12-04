# 녹슨 제재소 (RustMill)

거주구역 오른쪽 외곽, 물레방아가 멈춘 버려진 제재소. 붉은 완장 갱단의 아지트이자 부두목 **볼트**의 사격장.
계획서: `Docs/RustMill_VoltScene_Plan.md`

## 들어오고 나가는 길
- **들어오기**: 거주구역(#5)에서 기지 첫 치료를 마치고 나와 동쪽 포털(`Portal (2)`) → **#6 숲**(Forest 맵 재사용, 첫 포레스트와 다른 구역).
  #6의 몬스터를 모두 처치하면 #6 동쪽 포털(`Portal`, 예전 #7 연결)이 열리고 **W** → 제재소 서쪽 입구(`Portal West`).
- **나가기**: 서쪽 포털 하나뿐 → #6 숲 동쪽 포털 옆. 볼트를 쓰러뜨린 뒤에도 더 동쪽으로 가는 길은 없고 돌아가는 길뿐이다.
- 맵 번호 **#8** (`StoryWorldNetwork`, #6·#7은 이미 Forest 맵). 화면 지역 이름 "녹슨 제재소".

## 진행
1. 도착 → 혼잣말 (`rustmill_arrival`).
2. 서쪽 끝에서 14유닛 안으로 걸어 들어가면 볼트 등장 컷씬 → 1:1 전투 (`ForestVoltEncounter`, Forest 때와 같은 연출·AI·음악·체력바).
   전투 중에는 포털이 닫힌다.
3. 처치 → 혼잣말 (`rustmill_after_volt`) → 서쪽 포털이 열린다.
4. 볼트에게 죽으면 이 씬을 다시 불러 같은 자리(전투 시작 지점)에서 부활, 짧은 등장으로 재대결.
5. 이긴 뒤 다시 오면 볼트 없음, 포털 바로 열림. 진행은 `StoryFieldState.rustMillVoltEngaged / rustMillVoltDefeated`
   (기지 입장 때 기록, 침대 저장에 포함. 예전 세이브는 false).

## 파일
| 경로 | 내용 |
|---|---|
| `Assets/Scenes/RustMill/RustMill.unity` | 씬 (Forest 씬을 복사해 만든 것: 카메라·조명·UI·대사창·바닥이 Forest와 같다) |
| `Assets/Scenes/RustMill/Scripts/RustMillScene.cs` | 씬 이름·경로·맵 번호·위치·대사 경로 상수 (다른 코드는 이것을 쓴다) |
| `Assets/Scenes/RustMill/Scripts/RustMillSceneFlow.cs` | 도착·볼트 전투·포털 진행, 개발 단축키 |
| `Assets/Scenes/RustMill/Editor/RustMillSceneBuilder.cs` | 씬·맵 프리팹을 한 번 만드는 도구 (Tools/Scenes/Build RustMill Scene) |
| `Assets/!Map/#8_RustMill/` | 배경 레이어 `#8_L1~L5`, 조명 마스크 `#8_L2_Mask`·`#8_L3_Mask`, 노멀맵 `#8_L2_Normal`·`#8_L3_Normal`, 깃발 천 `#8_Flag`, 맵 프리팹 `#8_RustMill.prefab` |
| `Assets/Resources/Dialogue/RustMill/` | 대사 4개 |
| `Tools/MapArt/rustmill_riverside.py` | **지금 배경: 강변 제재소 (노을)**. 시안 `Docs/RustMill/v4_candidates` O3_Riverside 를 디자이너 회색 규칙으로 옮긴다 (`--install` 로 Assets 에 설치한 뒤 Unity 메뉴 Tools/Scenes/Refresh RustMill Art And Lights) |
| `Tools/MapArt/rustmill_layers.py` | 처음 배경 (흐린 숲속 제재소). 회색·노멀맵·마스크 규칙과 도구 함수는 riverside 가 그대로 가져다 쓴다 |
| `Tools/MapArt/rustmill_review.py` | 검수 이미지 → `Docs/RustMill/review/` |

## 개발 단축키 (에디터 Play Mode 전용)
- **F5** (Tools/Scenes/Go To RustMill): 필드 씬에서 제재소로 바로 이동 (포털과 같은 연출). 치료를 마치지 않은 테스트 상태(새 게임, Ctrl+2 로 바로 연 Market)면
  치료 완료 상태를 메모리에서 켠다. 켜지 않으면 돌아갈 때 거주구역이 아니라 쓰레기장 오프닝이 다시 시작된다.
- **F4** (Tools/Monster/Play RustMill Volt Entrance): 제재소에서 볼트 등장을 처음부터 다시.

## 배경 규칙 메모
- 건물·굴뚝·시계탑은 레이어 맨 아래 줄(107행)까지 그린다. 먼 레이어는 원근 카메라에서 위로 올라가 보여서, 땅 높이(95행)까지만
  그리면 공중에 떠 보인다.
- L2·L3·L4 는 바탕 회색 + 어두운 디테일 톤 + 밝은 디테일 톤 3색. L2·L3 는 디자이너 맵처럼 마스크와 노멀맵을 붙인다.
- 레이어마다 회색만 쓰고 색은 조명이 입힌다. 회색 레이어와 노을 미리보기는 같은 배경이다 (`Docs/RustMill/riverside_review/preview.png` 위: 조명 근사, 아래: 회색 원본).
- 노을 조명 (Refresh 메뉴가 놓는다, 값은 `RustMillSceneBuilder` 의 Sunset… 상수):
  `Global Light 2D_Back` 하늘 보랏빛, `_Far` 강·제재소 어두운 실루엣, `_Near` 근경 살짝,
  `Sunset Sun` 해 자리(L5)에서 하늘·강·제재소를 주황으로, `Sunset Fill` 같은 해가 근경(L2)에 약하게, `Mill Glow` 제재소 지붕,
  `Lamp` 동쪽 랜턴 기둥, `Mill Window Light`·`Mill Door Light` 제재소 창·문. 조명 위치는 레이어 픽셀 좌표로 계산해 각 레이어 깊이에 둔다.
