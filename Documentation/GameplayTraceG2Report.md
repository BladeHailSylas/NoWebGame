# Gameplay Trace G2 완료 보고서

작성일: 2026-11-27 (Asia/Seoul). 승인 범위인 G2를 구현했습니다. G3+G4와 G5는 진행하지 않았습니다. 커밋·push·브랜치·Version Bump 작업은 수행하지 않았습니다.

## 구현 결과

기존 Console 문자열을 파싱하지 않고 실제 판단값과 상태 전이를 JSONL로 기록합니다. 기존 `AttackTrace`의 Root/Command/Effect/Damage ID를 유지하고 `causedByEffectId`와 세션 Entity identity를 추가했습니다. 게임의 Key, 동등성, 직렬화된 기술·Scene·Prefab 설정은 변경하지 않았습니다.

| 경계 | 기록과 책임 |
|---|---|
| 입력·AI | 실제 Player 입력 phase, Attacker 요청·큐·거절, AI 공격/배회 결정. 요청 생성이나 난수 선택을 추가하지 않음 |
| Target | 검색 조건·선택/거절·최종 root/deferred Target 준비. Origin/Destination 확정과 구분 |
| Commit | Admission, Publish/보상 후 Mana/CD/Pending snapshot, 상태 전이 및 취소 이유. Publish 뒤 관찰자 호출 전 기록 |
| 예약·소유자 | Cast delay/CD 생성·스케줄·dispatch/취소·CD 종료 및 Attacker dispose. 전체 Scheduler 감사 기능은 아님 |
| 공간 | 실제 BasePosition 입력, Origin/Destination, 설정·성공/실패. Destination Disabled 경로 포함 |
| 실행·Chain | 시작/반환/예외, 부모 Command와 원인 Effect에서 후속 Command 연결. 반환은 효과 전체 종료를 의미하지 않음 |
| Projectile/Area | 생성 객체 identity, 시작·종료 사유/위치/publish, 기존 충돌·관계 판정. Area 비활성화는 기존 재활성화 가능 계약상 종료로 바꾸지 않음 |
| Damage/Stats | 전달·수신 요청값, 관계 정책, 실제 DR/방어/AP/증폭 계산, 정수 변환, HP/Shield/SpecialShield 반영 전후, Reset |
| Entity | 이름·instanceID·layer·relationProfile 및 세션 identity, 활성/비활성/파괴 관측. 최초 활성화가 기록 시작보다 빨라도 첫 사용 시 신원 기록 |

주요 코드: `Diagnostics/Runtime/GameplayTrace/GameplayTraceHooks.cs`, `AttackTrace.cs`, `Combat/Casting/*`, `Combat/Spatial/SpatialExecution.cs`, `Combat/Stats/StatsContainer.cs`, `Combat/Effects/Runtime/*`. 새 검사는 `Assets/ExitLab/Editor/GameplayTraceCastChecks.cs`입니다.

## 보존한 경계

- **Commit 원자성:** ApplyResources/rollback 내부의 추가 작업은 scalar snapshot 복사입니다. DTO 생성·직렬화는 자원 확정/보상 뒤 수행합니다. 관찰자의 실패나 Mana 변경이 이미 확정된 Commit snapshot을 오염시키지 않습니다.
- **실제 피해:** DR 곱셈 합성·0.15 하한·연산 결합 순서·기존 정수 변환 위치를 유지했습니다. 계산에 사용한 값을 기록하며 사후 변경된 Stats로 핵심 수식을 재계산하지 않습니다. Fixed는 적용하지 않은 DR/방어 수치를 unknown으로 표시합니다.
- **사망 재진입:** HP=0/IsDead=true 반영 직후, 기존 Died 콜백 전 snapshot을 기록합니다. 콜백 위치와 예외 전파를 바꾸지 않습니다. 콜백에서 Reset한 결과는 별도 StatsReset입니다.
- **직접 실행:** NewMechanism 공통 경계에서 관측하지만 Stack Trigger 등에 루트 Mana/CD/Pending을 추가하지 않습니다. Trigger 누적·소비·payload 인과관계는 G3+G4에 남습니다.
- **기록 실패:** DTO 생성 예외도 게임으로 전파하지 않고 encodeFailed/dropped/incomplete로 표시합니다. worker I/O 실패·큐 초과가 실행 성공/실패를 제어하지 않습니다. 기존 Unity Console 자체의 예외 정책을 새 시스템이 바꾸지는 않습니다.
- **ID:** 같은 이름의 Entity는 다른 identity를 가집니다. 새 세션에서 과거 AttackTrace의 actor identity를 재사용하지 않습니다. config 변경/기록 중간 활성화는 기존 coverage 제한을 유지합니다.

## 자동 검증

원본 Unity 대신 `audit-results/pipeline-p0-a1/validation` 사본에서 Unity 6000.3.10f1 batch 검증을 수행했습니다. 사용자 최종 전투 플레이를 대신 완료했다고 판단하지 않습니다.

| 검사 | 결과 |
|---|---:|
| G2 구조화 기록·도메인 결과 비교 | 62 통과 |
| G1 기록 기반·오류·경계 회귀 | 72 통과 |
| Namespace 이관 회귀 | 229 통과 |
| Cast 및 관련 EditMode 회귀 | 874 통과 (기존 Console Trace 19 포함) |
| Cast lifecycle PlayMode | 68 통과 |
| Stack PlayMode | 313 통과 (전이101/Buff143/Trigger46/수명23) |
| Stack 기준 검사 | 24 통과 |
| Travel 통합 회귀 | 96 통과 |
| 실제 입력 경로 위임 검사 | 30 통과 |

