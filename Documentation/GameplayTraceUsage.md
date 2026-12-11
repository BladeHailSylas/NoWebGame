# Gameplay Trace 사용 안내

현재 구현 단계: **G2 Cast·효과·피해 기록 연결**. 입력·AI·Target 준비·Commit·취소·공간·Chain·Projectile/Area 수명·피해 계산/반영을 구조화하여 기록합니다. Stack·Buff·CC·Trigger·Variable·Switch의 내부 전이 연결은 G3+G4 범위이며 아직 미구현입니다. 현재 파일만으로 T01~T13 전체 과정 정합성을 판정하지 마십시오.

## Editor에서 기록 시작

1. 원본 Unity를 열어 새 코드의 import·컴파일이 끝난 뒤 시험 씬을 사용합니다. 기존 씬은 이번 구현에서 수정하지 않았습니다.
2. 진단용 빈 GameObject에 `GameplayTraceSettings` 컴포넌트를 하나 추가합니다. 기존 `AttackTraceSettings`와 별개이며 그 컴포넌트를 교체할 필요는 없습니다.
3. `Trace Enabled`를 켜고 `Categories=Everything`(내부적으로 `All`로 처리), `Actor Filter`는 비워 둡니다. 기본값은 OFF입니다. `Source Label`에는 시험하는 작업 기준을 기입합니다. 자동 Git 조회나 버전 변경은 하지 않습니다.
4. Play에 진입하면 새 세션 파일이 생성됩니다. Inspector의 `Output File`에 실제 절대 경로, `Recording Status`에 상태와 카운터가 표시됩니다. 표시 갱신은 대략1초 간격입니다.
5. `Test Id=T05`, `Run Id=1` 등으로 설정한 뒤 컴포넌트 메뉴의 `Trace/Start scenario`, `Trace/Record observation marker`, `Trace/End scenario`를 사용합니다.
6. Play 종료 또는 `Trace/Close session`으로 종료합니다. 같은 Play 안에서 다시 기록하려면 `Trace/Start new session`을 명시적으로 사용합니다. 실패한 기록기는 자동으로 무한 재시작하지 않습니다.

기본 저장 폴더는 `Application.persistentDataPath/GameplayTraces/`입니다. 이번 환경에서는 `C:/Users/jeongyoonman/AppData/LocalLow/DefaultCompany/NoWebGame/GameplayTraces/`가 예상 경로이며 실제 값은 Inspector를 기준으로 합니다. 파일명은 UTC 시각과 세션 GUID를 포함합니다. 이전 파일을 덮어쓰거나 자동 삭제하지 않습니다.

설정 객체가 비활성화되거나 scene에서 제거되는 것만으로는 세션을 닫지 않습니다. scene 간 세션을 유지하기 위한 정책입니다. 새 설정 소유자가 없으면 Inspector/주기 health 생산은 멈출 수 있지만 이미 연결된 기록 API와 writer는 유지됩니다. Play 종료는 Editor lifecycle 보조 코드가 처리합니다. 같은 시점에 활성 설정은 하나만 소유자가 됩니다.

`Trace Enabled`를 끄면 일반 기록은 중단하고 health/config는 유지합니다. 다시 켜면 configEpoch가 증가하고 identity coverage가 끊겼음을 표시합니다. 설정 변경 전후의 상태를 하나의 완전한 생애로 단정하지 않습니다. 새 세션부터 전체 범위를 기록하는 것이 최종 시험의 기본입니다.

## G1 marker와 snapshot의 한계

메뉴의 observation marker는 시점과 testId/runId만 남기며 HP·DR·Stack·Pending을 자동 읽지 않습니다. 레코드의 `snapshotCoverage=NoGameplaySnapshotProvidersInG1`이 이 한계를 나타냅니다. API로 명시적 값을 제공한 경우도 `CallerSuppliedValuesOnly`이며 게임 전체 snapshot이 아닙니다. G2의 자동 이벤트와 marker는 별개입니다. Stack 연결은 G3+G4, 통합 marker snapshot 공급자는 G5에서 마무리합니다.

