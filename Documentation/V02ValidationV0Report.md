# V0 완료 보고서 및 제한적 B안 선택 자료

작성일: 2026-12-02. 대상 후보: **v02-v0-4edb9d5c22a6**.

## 1. 완료 범위와 다음 승인 지점

V0의 후보 기준 고정, 기존 증거 대조, 전체 조건 대응표, 회귀 실행 목록, V1 기대값 표 및 B01~B05 적용 범위 검토를 완료했습니다. **제한적 B안을 권장합니다.** 순수 추가 비용은 설계·구현·검증·여유를 합쳐 약7시간, 상한8시간(1인일=8시간 가정)으로 제안합니다. B04/B05와 기존 필수 오류 처리를 별도 추가 작업으로 중복 산정하지 않았습니다.

이번 V0는 원 계획 §4의 '각 A 조건을 최신 후보 재실행 대상으로 지정'하는 준비 단계입니다. Unity와 기존 자동 검사를 실행하지 않았으며 기존 성공을 현재 후보의 신규 PASS로 표시하지 않았습니다. V1 코드, 새로운 검증 도구, 사본 생성·동기화, 기존 코드/애셋/설정/계획서 개정 및 Git 작업은 하지 않았습니다.

이 보고서와 V0 증거 파일만 추가했습니다. **A/B 최종 선택, B 적용 범위·추가 비용, V1 착수 승인 전까지 대기합니다.** V0 완료는 v0.2 검증 또는 릴리스 완료가 아닙니다.

## 2. 고정한 기준과 산출물

증거 폴더: [audit-results/v02-validation/v0-20261202](../../audit-results/v02-validation/v0-20261202).

| 산출물 | 내용 |
|---|---|
| [baseline-manifest.json](../../audit-results/v02-validation/v0-20261202/baseline-manifest.json) | Assets/Packages/ProjectSettings/Documentation 총1170개 파일 SHA-256. 후보 fingerprint는 문서를 제외한1118개로 계산 |
| [g5-baseline-delta.json](../../audit-results/v02-validation/v0-20261202/g5-baseline-delta.json) | G5 source-final과 추가/변경/삭제 비교. Git 미커밋 목록이 아니라 과거 콘텐츠 대비 차이 |
| [validation-environment.json](../../audit-results/v02-validation/v0-20261202/validation-environment.json) | Unity 설치, Reload, 기존 사본 차이·marker·과거 출력 경로. 실행 준비 상태 분리 |
| [coverage-conditions.json](../../audit-results/v02-validation/v0-20261202/coverage-conditions.json) | T01~T13의75개 조건. 원문 조건/분류/근거/잔여/담당 단계/관련 suite 및 현재 미실행 상태 |
| [execution-plan.json](../../audit-results/v02-validation/v0-20261202/execution-plan.json) | R1~R11 기존 public 진입점·포함 검사·환경·종료 방식·실행 시점·사전 조건 |
| [v1-expectations.json](../../audit-results/v02-validation/v0-20261202/v1-expectations.json) | 승인 대기 중인 V1 메서드·수치·반복·과정/결과 assertion 표를 기존 계획에서 고정 |
| [historical-evidence-index.json](../../audit-results/v02-validation/v0-20261202/historical-evidence-index.json) | 과거 결과 집계/JSON reader 보고/exit 파일의 경로·hash·종료값. HISTORICAL_ONLY |

Coverage는 A39/B12/C15/D9, 합계75개입니다. 이는 문서의 조건 행 수이며 assertion 수나 PASS 수가 아닙니다. 조건 ID는 `T01.01`처럼 현재 조사 표의 행 순서에 따라 고정했고 원문도 함께 저장했습니다. T별 조건 수는 6/5/5/7/8/6/6/5/7/4/5/5/6입니다. 모든 조건의 현재 후보 결과는 NOT_RUN, 과정·결과 판정은 NOT_EVALUATED입니다.

G5 최종 manifest와 대조한 결과:

