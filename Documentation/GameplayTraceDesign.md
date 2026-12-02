# Gameplay Trace System 조사 및 최소 도입 설계

작성일: 2026-11-25. 상태: **설계·권장 정책 승인, G0~G2 완료, G3+G4 승인 대기**. 현재 NoWebGame namespace 이관 및 DR 수정이 반영된 로컬 코드를 기준으로 합니다. 코드·애셋·패키지·버전·Git 변경 및 Unity 실행은 이번 조사에 포함하지 않았습니다.

## 1. 권장 방향과 판정 모델

기존 AttackTrace의 명시적 전달 방식과 실행 ID를 재사용하고, `NoWebGame.Diagnostics.Runtime` 아래에 작은 기록 계층을 추가하는 안을 권장합니다. 파일 출력은 Unity Console과 분리하고, 실행 흐름과 독립 상태 수명을 서로 다른 ID로 연결합니다. 기존 문자열 로그를 파싱하여 상태를 복원하는 방법은 핵심 근거로 사용하지 않습니다.

v0.2 목표는 **누가 무엇을 요청했고, 어떤 판단을 거쳐, 무엇이 실제로 바뀌었는지 수동으로 대조할 수 있는 기록**입니다. 자동 성공 판정이나 게임 실행 제어를 도입하지 않습니다.

| 과정 판정 | 결과 판정 | 분류와 예 |
|---|---|---|
| 부합 | 부합 | 정확한 Key를 한 번 소비하고 의도한 후속 효과가 한 번 발생 |
| 부합 | 불일치 | DR 기여·합성·분기가 맞지만 실제 HP 변화가 기대와 다름 |
| 불일치 | 부합 | CC를 중복 획득·중복 해제하여 최종 카운터만 우연히0 |
| 불일치 | 불일치 | 잘못된 Key 소비 후 잘못된 대상에 효과 적용 |
| 어느 한 축이라도 근거 부족 | 별도 유지 | 판정 불가. 확인한 축의 결과는 보존하되 위 네 분류로 억지 배정하지 않음 |

정상적인 거부·준비 실패·미발동도 사전 조건에 따라 올바른 과정/결과일 수 있습니다. `ExecuteReturned`는 명중·피해·효과 종료 성공을 의미하지 않습니다. 기록이 없다는 것만으로 미실행을 증명할 수 없습니다. 기록 지점 자체가 빠진 경우는 seq 연속성만으로 탐지하지 못하므로, 항목별 필수 근거와 수동 관측을 함께 사용합니다.

## 2. 기존 구현 조사

아래 경로는 저장소 기준입니다. 모든 메서드 호출을 나열하지 않고 진단에 영향을 주는 경계를 정리했습니다.

| 실제 근거 | 현재 구조와 범위 | 재사용 및 부족한 점 |
|---|---|---|
| `Assets/Scripts/Diagnostics/Runtime/AttackTrace.cs:13` | AttackId, CommandId, ParentCommandId, EffectId, DamageId, CasterId/이름. Root→Command→Effect→Damage 값 전달 | 실행 계보 재사용. Command()는 부모 Command를 남기지만 기존 Effect/Damage ID를 초기화하므로 명중→자식 명령의 정확한 원인 이벤트 연결은 별도 필요 |
| 같은 파일 `AttackLog:31` | Interlocked ID/seq, 글로벌 Tick, Enabled/Detail/CasterFilter, Debug.Log 문자열 | Console 전용. seq는 필터 통과 후 부여되며 세션 파일·누락 계수·명시적 세션 초기화가 없음. Write 호출 전에 문자열 보간/Describe가 평가되어 꺼져 있어도 비용 발생 가능 |
| `AttackTraceSettings.cs:10` | 단일 활성 설정 소유자, Update마다 Console 설정 적용 | 활성화 UI 패턴 재사용 가능. 파일 기록 정책을 기존 OnDisable의 Console OFF와 묶지 않음 |
| `Combat/Runtime/Context.cs:93` | ILogger의 Info/Warn/Error, Logger가 `[Player:이름]` 접두사로 Unity Debug 출력 | 사람용 메시지는 유지. 구조화된 상태 전이의 대체 수단이 아님 |
| `Combat/Casting/Attacker.cs:158,283`, `CommandCollector.cs:65` | 입력/거부/Target 준비, 자원 적용·보상, Publish, Enqueued/Scheduled/Dispatch/Cancelled | 기존 경계를 유지하며 요청·검사·최종 자원 스냅샷 추가. CommitId는 준비된 CommandId를 사용함 |
| `CastCommit.cs:15`, `SkillRunner.cs:40` | Prepared→Committed→Executing→Returned/Cancelled/Exception/Aborted. Pending은 실행 진입 또는 종료에서 해제 | Commit 수명과 효과 수명을 분리한 계약 그대로 재사용. 파일 레코드로 명확한 전후 전이 필요 |
| `SkillUtils.cs:15`, `Spatial/SpatialExecution.cs:18` | Chain에 Trace 전달, 직접 실행에도 새 Root 생성, Target/Origin/Destination 준비 | ChildIndex/Source 재사용. ParentEffect 및 causeEvent, Disabled Destination 성공도 명시적으로 남길 필요 |
| `Effects/Runtime/ProjectileEntity.cs:100`, `AreaEntity.cs` | TravelEnded, AreaStarted/Query/Ended, 충돌·관계 로그 | 효과의 실제 수명 연결 가능. 명령 반환과 투사체/Area 종료를 구분해야 함 |
| `Mechanisms/DamageMechanism.cs:24`, `Interaction/InteractionFilter.cs:33`, `Stats/StatsContainer.cs:100` | 전달, 수신 정책, raw/calculated, HP/Shield 전후, 상세 DR/방어 수식 | 결과 근거 재사용. 문자열 대신 계산 당시 지역값을 구조화. 현재 DamageMath는 뒤에서 TotalDamageReduction을 다시 조회하므로 실제 적용 시점의 값과 구분 필요 |
| `Mechanisms/StackMechanism.cs:37`, Player/Enemy의 ApplyStack | Caster.name과 Transform으로 Key 작성 후 Entity→Manager 큐. AttackTrace는 이 경로에 전달되지 않음 | 가장 큰 인과 단절. StackDelta에는 현재 Key/Amount/Metadata/DurationOverride만 있음 |
| `Stacks/Runtime/StackManager.cs:55,89,153,235,294,560` | 큐→수량 clamp→예약 교체→Buff/CC/Variable/Trigger 확정. 반복 처리·만료·재진입·파괴 경계 | 상태 전이 전용 기록이 거의 없음. 일반 경고/예외만으로 요청·기여·소비의 대응을 판정하기 어려움 |
| `StackTriggerExecutor.cs:20` | 새 Root().Command().Effect(), 공간 준비, Manager 소비 후 직접 실행. 준비 실패/본문 예외는 Debug | 누적 원인 및 Stack 수명과 연결되지 않음. 새 실행 루트는 유지하되 소비된 상태와 명시적으로 연결 |
| `Actions/ActBridge.cs:139`, `Stats/StatsContainer.Buffs.cs:33` | CC 소유 handle, Buff 기여/revision 및 Commit/Rollback. CC 확정 후 Pending 취소 알림 | 소유 기여와 실제 카운터/능력치 변화 기록 필요. 확정 구간에 사용자 delegate를 넣으면 안 됨 |
| `VariableStorage.cs`, `VariableConsumption.cs`, `SwitchSelection.cs`, `StackManager.ConsumptionChange` | raw/public/배타 winner, 정확한 Key 선택, 캡처 Amount, 공유 소비 증표, Begin/Complete/Rollback/Dispose | 선택 사유·소비 증표·잠정 변경/확정을 구분할 기록 필요. Tell()의 Console 출력은 충분하지 않음 |
| `Systems/Time/Ticker.cs`, `DelayScheduler.cs` | Tick Step과 예약/Delta/남은 시간. DelayId는 갱신마다 교체 가능 | Tick은 입력 인수 우선 사용. 예약 ID를 상태 수명 ID로 사용하면 갱신과 새 주기를 혼동함 |
| `Prototypes/Enemy/TemporaryEnemyBrain.cs:66`, `ExitLab/Editor/AttackTraceChecks.cs` | AI 공격 판단은 Trace, 일부 이동 판단은 Debug. 기존 Trace 검사19개가 Console 구독 사용 | AI 선택/입력 시작을 연결. 기존 Console 호환 검사는 유지하고 독립 sink 검사를 추가 |

