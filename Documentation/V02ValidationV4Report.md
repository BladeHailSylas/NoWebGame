# V4 최종 회귀·검증 범위 통합 보고서

> 버전 상태 갱신: 2026-12-11 사용자 승인 후 **Alpha 0.2 Version Bump 완료**. [릴리스 노트](V02ReleaseNotes.md) 참조. 아래 검증 시점의 승인 대기 문구는 이력이며 Git 커밋·push·배포는 수행하지 않았습니다.

> 2026-12-11 최신 상태: **H1~H4 사용자 확인 PASS / 최종 차단 항목 해소 / Version Bump 별도 승인 가능**. 사용자 TraceOwner 수정과 AI 검사 갱신 후 사망3종·R1·R3·R5·T12 30주기/Drain을 검증했습니다. [후속 검증 보고서](V02FinalRegressionFixReport.md)의 재실행/재사용 구분과 선택34프로필/8,908 assertions PASS가 현재 판정입니다. 과거 실패는 보존하며 Version Bump는 실행하지 않았습니다.

작성일: 2026-12-04, T08.05 보완 승인 후 갱신. 범위: V4 및 승인된 실제 Skill 연결 검사 보완. 게임 로직·애셋·설정은 수정하지 않았습니다. 커밋·push·Version Bump·배포는 하지 않았습니다.

## 판정과 남은 완료 조건

**승인된 T08.05 보완을 포함해 V4를 완료했습니다. 현재 상태는 자동 검증 완료 / 사용자 H1~H4 플레이 결과 대기입니다.** 최초 V4에서 발견한 실제 Skill의0요청 전달 연결 누락은 기존 V2 smoke에 전용 `V4.TriggerRetryAsset` 프로필을 추가하여 해소했습니다. 실제 직렬화된 슬롯 요청→Cast→StackMechanism→Entity 큐→Trigger 경로를 실행하며, 물리 키 입력은 H1에 남습니다.

검사 누락을 게임 결함으로 오인하지 않았고 프로덕션 코드를 바꾸지 않았습니다. T08의 자동 대체가 이제 가능하므로 동일 논리의 사용자 반복은 필요하지 않습니다. 후보 변경·증거 부족·회귀 실패가 생기면 원래 절차 또는 자동 재검사를 유지합니다. 릴리스 승인과 Version Bump는 아직 완료하지 않았습니다.

자동 사망→비활성화/파괴는 사용자 승인에 따라 별도 미검증 정책으로 유지합니다. T12의 명시적 파괴를 이에 대한 성공 근거로 사용하지 않습니다. H1~H4의 물리 장치·표시·조작·자유 전투도 아직 사용자 미실시입니다.

## 후보와 실행 환경

원본 `NoWebGame`의 Assets/Packages/ProjectSettings/Documentation/Tools 1,189개 파일을 SHA256으로 고정했습니다. V3 최종 manifest의 기존 파일과 모두 일치했습니다. V0 이후 변경은 승인된 검사 확장/Driver/증거 검증기/문서이며, V4 시작 이후 게임 소스·애셋·설정은 그대로 보존했습니다. HEAD만으로 미커밋 후보를 대표하지 않습니다. ignored 상태인 DelegatedInputChecks도 hash에 포함합니다.

Windows, Unity6000.3.10f1, Python3.9. 원본 Editor 대신 `audit-results/v1c` 검증 사본에서 Batch 실행했습니다. 사본의 원본 대응 Assets/Packages는 일치합니다. 설정 차이는 기존 import의 Physics2D serializedVersion5→11 변환 및 EditorBuildSettings 줄바꿈입니다. 중력·simulation mode·충돌 행렬 등의 기존 값은 유지되며, 변환 전체를 byte 동일이라고 주장하지 않습니다. 원본 설정에는 변환을 적용하지 않았습니다.

실제 대표 씬은 PGBattlefield의 고유 경로 복제본입니다. Smoke의 Spec/GUID와 T13의 씬 경로·Reload 기록을 증거에 포함합니다. 기본 Reload는 Domain/Scene ON/ON이며 R7이 사본에서만 조합을 전환하고 복구합니다. 원본 공유 ScriptableObject와 시험 씬을 덮어쓰지 않았습니다.