새 코드의 관측 API는 `TraceRecorder.IsEnabled`를 먼저 확인하고 고정 DTO만 구성한 뒤 `TraceRecorder.Record`를 호출하는 방식입니다. 기록 결과로 게임 분기·소비·보상을 제어하지 않습니다. 임의 객체·Unity Object·delegate를 serializer에 넘기지 않습니다. G1의 `TraceValue[]`는 이름과 알려진 scalar 종류(text/integer/boolean/number)만 가지며 추후 도메인 producer가 catalog에 맞는 필드를 제공해야 합니다.

ID/seq/Tick은 문자열입니다. Tick0과 unknown을 `tickKnown`으로 구분하며 clockId가 없으면 `clockKnown=false`입니다. 일반 DR 숫자는 숫자로 남고 NaN/Infinity는 `valid=false`, `invalidReason`, 숫자0 placeholder로 표시합니다. placeholder를 실제0으로 판정하지 않습니다.

## 파일 읽기와 판정

파일은 UTF-8 JSONL입니다. 일반 텍스트 편집기로 `eventName`, `sessionId`, `testId`를 검색하거나 PowerShell에서 줄 단위로 읽을 수 있습니다. 예를 들어 아래에서 경로를 Inspector에 표시된 값으로 교체합니다.

```powershell
$tracePath = 'C:\경로\세션파일.jsonl'
Get-Content -LiteralPath $tracePath | ForEach-Object {
    $row = $_ | ConvertFrom-Json
    if ($row.category -eq 'Scenario') { $row }
}
```

긴 파일은 모든 레코드를 배열로 모으지 말고 줄 단위로 읽으십시오. 손상된 마지막 줄은 읽기 오류로 기록하고, 앞선 정상 레코드와 구분합니다. JsonUtility.FromJson만으로 극소수 값의 정확도를 검증하지 않습니다.

| 상태/필드 | 해석 |
|---|---|
| Starting/Running | 기록 시작/수집 중. 파일 존재 자체가 완전성을 보장하지 않음 |
| Draining | 종료 요청 후 큐 배출 중 |
| Closed | writer의 정상 종료. 별도로 incomplete와 loss/failed 확인 필요 |
| CapacityStopped | 파일 한도에 도달하여 데이터 수집 중단. 불완전 기록 |
| Faulted | 경로·write·flush·dispose 또는 시작 encoding 실패. 게임 실행은 계속됨 |
| CloseTimedOut | 종료 대기 상한 초과. worker가 뒤늦게 끝나더라도 정상 종료라고 바꾸지 않음 |
| WriterUnavailable | 이전 worker가 아직 살아 있어 새 worker를 만들지 않음. 게임 시작은 막지 않음 |
| attempted/accepted/written | 선택된 기록 시도, 큐/terminal 수락, 완전한 행 쓰기. 서로 같은 의미가 아님 |
| lastWrittenSeq/lastFlushedSeq | 완전한 행 write/flush 완료 고수위. 전원 장애까지의 영구 보존 보장은 아님 |
| filtered | 실제 Record 호출에서 필터로 제외한 수. IsEnabled gate에서 아예 만들지 않은 이벤트 수는 포함하지 않음 |
| dropped/encodeFailed/outputFailed | 손실/encoding/IO 실패 계수. outputFailed는 실패 횟수이며 잃은 행 수와 동일하지 않음 |
| firstLostSeq/lastLostSeq | 손실 관측 범위의 양 끝. lossDetailTruncated=true이면 사이의 모든 seq가 손실됐다는 뜻은 아님 |
| incomplete | 알려진 손실·실패·종료 지연·identity 용량 문제 등. false여도 아직 없는 gameplay hook의 존재를 보증하지 않음 |

주기 `HealthCheckpoint` 및 손실 후 `TraceGap`을 기록합니다. 큐가 포화되면 그 레코드도 실패할 수 있으나 메모리 health의 집계는 별도로 유지됩니다. 정상 종료 footer는 `SessionEnded`, phase=drained입니다. footer의 health는 **BeforeFooter** snapshot으로서 마지막 footer write/flush 완료까지의 수치를 주장하지 않습니다. 최종 live health와 함께 확인하십시오. 파일 출력 자체가 고장 나면 그 실패를 같은 파일에 반드시 기록할 수 없으므로 Inspector를 함께 확인해야 합니다.