G2는 off/on/출력 실패/큐 초과의 동일 시나리오에서 **실제 Mana·예약 수·Pending·HP·부모/후속 실행 횟수·Tick·예외 전파**를 비교합니다. 기록 내용 자체를 게임 결과의 oracle로 사용하지 않습니다. throwing Commit observer, 공간 준비 실패, 소비 뒤 취소 무환급, Mechanism 예외, 사망 콜백 Reset, 같은 이름의 Entity, 세션 재시작도 검사했습니다.

정상 JSONL 9개를 Unity serializer와 별개의 JSON reader로 줄 단위 파싱하여 순번 증가·footer·health·truncation 없음을 확인했습니다. 최종 Travel 파일의 생성 효과35개는 동일 객체 identity의 종료35개와 대응하며, Cast/Stack 파일도 각각2개 시작/2개 종료가 대응했습니다. 출력/overflow/capture 오류 시험의 incomplete는 의도한 결과이며 정상 회귀 파일과 구분합니다. 상세 파일은 `audit-results/gameplay-trace-g2/`의 `g2-results.txt`, `g1-results.txt`, `*-verified.log`, `*-verified-exit.txt`, `independent-json-check.json`, `regression-results/`에 있습니다. Unity 시작 시 기존 패키지 경로 경고와 의도적인 예외 주입 메시지를 전체 로그 무오류와 혼동하지 않았습니다.

## 플레이 항목과의 연결

| 항목 | 대조할 근거 |
|---|---|
| T01 입력·실행 | InputObserved phase → 큐/거절 → TargetPrepared → Commit snapshot → 실행 횟수 |
| T02 공간·대상 | 선택 Target 및 정책/검색 좌표 → 실행 직전 Origin → Destination 실제 입력/해석 결과 |
| T03 Pending 취소 | CommitTransition의 취소/실행 전이·refund=false, 예약 제거, 이후 실행/효과 종료 구분 |
| T05 DR | DamageRequested → DamageDecision → 실제 drProduct/drClamped/armorFactor/beforeInteger → DamageApplied |
| T10 AI·진영 | EntityObserved의 이름·진영 정보, AIChoice 대상/관계 범위, Target/수신 DamageDecision |
| T11 후속 Mechanism | 부모 command/effect → ChainRequested → 자식 실행, 객체별 EffectStarted/Ended, 충돌과 실제 피해 분리 |

T05의 Buff 기여 생성·갱신·해제 **과정 전체**, T04/T06~T09/T12의 Stack/CC/Trigger/Variable/Switch 상세는 아직 판정 근거가 완성되지 않았습니다. 실제 HP가 맞더라도 미기록 과정을 정상으로 판정하면 안 됩니다. 기존 사용자 점검표의 미실시 상태는 변경하지 않았습니다.

## 범위 및 남은 사항

- 기존 소스 24개 수정, 새 C# 2개와 meta 2개 추가. G2 시작 시 G1 기록 대비 기존 소스/애셋 차이는 없었습니다.
- 기존 Assets/Packages/ProjectSettings 파일의 삭제·이동·무승인 변경 없음. 기존 meta 보존, 전체 meta 588개 GUID 중복 없음. `Assets/PlayGroundAssets` 및 하위 파일은 수정하지 않았습니다.
- 설정·출력 상한/필터 정책은 G1 기준을 유지합니다. 원본 씬에 설정 컴포넌트를 자동 배치하지 않았습니다. 원본 Unity를 다음에 열 때 새 코드 import/컴파일이 필요합니다.
- `resourcesCaptured=false` 등 미확정 값과 누락/필터 조건은 판정 불가 근거입니다. Entity 정의/spec 및 활성 세대의 종합 snapshot, 전체 예약 delta 감사, 여러 충돌 세부 query의 전수 기록은 현재 근거보다 넓게 주장하지 않습니다.
- OFF에서도 일부 delegate/closure/인수 문자열 비용은 남습니다. 대규모 성능·메모리/identity 용량·Domain Reload ON/OFF·세션 재시작 matrix·통합 snapshot은 G5에서 검증합니다. 무할당 또는 완전한 비간섭을 일반적으로 입증했다고 주장하지 않습니다.

G2 완료 후 대기합니다. 다음 승인 단위는 **G3+G4**입니다.

## G2 후속 수정: Everything (2026-11-27)

사용자 수동 확인으로 Inspector Everything(-1)이 시작 검증에서 거부되는 문제를 발견했습니다. TraceOptions 복사본과 TraceSession.Configure에서 공통 정규화를 적용했으며 원본 설정/Scene은 변경하지 않았습니다. 단일·복합 비트 선택과 잘못된 미정의 비트 거부는 유지합니다. 같은 Everything 설정의 반복 적용은 configEpoch를 불필요하게 변경하지 않습니다.

`audit-results/trace-everything-fix/`의 검증 사본 실행 결과: 기록 기반80개(추가8개), G2 62개, Namespace229개, Cast 관련 EditMode874개 통과. SerializedObject로 Inspector의 -1 값을 설정한 PlayMode4개도 통과했습니다. 실제 JSONL의 header categories=All, SessionEnded, incomplete=false를 확인했습니다. 사용자 AI OFF/ON 두 세션 검증은 별도이며 G3+G4·Git 작업은 수행하지 않았습니다.
