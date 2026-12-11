# Gameplay Trace G0 구현 기준

작성일: 2026-11-25. 사용자가 설계와 권장 정책을 승인했습니다. 구현 단위는 **G0 → G1 → G2 → G3+G4 → G5**로 확정합니다. 본 문서는 G1 이후 구현 기준이며 실제 recorder 구현 완료를 의미하지 않습니다. 상위 설계는 [GameplayTraceDesign](GameplayTraceDesign.md), 이벤트 목록은 [GameplayTraceEventCatalog.csv](GameplayTraceEventCatalog.csv)입니다.

## 1. 확정 정책

| 항목 | 구현 기준 |
|---|---|
| 지원 대상 | 우선 Windows Unity 6000.3.10f1 Editor. 다른 플랫폼·개발 빌드는 미검증 |
| 기본 활성화 | 일반 실행 OFF, 최종 시험은 Play 시작부터 핵심 category 전체 ON. Console 설정과 독립 |
| 저장 | persistentDataPath/GameplayTraces 아래 세션별 UTF-8 BOM 없는 JSONL. UTC 시각+GUID 파일명, CreateNew로 기존 파일 덮어쓰기 방지 |
| 용량 | 큐 8,192건 및 encoding payload 8 MiB 이중 한도, 레코드 UTF-8 16 KiB, 세션256 MiB |
| 실패 정책 | 게임 비차단, drop-newest 및 누락 계수. encoder/IO 오류는 진단 내부에서 격리. 무한 재시도·자동 삭제·원격 업로드 없음 |
| 쓰기 | 메인 스레드에서 고정 DTO encoding, 단일 worker에 불변 문자열/바이트 전달. 1초 flush 목표, 매 레코드 sync flush 금지 |
| 종료 | 세션 종료 대기는 최대250ms 초기값. timeout은 incomplete. 게임 중 recorder를 닫을 때도 gameplay/예약을 재실행하지 않음 |
| 늦은 worker | session/path 불변. 이전 worker가 종료하지 않았으면 새 writer 무제한 생성 금지, 다음 세션은 WriterUnavailable로 표시. 게임 시작은 막지 않음 |
| 파일 한도 | 한도 초과 시 CapacityStopped. health/footer 여유를 포함해 상한을 지키며 기록 종료 불가 시 메모리 health로 불완전 상태 표시 |
| 수집 필터 | 시스템 category+detail. actor 필터는 actor/owner/target 기준이나 인과 closure 보장 없음. 최종 시험은 actor 필터 OFF |
| 성능 기준 | 대표5 Entity 부하에서 drop0, 생산 시간 p95가 frame budget의5% 이내. 60fps를 비교 기준으로 쓸 때 약0.833ms/frame. 실제 FPS/하드웨어와 함께 G5 판정 |

8 MiB는 직렬화 payload 한도이며 관리 객체 overhead를 포함한 실제 메모리 상한이라고 표현하지 않습니다. 상세 collider 목록·문자열은 개별 상한과 truncated 표기를 둡니다. 큐/record/파일 크기는 G1 경계 검사와 G5 실제 부하로 재검증하며, 손실을 감추는 핵심 이벤트 샘플링으로 예산을 맞추지 않습니다.

## 2. schemaVersion 1과 encoding

공통 envelope의 필드는 `schemaVersion`, `sessionId`, `seq`, `tickKnown`, `tick`, `clockId`, `frameKnown`, `frame`, `category`, **`eventName`**, `phase`, `reason`, `configEpoch`, `coverage`입니다. 설계 초안의 event 표기는 eventName으로 확정합니다. 실행 및 상태 식별자, 종류별 payload는 이벤트 목록과 아래 규칙을 따릅니다.