- 기존 Assets/Packages/ProjectSettings 파일의 콘텐츠 차이 및 누락은 없습니다.
- 변경 문서는 V02FinalPlaytestGuide.md, V02PlaytestChecklist.md입니다.
- 추가 문서는 CoverageReview, ImplementationPlan, ToolingFeasibilityReview의3개입니다.
- 사용자 문서의 수정 내용을 보존했습니다. Git 상태를 읽거나 조작하지 않았으므로 이 목록을 '미커밋 변경'으로 단정하지 않습니다.

## 3. 실행 환경과 미확인 사항

### 3.1 후보 환경

ProjectVersion은 Unity6000.3.10f1이며 해당 Editor 실행 파일이 설치되어 있습니다. 확인 시 실행 중인 Unity/UnityHub 프로세스는 조회되지 않았습니다. 실제 컴파일 성공을 이번에 확인했다는 뜻은 아닙니다.

EditorSettings의 옵션은 enabled=1/options=0으로 **Domain Reload ON / Scene Reload ON**입니다. 이 값을 기본으로 유지합니다. PGBattlefield와 Spec의 해시도 기존 조사 이후 바뀌지 않았습니다. 대표 씬은 기존 제안대로 PGBattlefield 기반 복제 구성을 후보로 유지하며, 실제 로드/참조 smoke와 최종 H 실행 전 manifest 확정을 남겨 둡니다. V0가 사람의 씬 실행 승인이나 E3 PASS를 대신하지 않습니다.

### 3.2 기존 사본은 바로 재실행하지 않음

기존 사본 `audit-results/pipeline-p0-a1/validation`을 읽기 대조했습니다.

| 항목 | 확인 결과 | 실행 전 처리 |
|---|---|---|
| 원본 Assets 파일 | 동일, 누락0 | 후보 hash 대조 유지 |
| 사본에만 있는 파일 |29개: C34Fixture/Probe, DirectoryLayoutAudit, G0TraceProbe, G5ValidationScene, StackPlaygroundBuilder, 과거 RegressionSamples 및 옛 디렉터리 meta 등 | 목록별 목적·초기화 영향 확인. 묵시적으로 후보의 일부로 간주하지 않음 |
| Packages | 동일 | 유지 |
| EditorSettings | byte hash는 다르지만 줄바꿈을 정규화한 텍스트는 동일 | Reload 불일치로 오해하지 않음. 사본 import 전후 hash 별도 기록 |
| Physics2DSettings | serializedVersion5→11, 필드 명칭/구조 및 기본 필드 추가 등 | import 변환 가능성이 있으나 현재 후보의 실행 등가성을 미리 단정하지 않음. 승인된 실행 준비 시 import 전후 차이 기록 |
| marker | 있음 | marker만으로 후보 일치/격리를 입증하지 못함 |
| g1-output-path.txt | 과거 gameplay-trace-g2 폴더 | 새 실행의 고유 출력 폴더로 지정하기 전 실행 금지 |

현재 상태는 **PREPARATION_REQUIRED_NOT_EXECUTED**입니다. 설치 문제로 실행 불가능하다고 판정한 것은 아니지만, 과거 결과를 덮어쓰며 현재 후보 검증을 시작할 준비도 되어 있지 않습니다. V1 승인 후 기존 사본의 수동 실행 준비 범위를 먼저 확정하고, 후보 파일·허용된 사본 보조 파일·import 변환을 분리한 manifest로 재확인해야 합니다. 이번 V0에서는 사본을 수정하거나 자동 생성/동기화 도구를 만들지 않았습니다.

### 3.3 과거 실패와 최신 판정 구분

G5의 최종 edit-final/short/cast-play/travel/input/reload/memory/load-measure exit는0입니다. 같은 폴더에는 **load-exit=1, load-run-exit=1**인 이전 실패 기록도 있습니다. 이를 삭제하거나 최신 성공으로 덮어쓰지 않았습니다. G5 완료 보고서와 최종 load-measure 결과를 최종 과거 근거로 연결하고, 이전 실패는 이전 시도임을 보존합니다.