StackKey 동등성은 **정의 객체+applierName**이며 Transform은 비교하지 않습니다. StackDefinition.ID는 문자열 GUID 기반이지만 런타임 임시 정의는 비어 있을 수 있고 복제 정의의 값도 동일성으로 단정할 수 없습니다. 진단을 위해 게임의 Key 동등성을 바꾸지 않습니다.

## 3. 권장 구성과 책임

새 파일의 권장 위치는 `Assets/Scripts/Diagnostics/Runtime/GameplayTrace/`, namespace는 `NoWebGame.Diagnostics.Runtime.GameplayTrace`입니다. 기존 파일 이동·namespace 재개편·assembly 분리는 포함하지 않습니다. 클래스명은 구현 시 최소 수로 조정합니다.

| 구성 | 책임 | 하지 않는 일 |
|---|---|---|
| TraceSession/Settings | 세션 시작·종료, category/detail 설정, 파일 경로·기록 상태·카운터 노출, 시험 구간 marker | 게임 Tick/예약 생성, 시전 성공 판정 |
| GameplayTrace facade | Enabled gate, 명시적 진단 context, 순번, 값 스냅샷 검증, 예외 격리 | 이벤트 구독자를 호출하거나 기록 성공 여부를 게임 분기에 반환 |
| TraceIdentity registry | Entity 생애·정의·Stack 생애·소비 증표의 진단 ID, 원인 연결 | gameplay Key 대체, 강한 참조의 무제한 보관 |
| 고정 DTO/encoder | schemaVersion, 공통 envelope, 종류별 숫자/enum/문자열 payload | Unity 객체 직렬화, 임의 getter/reflection/ToString 실행 |
| bounded queue + single file writer | 제한된 버퍼, 순서 보존, 비동기 일괄 쓰기·flush, 출력 실패 집계 | 메인 스레드 디스크 대기, 소비자가 게임 객체 조회 |
| TraceHealth | dropped/failed/filtered/lastWritten/lastFlushed, 마지막 오류·상태. Inspector에서 확인 | 손실을 정상 실행 또는 자동 판정으로 은폐 |

Unity Console 출력은 기존 AttackLog 호환 옵션으로 유지하되 파일 기록은 독립 설정을 사용합니다. 기존 `Application.logMessageReceived` 수집을 주 경로로 삼지 않습니다. 초기 이행 시 legacy 문자열을 보조 레코드로 남길 수 있지만 T01~T13 핵심 근거는 타입이 정해진 이벤트로 기록해야 합니다. 같은 경계의 구조화 이벤트와 Console 미러는 같은 event ID를 참조하고 별도 도메인 실행으로 세지 않습니다.

### 기록 형식과 읽기 경로

| 후보 | 장점 | 비용/제약 | 결론 |
|---|---|---|---|
| JSON Lines | 한 줄씩 검색·파싱, 이벤트별 payload, 손상된 마지막 줄과 앞선 완전한 줄 분리 | 문자열/수치 encoding 비용, 장시간 용량 | v0.2 권장 |
| CSV | 단순한 표·스프레드시트 열람 | 가변 상태/다중 ID/중첩 데이터 표현이 불편 | 필요할 때 사후 변환 |
| 일반 텍스트 | 기존 로그와 비슷함 | 필드 의미·누락·버전 호환이 불명확 | 보조 Console만 |
| binary/DB | 압축·대량 질의 확장 가능 | 전용 해석 도구·의존성·수명 관리 증가 | v0.3 이후 |

기존 manifest에 Newtonsoft 직접 의존은 없습니다. v0.2는 추가 패키지 없이 고정 DTO와 현재 Unity JSON 모듈을 우선 검증합니다. 직렬화는 메인 스레드에서 선택된 이벤트만 처리하고, worker에는 완성된 UTF-8 line 또는 불변 문자열만 넘깁니다. worker에서 Unity API를 호출하지 않습니다. long 정밀도·유니코드·escape·round-trip double·비유한 값 처리는 G0 실험 통과 조건이며, 미충족 시 필요한 좁은 encoder로 대체하고 패키지 추가는 따로 합의합니다.