상한은 큐8,192건 및 UTF-8 payload8MiB, 레코드16KiB, 파일256MiB입니다. 큐가 차면 새 기록을 버리고 게임을 기다리게 하지 않습니다. footer용 공간은 파일 상한 안에서 확보합니다. record의 scalar 값은 최대64개, 문자열은 크기를 제한하고 `truncated`를 표시합니다. 여기서 payload8MiB는 관리 객체와 임시 encoding 할당까지 포함한 총 메모리 보장값이 아닙니다.

## 다음 단계

G2에서 Cast/Commit·공간·효과·피해 경계를 연결했습니다. G3+G4에서 Stack·Buff·CC·Trigger·Variable·Switch의 요청/수명/소비 관계를 연결했습니다. G5에서 통제 부하·재시작·회귀 검증을 완료했습니다. 최종 사용자 전투 플레이는 별도입니다. 검사 결과는 [G1 보고서](GameplayTraceG1Report.md) 및 [G2 보고서](GameplayTraceG2Report.md)에 정리했습니다.

## G2 기록을 대조하는 순서

1. `InputObserved`의 실제 입력 phase와 `AttackRequest`를 구분합니다. 입력 phase 자체에 Root가 없으면 같은 actor·Tick·seq로 대조하며, 없는 requestId를 추측하지 않습니다. `AIChoice`는 실제 선택을 기록하고 난수를 다시 뽑지 않습니다.
2. `CastRequestQueued → TargetPrepared → CastAdmission → CastCommitted`를 rootId/commandId로 연결합니다. `TargetPrepared.phase=query/selected/rejected`는 검색 관측이며 `root/deferred`가 최종 선택 경계입니다. Origin은 아직 확정하지 않습니다.
3. Commit의 Mana/CD/Pending snapshot은 **Publish 뒤, CommandEnqueued 관찰자 실행 전**입니다. `resourcesCaptured=false`이면 외부 시험/비표준 Commit 경로의 자원 숫자를 실제 값으로 판단하지 않습니다. `CastCompensated.rolledBack` 역시 실제 Attacker 보상 캡처 여부를 확인합니다. Switch receipt ID는 G3+G4의 ConsumptionChanged 및 SwitchSelected와 연결합니다.
4. `CommitTransition`으로 실행 시작 시 Pending 해제, 취소·실패·반환을 확인합니다. 취소의 `refund=false`는 발동 전 자원 보상과 구분합니다. `ReservationChanged`는 Cast 소유 예약의 생성·스케줄·dispatch/취소·CD 종료를 기록하며 Scheduler 전체 감사 로그가 아닙니다.
5. `SpatialPrepared`에서 origin/destination 및 실제 입력 좌표·설정을 확인합니다. destinationEnabled=false인 경우도 Origin을 기록합니다. `ExecutionFinished.phase=returned`는 효과 전체 종료나 피해 적용 성공을 뜻하지 않습니다.
6. `ChainRequested`의 parentCommandId와 causedByEffectId를 연결합니다. effectId는 실행 흐름, `EffectStarted/EffectEnded.values.effectInstanceId`는 생성 객체 수명입니다. `EffectHit`는 충돌/관계 허용 여부이지 실제 HP 감소가 아닙니다.
7. `DamageRequested.phase=observed`는 DamageMechanism 전달 값, `statsReceived`는 StatsBridge 수신입니다. 같은 damageId의 서로 다른 경계이며 중복 피해로 세지 않습니다. `DamageDecision`은 수신 정책, `DamageCalculated`는 실제 연산, `DamageApplied`는 실제 HP/Shield/SpecialShield 전이입니다.
8. Fixed 피해는 armorFactor/drProduct/drClamped/afterInteger가 known=false이고 damageAfterMitigation에 실제 값을 기록합니다. DR 적용 피해는 곱셈 합성과 0.15 하한 뒤 정수 변환을 별도 값으로 확인합니다. `DamageApplied.phase=beforeDeathCallback`은 사망 콜백의 Reset/다른 피해에 오염되기 전 snapshot입니다. `skipped`는 변화가 없는 거절입니다.
9. Entity 첫 사용 시 이름·instanceID·layer·relationProfile과 세션 identity를 기록합니다. 같은 이름은 같은 Entity가 아닙니다. 새 세션에서 이전 AttackTrace의 actor identity는 unknown으로 두어 새 ID와 혼동하지 않습니다. 기록 중간 활성화/필터 변경은 완전한 수명 기록을 보장하지 않습니다.

