# Gameplay Trace G3+G4 통합 완료 보고서

작성일: 2026-11-27. 승인된 G3+G4를 통합 구현했습니다. G5는 미착수입니다. Git·push·Version Bump는 수행하지 않았습니다.

## 구현 결과

| 범위 | 기록과 연결 |
|---|---|
| Stack 요청 | TraceRequestContext와 선택적 ITracedStackReceiver. 실제 요청 ID를 큐·재진입까지 보존하고 StackMechanism의 원인 Effect/Cast와 연결 |
| Stack 수명 | Manager + 실제 StackKey별 stateId. 수량·payload·예약 전후, 갱신/만료/종료/Dispose. 주기형 Variable의 0 상태 수명 유지 |
| Buff/Stats | 소유 기여 ID·revision·정수/퍼센트 기여 전후, 실제 Stats와 AP/DR 합성값. ordinary와 owned 구분 |
| CC | Key별 acquire/refresh/release, 전체 및 소유 제한 카운터, 실제 행동 허용 상태, 확정 후 Pending 취소 알림 |
| Trigger | 시도별 attemptId, 공간 준비 결과, 전체 수량/payload 소비, 새 직접 실행 root/effect 연결, 실행 예외·재진입·만료 |
| Variable | raw/public 수량, 배타 그룹의 실제 승자, 주기 회복, 선택된 Key·증표 |
| Switch/소비 | 수락 때 고정한 분기·Consume·수량, receipt와 Command 연결, 소비 확정·보상·폐기·재사용 noop |
| Time/종료 | 해당 Stack 예약 교체·해제, 예약 시간 수정, 소유자 정리 결과 |

새 코드: `TraceRequestContext.cs`, `StackManager.Trace.cs`, `GameplayTraceStackChecks.cs` 및 각 meta. 기존 소스 16개를 수정했습니다. Stack 상태의 실제 저장소·Key·payload·수명 정책을 대체하지 않았습니다.

## 보존한 실행 계약

- 기존 IStackable.ApplyStack 호출은 유지됩니다. Player/Enemy는 선택적 추적 인터페이스로 큐에 원인 정보를 전달합니다. 미지원 수신자는 기존 호출을 그대로 수행하고 untracedReceiver로 표시합니다.
- Stack/Stats/CC 및 소비 확정·보상 내부에는 진단용 scalar/reference만 보존합니다. VariableStorage의 내부 갱신은 Unobserved 경로를 사용하고 트랜잭션 완료 뒤 공개 상태를 기록합니다. 기록 실패는 게임 예외 처리나 소비 승인 조건이 아닙니다.
- CC 확정 기록은 기존 Pending 취소 알림보다 먼저 남깁니다. 같은 Key의 양수 갱신에 제한을 추가하지 않으며 다른 Key의 제한은 독립입니다.
- Trigger 준비 실패는 상태/payload를 유지합니다. 수량 증가 없는 새 요청도 재시도하며, 성공하면 실행할 payload를 확보한 뒤 전체 소비하고 한 번 직접 실행합니다. 소비 뒤 예외에도 복구/자동 재시도하지 않습니다. 실행 중 재진입은 다음 누적 주기입니다.
- Target/Origin/Destination, 루트 Mana/CD/Pending, Switch 증표 소비와 후속 Chain 계약을 유지했습니다. Trigger에 루트 자원 비용을 추가하지 않았습니다.
- 영구 지속시간 sentinel, disable 중 큐, 적용자 이름 기반 Key, Variable 배타 그룹 선택 규칙은 변경하지 않았습니다. 설정 epoch가 바뀌면 관측 ID만 새로 부여하며 게임 상태는 변경하지 않습니다.

## 자동 검증

원본 Unity 대신 기존 검증 사본에서 Unity 6000.3.10f1 batch 검사를 수행했습니다. 실제 사용자 전투 플레이 완료를 주장하지 않습니다.

| 검사 | 결과 |
|---|---:|
| G3+G4 상태 비교·기록 증거 | 121 통과 |
| G2 Cast 추적 회귀 | 62 통과 |
| G1 기록 기반 회귀 (Everything 수정 포함) | 80 통과 |
| Namespace | 229 통과 |
| Cast 및 관련 EditMode | 874 통과 |
| Cast lifecycle PlayMode | 68 통과 |
| Stack 전이/Buff/Trigger/수명 | 313 통과 |
| Stack 기준 검사 | 24 통과 |
| Travel | 96 통과 |
| 실제 입력 경로 위임 검사 | 30 통과 |

G3+G4는 off/on/필터/출력 실패/큐 초과에서 실제 중첩량·Stats·CC·예약 수·실행 횟수·소비 증표 결과를 대조합니다. 로그를 게임 결과의 유일한 판정 기준으로 사용하지 않습니다. 동일 Buff 갱신과 새 수명 ID, CC 독립 기여, Trigger 준비 실패·0 증가 재시도·소비 후 예외·재진입, Variable 0 상태 회복, 보상·폐기·옛 증표 재사용을 검사했습니다.