새 게임 결함은 이번 읽기 조사에서 입증하지 않았습니다. 최신 후보의 import/컴파일·baseline 실행은 미확인입니다. 실행 중 기준 실패가 나오면 관련 확장 검사를 섞기 전에 재현·환경·기대값을 보고하고 해당 부분을 멈춥니다.

## 4. 기존 회귀 실행 배치

| ID | 진입점 | 포함 범위·중복 방지 | 재실행 배치 |
|---|---|---|---|
| R1 | GameplayTraceCastChecks.Run | G2→G1→Namespace 및 CastLifecycle→Commit→Preparation→Time→BasePosition→RelativeTarget/AttackTrace→TemporaryEnemy/EntityRelation/Origin, TargetContract | V1 관련 확장 전 기준 실행, 변경 후 해당 회귀, V4 최신 후보 |
| R2 | GameplayTraceIntegrationChecks.RunShort | G5 snapshot→G34→StackLifecycle/Trigger/Buff/Transition/Baseline | V1 Stack 기준·회귀, V4. Stack5개를 별도 전수 실행하여 중복 산정하지 않음 |
| R3 | CastLifecycleChecks.RunPlayMode | Play 수명68건의 과거 근거. RunWithRegression 전체를 호출하는 것은 아님 | V1 기준, V2 관련 수명, V4 |
| R4 | TravelRegressionLauncher.Run | 통제 물리 및 자연 FixedUpdate ProductionChecks | V2 실제 경로 기반, V4 |
| R5 | PipelineDelegatedValidation.DelegatedInputChecks.Run | 합성 입력→실제 Player/Enemy/Stack/Switch, 수동 물리 | V1 기준, V2 연결, V4 |
| R6 | GameplayTraceChecks.RunPlayMode | 실제 Trace settings/Play 종료 근거. R1의 동기 Run과 별개 | Trace 실행 기준 및 V4 변경 영향 |
| R7 | GameplayTraceReloadChecks.Run |4 Reload 조합×2, Trace 수명 | 기존 G5 근거 유지. static/driver/수명 변경 영향 시 V3/V4 재실행. 신규 T13은 별도 필수 |
| R8 | GameplayTraceIntegrationChecks.RunMemory | 양수 피해·OFF/ON36000Tick·관측 보유 상태, Null sink | 기존 근거 유지, 관측/보유 영향 시 V3/V4 재실행. 신규 T12 대체 아님 |
| R9 | GameplayTraceIntegrationChecks.RunLoad | G5 장시간 제어 부하 | Trace 부하/옵션 변경 영향 시 V4 재실행. H4 및 T12 대체 아님 |
| R10 | TimeLifecyclePlayModeLauncher.Run | 자연 시간 초기화/수명 | 시간·초기화 경로 영향 시 V1/V3. E0 TimeSystem과 구분 |
| R11 | TemporaryAIPlayModeChecks.Begin | 자연 Start/AI 이동·공격 | V2 AI 기준. 과거 코드 존재를 최신 성공으로 취급하지 않음 |

R1 외의 위 짧은 이름은 `ExitLab.` namespace입니다. A 조건 대응 JSON에는 관련 R번호와 원문 근거를 함께 보존했습니다. 기존 결과가 없는 환경은 확인된 과거 PASS라고 쓰지 않습니다. V4에서는 조건별로 최신 실행과 사용 가능한 과거 근거의 역할을 다시 대조합니다.

실행 지침:

1. 원본과 다른 사본 절대 경로, marker, 후보 hash 및 허용 보조 파일을 확인합니다. 같은 사본에서 Unity를 동시에 실행하지 않습니다.
2. 새 run 출력 폴더를 사용하고 고정 상대 경로의 legacy 결과도 run별로 보존합니다. 과거 `run-next.ps1`는 과거 출력·복사·대기 파일을 사용하므로 그대로 재사용하지 않습니다.
3. R1은 동기 Run 종료 뒤 프로세스 종료가 가능한 방식입니다. R2~R11의 비동기 진입점에는 Play/Coroutine 완료 전에 종료하는 옵션을 붙이지 않습니다. finite timeout과 실패 증거 보존은 기본 실행 품질이며 B 비용이 아닙니다.
4. 예외 주입의 예상 로그와 실제 실패를 구분하되 exit0만으로 PASS를 정하지 않습니다. 결과 파일·횟수·과정/결과 근거를 확인합니다.
5. **Attack Trace 메뉴의 내부 OriginCastPositionChecks Single 씬 교체 경로**, **BasePosition 메뉴와 batch Guard의 불일치**를 위험 항목으로 유지합니다. 일반 개발 Editor에서 우회 실행하지 않습니다.
6. TravelRegressionLauncher처럼 자체 Guard가 없는 진입점도 사본 경로 검증 후 batch로만 사용합니다. 현재 Guard를 제거/완화하거나 메뉴 문제를 수정하지 않습니다.