- 모든 session 내 ID와 seq/Tick은 십진 문자열 또는 명시적 진단 ID 문자열입니다. Tick unknown은 tickKnown=false 및 빈 문자열, 유효한0은 true와 "0"입니다.0/null/필드 부재를 미상 상태와 임의로 혼용하지 않습니다.
- 값의 부재는 known/present 상태로 구분합니다. serializer가 null 객체를 어떤 모양으로 출력하든 reader는 presence를 기준으로 해석합니다. 정확한 payload DTO 필드 배치는 G1에서 catalog에 맞춰 고정합니다.
- HP/수량 등 게임 int는 JSON 정수, 유효한 float/double은 JSON 숫자로 기록합니다. 비유한 값은 valid=false·invalidReason(NaN/PositiveInfinity/NegativeInfinity), 숫자0 placeholder로 남깁니다.0을 실제 결과로 판정하지 않습니다.
- 문자열 escape·유니코드·개행은 JsonUtility.ToJson의 compact 출력에 맡깁니다. Unity 객체·Dictionary·임의 사용자 클래스는 직렬화하지 않고 고정된 Serializable DTO 및 배열/값 필드만 사용합니다. 임의 object를 입력받는 범용 logging API는 만들지 않습니다.
- G0에서 JsonUtility 출력은 독립 JSON 파서로 검사한9개 double 값의 비트값을 모두 보존했습니다. 다만 JsonUtility.FromJson의 double.Epsilon 복원은 정확하지 않았으므로, **기록 검증 reader는 Unity FromJson만을 기준으로 삼지 않습니다.** 일반 DR 값은 양쪽에서 정확했습니다.
- 비교용 invariant G17 writer도 검사했지만 새 encoder를 도입할 필요가 확인되지 않아 채택하지 않습니다. G1의 추가 DTO와 실제 필드가 기존 직렬화 제약을 벗어나면 좁은 대안을 별도 검토합니다. 외부 패키지 추가 없음.
- G0 numeric 파일의 valueBits는 검증 oracle이며 모든 프로덕션 레코드에 비트 문자열을 중복 기록하라는 요구가 아닙니다. 독립 reader의 정확한 숫자 파싱 여부는 회귀로 남깁니다.

JSONL 파일 안에 예쁜 출력용 들여쓰기/원문 개행을 넣지 않습니다. 손상된 마지막 줄은 별도 실패로 보고 앞선 완전한 줄만 분석하며, 그 이후 미실행을 추론하지 않습니다.

## 3. ID와 시계 계약

| ID | 생성·유지·종료 |
|---|---|
| sessionId | 새 Play/명시적 새 세션마다 GUID. 기존 AttackLog/DelayScheduler 게임 관련 카운터를 초기화하지 않음 |
| seq | 선택 이벤트의 encoding/enqueue 시도 전1부터 증가. drop/encoding failure는 gap으로 관측. 필터 제외는 seq 없이 filtered count |
| root/command/effect/damage | 기존 AttackTrace 값 보존, sessionId와 함께 해석. causeSeq/causedByEffectId 추가로 Chain 원인 보완 |
| requestId | Stack 요청 접수마다 하나. 재진입 큐 전달에서 새 요청으로 재발급하지 않고 같은 요청 ID 유지 |
| stateId | 소유 Manager 생애+실제 StackKey의 상태 생애. 갱신/예약 교체는 유지, 완전 종료 후 생성은 신규. periodic Variable의0 저장은 종료와 다름 |
| attemptId | Trigger 임계값 준비 시도마다 새 ID. 실패 후0 증가 재시도도 새 attempt |
| receiptId | 동일 VariableConsumption 객체에 하나. Chain 공유·완료 후 no-op는 같은 ID, 새 캡처는 새 ID |
| contributionId | Buff/CC 소유 기여 handle에 하나. rollback/해제/Dispose는 이유와 phase 구분 |
| entityLifeId/definitionId | 진단 레지스트리의 세션 identity. Unity instanceID/이름/asset GUID는 설명 필드이며 게임 동등성을 바꾸지 않음 |
| clockId | 관측한 Ticker 객체/시간축별 identity. tick 인수가 있으면 우선 기록하고 다른 clock을 한 축으로 합치지 않음 |

tick 인수만 있고 clock을 확정할 수 없으면 tickKnown=true, clockKnown=false로 둡니다. enqueue 시각과 실제 처리 tick을 별도 필드로 남깁니다. G0의 시계 실험은 unknown/0/서로 다른 clock ID 표현 검사이며 실제 여러 Ticker에 hook을 설치한 시험은 아닙니다.

Seq는 관측 배출 순서입니다. 임계 구간에서 지역값을 캡처했다가 확정 후 배출하는 경우 capturedTick/operationId/phase를 남깁니다. 콜백 재진입과 과거 snapshot을 seq만으로 다시 실행 순서로 재구성하지 않습니다.

기록을 껐다 켜면 진단 상태 registry의 coverage generation을 전환하고 기존 활성 상태를 originKnown=false로 다시 관측합니다. 기록이 없던 동안 같은 Key가 제거·재생성됐는지 알 수 없으므로 옛 stateId를 확실한 연속 수명처럼 재사용하지 않습니다. category filter 변경도 해당 생애 추적 범위의 연속성을 표시합니다. 진단 identity 추적을 위해 꺼진 상태에서 gameplay collection을 매 Tick 순회하지 않습니다.

## 4. Stack 요청 전달과 G3+G4 통합 경계