R7 종료 후 사본 EditorSettings도 줄바꿈이 LF로 저장됐습니다. 줄바꿈 정규화 후 원본과 텍스트가 같고 Reload 값은 복구되어 있습니다. byte hash 일치와 설정 값 복구를 구분하여 최종 무결성 결과에 기록했습니다.

## 실행 및 판정 근거

증거 루트는 저장소 상위 작업 폴더의 `audit-results/v02-validation/v4-20261204`입니다. Git에 포함되지 않을 수 있으므로 보고서와 별도로 보존해야 합니다.

최초 V4 후보 fingerprint: `785af614b1492cb36f4cc36f28d4be19360d45545d5dfe00cebbeaec1d6db418` (Assets/Packages/ProjectSettings, V0와 같은 정렬·SHA256 방식). T08 보완 후 최신 후보는 아래 보완 절에 기록합니다.

| 실행 | 실제 결과 | 판정 범위 |
|---|---|---|
| R1/R2/R3/R4/R5/R6 | 모두 exit0 | Cast·Stack·입력·Play 수명·Travel·Trace 회귀 |
| V1 확장12프로필 | 3,151 assertions, 과정/결과 PASS | T01~T09의 지정 논리·수치·반복 |
| V2 16프로필 | 3,245 assertions, 과정/결과 PASS | 실제 CC 명중·AI·피해·자연 수명·Chain·대표 애셋 |
| V3 새 용량 pilot | 248 assertions, 과정/결과 PASS | 일반/사망 구간 측정, 기본 한도 gate |
| V3 T12 본시험 | 2,171 assertions, 과정/결과 PASS | 동일 실행30주기와302Tick Drain |
| V3 T13 | 24×3=72 assertions, 과정/결과 PASS | 실제3회 Play, 새 세션·자연 초기화·대표 계약 |
| R7 | 96 PASS 항목, exit0 |4 Reload 조합×2회 Trace 수명 |
| R10/R11 | 20 / 5 assertions, 각각 exit0 | 자연 시간 수명 / 실제 AI 초기화·공격·이동·비활성 |
| Python 음성 검사 | 15+9+9=33개 PASS | 누락·중복·잘못된 상태/인과관계·FAIL 보존·CLI 의미 |

선택 프로필 합계 **33개 / 8,887 assertions**, 모두 과정·결과 PASS입니다. 기존 회귀의 assertion과 재사용된 assertion이 겹칠 수 있어 두 합계를 더한 신규 검사 수로 표시하지 않습니다. 구현된 프로필의 PASS는 누락된 T08.05 연결의 PASS가 아닙니다.

위 33프로필은 최초 V4 실행 집계입니다. 보완 후에는 **75개 원 조건 중 자동 범위66 PASS / 사용자9 미실시**입니다. H1~H4가 사용자9조건을 묶습니다. T08 보완 결과·최신 후보 및 재사용 범위는 아래 보완 절과 별도 manifest에 연결합니다.

이번 T12 실제 기록은 **19,753,766bytes / 8,228records**입니다. 새 pilot의30주기 예상20,656,570bytes,25%여유25,820,713bytes/identity889는 기본256MiB/8,192 미만입니다. 표본 queue 최대6,252bytes/3records이며 실제 파일 health와 별개로 확인했습니다. 한도는 변경하지 않았습니다.

T13의 서로 다른 sessionId: `e316192fabac4ce19c29a7fc85d5d014`, `b1d8fcc368a34d83ba80e96c8d928dbc`, `9932133aed7c4e0dbaa505bbefefa165`. 모두 기본 ON/ON이며 R7의 다른 조합 결과와 혼합하지 않습니다.


`selected-evidence.json`은 각 case의 domain JSON, 실제 JSONL, 독립 Python judgment, assertion 수 및 과정/결과를 연결합니다. C#의 PendingExternalTrace는 실패가 아니라 외부 과정 대조 전 상태이며, 최종 판정은 judgment입니다. `source-baseline.json`, `candidate-comparison.json`, `candidate-fingerprint.json`, `final-integrity.json`, `evidence-manifest.json`이 후보와 결과를 묶습니다.