## 5. V1 기대값과 적용 파일 고정

기존 계획의 V1 표를 증거 JSON에 그대로 고정했습니다. 주요 기준은 다음과 같습니다.

- T01: 정상 root 비용10·실행1, 빈 설정/사전 거부0, 요청별 ID의 비용/실행/취소 구분.
- T02: delay120, 모드별10회, Target identity 고정·Origin 실행 위치·Entity live/Position fixed 및 이전 Context 비재사용.
- T04: 각 Buff20주기, max3 후10재적용, 기준100의120/130/100 및 기준5의6/5, AP 총량·타 Key 보존.
- T05: 실제 Normal100→HP100/80/60/15/15, .8/.81 구별, Fixed 우회 및 작은 정수화0 별도.
- T06: 네 CC의20주기·동일 Key 기여1·독립 해제. 실제 Projectile10명중×20은 V2 담당입니다.
- T07~T08: threshold3의20주기, 초과1회/전체 소비, 실패 유지·0 재시도·300Tick 만료·소비 후 무복구. 임시 Enemy 자기 피해10발동은 V2입니다.
- T09: max3/period120의 경계, 정확한 Key/캡처량·보존/중첩/기본 분기·늦은 보상 및 모든 receipt 과정 대조.

수치의 정확한 요청/수락/적용 Tick 위상은 해당 기존 fixture에서 검증한 계약을 사용합니다. 실제 결과를 역산하여 기대값을 고치지 않습니다. Fixture/새 runtime Definition은 승인된 V1에서 작성하며 이번 V0에서는 만들지 않았습니다.

## 6. B01~B05: 기존 요구와 순수 추가 범위

### B01 Completion Contract — 핵심 추가

**기존에 포함:** 조건별 기대/실제값, 과정·결과 분리, FAIL 및 판정 불가 기록, manifest/conditions 출력. 이 기록 자체는 A에도 필수입니다.

**미확정:** 새 core가 호출자에게 어떤 완료 정보를 넘기는지, 검사 예외와 증거 I/O 예외·정리 예외가 함께 발생했을 때 어떤 정보를 보존하는지. 현재 BU.Run 등은 void/throw와 결과 파일에 의존하고, 새 V02 driver의 내부 결과 전달 계약은 아직 없습니다.

**추가 제안:** 새 core/추가 메서드가 해당 클래스 내부의 작은 결과 값 또는 명시적 완료 콜백으로 결과를 전달합니다. 필요 필드는 실행 완료/Timeout/미완료, 과정 판정, 결과 판정, 원래 검사 실패, 증거 오류, 정리 오류입니다. 모든 legacy 검사에 공통 반환 타입을 강요하지 않습니다. 단일 status에 오류를 덮어쓰는 대신 서로 독립된 항목으로 보존합니다.

**대상:** StackBuffChecks에 추가할 BuffTotalCycles, StackTransitionChecks.CCOwnershipCycles, StackTriggerChecks.TriggerTwentyCycles, CastPreparationChecks.SpatialTenCycles, TimeSystemChecks.Variable120Boundaries, CastCommitChecks/GameplayTraceStackChecks의 새 receipt 검증 메서드 및 V02IntegrationChecks/V02CombatCycleChecks/V02SessionChecks의 신규 core/Finish. 실제 메서드 이름은 기존 계획의 제안명이며 아직 구현되지 않았습니다.