제안 파일: `Application.persistentDataPath/GameplayTraces/<UTC시각>_<sessionId>.jsonl`. 실제 절대 경로는 설정 컴포넌트에 표시하고 UTF-8로 저장합니다. 경로와 플랫폼 접근성은 G0에서 대상 Windows Editor 기준 확인합니다. 일반 편집기에서 `sessionId`, `stateId`, `rootId`, `damageId`로 검색하고 PowerShell `Get-Content ... | ConvertFrom-Json` 등으로 필터링할 수 있습니다. 대용량 파일은 전체 메모리 로드보다 줄 단위로 읽습니다. 전용 뷰어/시각화는 만들지 않습니다.

## 4. 레코드와 식별자

### 공통 envelope

| 필드 | 의미 |
|---|---|
| schemaVersion/sessionId/seq | 스키마와 세션 내 전역 순번. seq는 선택된 이벤트의 기록 시도 시점에 부여 |
| tickKnown/tick/clockId/frame | 도메인 메서드에 전달된 Tick 우선. 없으면 알려진 현재 시계 snapshot, 초기화 전은 unknown. 다른 Ticker를 동일 시간축으로 합치지 않음 |
| category/event/phase/reason | 분류와 안정된 이벤트명. requested/prepared/provisional/committed/rolledBack/rejected/ended 등 구분 |
| configEpoch/coverage | 적용 중 기록 설정과 수집 범위. 중간 활성화·필터링·불완전 원인 연결 표시 |
| rootId/commandId/parentCommandId/effectId/damageId | 기존 AttackTrace의 값, sessionId와 함께 해석 |
| causeSeq/requestId/stateId/receiptId | 원인 이벤트, 요청, 독립 상태 생애, 소비 증표. 여러 원인은 연관 이벤트들의 관계로 표현 |
| actorId/targetId/ownerId/definitionId | 적용자·대상·상태 소유자·정의의 진단 식별자. 이름/Unity instance ID는 설명 메타데이터 |
| requested/decision/before/after/applied | 요청값, 판정 근거/선택값, 확정 전후, 실제 반영값. 없는 값은 presence/known 상태로 구분하며0을 미상으로 쓰지 않음 |

ID의 JSON 표현은 큰 정수 정밀도 손실을 피하도록 문자열을 권장합니다. Tick/seq도 같은 정책을 적용하면 도구에서 정렬할 때 숫자 변환이 필요함을 문서화합니다. 피해·배율 등 수치는 숫자로 기록하고 NaN/Infinity는 `valueValid=false`와 별도 이유로 표현합니다. 임의의 긴 문자열은 길이를 제한하고 `truncated=true`를 남깁니다.

예시(설계용, 실제 관측 결과가 아님):

```json
{"schemaVersion":1,"sessionId":"s-example","seq":"42","tickKnown":true,"tick":"180","clockId":"clock1","category":"Stack","event":"StackChanged","phase":"committed","requestId":"q9","stateId":"st3","ownerId":"e1","actorId":"e4","definitionId":"d2","causeSeq":"40","requested":{"delta":2},"decision":{"max":3,"afterAmount":3},"before":{"amount":2},"after":{"amount":3},"applied":{"delta":1},"configEpoch":1}
```

### ID 수명과 연결 규칙

1. **실행 흐름:** AttackId를 rootId로 매핑합니다. Chain은 기존 ParentCommandId와 함께 `causedByEffectId`/causeSeq를 추가합니다. Projectile/Area는 생성에 사용된 effectId 및 별도 effectInstanceId로 시작/종료를 묶습니다. CommitId=CommandId는 기존 계약대로 유지합니다.
2. **Stack 요청:** 입력마다 requestId를 부여하여 큐 수집·처리·거부·재진입 지연을 연결합니다. 원인이 없는 초기 CharacterVariables·환경 요청도 `source=Initialization/Environment/Unknown`으로 드러내며 가짜 Cast를 만들지 않습니다.
3. **Stack 수명:** `(owner 생애 ID, 실제 StackKey)`에 stateId를 부여합니다. 갱신·상한 재적용·DelayId 교체는 같은 생애, 완전 제거/만료/Trigger 소비 후 재생성은 새 생애입니다. 수량0이라도 주기 Variable 저장/예약이 살아 있으면 같은 생애입니다.0만 보고 종료를 선언하지 않습니다.
4. **다중 원인:** 동일 stateId의 RequestApplied 이벤트들이 각각 causeSeq/rootId를 가집니다. TriggerConsumed는 stateId와 준비 attemptId를, 새 Trigger 실행 Root는 그 소비 이벤트를 참조합니다. 전체 누적 원인 배열을 매 이벤트 복사하지 않고 stateId로 역추적합니다. 마지막 요청만을 전체 payload의 원인으로 표시하지 않습니다.
5. **증표/기여:** VariableConsumption 객체의 receiptId는 Chain 공유 동안 동일합니다. Buff/CC는 stateId와 contributionId를 연결하며 갱신은 기여 identity/revision을 보존하고 완전 종료는 닫습니다. rollback 때문에 임시 기여가 만들어졌다가 사라지는 것도 committed와 구분합니다.
6. **Entity/정의:** Entity 재생성 때 새 entityLifeId, 이름 변경은 metadata 변경. StackKey의 적용자 이름 캡처값과 실제 actorId는 둘 다 기록합니다. 같은 이름의 다른 Entity가 게임상 같은 Key가 되는 경우를 진단으로 숨기지 않습니다. definitionId는 세션 진단 identity이며 asset GUID/StackDefinition.ID/이름/type을 설명으로 붙입니다. runtime 정의도 유일하게 구분합니다.
7. **중간 활성화:** 기록 시작 시 기존 상태를 관측하면 `StateObserved(origin=unknown, sinceEnable=true)`로 등록합니다. 이를 정상 생성으로 위조하지 않습니다. 전체 수명 검사는 새 Play 세션부터 기록하는 것을 기본으로 합니다.

진단 ID는 기존 동등성/hash/랜덤/예약/공개 API의 게임 조건에 사용하지 않습니다. 진단 registry가 포화되면 기록 손실로 표시하고 게임 상태 등록은 계속됩니다. session/scene 종료·상태 종료 시 registry를 회수하고 ID는 같은 세션에서 재사용하지 않습니다.