R1 Cast/Commit/Preparation/Time/공간·관계/G1·G2, R2 G5 short/G34/Stack, R3 Play 수명, R4 Travel, R5 합성 입력, R6 Trace Play, V2 실제 연결 및 smoke, V3 pilot/30주기/3세션을 재실행했습니다. 새 Driver의 Editor callback 공존을 고려해 R7의4 Reload 조합×2회도 다시 검사했습니다. R10 자연 시간 수명과 R11 자연 AI도 개별 실행해 과거 코드의 존재를 최신 성공으로 오해하지 않도록 했습니다.

R8 장시간 OFF/ON 메모리 및 R9 G5 장시간 부하는 재실행하지 않았습니다. G5 당시와 현재의 프로덕션·Trace 구현, 해당 장시간 검사 구현이 hash 동일하고, 이번에는 테스트 전용 확장/문서만 변경되었습니다. 기존 `memory-results.txt`/`memory-exit.txt`, `load-measure-exit.txt`/`load-metrics.json`을 과거 근거로 연결합니다. G5 폴더의 이전 load 실패는 삭제하지 않으며 최종 load-measure와 구별합니다. 이 재사용은 T12 연속30주기·실제 파일·Drain 또는 T13 게임3세션을 대신하지 않습니다.

## 세부 Coverage와 문서 개정

[조건별 대조표](V02ValidationV4Coverage.md)는 원 조사표의 조건 ID, A~D, 환경 E0~E3/H 및 기존 메서드 근거를 보존합니다. 결과는 T 전체가 아니라 세부 조건별로 적용합니다. 기존 A의 직접 assertion, 확장 프로필의 JSONL 과정 판정, E3 대표 연결을 서로 다른 근거로 표시했습니다.

- [최종 가이드](V02FinalPlaytestGuide.md): 맨 앞에 자동 근거/사람 잔여/H1~H4/T08.05/Trace 판정 절을 추가했습니다. 원래 T01~T13 요구와 반복 절차를 삭제하지 않았습니다.
- [점검표](V02PlaytestChecklist.md): 기존 사용자 텍스트 전체를 byte 그대로 앞부분에 보존하고 새 V4 자동 안내·새 환경표·H 미실시·T08 BLOCKED 표를 뒤에 추가했습니다. 11월26일의 체크와 commit9d98374를 최신 사용자 PASS로 바꾸지 않았습니다.
- 구현 계획·조사 원문, 사용자 TickerRunner, 프로덕션 소스·애셋·설정은 수정하지 않았습니다.

최초 T08.05 검사는 `StackTriggerChecks.TriggerGuideRetry`의 직접 ApplyStack뿐이었고 Smoke는 실패 Trigger Skill2를 실행하지 않았습니다. 이 누락을 발견한 이력과 최초 증거는 보존합니다. 보완 후 `Smoke`가 별도 `TriggerRetryAsset`을 실행하므로 현재의 미검증 항목은 아닙니다.

## 승인된 T08.05 보완 결과

`V02IntegrationChecks.TriggerRetryAsset`은 실제 Test_Trigger_PrepareFailure Spec의 Skill1(+3)/Skill2(0), 같은 Trigger Definition 참조, threshold3/duration300을 검증합니다. Spec·Skill·Definition 및 managed reference를 런타임 복제하고, 원본 JSON 불변도 검사합니다. 원본 애셋은 저장하지 않습니다.

- 성공 경로: 실제 +3 슬롯→UnsupportedDestinationMechanism 준비 거부→수량3/payload 보유. 복제 Dummy의 Destination만 Disabled로 수정하고20Tick 기다려도 효과 없음. 실제0 슬롯 요청 후 같은 state에서 실제 증가0, 전체 소비1회, Dummy→Buff 한 번, 공격100→110을 확인합니다.
- 만료 경로: 다른 owner의 실제 +3 준비 실패 뒤 자연300Tick 만료로 state/payload 제거. 이후 설정 수정·0 슬롯은 state를 부활시키거나 실행하지 않으며 공격100을 유지합니다.
- 두 경로 모두 Mana100, 종료 Pending0 및 payload0, 자연 객체 정리, 원본 애셋 불변을 직접 검사합니다. 실제 애셋 요청 payload는0입니다. payload 저장 항목의 존재/제거와 값0을 혼동하지 않습니다.
- Python `check_trigger_retry_asset`은4개 슬롯 root·5개 Stack 요청·3개 attempt·1개 consume·직접 실행/후속 총2개를 연결합니다. 만료 Tick 차이300, state/definition/request/effect 인과관계, Trigger 직접 root에 비용 확정 없음, Buff 기여100→110 및 해제를 대조합니다.
- 신규 도메인21 assertions와 과정 판정 PASS, 기존 AssetSmoke25 assertions PASS입니다. 검증기 음성8개는 잘못된 큐 effect/0수량/retained/request/만료Tick/Buff 수치·불완전 footer·FAIL 보존을 검사합니다.