권장 구체안은 기존 `IStackable.ApplyStack`을 보존하고 진단용 보조 인터페이스 `ITracedStackReceiver`와 값 타입 `TraceRequestContext`를 추가하는 것입니다. 이름은 G1/G3+G4 구현 시 충돌 검사를 거쳐 고정합니다.

1. StackMechanism은 대상의 보조 인터페이스 지원 여부를 확인하여 기존 CastTrace/cause를 포함한 요청을 전달합니다. 미지원 대상은 기존 IStackable 호출을 그대로 사용하고 coverage를 알 수 없는 경로로 표시합니다. 원래 게임 호출의 예외를 새 catch로 삼키지 않습니다.
2. PlayerEntity/EnemyEntity의 진단 overload는 기존 queue 경로를 공유합니다. 진단 인수 때문에 기존 tick/amount/payload/duration의 의미를 바꾸지 않습니다. Actor 이름과 StackKey의 캡처 applierName을 별도로 기록합니다.
3. StackDelta에 선택적인 readonly 진단 context를 추가하고 기존 생성자는 default로 호환합니다. Metadata 정수·Key 동등성·StackDefinition 직렬화는 그대로입니다. 초기 CharacterVariables와 임시 Enemy Trigger의 요청은 initialization/temporary source로 식별합니다.
4. Manager는 request→state→contribution/receipt/attempt 관계를 관측합니다. 준비 성공 후 소비된 state와 새 Trigger root를 연결합니다. payload는 기존 정수 합산 그대로이며 원인 배열을 payload 안에 넣지 않습니다.
5. Variable0/충전, 소비 증표 보상, Trigger 준비 실패/소비 확정/재진입이 같은 state lifecycle을 공유하므로 G3+G4를 통합 구현합니다. 내부 작업은 Stack 요청→Buff/CC→Variable/receipt→Trigger 순으로 하되 중간 회귀를 수행합니다.

진단 API의 기본값/disabled 경로는 값 복사와 빠른 gate 수준이어야 합니다. 객체/스냅샷/문자열 확장은 gate 뒤에서만 수행합니다. 새로운 global currentTrace나 게임 이벤트 구독 계층을 만들지 않습니다.

## 5. 이벤트 카탈로그 사용 규칙

[CSV 목록](GameplayTraceEventCatalog.csv)의54개 eventName을 G0 기준으로 고정합니다. 공통 envelope는 모든 행에 적용하며 RequiredFields는 사건별 추가 필드입니다. unknown 또는 적용 불가인 필드에는 known/present로 이유를 드러냅니다. 요청값을 applied 값으로 그대로 복사하지 않습니다.

카탈로그의 producer는 기록 경계를 소유한 기존 코드입니다. 상태 getter/순수 계산 함수 호출마다 자동 기록하는 의미가 아닙니다. category 이름은 InputAI, CastCommit, Mechanism, Stack, Buff, CC, Trigger, VariableSwitch, Stats, Lifetime, Time, Scenario, Health로 고정합니다. 기존 설계의 Time 관측을 독립 분류로 명시하되 예약 조회 전체를 기록하지 않습니다.

하나의 원자 operation에서 서로 다른 phase가 있으면 operationId로 묶습니다. 예를 들어 CastAdmission(provisional), ConsumptionChanged(provisional), CastCommitted/ConsumptionChanged(committed) 또는 CastCompensated/ConsumptionChanged(rolledBack)입니다. 확정 전 구간의 실제 관측 호출은 넣지 않고, 순수 지역 snapshot을 안전한 확정/보상 이후 배출합니다. phase는 당시 캡처값의 의미이며 배출 위치가 곧 게임 상태 변경 시점이라는 뜻은 아닙니다.

## 6. 변경 경로 기준

아래는 후속 단계의 변경 후보 목록이며 이번 G0에서는 원본 코드에 적용하지 않았습니다. 같은 파일이 여러 단계에서 바뀔 수 있으므로 단계별 diff를 따로 검토합니다.