### Stack 경계의 최소 변경안

현재 IStackable→Player/Enemy→StackDelta 경로에 원인 정보가 없으므로 파일 sink만 추가해서는 인과관계 요구를 충족하지 못합니다. 기존 호출 시그니처를 유지하면서 **선택적인 진단용 요청 context를 전달하는 overload/좁은 보조 인터페이스**를 추가하는 안을 권장합니다. StackMechanism에서 이미 가진 CastContext.Trace를 넘기고, 기존 호출은 default unknown으로 동작하도록 합니다. 구체 경로와 호출 수는 구현 G0에서 확정합니다.

StackMetadata는 현재 payload 정수이므로 진단 데이터를 그 정수에 섞지 않습니다. StackKey/StackDefinition 직렬화 필드도 변경하지 않습니다. 전역 currentTrace/ThreadStatic을 원인 전달로 사용하지 않으며, 기존 StackDelta의 큐·재진입·초기화 동작은 유지합니다. Trigger executor는 선택적 진단 context만 받아 준비/소비 이벤트를 연결하고 루트 Commit을 만들지 않습니다.

## 5. 시스템별 최소 기록 경계

아래는 v0.2 필수 범위입니다. 모든 Tick/메서드 호출, 모든 물리 후보의 상세 목록은 기본 기록에서 제외합니다.

| 분류/기록 지점 | 최소 데이터 및 과정 근거 | 별도 결과 근거 |
|---|---|---|
| Input/AI — Player 입력 callback, BeginInput, AI 선택 | 입력 phase/slot, actor, 요청 Tick, 선택 대상·관계·거리, 허용/거부 이유. AI가 대상 없음/공격 불가일 때도 필요한 판단 결과 | 수집 requestId, 후속 Root 유무. 입력은 생성됐으나 거부된 경우를 구분 |
| Cast/Target — TryValidateRootRequest, CaptureVariable, TryPrepareRoot | 비용 요청, 현재 Mana/CD/Pending, 대상 mode/policy/range, 선택 target, 준비 결과 | Prepared와 Commit 수락 또는 거부; Target 준비를 자원 확정으로 표시하지 않음 |
| Commit — TryAcceptRoot/ApplyResources/보상/Publish | operationId, 전후 Mana/CD/Pending, Delay/due, receipt. tentative와 보상, 거부 사유 | Publish 이후 최종 자원 snapshot, 실패 시 복원 snapshot. 이후 취소는 refund=false |
| Dispatch/Mechanism — Collector, Runner, SpatialExecution, 직접 Execute 경계 | 예약 처리 Tick, lifetime 재검사, Target/Origin/Destination, 입력 Damage snapshot, 실행 종류 Root/Chain/Trigger | Returned/Rejected/Exception 및 effectInstance 생성/종료. 반환을 명중 성공으로 표현하지 않음 |
| Chain/Projectile/Area — SkillUtils와 효과 lifecycle | 부모 effect·trigger·childIndex, 원인 hit/exit, hit target, 종료 cause/position/publish 여부 | 자식 명령 수락/거부, 실제 후속 횟수, 중복 종료 억제. 물리 쿼리는 수량/결정 요약 우선 |
| Stack — Enqueue/SwapAndApply/ApplyStackCore | requested delta/payload/duration, requestId, 실제 처리 Tick, 재진입 defer, before/max/clamped-after, definition/applier/owner | committed amount/payload/예약 교체, rejected/rolledBack. 수량 증가0인 갱신도 기록 |
| Buff — PrepareBuffChange, Manager 확정/제거/Dispose | base×value×total, 반올림 전후 기여, handle/revision, before/after contribution | 실제 Attack/Armor/Speed 전후, AP/DR 기여와 총 배율. 준비값만으로 적용 성공 판정 금지 |
| CC — Acquire/Release, NotifyCCCommitted, legacy Apply/Remove | state/contribution, fresh/refresh/release, 소유/전체 카운터 전후 | CanMove/CanAttack 및 Pending 취소 원인. refresh에서 실제 획득 여부와 중복 release 무효 결과 |
| Trigger — ApplyTrigger/TryPrepare/소비/ExecutePrepared | amount/threshold/payload 전후, attemptId, 실패 사유, 소비 확정 이벤트 | 새 root 연결, ExecuteReturned/Exception. 준비 실패는 retained, 소비 후 예외는 restored=false. 재진입은 새 request로 다음 처리 Tick과 연결 |
| Variable — Storage 변경/주기 완료/TrySelect | raw/public/winner 변화, 적용자 정렬 선택, captured amount/key, 주기 예약 | 최종 공개/비공개 수량, 충전 후 값,0 상태 보존 여부. 충전을 새 외부 적용으로 오인하지 않음 |
| Switch/소비 — SwitchSelection, ConsumptionChange | 선택 branch/index/default, Consume, receiptId, captured amount, availability, Begin 잠정값 | Complete/Consumed, Rollback/복원, DiscardOnDispose, 이미 소비한 증표의 no-op. 후속이 새 수량을 재소비했는지 확인 |
| Damage/Stats — DamageMechanism→Filter→ApplyDamage | damageId, 요청 attack/value/type/AP/amplitude, 관계 허용, raw, armor factor, DR 합성 전후/하한, 정수화 전후 | HP/Shield/SpecialShield 실제 전후, dead, Died 알림. Fixed의 bypass와 무효/음수 요청 거부 명시 |
| Lifetime — OnEnable/Disable/Destroy, Dispose | actor generation, 활성 상태, 취소 이유, 큐·소유 효과·예약 count 요약 | 종료 후 실제 count, 다른 Entity 상태와 분리. disable을 Dispose로 기록하지 않음 |
| Scenario — 수동 시작/종료 marker, 선택 Entity snapshot | testId(T01 등), runId, 시험 설정, 활성 category/filter/coverage | 전후 HP/Mana/DR/CC/Pending/Stack 요약. 의도된 periodic/영구 상태도 표시 |

DR 수식은 실제 계산 경로의 지역값을 기록합니다. 진단 때문에 DamageReduction이나 관계 선택을 다시 실행하여 별도의 결과를 만들어서는 안 됩니다. 일반 목록형 DR도 기여 변경 또는 시험 snapshot에 포함하여 Stack 소유 기여만으로 결과를 설명하지 않습니다.

