# v0.2 V1 검증 자동화 완료 보고서

2026-12-02. 제한적 B안을 적용한 V1을 완료했습니다. 기존 검사 확장과 관련 회귀를 검증 사본에서 실행했으며, 12개 증거 프로필의 **과정 PASS / 결과 PASS**를 확인했습니다. V2에는 진입하지 않았습니다. 이 결과는 최종 릴리스 승인이나 H1~H4 완료를 뜻하지 않습니다.

## 승인 범위와 기준

- Gameplay Trace의 미커밋 작업을 먼저 `826efe41a457bb4254967709b809457503dd60ae` — `feat(trace): add structured gameplay tracing and regression evidence`로 커밋했습니다.
- 사용자의 점검표 기입 내용, 기존 조사·계획 문서 4개, TickerRunner 작업 상태는 해당 커밋에서 제외했습니다. 점검표에서는 G5 Trace 안내 추가분만 커밋했습니다.
- 이번 V1 변경은 커밋하지 않았습니다. push, Version Bump, 배포, 새 브랜치 생성은 하지 않았습니다.
- [기존 구현 계획](V02ValidationImplementationPlan.md), [V0 보고서](V02ValidationV0Report.md)의 단계·환경·Coverage 분류와 릴리스 기준을 유지합니다. 기존 가이드·점검표·계획서를 개정하지 않았습니다.
- 프로덕션 코드, 기존 씬·Definition·Prefab 및 원본 프로젝트 설정은 변경하지 않았습니다. 새 영구 시험 애셋은 없습니다.

기준·결과 근거는 저장소와 같은 상위 디렉터리의 [V1 증거 폴더](../../audit-results/v02-validation/v1-20261202)에 있습니다. 핵심 파일은 `source-baseline.json`, `final-source-manifest.json`, `final-integrity.json`, `judgment-summary.json`, `coverage-status.json`입니다.

## 실행 환경과 회귀 결과

Unity `6000.3.10f1`, Python `3.9`, Windows에서 실행했습니다. 원본 프로젝트를 열지 않고 `audit-results/v1c`에 준비한 격리 사본에서 기존 Batch 진입점과 Guard를 사용했습니다. 실행별 timeout은 300초이며 프로세스 PID·종료 코드·Unity 로그를 보존했습니다. 신규 Launcher나 사본 동기화 도구는 구현하지 않았습니다.

| 실행 | 기준 실행 | 최종 적용 후 실행 | 결과와 범위 |
|---|---|---|---|
| R1 `GameplayTraceCastChecks.Run` | `baseline-r1-ready` | `verified-r1` | exit 0. G2/G1, namespace, Cast/Commit/Preparation, Time, 공간·관계·대상·기존 AI 회귀 |
| R2 `GameplayTraceIntegrationChecks.RunShort` | `baseline-r2` | `verified-r2` | exit 0. G5 snapshot, G34 및 기존 Stack 회귀 |
| R3 `CastLifecycleChecks.RunPlayMode` | `baseline-r3` | `verified-r3` | exit 0. 기존 Play 수명 68개 assertion과 새 Trace 대조 |
| R5 `DelegatedInputChecks.Run` | `baseline-r5` | `verified-r5-cleanup` | exit 0. 합성 InputAction·실제 Player/Enemy 경로, DR 행렬, 기존 입력 회귀 |
| R6 `GameplayTraceChecks.RunPlayMode` | `baseline-r6` | `final-r6` | exit 0. 실제 Trace settings 시작 및 Play 종료 footer |

R4 Travel, R7 Reload 조합, R8 장시간 관측, R9 부하, R10 자연 Time 초기화, R11 자연 AI 검사는 V0 실행 배정대로 후속 단계/영향 시점에 남겼습니다. 기존 근거와 이번 재실행을 혼합해 최신 후보 PASS로 표시하지 않습니다.

최초 긴 경로의 사본에서는 licensing 및 PackageCache 경로 문제로 검사 실행에 도달하지 못한 시도가 있었습니다. 별도의 짧은 경로에 사본을 다시 준비한 후 기준 검사를 통과했습니다. 실패 시도 로그도 보존했습니다. 사본 import 후 Physics2DSettings는 serializedVersion 5→11 및 Unity 필드 변환을 거쳤습니다. 중력·SimulationMode·레이어 충돌 행렬 등 기존 주요 값은 유지되며 EditorBuildSettings의 차이는 줄바꿈입니다. 원본 설정에는 이 변환을 적용하지 않았습니다. E2 자연 물리 성공을 이 결과로 대신하지 않습니다.