증거는 `audit-results/v02-validation/v4-t08-20261204`의 `selected-evidence.json`, `reader-tests.json`, `candidate-and-integrity.json`, `evidence-manifest.json`에 있습니다. 기존 실패/보류 보고서 사본은 `docs-before`에 보존했습니다. 새 파일은 Python 음성 검사뿐이며 영구 Unity 애셋·새 실행 프레임워크는 추가하지 않았습니다.

관련 V2 본시험과 R2 Stack/Trigger 회귀를 재실행했고 모두 exit0입니다. 최신 Python 검증기로 최초 V4 프로필 전체도 다시 판정했습니다. 최종 선택 근거는 **34프로필 / 8,908 assertions / 과정·결과 모두 PASS**, 이번 Unity 재실행21프로필 및 영향 없는 기존13프로필 재사용입니다. Reader 음성 검사는 기존33+신규8=41개 PASS입니다. T12/T13 게임·Driver 본문과 World/정리 코드는 변경하지 않았으므로 앞선 성공을 영향 분석에 따라 재사용합니다. 이번 변경은 Smoke 종료 후 별도 프로필 호출과 그 전용 assertion에 한정됩니다. 모든 Unity 검사를 다시 실행했다는 의미는 아닙니다.

보완 후 최신 후보 fingerprint는 `bbce6a8cde346a2d2275bb154647601a04aa6e55abaf3d235b12c8706befa037`입니다. Python과 문서의 파일별 hash는 보완 manifest에 별도로 포함합니다. 원본 프로덕션 소스·애셋·설정은 보완 전과 동일하며 기존 사용자 점검 기록도 보존했습니다.

## T12·T13의 해석 범위

T12는 동일 clock/session에서600Tick×30주기, 시작/매 주기500·599/전체 직후/302Tick Drain을 비교합니다. 중간 Reset이나 세션 분할이 없습니다. 사망은10·20주기이며 HP0/IsDead/Pending 취소 확인 후 Driver가 Object.Destroy를 요청하고 자연 OnDestroy 정리를 기다립니다. 나머지 Entity·시계는 유지하고 세대별 HP/Mana를 독립 계산합니다.

허용 상태는 Player 영구 Variable2, DummyAlly 정상 충전3, 생존 DummyEnemy의 AllowEnemyDamage1·SwitchCharge3입니다. 첫 주기+300까지의 Ally Buff만 한시 허용합니다. 끝난 Buff/CC/payload/Pending/receipt/큐/일회성 예약은 불허합니다. CD 사전의 default DelayId 슬롯은 활성 예약이 아닙니다. 최종 DummyEnemy 세대3 HP9170/Mana800, 전역 예약0을 확인하며 단순 초기 HP 복귀를 요구하지 않습니다. 상세 oracle은 [V3 보고서](V02ValidationV3Report.md)와 해당 실행 `cycle-ledger.json`에 있습니다.

새 pilot에서 cold/일반2/파괴/Drain 비용을 분리하고 일반28+파괴2의 보수적 외삽과25% 여유를 확인한 뒤 본시험 gate를 준비했습니다. 기본 한도는 변경하지 않았습니다. `capacity-approved.json`은 검토 완료 증거이며 파일의 존재 자체가 사용자 승인 또는 용량 검증을 대신하지 않습니다. queue peak는 Tick 후 표본 최대이며 모든 순간의 절대 최대가 아닙니다.