**효과:** 현재 호출자가 기록 성공과 게임 검증 성공을 혼동하지 않고, FAIL 후 cleanup 실패가 발생해도 두 원인을 받습니다. 향후 메뉴가 Console/exit code를 재해석할 필요가 줄어듭니다. 기존 메서드의 모든 반환 타입 변경은 제외합니다.

### B02 Execution Boundary — 신규 driver에만 추가, 기존 충족분 제외

**기존에 포함:** 많은 Cast/Stack private 검사 메서드는 이미 Exit하지 않습니다. BU.Run도 직접 Editor를 종료하지 않고 wrapper가 종료합니다. 이 부분은 유지이며 추가 비용0입니다.

**추가 제안:** 신규 V02 driver의 core/fixture/assertion은 결과만 전달하고 마지막 batch Finish에서 증거·정리 결과를 취합한 뒤 Exit합니다. 기존 GameplayTraceIntegrationChecks처럼 core와 완료 경로의 Exit가 섞이는 패턴을 신규 코드에 복제하지 않습니다. 동기 함수와 SessionState 기반 비동기 driver는 별개로 둡니다.

**대상:** 계획된 `Assets/ExitLab/Editor/V02IntegrationChecks.cs`, `V02CombatCycleChecks.cs`, `V02SessionChecks.cs`의 Begin/검사 core/Finish. 기존 public Run·RunPlayMode·Guard·legacy Exit 경로는 그대로 유지합니다.

**효과:** 새 메서드를 호출해 검사해도 예상치 못한 Editor 종료가 없고, 완료 정보를 한 번 받아 종료 여부를 정할 수 있습니다. 향후 UI 연결 시 core에서 Exit를 찾고 제거하는 재작업을 줄입니다.

### B03 Cleanup Boundary — 필수 정리에 더해 복합 실패 보존

**기존에 포함:** fixture Dispose/finally, 사본 격리, 정상/실패 시 소유 객체와 설정·구독 정리. 이것을 새 B 기능으로 산정하지 않습니다.

**추가 제안:** 직접 수정하는 새 경계에서는 core 실패를 먼저 보관하고 정리 단계와 증거 저장을 별도로 시도합니다. 정리 단계 하나가 실패해도 가능한 나머지 소유 자원의 해제는 시도하며, 정리 오류를 원래 실패와 나란히 결과에 추가합니다. 증거 저장 예외가 정리 진입을 막지 않도록 합니다. 건강한 성공 판정은 cleanup 성공까지 필요합니다.

**대상:** 위 신규 core/Finish, 새 V1 검사에서 추가로 소유하는 runtime Definition/구독/temporary fixture의 try/finally. 기존 RelativeTargetPipelineChecks/OriginCastPositionChecks 전체 정리 경로를 리팩터링하지 않습니다. 기존 BU 등 이미 복원 후 I/O를 수행하는 부분은 같은 작업을 다시 하지 않습니다.

**효과:** 현재 검사의 원인 손실과 잘못된 정상 완료를 줄이는 실질적 개선입니다. 사본 밖의 일반 Editor 완전 복구, 프로세스 강제 종료 이후 복원, legacy 전수 정리는 보장하지 않습니다.

### B04 Async Lifecycle — 기존 계획 유지, B01 전달 형식만 연결

SessionState 최소 정보, Play callback, deadline/Timeout, 세션별 결과 및 미완료 처리는 V2/V3의 기본 실행 품질입니다. 범용 scheduler·전역 서비스·대화형 취소를 만들지 않습니다. 별도 B 추가 구현 비용은0으로 두고 B01 결과를 기존 stage/Finish에 연결하는 작업만 B01 비용에 포함합니다.

대상은 V02IntegrationChecks.Begin의 자연 수명 진행, V02CombatCycleChecks.ThirtyCycles/Finish, V02SessionChecks.ThreeSessionGameplay의 EnteredPlayMode/EnteredEditMode 처리입니다. reload를 넘어서는 정보는 runId, stage/index, deadline, 증거 경로와 필요한 이전 세션 식별자뿐이며 게임 객체를 보관하지 않습니다.