## 구현한 검증 조건

12개 프로필의 도메인 assertion 기록은 합계 **3,151개**입니다. 기존 assertion을 증거에 연결한 항목도 포함하므로 전부 신규 assertion이라는 의미는 아닙니다. JSONL 판정은 도메인 결과와 별도로 실행했습니다.

| 조건 / 환경 | 구현 메서드 | 직접 상태 및 독립 기대값 | 과정 판정 |
|---|---|---|---|
| T01 / E0 | `CastCommitChecks.RequestEvidenceMatrix` | 기존 PipelineBaseline/ManaAndLocks/Timing 재사용. 빈 설정·비용·Pending/CD·재사용 | 22개 요청, 8개 확정, 14개 거부, 5개 실행의 전체 연결. 확정·취소·실행 순서 및 비용 |
| T01 / E1 | `DelegatedInputChecks.InputEvidenceMatrix` | 기존 NormalInputs/EmptyInputs의 실제 InputAction 콜백·도메인 assertion | 17개 요청, 정상 5개/빈 설정 거부 12개, 거부 후 실행 없음 |
| T02 / E0 | `CastPreparationChecks.SpatialTenCycles` | Entity/Position/명시 AI 각 10회, delay120. 비용·Target identity·실행 시 Origin·live/fixed Destination·Pending | 30개 고유 command, 정확한 delay, 공간 좌표와 Target identity. 프레임/실제 마우스 체감은 제외 |
| T03 / E0 및 기존 E1 | `CastLifecycleChecks.CancellationEvidence` | 기존 CC/사망/비활성/재활성/예외/재진입. Play에서는 기존 Area/Projectile 수명 포함 | 모든 확정 root의 비용·종료·Pending·취소 후 실행 부재. 효과 자체 시작/종료 ID 별도 확인 |
| T04 / E0 | `StackBuffChecks.BuffTotalCycles` | Damage/Armor/Haste/Slow/AP/DR, Damage 기준5 별도. 7조합×20주기, 상한 재적용 각10회, split=batch, 감소/Clear/타Key 보존/만료 | 요청 2,520개와 수량 전이 대응, 총량 상한, 기여 소유 ID, 갱신 및 해제 560개 균형 |
| T05 / E1 | `DelegatedInputChecks.DamageReductionMatrix` | 실제 입력→Commit→DamageMechanism→Player 수신→HP. 독립 예상 피해 `[100,80,60,15,15,15,100,0,80,81,70,80,90,100,100]` | 15회 비용·실행·피해 ID, DR 곱과 하한·정수화·실제 HP. Fixed의 미적용 계산 필드는 근거로 사용하지 않음 |
| T06 / E0 | `StackTransitionChecks.CCOwnershipCycles` | 네 CC×20주기. Key A 10회 요청, B 독립 유지, 189/200Tick 경계와 전부 종료 | acquire/release 각1, refresh 제한량 불변, owner/state/handle 소유권과 최종 제한0 |
| T07 / E0 | `StackTriggerChecks.TriggerTwentyCycles` | `+1+1+1`, `+3`, `+5` 각각20주기. 발동60회, 초과 이월0, 새 payload7의 독립 누적·만료 | attempt→준비→소비→실행 ID/순서, payload `[3,3,5]×20`, 새 state60개, 루트 비용 확정 없음 |
| T08 / E0 | `StackTriggerChecks.TriggerGuideRetry` | 실패 Definition,299Tick의0요청 재시도,300Tick 만료, 만료 후0요청 미발동 | 실패2·성공1 attempt, 준비 실패 시 retained, 소비/실행1회. 기존 상한 재시도·예외·재진입 검사도 유지 |
| T09 / E0 | `TimeSystemChecks.Variable120Boundaries` | max3/period120.119/120/121,239/240,0개 소비, 전량 소비 후419/420, 재상한/예약0 | 명시 요청과 주기 변화의 Tick·전후량·실제 delta. 수량0과 `ConsumeVariable(...,0)` 구분 |
| T09 / E0 | `CastCommitChecks.ReceiptEvidenceMatrix` | 기존 SwitchCosts의 정확한Key·고정 분기·보존형·중첩·새 수량·기본 분기·실패 계약 | 수락7, 실행6, 취소된 독립 명령 실행0, receipt 소비3회/각1회, child 루트 비용 없음 |

T05의 15행에는 DR 없음,20%,20%+25%,85%,85%+50%,100%,Fixed 우회, Normal1×하한0.15의 정수화0, 동일Key .8/독립Key .81, 상한, 감소, 다른Key 보존, 제거, 만료를 포함합니다. 공격100·방어/AP/증폭/Shield/재생0을 기존 Fixture 설정으로 사용했습니다.