T13은 실제3번 Play 진입·종료, 자연 Awake/OnEnable/Start, 기본 Reload를 사용합니다. 매회 초기값 및 입력/DR/독립CC/Trigger를 다시 검사하고 종료 전 살아 있는 Buff/CC/Pending/payload를 남깁니다. 종료 전에 게임 상태를 Clear하지 않습니다. 세션별 ID와 다음 초기 도메인 상태를 확인합니다. 합성 Keyboard는 실제 물리 장치 관측을 대신하지 않습니다.

## 누적 주의점 — 게임 계약과 관측

1. **사망과 파괴는 다릅니다.** 관측된 Enemy 사망 경로는 사망 표시/Pending 취소를 수행하지만 자동 Destroy하지 않습니다. EnemyEntity.Die의 비활성화 메서드 존재만으로 Stats.Died에 연결됐다고 판단할 수 없습니다. 승인된 명시 Destroy와 자동 사망·파괴를 별도 표시해야 합니다.
2. **과정과 결과를 독립 판정합니다.** 정상 HP/카운터가 잘못된 중복 적용/해제로 우연히 만들어질 수 있습니다. 독립 기대값, 실제 도메인 상태, 과정 ID/순서/횟수를 함께 사용합니다. Trace 단독 oracle은 아닙니다.
3. **Trace 누락은 PASS가 아닙니다.** 필수 Category/actor 누락, overflow/drop/출력 오류, unknown, 미종료/불완전 footer는 관련 축 판정 불가입니다. 이미 입증된 도메인 FAIL은 유지합니다. 정상 footer도 게임 정리 완료를 뜻하지 않습니다.
4. **종료 관측 범위:** EditorLifecycle은 ExitingPlayMode에서 기록을 닫으므로 이후 모든 OnDestroy를 파일로 입증하지 못합니다. T13의 다음 세션 독립 초기값이 별도 근거입니다. `(sessionId,id)`로 비교하고 root/effect/receipt와 Stack state 수명 ID를 혼용하지 않습니다.
5. **CD 표시:** snapshot의 cooldown 불리언은 사전 ContainsKey에 기반해 만료 default DelayId에서도 true일 수 있습니다. 실제 잔여 예약/시간/재사용을 확인해야 하며, 사전 Count0이나 불리언만으로 누수를 판단하지 않습니다. 이번 범위에서 계측을 수정하지 않았습니다.
6. **기록 설정:** Everything의 Inspector -1 정규화 수정은 유지됩니다. SourceLabel=unknown은 최초 ArgumentException 원인이 아니었습니다. GameplayTraceSettings는 traceEnabled=false여도 enabled 상태 Update가 수동 recorder 설정에 영향을 줄 수 있어 자동 fixture에서는 컴포넌트 자체를 비활성화합니다. 사용자 시험에서는 정상 Settings 경로를 사용합니다.
7. **용량:** 새 T12 약20MB와 G5 장시간 약220MiB/identity8,032는 다른 시나리오입니다. 전자는 임의의 H4 기록량을 보장하지 않습니다. 기본256MiB/identity8,192를 올리지 않았고 필수 근거를 끄지 않았습니다. 부족하면 시험 전용 조정을 별도 승인받아야 합니다.
8. **Key와 수명 정책:** 적용자 구분은 정의+적용자 이름이며 Transform identity만으로 분리되지 않습니다. 같은 이름의 충돌 정책, duration65535의 Variable 영구/Buff 유한 차이, 비활성 중 요청 큐와 재활성 처리 정책은 변경하지 않았습니다. Disable는 Destroy/Dispose가 아닙니다.
9. **Buff/DR:** 총량별 기여는 자기 handle만 갱신/해제합니다. 같은 Key10%×2의 잔여배율.8과 독립 Key10%×2의.81은 다릅니다. DR은 피해 잔여배율이며 하한.15, Fixed 우회, 최종 작은 피해의 정수화0은 서로 다른 계약입니다. 과거 DR 소수점 절삭 결함과 혼동하지 않습니다.
10. **Trigger:** 직접 실행에는 루트 Mana/CD/Pending을 추가하지 않습니다. 준비 실패는 유지, 새 요청(실제 증가0 포함)에만 재시도, 성공은 payload 확보→전체 소비→한 번 실행, 초과 이월 없음입니다. 소비 뒤 예외는 복구/자동 재실행하지 않고 실행 중 새 요청은 새 주기입니다. Enemy 임시 예제의 payload3 Fixed 자기 피해는 DR 시험이 아닙니다.
11. **Projectile/후속:** classified onCompleted/onInterrupted와 legacy onExpire는 다릅니다. 속도0은 TimeExpired 전에 MovementBlocked가 될 수 있습니다. Cursor 애셋 EnemyHit과 Entity-target TargetHit도 구분합니다. 시전자 CC 사례는 효과가 실제 비행 중일 때 적용됐는지 과정으로 확인합니다. StackMechanism.onExpire를 Stack duration 만료 알림으로 해석하지 않습니다.
12. **Tick/AI:** 요청 Tick과 실제 적용 Tick은 큐 위상 때문에 다를 수 있습니다. 60Tick을 정확한 벽시계1초로 가정하지 않습니다. AI 선택 mask, Mechanism 효과 mask, 수신 AllowEnemyDamage 정책은 독립입니다. Variable의 실제 name을 사용하고 같은 거리 후보의 특정 승자를 가정하지 않습니다.