| 단계 | 예상 경로·파일 | 허용 목적 |
|---|---|---|
| G1 | `Assets/Scripts/Diagnostics/Runtime/GameplayTrace/` 신규 DTO/설정/세션/queue/writer/health/identity, 필요한 Editor lifecycle 보조, `Assets/ExitLab/Editor/GameplayTrace*Checks.cs` | 독립 recorder와 검증. 기존 파일 이동·asmdef 추가 없음 |
| G2 | Diagnostics/Runtime의 AttackTrace, 필요 시 AttackTraceSettings | Console 호환·구조화 경계 연결, gate·명시 context |
| G2 | Combat/Casting의 Attacker, CastCommit, CommandCollector, CastPreparation, SkillRunner, SkillUtils, SkillCommand/CastContext의 필요한 진단 전달 | 입력/Commit/보상/Pending/Chain 기록. 반환·자원·취소 계약 불변 |
| G2 | Combat/Spatial/SpatialExecution, Combat/Targeting의 TargetResolver/RelativeTargetResolver/ExplicitAttackTarget/TargetPolicy/RelativeHitQueries | 준비·선택·거부·공간 값 기록 |
| G2 | Combat/Effects/Runtime의 ProjectileEntity/AreaEntity 및 실제 생성 Mechanism, Combat/Mechanisms/DamageMechanism, Combat/Interaction/InteractionFilter, Combat/Stats/StatsBridge/StatsContainer | 효과 수명·원인·실제 피해 snapshot |
| G2 | Entities/Player/PlayerEntity, Entities/Enemy/EnemyEntity, Prototypes/Enemy/TemporaryEnemyBrain | 입력 phase/AI/lifecycle 관측. 기존 AI 지원 범위 확대 없음 |
| G3+G4 | Combat/Mechanisms/StackMechanism, PlayerEntity/EnemyEntity, Diagnostics의 보조 인터페이스, Combat/Stacks/Runtime의 StackManager/StackDelta/StackTriggerExecutor | queue 요청 cause, 상태 생애, 소비→직접 실행 연결 |
| G3+G4 | Combat/Actions/ActBridge, Combat/Stats/StatsContainer.Buffs 및 일반 Buff 변경 경계 | 소유 기여·카운터·반올림·실제 상태 전후 |
| G3+G4 | Combat/Stacks/Runtime의 VariableStorage/VariableConsumption, Combat/Casting/SwitchSelection/CommandCollector/Attacker, Mechanisms/SwitchMechanism | 공개/배타 선택·소비 증표·보상·후속 분기 관측 |
| G2/G3+G4 | Systems/Time/DelayScheduler의 변경 경계와 owner별 예약 취급 | reservation/Delta 변경값, 게임 Tick·예약 순서 변경 없음 |
| G5 | 기존 플레이 가이드·점검표, ExitLab 신규/기존 검사, 필요 시 PlayGroundAssets의 승인된 시험용 구성 | 사용법·health·marker와 비간섭·성능 검증 |

G1 초기 snapshot은 안전한 값 DTO와 제한된 관측 계약만 준비하고 실제 도메인 채우기는 G2/G3+G4에서 수행합니다. 내부 컬렉션을 매번 reflection으로 순회하는 inspector 도구를 기본 구현으로 삼지 않습니다. private 값을 노출해야 하면 읽기 전용 내부 snapshot 메서드로 제한하며 게임 의사결정 API를 새로 만들지 않습니다.

## 7. G1 이후 검증 게이트

- G1: 실제 bounded queue의 record/byte 상한, UTF-8 크기, filtered/drop/encode fail 구분, 정상/timeout/fault 종료, 파일 충돌, session reset, header/footer/독립 reader 검사. G0 파일 실험이 이 구현 검사를 대체하지 않습니다.
- G2: 기존 Trace19개 호환, Cast874/68, Travel96, 입력30. ILogger/Console 실패·writer fault가 게임 예외/보상 경계를 바꾸지 않는지 별도 실제 상태 oracle 사용.
- G3+G4: Stack313+기준24를 바탕으로 trace off/on/filter/fault 비교. Key 갱신·새 수명, periodic0, receipt 공유·보상, Trigger 실패/0재시도/전체 소비/재진입과 cause 관계 검사.
- G5: Domain Reload ON/OFF, Play/scene 재시작, registry 정리·기록 중간 활성화, UI 경로/health,5 Entity10분 부하. Unity Profiler로 실제 allocation/frame·GC·producer 시간과 IO 대기 여부 측정. trace 내용을 trace 자체로만 검증하지 않음.

세션 중 writer가 죽거나 큐가 넘쳐도 “게임은 같은 결과, Trace는 불완전”이어야 합니다. 의미적 동등성 검증은 고정 seed·입력·Tick 순서에서 도메인 값, 예약, 실행 횟수, 예외 계약을 비교하며 wall-clock과 물리 프레임 전체의 완전 동일성을 주장하지 않습니다.

G0 이후 단계에서는 각 단위 완료를 보고한 뒤 대기합니다. 커밋·push는 사용자 명시 요청 시에만 수행합니다. Version Bump·릴리스 작업은 여전히 별도 승인 대상입니다.