### B05 Independent Trace CLI — 기존 계획 유지

명시 input/expected/output, 기계 판독 결과, 오류/증거 부족 구분, 독립 Python 실행은 이미 V1~V4의 `Tools/Validation/v02_trace_checks.py` 요구에 포함됩니다. CLI 인수·종료 코드 정의도 독립 실행에 필요한 기본 계약이며 B 순수 추가 비용으로 산정하지 않습니다. Unity의 Python 호출/설치는 하지 않습니다.

짧은 보완안: 결과 JSON에는 과정/결과 판정, 입증된 FAIL, evidence/tool 오류를 각각 남깁니다. exit0은 완전한 정상, exit1은 입증된 assertion FAIL, exit2는 FAIL이 입증되지 않았지만 증거 부족/입력·도구 오류/미완료 상태를 뜻하도록 제안합니다. 동시에 FAIL과 I/O 오류가 있으면 상세 결과에 모두 보존하고 FAIL 우선으로 처리합니다. 결과 파일 자체가 쓰이지 못하면 stderr/종료값은 전달 수단일 뿐 파일이 있는 것처럼 취급하지 않습니다. 정확한 CLI 구현은 V1 승인 후입니다.

## 7. 짧은 실행 계약 보완안 — B 채택 시에만 신규 코드에 적용

1. 기존 `Run()`/`RunPlayMode()`는 유지하고 새 검사 메서드/driver가 만든 로컬 결과를 호출자가 받습니다. 공개 API 전면 변경, 공통 result framework는 만들지 않습니다.
2. core 검사 실패, 과정/결과 verdict, 실행 미완료, evidence 오류, cleanup 오류를 별도 저장합니다. 기존 FAIL은 뒤의 어떤 오류에도 지워지지 않습니다.
3. 신규 batch 경계는 **core 종료 → 가능한 정리 모두 시도 → 결과/증거 저장 시도 → 최종 완료 통지/Exit**를 보장합니다. 실패 직전 도메인 snapshot은 정리 전에 확보하고, 정리 후 상태로 실패 근거를 대체하지 않습니다. 저장 실패에도 정리는 이미 시도되거나 finally로 보장됩니다.
4. 새 비동기 driver는 완료 통지를 한 번만 수행하도록 기존 stage/완료 플래그로 제한합니다. timeout 때 이미 확인된 FAIL이 있으면 FAIL을 유지하고 미완료를 함께 표시합니다.
5. 종료 코드만으로 전체 PASS를 결정하지 않습니다. 결과·evidence·cleanup이 모두 충족되어야 정상 완료입니다. legacy 검사 실패는 기존 로그/예외/종료 경로로 보존하고 신규 결과로 무리하게 전부 변환하지 않습니다.

추가 검증은 신규 경계에서 다음 최소 사례로 제한합니다: 정상 결과 전달, core FAIL+cleanup FAIL 동시 발생, evidence 쓰기 실패에서도 cleanup 시도, cleanup 단독 실패의 정상 완료 금지, 비동기 timeout/중복 callback의 미완료 및 단일 완료 처리. 기존 도메인/Trace fault 시험 전체를 B 검증으로 중복 재작성하지 않습니다. 경계 검사는 새 테스트 파일/클래스 체계를 만들지 않고 해당 신규 검사 클래스의 작은 자체 검증으로 배치할 수 있습니다.

## 8. 비용·단계 영향·호환성

기본 A안 구현 비용은 기존 추정 **4.75~9.5인일**입니다. 아래 B 비용은 기본 T01~T13 자동화·필수 오류 처리·JSONL·fixture 정리와 분리한 추가분입니다. 시간은 예산 추정이지 이번 V0의 실측 공수 기록이 아닙니다.