기존 G2 `StructuredEvidence`는 확정 root 전체의 비용과 취소 root 실행 부재를 추가 검사합니다. G34 `SwitchProfiles`는 표본 `.Any` 확인에 더해 모든 유효 receipt 및 실행 분기의 연결을 검사합니다. 기존 OFF/ON/필터/출력실패/overflow 도메인 비교와 원자성·보상·늦은 부활 방지 검사는 삭제하지 않았습니다.

T08의 실제 Skill 애셋에서 0 요청을 전달하는 직렬화 연결은 V2/E3에 남습니다. T06의 요청 반복은 실제 Projectile10명중 시험을 대신하지 않습니다. T03 기존 Play Fixture의 수명 검사는 V2 자연 프레임 Destroy 시험과 다릅니다.

## 제한적 B 적용 결과

| 계약 | 적용한 범위 | 유지하거나 후속으로 남긴 범위 |
|---|---|---|
| B01 | 새 `V1CheckEvidence`에 완료 여부, 결과 판정, 과정 미판정 상태, assertion, 원래 실패, 정리 실패, 증거 저장 실패를 각각 전달. 호출자가 `RequireDomainSuccess`로 실행 경계에 전달 | 모든 기존 검사의 반환 타입 통합은 하지 않음. 과정은 외부 CLI 완료 전 PASS로 표시하지 않음 |
| B02 | 신규 검사 메서드는 결과를 반환하며 Editor 종료 호출 없음. 기존 Guard와 Batch/Play callback이 최종 종료 담당 | 기존 진입점 전체 리팩터링·공통 Runner 없음 |
| B03 | 신규 Fixture/StackManager/Definition을 별도 정리 시도로 해제. DR Definition 파괴 전 소유 Stack 기여 정리. 결과 저장은 정리 시도 이후. 복합 실패를 별도 배열로 보존 | 기존 Fixture 전체 안전화·일반 개발 Editor 복구 보장은 제외 |
| B04 | 기존 SessionState/Play callback 재사용, 실행 프로세스의 timeout·종료 근거 보존 | 신규 장시간 Driver·Play 재진입 진행 정보는 V2/V3에서 구현. 이번 단계의 완료로 선인정하지 않음 |
| B05 | 독립 Python CLI, 명시 domain/trace/expected/output, JSON 결과와 종료 코드 | Unity의 Python 자동 호출·설치·UI 없음. 원 계획의 필수 범위이므로 B 추가 비용으로 중복 계산하지 않음 |

`V1CheckEvidence.CheckFailureBoundaries`에서 도메인 실패와 정리 실패를 동시에 주입하고, 다음 정리 시도가 실행되는지 확인한 뒤 증거 저장도 실패시켰습니다. 원래 FAIL 및 세 실패 원인이 유지되며 정상 완료로 처리되지 않았습니다. `failure-boundary-contract.json`의 FAIL은 이 **의도된 음성 검사 결과**이며 게임 결함 판정이 아닙니다.

순수 B 추가 비용은 인력 환산 **추정**으로 V0 검토0.75h + V1 구현1.25h/추가검증0.75h + V2/V3 연결·검증2.5h + V4 통합0.75h + 여유1h = **7h** 범위를 유지합니다. 기존 V1 자동화/JSONL 검증 구현 비용은 이 합계와 별개입니다. 이는 실측 인시 보고가 아니라 남은 작업을 포함한 상한 관리용 추정입니다. 후속에서 8h 상한 초과 또는 공통 실행 기반 구축이 필요해지면 범위를 확장하지 않고 보고합니다.

## 독립 Trace CLI와 오류 판정

새 파일은 [v02_trace_checks.py](../Tools/Validation/v02_trace_checks.py), [test_v02_trace_checks.py](../Tools/Validation/test_v02_trace_checks.py)입니다. 표준 Python 라이브러리만 사용합니다. 저장소 루트에서 다음과 같이 실행합니다.

```text
python Tools/Validation/v02_trace_checks.py --domain <V1도메인결과.json> --expected T05.DamageMatrix --trace <정상종료된세션.jsonl> --output <판정결과.json>
python Tools/Validation/test_v02_trace_checks.py
```