## 누적 주의점 — 시험 환경·운영

- E0/E1의 직접 호출·수동 Tick/물리는 자연 프레임 E2나 직렬화 E3 전체를 대체하지 않습니다. 실제 장치·포커스·표시·AI 체감·자유 전투는 H로 유지합니다. 모든 자동 시험 변형이 영구 애셋으로 준비된 것은 아닙니다.
- 씬 복제만으로 공유 Spec/Skill/Stack이 복제되지 않습니다. 논리 시험은 런타임 복제, 직렬화는 실제 대표 애셋의 최소 smoke로 구분합니다. 원본 PlayGroundAssets를 정리/이동하지 않았습니다.
- 검증 사본 Guard를 유지합니다. **Attack Trace 메뉴의 내부 Single 씬 교체**, **BasePosition 메뉴와 Guard의 불일치**는 해결되지 않은 실행 위험입니다. 작업 중인 일반 Editor에서 실행하지 않습니다.
- 동기 R1은 `-quit`, 비동기 Play Driver는 자체 완료 종료를 사용합니다. R5 namespace는 PipelineDelegatedValidation입니다. 잘못된 진입점/인수/timeout 시도는 PASS 근거가 아닙니다. Batch 전용 Exit를 일반 Editor 툴로 노출하지 않았습니다.
- 제한적 B의 완료/실패/판정 불가/정리·증거 오류 분리는 유지합니다. 실패 주입 결과의 FAIL과 게임 결함을 구분합니다. 정리/증거 오류는 기존 FAIL을 가리지 않고 정상 완료로 승격되지 않습니다. B 추가7h 추정은 실측 인시가 아니며 공통 Runner/UI/새 MenuItem은 만들지 않았습니다.
- 사용자 TickerRunner 및 미커밋·ignored 검사 파일을 보존합니다. 자동 결과는 명시한 후보 hash에만 적용됩니다. 원본의 import/컴파일이 새 직렬화 변경을 만들면 영향 대조가 필요합니다.
- 기존 G5/V1/V2/V3 실패 시도와 진단은 보존합니다. 최종 채택 run과 과거 실패를 섞어 세지 않으며, 자동 사망 가정의 진단 FAIL은 승인된 명시 파괴 시험 PASS로 덮어쓰지 않습니다.

## 다음 결정과 릴리스 gate

1. T08.05의 자동 근거가 완비되었습니다. 해당 수동 반복은 생략할 수 있지만 후보 변경 또는 근거 손실 시 영향 범위 재검증이 필요합니다.
2. 사용자는 최신 가이드에 따라 대표 복제 씬 구성·현재 후보·Reload를 기록하고 H1~H4를 수행합니다. 약21~30분은 준비/실패 재현 제외 추정이며 H4 최소10분은 유지합니다.
3. 미검증 자동 사망·파괴 정책과 새 결함/판정 불가를 결과 검토 때 함께 확인합니다. 새 프로덕션 결함은 별도 수정 승인 대상으로 보고합니다.
4. 모든 필수 조건과 사용자 결과 검토 이후에만 릴리스 판단 및 Version Bump 승인을 요청합니다. 현재는 그 단계가 아닙니다.