예약은 관련 operation에서 DelayId/만료·주기 종류/due/Delta를 기록합니다. ModifyDelta가 사용하는 경로는 변경 이벤트도 기록하되 모든 IsCompleted/GetRemaining 호출을 기록하지 않습니다. owner가 제공하는 실제 Tick과 글로벌 시계의 차이를 숨기지 않습니다.

## 6. 확정 경계와 관측 비간섭성

### 원칙

- 게임 상태 변경 성공 조건에 Trace 성공을 넣지 않습니다. caller는 TryRecord의 성공 여부로 return/throw/rollback/재시도를 하지 않습니다.
- gate는 문자열 생성·snapshot 확장 전에 확인합니다. ID/필드 복사에는 사용자 delegate, Unity 객체 serializer, 재탐색, 랜덤, 예약 API를 사용하지 않습니다.
- 파일 작업은 worker 하나가 수행합니다. 생산자는 비차단 큐에 값을 넣고, 포화 시 게임을 기다리게 하지 않습니다. worker에는 UnityEngine.Object·Context·컬렉션 참조를 전달하지 않습니다.
- recoverable 관측/encoding/IO 예외는 진단 계층 내부에서 격리합니다. 기존 게임 예외의 전파/격리 범위는 유지하고, 게임 호출을 새 blanket catch로 감싸 성공처럼 만들지 않습니다. 프로세스 중단·메모리 고갈까지 무조건 안전하다고 보장하지 않습니다.
- Console 미러와 보조 health 경고도 같은 예외 격리 범위에 둡니다. 진단 오류를 다시 같은 logger로 기록하는 재귀 경로는 만들지 않습니다. 기존 문자열 호출을 구조화 경계로 이행할 때에는 보간·Describe 평가도 gate 안으로 옮기는지 확인합니다.
- 종료 시 flush 대기는 상한을 두고 게임 작업 재시도·예약 생성과 분리합니다. Play 도중에는 동기 Flush를 하지 않습니다.

### 원자 구간별 배치

| 경계 | 기록 배치 |
|---|---|
| Commit ApplyResources→Publish | 순수 값인 before와 필요한 결과만 지역값에 보관. Publish와 자원 확정 사이에 logger/observer/serializer를 호출하지 않음. Publish 이후, 기존 Notify 이전 안전한 지점에서 확정 레코드를 배출. 실패는 기존 보상 finally 완료 후 최종 복원 결과 기록 |
| BuffChange.Commit | 기존 필드 갱신 순서 유지. Manager의 전체 확정/Complete 후 committed 레코드. catch는 기존 Rollback과 예약 복원 후 rolledBack 레코드. provisional 값을 committed로 선출력하지 않음 |
| CC | 실제 카운터 변경값 캡처 후 Manager 상태 확정 기록, 기존 NotifyCCCommitted 직전에 읽기 전용 snapshot 완료. Pending 취소 콜백은 기존 위치/순서 그대로. raw counter 변경이 잠정이었다면 phase 명시 |
| Variable receipt | Begin은 provisional, Complete는 committed, Rollback은 compensated. 루트 Commit 내부에서는 별도 writer 호출 대신 작은 지역 진단 값 묶음을 확정 후 배출. disposal로 복구가 닫힌 경우 별도 종료 이유 |
| Trigger | 준비 성공 snapshot→소비 확정→기존 직접 실행 순서 그대로. 기록 실패가 소비를 취소하거나 Execute를 건너뛰지 않음. consumed 이벤트는 실행 전, 실행 중 재진입은 새 요청에 cause 연결 |
| Damage/사망 | HP/Shield 변경 직후 수치를 지역값에 보관하여 Died 콜백이 후속 상태를 바꿔도 원 피해 결과를 잃지 않음. 관측을 위해 Died 호출 순서를 이동하지 않음. 사후 배출 시 capturedAt/phase로 구분 |

seq는 **기록 배출 순서**입니다. 콜백 내부 이벤트가 먼저 배출되고 바깥 operation의 캡처 결과가 나중에 배출되는 경우가 있으므로 seq를 모든 필드 대입의 정확한 순서라고 주장하지 않습니다. operationId/phase/cause와 captured tick으로 부분 순서를 해석하고, 필요한 경계는 기존 콜백 전후의 안전 지점에 begin/end를 둡니다. Trace를 새 게임 이벤트 버스로 만들지 않습니다.

## 7. 세션, 필터와 기록 신뢰도

### 세션과 제어

기본은 새 Play 시작부터 종료까지 한 세션, scene 변경은 같은 세션 안의 lifecycle 이벤트입니다. Domain Reload ON/OFF 모두 진단 static·worker·settings owner를 명시적으로 정리하고 새 sessionId를 만듭니다. 게임 ID 카운터를 진단 때문에 초기화하지 않습니다. test marker에는 T번호/run번호를 사용하며, marker 생성은 입력/예약이 아닌 관측 행위입니다.

header에는 schema/build label(Unity 버전, application version, 사용자 지정 source label), scene, 시계 정보, category/detail/filter 설정, 용량/버퍼 정책을 남깁니다. 런타임에서 Git을 실행하거나 버전 값을 바꾸지 않습니다. 사용자가 정확한 소스 기준을 기입하지 않았다면 unknown으로 남깁니다.

필터는 InputAI/CastCommit/Mechanism/Stack/Buff/CC/Trigger/VariableSwitch/Stats/Lifetime/Health로 구분합니다. lifecycle·health·설정 변경은 기록을 켠 동안 제외하지 않습니다. 기본 재현 프로필은 모든 핵심 전이를 켜고 물리 후보 상세와 매 Tick 변화를 끕니다. Entity별 제한은 actor뿐 아니라 owner/target도 고려하지만 인과 closure를 완전하게 보장하지 않으므로 최종 통합 시험에서는 Entity 필터를 끄는 것을 권장합니다. 조회 시 필터와 수집 시 필터를 구분합니다.

중간 설정 변경은 configEpoch와 ConfigChanged를 남기며 해당 구간의 누락 category는 판정 불가 근거입니다. 요청된 카테고리가 꺼져 있으면 filtered count를 별도로 집계하고 손실(drop)과 혼동하지 않습니다.

