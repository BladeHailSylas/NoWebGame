# v0.2 Dash 시작 벽 접촉 수정 보고서

작성일: 2026-12-11. 승인 범위: 벽 접촉 Dash 재현·최소 수정·Cast/Projectile 관련 회귀. Git 작업, Version Bump, 기존 씬·애셋·프로젝트 설정 변경은 수행하지 않았습니다.

## 원인과 수정 전 재현

`DashMechanism → PlayerEntity/ActBridge → Mover → FixedMotor.CreateTravel → TravelMotion.Advance → AfterPhysics → FinishDash` 경로를 사용합니다.

기존 TravelMotion은 시작 위치 Overlap을 거리0 접촉으로 등록하고 Collider.Cast 결과와 함께 정렬했습니다. 벽이면 이동 방향에 관계없이 이동량0·WallBlocked를 예약하므로, 이미 접촉한 벽에서 벗어나는 Dash도 종료될 수 있었습니다. Cast의 시작 겹침 법선은 검사 방향의 반대일 수 있어 이를 그대로 방향 판정에 사용할 수 없습니다. [Unity Collider2D.Cast 문서](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/collider2d/cast)

수정 전 현재 코드를 검증 사본에서 실행했습니다. 반지름0.5 원형 본체, 중심x=0.55·너비0.1 벽, 왼쪽 목적지에서 **WallBlocked**가 발생했습니다. 즉 벽 반대 방향의 정상 Dash를 막는 결함을 실제 Unity 물리로 재현했습니다. 증거는 `before/results.txt`와 `before/unity.log`입니다. 원래 사용자 Trace에는 Dash 물리 종료 사유가 없어 해당 플레이 시행의 원인까지 동일하다고 단정하지는 않습니다.

## 최소 수정

| 파일 | 변경 |
|---|---|
| `Assets/Scripts/Movement/Travel/TravelMotion.cs` | 기본 false인 시작 벽 분리 옵션, 기본 볼록 형상의 얕은 접촉 방향 판정 |
| `Assets/Scripts/Movement/Physics/FixedMotor.cs` | Dash CreateTravel에서만 옵션 활성화 |
| `Assets/ExitLab/TravelRegressionRunner.cs` | 기존96항목에 시작 접촉·유료 Player·자연 물리 회귀101항목 추가 |

옵션이 false인 Projectile은 기존 분기를 그대로 사용하며 추가 Distance 조회도 하지 않습니다. Cast 비용·확정·Pending·CD, Mover 종료·콜백, 명중·관계 정책 및 전방 충돌 판정은 수정하지 않았습니다.

Dash에서 거리0에 가까운 시작 벽 접촉만 다음 조건으로 처리합니다.

1. 본체와 벽 모두 Circle/Box/Capsule의 볼록 기본 Collider입니다.
2. Collider.Distance가 유효하고 거리가 -0.025 이상 0 이하인 얕은 접촉입니다. 양수 거리, 깊은 겹침, 불명확한 법선, Polygon/Composite/Edge 등에는 기존 차단 판정을 유지합니다.
3. Cast의 겹침 법선 대신 실제 Collider 간 Distance 법선을 사용합니다. 이동량이 벽 안쪽으로 향하지 않는 이탈·평행 이동만 허용합니다. 수치 허용 오차는 각도가 아닌 실제 이동량 기준1e-6으로 제한합니다.
4. 허용한 시작 접촉만 건너뛰고 나머지 벽·Entity의 전체 sweep은 계속합니다. 전방의 양수 거리 충돌을 무시하거나 벽 Collider 전체를 필터에서 제거하지 않습니다.

Unity6000.3.10f1 실측에서 원형/박스의 외형상 접촉 거리는 약-0.01, 박스/박스는 약-0.02로 형상 skin이 포함되었습니다. 최종 허용 상한은 **0.025 world unit**입니다. 이는 실제 관통0.025를 무조건 허용한다는 뜻이 아닙니다. 방향 조건을 동시에 충족해야 하며 깊은 관통은 차단합니다. 일반 이동의 depenetration 호출, 위치 순간 보정, 벽 슬라이딩 또는 전역 Physics 설정 변경은 추가하지 않았습니다.

## 회귀 결과

**확장 Travel 회귀197항목 PASS, exit0**입니다. 기존96항목을 삭제하거나 완화하지 않았습니다.