| 단계 | 추가 설계/문서 | 순수 추가 구현 | 순수 추가 검증 | 합계 | 영향 |
|---|---:|---:|---:|---:|---|
| V0 |0.5h|0|0|0.5h|현재 B 계약 비교와 작은 보완안. 이 단계에서도 B 구현은 없음 |
| V1 |0.25h|0.75h|0.75h|1.75h|새 메서드의 결과/실패 보존 경계와 대표 복합 실패 검사 |
| V2 |0|1h|0.75h|1.75h|신규 자연 수명 driver의 core/Finish·정리 분리 |
| V3 |0|0.5h|0.5h|1h|같은 결과 계약 연결·timeout/미완료 전달. 기본 async 구현은 A 비용 |
| V4 |0.25h|0|0.75h|1h|실행 계약 문서·최신 경계 회귀. 기본 전체 회귀는 A 비용 |
| 추가 불확실성 여유 |—|—|—|1h|국소적인 연결 차이 대응 |
| 총계 |1h|2.25h|2.75h|**7h**|여유1h 포함. 승인 상한8h 이내 |

B 선택 시 전체 추정은 기본 비용에 최대1인일을 더한 범위이며, 기본 구현 자체의 변동/새 결함 수정 비용을 B 비용에 숨기지 않습니다. 7시간 추정이 실제로 성립하려면 기존 공개 진입점·legacy 결과 구조를 그대로 두고 신규/직접 수정 메서드만 다뤄야 합니다.

각 단계 완료 보고서에 B 추가 작업/검증 공수를 별도 기록합니다. 예상 누계가8시간을 넘거나 기존 전체 이관/공통 실행 기반이 필요해지면 B를 형식적으로 축소 완료하지 않습니다. 추가 작업에 들어가기 전에 보고하고 **A안 전환을 우선 권장**합니다. 이미 적용한 승인 범위의 국소 개선도 사용자가 검토할 수 있게 명시하며 임의로 되돌리지 않습니다.

호환성: 기존 public void 진입점과 Guard는 유지, 기존 suite 포함 관계 유지, 검사 기대값·횟수 변경 없음. 결과 전달 보강으로 legacy 외부 호출 방식이 바뀌면 안 됩니다. 신규 결과 타입이 있더라도 새 driver 내부 또는 해당 검사 범위에 한정합니다.

남는 위험: 기존 검사 자체의 I/O/정리 취약점은 그대로 존재합니다. process crash 이후 복구를 보장하지 않습니다. 현재 사본의 추가 파일/설정 차이는 별도 실행 준비 문제이며 B로 해결하는 기능이 아닙니다. 해당 문제가 실제 baseline 실패로 나타나면 범위를 확대하지 않고 보고합니다.

## 9. 최종 권장과 승인 요청 범위

**제한적 B안을 권장하는 이유는 B01/B03의 복합 실패 보존과 B02의 신규 driver 종료 분리가 실제 동작 품질을 바꾸기 때문입니다.** Console/문서 명칭 변경만 하는 안이 아닙니다. 기존 계획의 필수 산출물·timeout·CLI·fixture 재사용을 추가 비용으로 중복 계산하지 않았습니다.

채택 범위는 V1에서 새로 추가/직접 수정하는 검사 메서드, V2/V3 신규 driver 및 신규 결과 전달 경계입니다. 신규 MenuItem/EditorWindow, ValidationRunner, Batch launcher, 사본 자동 생성/동기화, legacy 전수 안전화/API 통합, Guard 변경, 범용 판정 엔진은 모두 제외합니다.

사용자 결정이 필요한 사항:

1. A안 또는 위 제한적 B안 중 최종 선택.
2. B라면 위 적용 범위와 **추가7시간 추정·8시간 상한** 승인.
3. 선택한 방안을 전제로 **V1 구현 착수 승인**. V1 시작 시 사본 실행 준비와 기존 관련 baseline을 먼저 확인하며, 기준 실패는 확장 전에 보고합니다.

T01~T13/H1~H4, 같은 실행의 T12 30주기·Drain, T13 실제 Play, Trace 용량·건전성, 기존 릴리스 기준은 유지합니다. V0와 V1 사이에 이번 A/B 결정 gate를 추가한 것 외에는 기존 단계 승인 구조를 바꾸지 않습니다. 다음 승인이 올 때까지 V1을 시작하지 않습니다.
