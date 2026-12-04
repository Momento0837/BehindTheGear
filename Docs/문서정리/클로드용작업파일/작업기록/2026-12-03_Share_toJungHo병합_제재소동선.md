# 2026-12-03 Share_toJungHo 병합 + 제재소 동선 변경

## 병합 (사용자 요청)
- 대상: origin/Share_toJungHo (08e79ac, 팀원). 새 맵이 아니라 조명 마스크(갱단B·이든·#1 Layer4), 셀레나 초상화 3종, 폰트,
  월드 포털 연결 변경(3↔5, 4↔6, 5↔6), ScenePortal2D·StorySceneFlow·점검 스크립트.
- 병합 커밋 `1ba4857` (부모 3096e8c, 08e79ac). 커밋끼리 충돌 없음. Push 안 함.
- 방법: 미커밋 작업 17개 파일이 겹쳐 `git merge` 불가, 되돌리기(checkout)는 차단됨 → 임시 worktree에서 병합 커밋 생성 →
  JungHO를 그 커밋으로 옮기고(update-ref) 바뀐 파일만 작업 트리에 씀(겹치지 않는 파일은 로컬 수정 없음을 먼저 확인).
- 겹친 파일 처리: GangB 메타 5·StorySceneFlow(.Network)·StoryWorldMap = 3-way 자동 합침(로컬 수정 유지),
  폰트 8개 = 팀원 버전(사용자 선택), StoryWorldNetwork = 아래 동선으로 수동 해결.
- 백업: scratchpad sharemerge/backup_dirty (병합 전 로컬 파일), sharemerge/backup_route (동선 수정 전).

## 동선 (사용자 결정)
- 거주구역 #5 동쪽 `Portal (2)` → #6 숲 (팀원 연결). #6은 Forest 맵 재사용, 첫 포레스트와 다른 구역.
- #6 동쪽 `Portal` (예전 #7 연결) → 녹슨 제재소 #8. #6 몬스터가 모두 쓰러지면 열림(세션 동안 유지, 볼트와 만난 뒤엔 저장된 진행으로 계속 열림).
- 제재소 출구(서쪽 `Portal West`)는 #6으로 복귀. 볼트 처치 후에도 더 동쪽 길 없음.
- #7은 연결에서 빠짐(맵 데이터는 그대로).
- 파일: StoryWorldNetwork.cs(링크), RustMillScene.cs(EntryMap/EntryMarker), RustMillSceneFlow.cs(GuardRustMillEntry, 출구 이름, F5),
  StorySceneFlow.Network.cs(가드 시작, 세션 리셋), RustMill/README.md.

## #6 숲 몬스터 (사용자 요청: 살쾡이 10마리 오른쪽에서 우르르, 갱단 2명)
- 새 파일 `Assets/Player/Script/StorySceneFlow.ForestSix.cs`: #6에 처음 들어오면 씬의 갱단 몬스터를 복제해 배치.
  살쾡이 10 = 동쪽 끝 -4 ~ -13 구간(제재소 포털 앞), 갱단 2 = 동쪽 끝 -16, -18.2 (플레이어 평타 2방, 오프닝 갱단과 같음).
  필드 저장 제외(IsAmbientSpawn), 전리품 = 씬 전리품, 맵 표시 토글은 networkActors에 등록.
- 제재소 포털 가드(`GuardRustMillEntry`)가 이 무리를 셈 → 전부 쓰러지면 열림. 길을 연 뒤(세션)·볼트를 만난 뒤엔 다시 배치 안 함.
- 씬 파일은 수정하지 않음.

## 검증 (Play Mode, 개발 단축 이동 DevTravelLink 사용)
- 병합 후 컴파일 성공, 콘솔 오류 0 (사용자가 Forest Reload).
- Market → #5 → #6: 살쾡이 10·갱단 2 배치, 제재소 포털 닫힘. 화면 `2026-12-03_Share_toJungHo병합_제재소동선/01_forest6_gang.png`.
- 12마리 처치(코드로 피해) → 포털 열림 → 제재소 도착(출구는 "Portal to #6_Forest" 하나) → #6 복귀: 몬스터 재배치 없음, 포털 열림, #6 동쪽 포털 옆 도착.
- (수정 전) #6에서 죽으면 Forest가 오프닝 이야기부터 다시 시작됨(RestartAtCombat → 오프닝 재생).

## #6 사망 재시작 (사용자 요청: #6에서 죽으면 #6에서 다시)
- `PlayerDeathRestart.cs`: 제재소 재도전 다음에 `StorySceneFlow.TryBeginWorldMapRetry` → #6이면 Forest를 다시 불러오되 오프닝 플래그 안 씀.
- `StorySceneFlow.ForestSix.cs`: retryWorldMap, `ConsumeWorldMapRetry`, `ReviveForWorldMapRetry`(부활 + 사망 화면 해제). 위치 = #6 서쪽 입구(`Portal (1)`, #5에서 들어오는 곳) 오른쪽.
- `StorySceneFlow.Network.cs`: 재시작이면 오프닝 재생·잠금 검사를 건너뛰고 #6 선택. 세션 리셋에 retry 초기화.
- 무리: 길을 열기 전에 죽으면 살쾡이 10·갱단 2 다시 배치, 연 뒤에 죽으면 배치 없음·포털 열림 유지.
- 검증(Play Mode, MCP): 살쾡이 3마리 처치 후 플레이어 사망(피해 9999) → Forest #6 서쪽 입구 부활, HP 6, 사망 화면 해제, 조작 잠금 없음,
  RestartAtCombat=false, 무리 다시 12. 무리 전멸 후 사망 → #6 부활, 무리 0, 제재소 포털 열림. 콘솔 오류 0. 화면 `02_forest6_death_retry.png`.
- 미검증: 실제 세이브 이어하기 리그로 같은 경로(테스트 플레이어로만 확인).
- 미검증: 실제 키 입력으로 싸우기, 살쾡이가 실제로 몰려오는 감각(인식 범위 안에 들어가야 추격), 세이브 이어하기로 #5→#6.
- 알려진 영향: 팀원 점검 `StoryWorldNetworkChecks`/`StoryWorldNetworkPlayCheck`는 6↔7 경로를 기대하므로 이번 동선과 맞지 않음(수정 안 함).