### 누락/실패

- 선택된 이벤트는 encoding/enqueue 전에 seq를 부여합니다. buffer overflow, encoder 실패, record 크기 초과는 dropped/encodeFailed count 및 손실 seq 구간을 health에 집계합니다. 필터 제외에는 seq를 부여하지 않고 config/filtered count로 설명합니다.
- 큐 외부의 작은 health 집계 슬롯을 두어 큐 포화 시 손실 보고 자체도 조용히 사라지지 않게 합니다. 손실 구간 목록도 상한을 두고 초과 시 `lossDetailTruncated=true`와 전체 count·최초/최후 seq를 보존합니다.
- 단일 writer는 FIFO 순서를 유지하고 실제 write/flush 고수위를 구분합니다. write 중 예외가 나면 해당 session sink를 Faulted로 전환하고 무한 재시도·무한 버퍼링을 하지 않습니다. 그동안 게임은 계속되며 health 상태·미기록 count는 메모리에서 확인할 수 있습니다.
- 같은 고장 난 디스크에 실패 기록이 반드시 남는다고 보장할 수 없습니다. Inspector 상태/마지막 오류/파일 경로와 선택적인 Console 1회 경고를 보조 경로로 둡니다. 정상 경로의 열람은 JSONL로 독립적입니다.
- checkpoint와 정상 종료 footer에 accepted/written/flushed/dropped/failed, 마지막 seq, close 상태를 기록합니다. 정상 flush도 전원 장애까지의 영구 보존을 보장하는 표현으로 쓰지 않습니다.
- footer 부재, 불완전 마지막 줄, 손실 count, Faulted/용량 제한은 불완전 세션입니다. 마지막 완전한 줄까지 분석할 수 있지만 이후 미실행을 증명하지 못합니다. footer가 있어도 필수 hook의 부재까지 증명하지 못합니다.

## 8. T01~T13 과정 및 결과 근거

[기존 가이드](V02FinalPlaytestGuide.md)와 [점검표](V02PlaytestChecklist.md)는 유지합니다. 구현 승인 후 각 항목에 아래 근거 열을 추가하는 방식으로 연결하며 이번에는 기존 점검표를 변경하지 않습니다.

| 항목 | 과정 판정에 필요한 기록 | 결과 판정에 필요한 기록/관측 |
|---|---|---|
| T01 입력 | Input phase→request→slot/binding→검사→Commit/거부, CD/Mana/Pending before | 자원 after, 실행 횟수, 피해/효과. 실제 장치/화면 응답은 사용자 관측 |
| T02 공간 | 준비된 Target ID, 선택 mode·정책·위치, dispatch 시 Origin/Destination, cause 연결 | 실제 effect spawn/종료 위치, target별 hit.10회 run marker로 이전 요청 혼입 확인 |
| T03 Pending | Commit→CC/lifetime→Cancel reason, Pending 해제, no-refund snapshot | 이후 충분한 대기 구간의 terminal 상태·실행 유무, 새 Cast, 이미 생성된 효과의 별도 종료 |
| T04 Buff | 요청 배치와 total/clamp, 계산 기여, handle/revision·제거 원인 | 실제 stats/AP 전후,20주기 종료 snapshot. 상한 추가 획득을 결과만으로 숨기지 않음 |
| T05 DR | 일반/소유 DR 기여, product, floor, armor/AP/amplitude, Fixed bypass·정수화 | 실제 HP/Shield 전후와 사용자 표시. 계산 중간값과 실제 감소량을 독립 대조 |
| T06 CC | 동일 state refresh와 Acquire 여부, 다른 owner/applierKey별 기여, release once | 전체/소유 counter, CanMove/CanAttack, 실제 이동·공격 복구. 마지막0만으로 과정 PASS 금지 |
| T07 Trigger | 누적 요청·payload, threshold attempt, 준비 성공→전체 소비→새 root, 이후 새 state | 실제 Buff/자기 피해 횟수와 값, 루트 비용 독립. Fixed 예시와 DR 관측 분리 |
| T08 Trigger 실패 | 준비 reason, retained amount/payload, 요청 없는 구간,0 증가 재시도, expiry 종료 | 효과 미발생/1회 발생, 만료 후0 요청 결과. 누락 없는 구간과 종료 snapshot이 있어야 미발동 판정 |
| T09 Variable/Switch | raw/public·선택 Key·캡처 수량, branch/Consume, receipt Begin/Complete/rollback, periodic | 실제 수량·후속 횟수·루트 비용, 수락 후 새 수량 보존. 충전과 소비를 다른 원인으로 구분 |
| T10 AI/관계 | AI 후보 요약·선택 target·관계/정책, dispatch 유효성, 수신 허용/거부 | 실제 피해 대상/HP와 Pending, 무효 대상의 대체 선택 없음. 이름과 진영은 따로 기록 |
| T11 연동 | effect hit/exit→Chain child→Stack/후속 수락의 cause 연결 | 실제 상태/피해, 종료1회, 타 요청 Context 혼입 여부 |
| T12 반복 | run marker30개, 각 request/state/receipt의 연결, 관련 lifecycle·예외 | 시작/최종 stats·CC/Pending/소유 기여/큐/예약 요약, 의도된 periodic/영구 상태 목록 |
| T13 수명 | Enable/Disable/Destroy·세션 경계, 취소/dispose 원인, generation | 재활성/재시작 snapshot, 타 Entity 기여 보존, 새 세션 상태 미유입. 실물10분 플레이 체감은 수동 기록 |

점검표 추가 제안: `session 파일 / testId·runId / seq 구간 / processVerdict / outcomeVerdict / evidenceCoverage / 근거 ID / 결함 ID`. 각 축은 부합·불일치·판정 불가로 기록하고 위 네 유형은 둘 다 판정 가능할 때만 선택합니다. 결함은 두 축 중 하나만 불일치여도 조사 대상이며, trace 손실은 게임 결함으로 자동 분류하지 않습니다.

5개 Entity(Player/DummyAlly/CasterEnemy1/CasterEnemy2/DummyEnemy)의 초기 이름·layer·관계 profile·Spec 설명을 header 뒤 EntityObserved 레코드로 남깁니다. 두 Caster의 같은 정의/다른 적용자 Key가 로그에서 구분되어야 합니다. 통합 시험에는 양쪽 Caster와 수신 Player의 기록을 모두 포함합니다.