- 종료0: 과정·결과 PASS이며 정리/증거 오류 없음.
- 종료1: 독립적으로 확인된 과정 또는 도메인 FAIL. 다른 근거가 부족해도 기존 FAIL 유지.
- 종료2: 불완전·판정 불가·정리/증거 오류. PASS로 승격하지 않음.
- 모든 프로필은 session 시작/정상 footer, seq 연속성, footer 수량, category/actor coverage, configEpoch, truncation, dropped/encode/output/identity 상태를 확인합니다. 필수 값의 `known/valid=false`는 값0으로 대체하지 않습니다.
- `ScenarioStarted/Ended`의 testId/runId로 해당 실행의 기록 범위를 분리합니다. Trace는 실행 순서·수량·연결 근거이며 독립 도메인 assertion을 대신하지 않습니다.

Reader 음성 검사15개가 통과했습니다. 추가로 실제 T02 로그를 복제하여 잘못된 root 연결, 중복 실행, footer 누락, 도메인 FAIL+footer 누락을 주입한 4개 검사가 각각 기대한 FAIL/판정 불가를 반환했습니다. 원래 로그는 수정하지 않았습니다. 근거는 `reader-negative-checks.json`, `reader-real-trace-mutations.json`입니다.

정상 검증 대상 Trace 중 가장 큰 세션은 약72.7MB로 기존256MiB 한도 안이었고 기록 손실이 없었습니다. Trace 기본 설정·한도·아키텍처를 변경하지 않았습니다. 이 수치가 T12의30주기 용량 사전 검사를 대신하지는 않습니다.

## Coverage 상태와 후속 범위

[75조건 상태표](../../audit-results/v02-validation/v1-20261202/coverage-status.json)는 원래 A~D 분류를 유지합니다.

| 상태 | 조건 수 | 의미 |
|---|---:|---|
| 기존 환경에서 관련 재실행 완료 | 30 | 기존 A 조건의 지정된 실행 묶음을 이번 후보에서 확인 |
| 일부 재실행, 나머지 실행 배정 유지 | 9 | A 조건에 연결된 R4/R7/R8 등 후속 근거가 남음. 전체 최신 PASS로 표시하지 않음 |
| V1 확장 완료 | 11 | B 조건의 E0/E1 범위 PASS. 실제 애셋·자연 프레임 범위로 확대하지 않음 |
| V2/V3/H 미실행 | 25 | Projectile 반복 B1개, 통합 C15개, 사용자 D9개 |

V2에서는 실제 Projectile10명중×20주기, 자연 물리/AI/파괴 수명, 임시 Trigger 자기 피해10발동, 대표 직렬화 연결과 동시 Mechanism을 검증해야 합니다. V3의 동일 실행30주기·Drain 및 실제 Play 재진입3회도 미실행입니다. H1~H4의 입력 장치·조작/표시·AI 관측·대표 통합 씬 자유 전투는 그대로 유지합니다. 자동화 미완료 또는 판정 불가 항목의 기존 수동 시험은 삭제하지 않습니다.

## 변경 파일과 보존 확인

기존 검사 파일9개를 확장하고 `V1CheckEvidence.cs/.meta`, Python 검증기/음성 검사, 이 보고서를 추가했습니다. 별도로 기존 `Assets/PlayGroundAssets/PipelineDelegatedValidation/Editor/DelegatedInputChecks.cs`를 확장했습니다. 이 파일은 현재 저장소 ignore 규칙에 포함되므로 **일반 Git diff/stat에 나타나지 않습니다.** 변경 전후 해시와 사본 일치를 증거에 포함했습니다. 추후 V1을 커밋할 때 이 검사 파일도 보존 대상에 포함해야 하며, 이번에는 ignore 규칙 변경이나 강제 staging을 하지 않았습니다.

`final-integrity.json`에서 원본 기존 파일의 변경은 위 시험 소스10개뿐임을 확인했습니다. 프로덕션·Packages·ProjectSettings, 사용자 점검표, TickerRunner는 V1 시작 해시와 같습니다. 시험 소스와 실제 실행 사본의 내용도 일치합니다.

구현 중에는 시험 대상 두 개의 위치 중첩, 닫힌 Trace 세션 참조의 재사용, owner 합계 CC 필드와 개별 handle 필드의 구분, Fixed에서 적용되지 않는 정수화 필드의 취급을 수정했습니다. 각각 Fixture/증거 해석의 문제로 확인했으며 게임 로직이나 계약을 변경해 통과시키지 않았습니다. 이번 범위에서 별도의 프로덕션 수정이 필요한 신규 결함은 확인되지 않았습니다.

**V1 작업 종료 후 대기합니다.** V2/V3 착수, V1 커밋, Version Bump와 push는 각각 사용자 요청·승인 범위를 따릅니다.