- 원형·박스·캡슐 각각 외형상 접촉/미세 겹침에서 이탈·평행·대각 이탈·벽 진입: 올바른 위치/종료 원인, 종료 콜백1회, Dash와 PreventingActivation 해제.
- 깊은 겹침의 보수적 차단, 두 벽 모서리의 동시 이탈/진입 판정, 회전된 벽의 이탈·평행 이동.
- 한 벽에서 빠져나오는 고속 Dash가 같은 sweep의 다른 벽을 통과하지 않음.
- 시작 위치에 실제 양수 간격이 있는 벽의 전방 차단과 반대 방향 이동 유지.
- Projectile의 초기 겹침 WallBlocked 유지 및 기존 명중·관통·벽 우선순위·후속·수명·취소 회귀.
- 실제 Player의 Mana10/지연2Tick/CD30 Dash: 정상 이탈과 벽 진입 모두 비용1회·비환급, Pending0, 종료1회, CD 중 재요청 무소비, CD 후 새 비용1회·새 종료1회, 일반 이동 재개.
- 자연 FixedUpdate의 solid Collider에서 이탈·평행·진입 및 종료 후 정리, 기존 자연 Projectile/Dash 회귀.

Cast/입력/수명/Projectile 관련 R1·R3·R5·V2 실행은 모두 exit0이며, 23개 증거 프로필의 3,606개 assertion 및 JSONL 대조에서 과정·결과 모두 PASS입니다. 결과는 `regression-summary.json`, `selected-evidence.json`에 연결합니다. 이 통합 회귀 후 완화 대상에서 양수 거리를 명시적으로 제외하는 보수적 경계 보완을 적용하고 최종 Travel 197항목을 다시 실행했습니다. 전체 통합 검사를 이 마지막 경계 보완 후 다시 실행한 것으로 간주하지 않습니다. 서로 겹치는 assertion을 모두 신규 검사 수로 합산하지 않으며, 전체 V0~V4 재실행도 아닙니다.

## 증거와 원본 보존

증거 루트는 저장소 상위 작업 폴더의 `audit-results/dash-wall-20261211`입니다. 실행은 기존 `audit-results/v1c` 검증 사본에서 수행했고 원본 Unity Editor를 실행하지 않았습니다. 시작 후보의 현재 소스를 사본에 반영했으며 기존 사용자 `using` 변경과 TickerRunner 변경을 보존했습니다.

최종 hash 대조에서 작업 시작 후 원본 `Assets/ObjectInstances/SkillData/SkillData 3.asset`과 `Assets/PlayGroundAssets/ObjectInstances/PGSkillData 2.asset`의 별도 변경을 관측했습니다. 전자는 mode 및 직렬화 필드, 후자는 destination.mode 변경입니다. 이 작업에서 수정하지 않았으며 그대로 보존했습니다. 검증 사본의 두 애셋은 시작 기준 hash와 일치하므로 최신 애셋 변경까지 검증 완료로 간주하지 않습니다. 그 외 기존 파일 변경은 위 소스·검사 3개이며 프로젝트 설정 변경은 없습니다.

- `source-baseline.json`: 변경 전 원본 파일 hash.
- `before`: 수정 전 방향 오류 재현. 예상 FAIL이며 최종 성공 근거가 아닙니다.
- `after`, `contact-diagnostic2`: 접촉 skin 상한 검토 중 실패와 실제 거리·법선 측정. 최종 상한 보완 근거입니다.
- `contact-diagnostic`: 신규 시험 코드의 접근 지정자/using 컴파일 오류 시도. 검사가 실행되지 않았으며 이 폴더의 복사된 results는 이전 결과이므로 판정에서 제외합니다. 오류는 시험 코드에서 수정했습니다.
- `verified-travel`: 경계 보완 전193항목 성공.
- `final-travel`: 양수 거리 제외 보완 후 최종197항목 성공.
- `r1`, `r3`, `r5`, `v2`: 관련 기존 회귀와 새 후보의 도메인/Trace 증거.
- `candidate-and-integrity.json`, `evidence-manifest.json`: 최종 소스와 증거의 hash 및 변경 범위.

## 남는 한계와 릴리스 상태

이 수정은 평면·볼록 기본 벽의 얕은 시작 접촉만 다룹니다. 깊은 관통 탈출, 복합/오목 지형을 따라 움직이는 Dash, 벽 슬라이딩 등은 새 기능으로 확장하지 않았습니다. 다른 크기·형상의 게임 콘텐츠를 추가하면 상한과 접촉 정책을 다시 검증해야 합니다.

Gameplay Trace의 Dash 물리 종료 계측은 이번에 확장하지 않았습니다. 시험은 실제 Mover.LastDashResult·물리 위치·콜백 횟수·도메인 상태로 판정합니다. 기존 JSONL 검증은 Cast/비용·Projectile 등 이미 기록되는 관련 계약을 확인합니다.

최종 사용자 H1~H4와 릴리스 결과 검토는 계속 필요합니다. H2에서 실제 PGBattlefield의 벽 접촉 이탈·평행·진입을 짧게 재확인하는 것이 좋습니다. 이번 성공은 사용자 자유 전투 또는 자동 사망·파괴 미검증 정책을 대신하지 않습니다. 별도 승인 전에는 Version Bump·push·배포하지 않습니다.