## 9. 성능 비용과 초기 예산 제안

다음은 측정 결과가 아닌 시작 정책입니다. G0/G5에서 실제 부하로 조정하고 확정합니다.

- 핵심 이벤트만 켠 기본 프로필. 성공/거부/rollback/소비/종료/health는 샘플링하지 않음. 매 Tick 이동·전체 Collider 목록은 상세 프로필에서도 상한/요약 사용.
- 큐는 예를 들어 8,192건 및 직렬화 payload 8 MiB의 이중 제한, 레코드당 16 KiB 제한. 문자열/객체 overhead까지 포함한 실제 메모리는 별도 측정. 꽉 차면 drop-newest, count/손실 구간 표시. 게임을 막아 무손실을 강제하지 않음.
- writer는 일괄 write, flush 간격 초기안1초. 세션 파일 초기 한도256 MiB, 도달 시 CapacityStopped로 기록 중단/불완전 표시. 기존 파일 자동 삭제 없이 사용자 정리. rotation/compression은 v0.3 후보.
- off 상태는 gate 위주이며 진단을 위한 Unity 객체 조회/문자열 보간/컬렉션 순회가 없어야 함. on 상태의 JSON encoding·지역 snapshot 할당 비용은 인정하고 측정. closure를 매 호출 만드는 lazy API도 기본 해법으로 쓰지 않음.
- 확정 시험에서는 고정 seed/동일 입력 자동 실행으로 off/on/필터/fault 조건의 gameplay 상태를 비교합니다. 물리 프레임과 실물 플레이는 시간 지연에 민감하므로 “wall-clock까지 동일”을 약속하지 않음.
- 잠정 수용 기준:5개 Entity의10분 대표 부하에서 drop0, trace 생산 비용 p95가 프레임 예산의5% 이내, trace 때문에 반복 프레임 초과/지속 GC 급증 없음. 절대 수치는 하드웨어·FPS 목표와 함께 G0에서 합의. 초과하면 상세량 축소/encoder 개선 후 재검증하고 핵심 근거를 조용히 샘플링하지 않음.

유한 버퍼·무블로킹·무손실은 디스크가 무기한 느려지는 상황에서 동시에 보장할 수 없습니다. **게임 실행 보존을 우선하고 손실을 드러내는 정책**을 권장합니다. Trace가 꺼지거나 고장났다고 게임이 달라지면 도입을 중단해야 합니다.

## 10. 단계별 구현 계획과 종료 기준

사용자 승인에 따라 작업 흐름은 G0 → G1 → G2 → G3+G4 → G5입니다. G3+G4는 하나의 통합 단위로 진행하며 각 작업 단위 완료 후 보고하고 대기합니다. 상세 계약과 검증 근거는 [G0 구현 기준](GameplayTraceG0Contract.md) 및 [G0 완료 보고서](GameplayTraceG0Report.md)를 따릅니다.

| 단계 | 범위 | 완료·회귀 기준 |
|---|---|---|
| G0 계약/시험 설계 | event catalog·ID/필수 필드·정책 확정, 사본 serializer/세션/IO 작은 실험, 변경 경로 목록 | JSON precision/Unicode/escaping, session lifecycle, Tick unknown/multiple clocks, 기존 상태 baseline 확보. 원본 도메인 수정 전 검토 |
| G1 기록 기반 | bounded sink/health/settings/header/footer/filter/marker, 읽기 사용법 | 독립 JSONL 생성·순번·필터 epoch·종료, directory denied/disk write failure/queue saturation/oversize/close timeout 시험. 기존 게임 회귀 동일 |
| G2 Cast와 효과 | 기존 Trace→구조화 기록, Commit/보상·Pending, 공간·Chain·Projectile/Area·Damage | T01~T03/T05/T10/T11 근거 연결. commit observer 실패가 자원/예외 경계를 바꾸지 않음. 기존 Trace19개 호환 및 Cast874/68·Travel96·입력30 |
| G3 Stack·Buff·CC | 요청 context 전달, state/contribution ID, enqueue/reentry/expiry/dispose 및 실제 stats/counter | 동일 Key 갱신·다른 Key·rename 충돌·상한·부분 제거·reset·dispose 추적. Stack 전이101/Buff143/수명23/기준24 및 DR 정상성 |
| G4 Trigger·Variable·Switch | attempt/consume/root 연결, raw/public/winner·receipt·branch/rollback/discard | 준비 실패→0재시도, 전체 소비→예외/재진입, 만료 payload, 다중 원인, 증표 공유·새 수량 보존. Trigger46 및 전체 Stack313+기준24 |
| G5 관측 비간섭·사용 안내 | 통합 core 프로필, snapshot/marker, T01~T13 근거표·점검표 연동, 성능·fault 비교 | 전체 회귀 및 namespace229, off/on/IO fault/overflow에서 게임 결과·예약·예외 의미 동등. Domain Reload ON/OFF·scene/Play 재시작.5 Entity 성능시험 및 손실 판정. 사용자 최종 플레이는 별도 |

G1만 완성된 상태를 “Gameplay Trace 도입 완료”로 보고하지 않습니다. 핵심 상태 전이와 인과 연결이 빠지면 T04~T09/T12의 과정 판정 목적을 달성하지 못합니다. 최소 구조는 작게 유지하되 관측 범위는 이 항목들을 덮어야 합니다.

자동 검증 추가 항목: 원인 중간 이벤트 손실·actor filter로 부모가 없는 경우, 기록 시작 전 활성 Stack, 같은 이름의 서로 다른 Entity, 임시 definition ID 없음, 여러 Stack 요청의 하나 Trigger 발동, refreshed DelayId와 같은 stateId,0 Variable 재충전, 로그 실패 중 rollback, 죽음 콜백 재진입 snapshot, writer 세션 격리, 순번 gap/깨진 마지막 줄. 상태 oracle은 Trace 출력 자체가 아니라 실제 도메인 값/예약/실행 횟수를 사용합니다.

v0.3 후보: 자동 판정·불변조건 엔진, 전용 뷰어와 인과 그래프, 자동 요약/이상 탐지, DB 인덱스, 스트리밍/압축/rotation, 대규모 동시 스레드 사건 정렬, 장기 정의 식별 manifest. 재현 가능한 입력 replay도 별도 기능이며 Trace가 게임의 결정성 자체를 보장하지 않습니다.