`values`의 unknown/valid와 health를 함께 확인하십시오. core 기록은 기존 Console 문자열을 파싱하지 않습니다. DTO 생성 예외도 encodeFailed/dropped 및 incomplete로 표시됩니다. 원본 Console 기록의 기존 예외 정책을 새 시스템이 변경하거나 모든 Console 장애까지 격리하는 것은 아닙니다.

전용 대규모 성능 시험은 G5에 남습니다. 기록 OFF에서는 DTO/직렬화/파일 출력이 생략되지만 일부 호출 경계의 delegate/closure 및 문자열 인수 비용은 남습니다. 이것을 무할당이라고 해석하지 않습니다.

## Everything 시작 실패 수정 (2026-11-27)

Inspector의 Everything(-1)을 시작/실행 중 설정 변경 모두에서 정의된 All(8191)로 정규화합니다. 다른 미정의 비트의 거부는 유지합니다. 재시험은 import·컴파일 완료 후 Categories=Everything, Actor Filter 비움, Trace Enabled 활성화로 진행합니다.

AI OFF/ON은 각각 별도의 Play 세션으로 측정하고 Source Label을 `AI_OFF` / `AI_ON`으로 구분하면 됩니다. 같은 Player 입력과 비슷한 실행 시간을 유지한 뒤 Play를 종료하여 파일을 마감합니다. 두 JSONL을 전달하면 시작/종료·health·Cast/Mechanism 인과 연결을 비교할 수 있습니다. G3+G4의 미구현 상태 기록은 이번 수정으로 추가되지 않습니다.

## G3+G4 기록 읽기 (2026-11-27)

- StackRequested의 requestId는 큐와 재진입 StackDeferred를 통과해 유지됩니다. StackMechanism의 rootId/effectId가 원인입니다. Initialization·ExternalQueue·DirectApply는 별도 source이며 원인이 없으면 임의의 Cast를 연결하지 않습니다. 기존 IStackable만 구현한 수신자는 untracedReceiver로 표시됩니다.
- StackChanged/StackEnded의 before/requested/after/appliedDelta, payload, 예약을 대조합니다. stateId는 Manager와 실제 StackKey의 수명이며 갱신 시 유지되고 종료 후 새로 생성됩니다. 같은 이름의 Entity identity와 이름 기반 StackKey를 혼동하지 마십시오. 주기형 Variable은 0이 되어도 상태 수명이 남을 수 있습니다.
- StateObserved.originKnown=false이면 최초 생성부터 기록되었다고 판단하지 않습니다. 세션·설정 epoch 변경 뒤에는 새 관측 ID를 부여합니다. 요청의 Tick은 ManagerLastTick, 적용 기록은 실제 처리 Tick입니다. 독립 Scheduler의 clockId가 미확정이면 다른 clock의 Tick과 직접 비교하지 않습니다.
- BuffContributionChanged/BuffReleased는 소유 기여 ID, 정수 기여분, 총 수량, 실제 Stats 전후를 기록합니다. PercentageContributionChanged는 owned/ordinary를 구분하고 AP/DR 실제 합성 결과를 기록합니다. ordinary 목록 항목에 소유 기여 ID가 있다고 추정하지 마십시오.
- CCContributionChanged의 acquire/refresh/release, 전체 제한 수와 Stack 소유 제한 수를 확인합니다. CCCommittedNotification 이후 Pending 취소 기록을 연결합니다. Dispose의 batchReleased는 전체 정리 전후 집계로, 각 Key의 순차 해제 중간 수치를 의미하지 않습니다.
- TriggerAttempt → TriggerPrepared를 attemptId로 대조합니다. rejected는 누적 상태·payload 유지, ready 뒤 TriggerConsumed는 전체 소비입니다. TriggerExecutionLinked의 newRootId/preparedEffectId가 직접 실행을 연결합니다. 실행 예외에서도 restored=false/autoRetry=false입니다. 실행 중 StackDeferred는 새 누적 주기에 속합니다.
- VariableVisibilityChanged는 해당 Key의 raw/public 전후와 StorageProjection의 전체 공개 상태를 구분합니다. ExclusiveWinner의 winnerBefore는 현재 unknown이며 앞선 동일 그룹 기록과 대조해야 합니다. 실제 기존 선택 규칙(EarlierLastTickThenHigherPriority, 여러 그룹 승자 합집합)을 바꾸지 않았습니다. 이전 기록이 없거나 필터/손실이 있으면 이전 승자는 판정 불가입니다.
- VariableSelected의 receiptId, SwitchSelected의 고정 분기·Consume·capturedAmount, ConsumptionChanged의 committed/rolledBack/discarded/noop를 연결합니다. provisionalAfter는 transaction 중간량, after는 완료/보상/폐기 결과입니다. 소비 후 새로 쌓인 수량을 이전 receipt가 다시 소비했다고 해석하지 마십시오.
- Scope 종료 footer는 모든 게임 효과가 종료되었다는 뜻이 아닙니다. Play 종료 시 recorder가 Entity teardown보다 먼저 닫힐 수 있습니다. 수명 종료 검증은 Play 중 명시적 만료·소비·소유자 종료를 유발해 확인하십시오.