Switch는 기존 비용·고정 분기·독립 증표 중복 소비 방지·후속 Chain 검사를 위 다섯 기록 조건에서 실행했습니다. 별도로 admitted/committed의 receipt·command 연결과 지연 실행 시 분기·수량 일치를 검사했습니다.

정상 JSONL 11개, 총 10,322개 레코드를 별도 Python JSON reader로 파싱했습니다. 순번 중복/역전 없음, SessionStarted/SessionEnded, 잘림 없음, footer incomplete=false를 확인했습니다. 이 수치는 정상 결과 표본이며 의도적으로 실패시키는 fault/overflow 로그의 완전성을 주장하지 않습니다. 해당 실패 조건은 health.incomplete로 식별했습니다.

증거 위치: `audit-results/gameplay-trace-g34/`의 `g34-results.txt`, `g1-results.txt`, `g2-results.txt`, `regression-results/`, `independent-json-check.json`, `source-delta.json`. 입력 검사 첫 호출은 클래스의 namespace를 잘못 지정하여 진입점 탐색에서 실패했으며, 수정된 호출 `input-verified`는 정상 통과했습니다. 게임 코드 결함이나 테스트 실패를 숨기기 위한 재시도는 아닙니다. 예상된 예외 주입 로그와 Unity의 기존 시작 경고는 실제 회귀 실패와 구분했습니다.

## 플레이 항목별 활용

| 항목 | 과정/결과 대조 |
|---|---|
| T04 Stack | 요청 → 처리·수량 변화 → 만료/제거. 같은 stateId의 예약과 payload 확인 |
| T05 Buff·DR | 총량/기여 전후 → AP/DR 실제 합성 → G2 DamageCalculated/Applied |
| T06 CC | acquire/refresh/release → 제한 카운터 → Pending 취소 및 마지막 제한 해제 |
| T07 Trigger | 임계값 → 준비 실패/재시도 → 전체 소비 → 직접 실행·피해 → 새 누적 수명 |
| T08 Variable | raw/public·배타 승자 → 캡처 증표 → 주기 회복 |
| T09 Switch | 선택 Key/분기 → receipt 소비/보상 → 지연·후속 Chain의 고정 수량과 분기 |
| T12 복합·반복 | 요청/상태/기여/증표 ID별 교차 대조, 명시적 만료·소유자 종료 후 실제 결과 확인 |

기존 사용자의 체크리스트 결과는 바꾸지 않았습니다. 읽기 순서와 필드 해석은 [사용 안내](GameplayTraceUsage.md)의 G3+G4 절에 추가했습니다.

## 관측 한계와 G5 잔여 사항

- 기록 중간 활성화·필터 변경 이전 수명은 originKnown=false입니다. 독립 Scheduler의 clockId가 미확정이면 Tick 숫자만으로 다른 clock과 같은 순간이라고 판단하지 않습니다.
- Variable 배타 승자 기록은 현재 결과를 기록하며 winnerBefore는 unknown입니다. 앞선 동일 그룹 기록으로 대조할 수 있지만 시작 이전/필터/손실이 있으면 이전 승자는 판정 불가입니다. 여러 그룹 승자의 공개 합집합이라는 기존 규칙을 유지했습니다.
- Dispose의 batchReleased는 전체 정리 전후 집계이며 Key별 해제 중간값이 아닙니다. 일반 AP/DR 목록에는 소유권 핸들이 없으므로 Stack 소유 기여와 같은 ID를 보장하지 않습니다.
- recorder 종료와 게임 객체 teardown의 순서는 별개입니다. 정상 footer만으로 효과·Stack 전부 종료를 판정하지 않습니다. 수명 종료 검사는 Play 중 명시적으로 실행해야 합니다.
- OFF에서는 DTO/직렬화/파일 출력을 건너뛰지만 일부 delegate/closure 비용은 남습니다. 관측용 dictionary/identity 비용을 포함한 10분·5 Entity 성능/메모리 검증, Domain Reload 조합, 종합 snapshot·최종 가이드 대조는 G5 범위입니다.

기존 Assets/Packages/ProjectSettings의 삭제·이동 없음, 기존 meta 변경 없음, `Assets/PlayGroundAssets`와 `TickerRunner` 변경 없음으로 확인했습니다. 검증 사본의 최종 C#/meta는 원본과 일치합니다. 기존 파일의 BOM/줄바꿈 형식도 보존했습니다.

최대 Tick 기능은 추가하지 않았습니다. 자동 검사는 필요한 Tick을 직접 진행시켜 조건을 통제하므로 이번 구현에 필요하지 않았습니다. 원본 Unity를 다음에 열면 새 코드의 import·컴파일이 필요합니다. G3+G4 완료 후 G5 승인 전 대기합니다.