## 11. 구현 전 합의할 정책

| 결정 항목 | 권장안 | 미합의 시 영향 |
|---|---|---|
| 대상 환경 | v0.2 Windows Unity Editor 플레이 우선, 개발 빌드는 별도 확인 | 미지원 플랫폼의 파일/스레드 동작을 보장하지 않음 |
| 활성화 시점 | 최종 시험은 새 Play 시작부터 core 전 범위 ON, 일반 실행은 OFF | 중간 활성화/선택 category만 수집하면 일부 과정 판정 불가 |
| Console 호환 | 기존 AttackLog 출력·검사는 유지, 파일 기록 독립 | 기존 도구를 깨는 일괄 치환 회피 |
| 실패/용량 | 비차단 drop-newest, Faulted/CapacityStopped 표시, 자동 삭제 없음 | 무손실이 필요하면 별도 성능/운영 설계 필요 |
| 수치 예산 |8,192건/8MiB/16KiB/1초/256MiB는 G0 측정 후 확정 | 조용한 샘플링으로 충족하지 않음 |
| 저장 위치/보존 | persistentDataPath 하위 세션 파일, 수동 전달·정리 | Git 포함·원격 업로드 자동 수행 안 함 |
| 진단 context 추가 | Stack 진입점에 하위 호환 가능한 선택 정보, 게임 Key/직렬화 변경 없음 | 승인하지 않으면 Stack 원인 연결은 불완전으로 제한해야 함 |
| 관측 인터페이스 | 설정 Inspector에 경로/health·시험 marker/snapshot, 전용 뷰어 제외 | marker를 단순 화면 메모만으로 대체하면 seq 구간 대조가 불편 |
| 구현 단위 | G0→G1→G2→G3+G4→G5, 단위별 완료 보고 | v0.2 일정과 변경 위험을 확인하고 묶음 여부 결정 |

이 설계는 게임 정책 변경을 요구하지 않습니다. Target/Origin/Destination, 루트 Mana/CD/Pending, Switch 증표, Stack Trigger 직접 실행, 기존 CC/Buff 소유권, DR 하한·곱셈 합성, 영구 sentinel·disable 큐·이름 기반 Key는 유지 대상입니다. 구현 중 별도 릴리스 차단 결함이 발견되면 Trace 구현에 섞어 수정하지 않고 보고합니다.

이번 산출물은 본 설계안입니다. 테스트 결과나 성능 측정치를 새로 생성했다고 주장하지 않으며, 수치 예산과 새 API 상세는 구현 전 검증 대상입니다.

## G0 확정 기록

권장 정책을 채택하고 G3+G4 통합 단위를 확정했습니다. [이벤트 카탈로그](GameplayTraceEventCatalog.csv)의54개 eventName과 [G0 구현 기준](GameplayTraceG0Contract.md)이 후속 구현의 최신 기준입니다. G0의 serializer/세션/IO 실험과 기존 회귀 결과는 [완료 보고서](GameplayTraceG0Report.md)에 기록했습니다. 실제 recorder 및 gameplay hook은 아직 구현하지 않았으며 Git 작업은 수행하지 않았습니다.

## G1 완료 기록

[G1 완료 보고서](GameplayTraceG1Report.md)에 따라 독립 JSONL 기록기·설정·health·marker를 구현하고 사본 검증을 완료했습니다. [사용 안내](GameplayTraceUsage.md)를 따르며, 현재 자동 gameplay 기록 지점은 연결하지 않았습니다. 원본 기존 소스·애셋은 보존했고 새 코드7개와 meta를 추가했습니다. G2는 미착수이며 다음 단위 승인 전 대기합니다. 커밋·push·Version Bump는 수행하지 않았습니다.

## G2 완료 기록

Cast·Commit·공간 준비·Chain·Projectile/Area·Damage에 구조화 관측을 연결했습니다. 기존 Console Trace와 실행 ID를 보존하고 인과 효과 ID, 세션 Entity identity, 실제 자원/피해 snapshot을 추가했습니다. 보상 원자 구간에는 scalar 복사만 두고 Publish/rollback 뒤 기록하며, 사망 콜백 직전 피해 snapshot을 별도 보존합니다.

상세 범위·시험 결과·한계는 [G2 완료 보고서](GameplayTraceG2Report.md), 읽기 순서는 [사용 안내](GameplayTraceUsage.md)를 참조하십시오. G3+G4의 Stack 수량/기여/소비/Trigger 연결 및 G5의 통합 snapshot·성능·Domain Reload matrix는 수행하지 않았습니다. Git·push·Version Bump도 수행하지 않았습니다.

## G3+G4 완료 기록

Stack 요청 context와 수명 identity, Buff/CC 소유 기여, Trigger 준비·전체 소비·직접 실행, Variable 공개 상태와 Switch 소비 증표를 통합 구현했습니다. 확정·보상 구간에서는 진단용 scalar/reference만 보존하고 완료 뒤 기록합니다. 기존 IStackable 경로와 게임 정책은 유지합니다.

최신 구현 범위·검증·관측 한계는 [G3+G4 완료 보고서](GameplayTraceG34Report.md)를 참조하십시오. 위 G0~G2 단락의 미구현 표시는 해당 단계 당시의 이력입니다. G5는 별도 승인 전 미착수이며 Git 작업 및 Version Bump는 수행하지 않았습니다.


## G5 완료 기록

명시적 scenario snapshot, T01~T13의 과정/결과 증거표, 재시작 8회 조합, 기존 전체 회귀와 5 Entity 10분 통제 부하 검증을 완료했습니다. 통제 부하의 생산 시간 p95는 0.6534ms, 기록 손실은 0이었습니다. 실제 사용자 전투 플레이 완료나 일반적인 무할당·무누수 보장은 아닙니다.

[최종 G5 보고서](GameplayTraceG5Report.md)의 성능·용량·메모리 측정 범위와 잔여 사용자 시험을 확인하십시오. G0~G4 단락은 단계 당시의 이력입니다. 기존 소스 계약과 사용자 PGBattlefield 변경을 보존했으며 Git·push·Version Bump는 수행하지 않았습니다.