G3+G4 검사 결과는 [완료 보고서](GameplayTraceG34Report.md)에 있습니다. 통합 상태 snapshot, 10분 성능/메모리 검증과 Domain Reload 조합은 G5에 남습니다. 사용자의 기존 플레이 점검 결과는 자동으로 갱신하지 않습니다.


## G5 수동 snapshot 사용

GameplayTraceSettings의 Snapshot Targets에 관측할 Entity를 지정합니다. 새 배열의 기본값은 비어 있으므로 기존 씬을 자동 변경하지 않습니다. 시작/관측/종료 scenario 메뉴는 marker와 선택 Entity의 현재 상태를 기록합니다. marker만 필요한 경우 Targets를 비워 둡니다.

같은 snapshotId의 `entity`, `castSlot`, `stack`, `stackSummary`, `complete` 행을 읽습니다. Player/Enemy의 기존 Context를 읽으며 지원하지 않는 Entity는 contextKnown=false입니다. Stats·Act가 없는 경우 관련 Known 필드를 확인하십시오. `sharedSchedulerReservations`는 해당 Entity만의 예약 수가 아니라 공유 Scheduler 전체 수입니다. 별도의 collector/effect 전수 목록을 뜻하지 않습니다.

최대 32개 Target 및 Entity당 64개 Stack을 명시적 상한으로 두고 `targetsOmitted`/`statesOmitted`를 기록합니다. 해당 표시가 있거나 필요한 field가 미상이면 완전한 snapshot으로 판정하지 않습니다. 개별 Stack에는 정의·적용자·수량·payload·raw/public·duration·periodic·예약·남은 Tick과 Buff/CC 기여 ID를 기록합니다. duration sentinel과 periodic 예약의 실제 게임 의미를 바꾸지 않습니다.

Scenario는 사용자의 명시적 관측이므로 시스템 category/actor 필터와 독립적으로 기록합니다. 필터가 걸린 상황에서는 snapshot 사이 과정의 완전성이 보장되지 않습니다. 프로세스 내 scalar 읽기 순서대로 관측하며 여러 프레임을 잠그는 원자 snapshot이 아닙니다. 게임은 메인 스레드에서 관측 중 진행시키지 않습니다.

Unity Profiler의 `GameplayTrace.Producer`는 Observe 경계의 DTO 캡처·직렬화·enqueue를 측정하며 중첩 관측을 중복 합산하지 않습니다. 사전 scalar 캡처·직접 marker·health·worker IO는 이 marker에 모두 포함되지 않으므로 전체 workload 시간/할당과 함께 비교합니다. 기록 실패를 감추기 위한 샘플링은 적용하지 않습니다.


G5의 실제 측정값과 한계는 [완료 보고서](GameplayTraceG5Report.md)를 참조하십시오. 10분 통제 부하에서 약 220MiB와 8,032개의 identity 번호를 사용했습니다. 기존 파일/identity 상한을 유지하므로 시험 항목별로 세션을 분리하고 health를 확인합니다. 8,192 identity는 생존 객체 수만의 상한이 아니라 명시적 release까지 보수적으로 집계하는 제한입니다.
