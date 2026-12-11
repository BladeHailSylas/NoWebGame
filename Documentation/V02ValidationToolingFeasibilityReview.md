# v0.2 검증 툴화 타당성 및 도입 시점 보충 조사

작성일: 2026-12-02. 기준 문서: [구현 계획](V02ValidationImplementationPlan.md), [Coverage 조사](V02PlaytestCoverageReview.md).

## 1. 권장 결론

**B안을 좁게 채택하되, 추가 작업을 약0.5~1인일로 제한하는 방안을 권장합니다.** 이번에 새로 만드는 검사에서 결과 전달·환경 정리·Batch 종료 책임만 구별하고, MenuItem·EditorWindow·공통 실행 서비스는 만들지 않습니다. 기존 검사 전체를 재구성해야 한다면 그 부분은 유보하고 A안으로 진행하는 편이 v0.2 목적에 맞습니다.

근거는 다음과 같습니다.

- 검사는 이미 fixture와 하위 메서드, public Run, Play 전환 wrapper를 상당 부분 나누고 있습니다. 시스템별/묶음 Batch 실행에는 새로운 ValidationRunner가 필수적이지 않습니다.
- 반면 대화형 실행의 안전성은 균일하지 않습니다. 메뉴가 있어도 Batch Guard에 막히는 검사, 메뉴의 내부 호출이 씬을 교체하는 검사, 프로세스 종료를 정리 경계로 사용하는 검사가 공존합니다.
- MenuItem 몇 개만 붙여 현재 프로젝트에서 전체 회귀를 안전하게 실행할 수는 없습니다. Guard를 유지한다면 핵심 신규 검사는 별도 사본의 Batch 프로세스로 실행해야 합니다.
- 지금 분리해 둘 가치가 있는 것은 새 코드의 결과/종료/정리 경계입니다. 안전한 장시간 제어, 중단, 사본 관리, 결과 UI의 구현비는 지금이나 v0.2 이후나 대체로 남습니다. 지금 전체 툴화를 해야 큰 비용을 절약한다는 근거는 없습니다.

이 보고서는 소스의 정적 조사입니다. 메뉴 클릭, Unity 실행, 실패·중단 실험은 하지 않았으므로 아래 안전 분류는 실행 인증이 아닙니다. 새 보고서만 작성했으며 기존 계획·소스·애셋·설정·자동 검사·Git은 변경하지 않았습니다. 발견한 실행 안전성 문제는 여기서 보고만 합니다.

## 2. 기존 메뉴 등록과 실제 실행 범위

Assets의 C#을 검색하여 현재 MenuItem 등록13개를 확인했습니다. 그중 ExitLab 관련8개, 기타 진단/마이그레이션5개입니다. 메뉴 등록과 호출 경로의 안전성을 구별해야 합니다.

| 메뉴 / 구현 | 실제 동작·제한 | 일반 개발 프로젝트 판단 |
|---|---|---|
| Check Entity Relations / [EntityRelationChecks.Run](../Assets/ExitLab/Editor/EntityRelationChecks.cs) | Preview Scene의 Entity/Collider 관계표 검사. finally에서 Preview Scene 종료 후 결과 파일 기록 | 가장 적합한 기존 대화형 검사. 정상 Edit 상태에서 재사용 가능 |
| Check Relative Target Pipeline / [RelativeTargetPipelineChecks.Run](../Assets/ExitLab/Editor/RelativeTargetPipelineChecks.cs) | Edit 전용, 경로 없는 씬 거부, Additive 씬 사용. 전역 Physics2D 설정 변경·Simulate 후 finally 복원 | 조건부. Additive가 물리 세계를 완전히 격리한다는 뜻은 아님 |
| Check Temporary Enemy AI / [TemporaryEnemyChecks.Run](../Assets/ExitLab/Editor/TemporaryEnemyChecks.cs) | Edit 전용, 경로 없는 씬 거부. Additive fixture, 시계/Collector singleton을 교체하고 복원. Enemy Start 명시 호출 | 조건부. 사용자 씬의 물리 후보/ExecuteAlways 및 다른 검사와 동시 실행 피해야 함 |
| Check Base Position and Destination / [BasePositionChecks.Run](../Assets/ExitLab/Editor/BasePositionChecks.cs) | 메뉴가 있지만 시작부터 isBatchMode와 검증 사본 marker 요구 | 일반 Editor에서는 거부됨. 메뉴 존재를 지원 기능으로 세지 않음 |
| Check Attack Trace / [AttackTraceChecks.Run](../Assets/ExitLab/Editor/AttackTraceChecks.cs) | 자체 로그 옵션 복원 외에 TemporaryEnemyChecks.RunWithRegression을 호출 | **현재 일반 프로젝트 실행 비권장. 아래 내부 호출의 씬 교체 문제** |
| Create isolated scene (once) / [ExitLabBuilder.Build](../Assets/ExitLab/Editor/ExitLabBuilder.cs) | 기존 씬 경로가 있으면 거부. 저장 확인 후 Single 새 씬, Generated Prefab/씬 생성, SaveAssets | 검사 버튼이 아니라 환경 생성 도구. 사용자 승인·깨끗한 작업 상태 필요 |
| Validate saved scene (no gameplay) / ExitLabBuilder.Validate | 저장 씬을 필요 시 Additive 로드, 참조/물리 설정/의존 검사, 새로 연 씬만 닫음 | 조건부 읽기 진단. gameplay 검증 아님 |
| Open Temporary AI Playground / [TemporaryAIPlaygroundMenu.Open](../Assets/ExitLab/Editor/TemporaryAIPlaygroundMenu.cs) | 저장 확인 후 Single 빈 씬과 playground 생성. 자동 저장하지 않음 | 수동 시험 환경 개설이며 자동 검사 성공을 반환하지 않음 |
| Preview Migration / [TargetMaskMigration.Preview](../Assets/Editor/TargetMaskMigration.cs) | Scan 후 고정 경로에 보고서 저장 | 저장된 데이터의 미리보기. 미저장 변경까지 검증했다고 해석하지 않음 |
| Apply Reviewed Migration / TargetMaskMigration.ApplyReviewed | 검토·대화상자 뒤 원본 파일에 migration 적용 | 검증 묶음에 포함하면 안 되는 명시적 변경 도구 |
| Heavy MonoBehaviours / [MonoSizeReport](../Assets/Editor/MonoSizeReporter.cs) | MonoScript 타입의 멤버 수 집계/Console | 읽기 진단. 게임 계약 PASS와 무관 |
| Missing References / [MissingRefScanner.Scan](../Assets/Editor/MissingRefScan.cs) | AssetDatabase로 로드한 GameObject/Component를 순회 | 읽기 진단. 씬·ScriptableObject 전수 검증이나 managed reference의 완전성을 보장하지 않음 |
| Asset Dependency Graph / [DependencyGraphExporter.Export](../Assets/Editor/DependencyReporter.cs) | Assets/DependencyGraph.dot 쓰기 후 Refresh | 출력 파일을 덮어쓰는 진단. 원본 무변경 검사와 구별 |

### 중요한 내부 호출 경로

`AttackTraceChecks.Run → TemporaryEnemyChecks.RunWithRegression → EntityRelationChecks.Run → TemporaryEnemyChecks.Run → OriginCastPositionChecks.Run` 순서입니다.

[OriginCastPositionChecks.Run](../Assets/ExitLab/Editor/OriginCastPositionChecks.cs:42)은 Guard나 씬 저장 확인 없이 `NewScene(..., Single)`을 호출하고 GameTime의 Ticker/DelayScheduler를 교체합니다. finally는 시험 객체를 삭제하지만 이전 씬/시계를 원상 복구하지 않습니다. AttackTraceChecks의 바깥 finally는 AttackLog 옵션과 자신의 객체만 정리합니다. 따라서 **개별 TemporaryEnemyChecks.Run의 복원 코드가 존재해도 Attack Trace 메뉴 전체의 안전성을 보장하지 못합니다.** 실제 사용자 데이터 손실이 발생했다고 주장하는 것은 아니며, 안전한 대화형 경로가 아니라는 소스 근거입니다.

BasePositionChecks의 메뉴와 Batch 전용 Guard가 동시에 있는 것도 확인했습니다. 이 메뉴의 Guard를 제거하는 방식으로 해결하면 안 됩니다. 이번 조사는 두 문제를 수정하지 않습니다.

## 3. Batch·검사·환경·결과의 현재 책임 분리

### 3.1 재사용 가능한 구조

| 구조 | 실제 코드/호출 | 의미 |
|---|---|---|
| 동기 검사와 작은 fixture | StackBuffChecks.Run→DamageReduction/Scalars/Percentages/OwnershipAndReset/FailuresAndRollback; Fixture.Dispose | 내부 알고리즘/상태 검사 재사용 기반이 이미 있음 |
| 기존 회귀 묶음 | CastLifecycleChecks.RunWithRegression→CastCommitChecks.RunWithRegression→CastPreparationChecks.RunWithRegression→TimeSystemChecks.RunWithRegression→BasePositionChecks.RunWithRegression 등 | 시스템별/전체 선택 실행은 명시적 호출 목록으로 충분. 중복 포함을 펼쳐 확인해야 함 |
| Stack 묶음 Play wrapper | StackLifecycleChecks의 EnteredPlayMode callback→Run/Trigger/Buff/Transition/Baseline→Exit | Stack 5개를 묶는 진입점이 이미 있음. 개별 Run을 다섯 번 다시 실행할 필요 없음 |
| 검사 내용/시작 wrapper | Cast/Stack의 RunPlayMode vs Run; G5의 RunLoad vs StartLoad/Update | 부분적 분리는 존재. 공통 인터페이스로 전면 교체할 필요 없음 |
| 실제 프레임 검사 | TravelRegressionRunner.Start→Coroutine Run→ProductionChecks; TemporaryAIPlayModeChecks.Begin→Observe | 프레임과 자연 수명 검사는 일반 동기 Run과 다른 driver가 필요 |
| 실제 Play 재시작 | GameplayTraceReloadChecks.Run→Next→InPlay→AfterPlay→Next | Domain Reload를 건너는 진행 상태의 기존 사례. T13 신규 driver에 패턴 재사용 가능 |

관련 파일: [CastLifecycleChecks](../Assets/ExitLab/Editor/CastLifecycleChecks.cs), [TimeSystemChecks](../Assets/ExitLab/Editor/TimeSystemChecks.cs), [StackLifecycleChecks](../Assets/ExitLab/Editor/StackLifecycleChecks.cs), [StackBuffChecks](../Assets/ExitLab/Editor/StackBuffChecks.cs), [TravelRegressionRunner](../Assets/ExitLab/TravelRegressionRunner.cs), [TemporaryAIPlayModeChecks](../Assets/ExitLab/Editor/TemporaryAIPlayModeChecks.cs), [GameplayTraceReloadChecks](../Assets/ExitLab/Editor/GameplayTraceReloadChecks.cs).

### 3.2 현재 결합과 제한

- **Run에 여러 책임이 남아 있습니다.** Guard, 시계/씬 구성, assertion, static Results, 고정 경로 File.WriteAllLines가 한 클래스에 함께 있습니다. 하위 메서드가 있어도 public Run을 순수 검증 함수로 취급할 수 없습니다.
- **void/예외/로그/exit code가 섞입니다.** 일부 Check는 예외로 중단하고 일부 driver가 성공 여부를 기록한 뒤 프로세스를 종료합니다. V02의 조건별 과정/결과 판정을 그대로 전달하는 공통 반환 계약은 아직 없습니다.
- **출력 위치가 일정하지 않습니다.** Application.dataPath 기준 상위 경로, CWD 상대 경로, G5의 `g1-output-path.txt` 등이 공존합니다. 고정 이름 출력은 재실행 시 이전 증거를 덮어쓸 수 있습니다.
- **정리 코드는 존재하지만 사용자 작업 상태의 완전한 복구 계약은 아닙니다.** 여러 fixture가 IDisposable/finally로 객체·설정·구독을 복원합니다. 반면 OriginCastPositionChecks는 시계를 복원하지 않으며 TravelRegressionRunner는 프로세스 종료를 전제로 전역 물리/시간을 바꿉니다.
- **finally 안의 I/O도 실패할 수 있습니다.** RelativeTargetPipelineChecks는 결과 쓰기 뒤 씬을 닫고, OriginCastPositionChecks는 결과 쓰기 뒤 Collector 해제/객체 삭제를 수행합니다. 쓰기 실패 시 후속 정리가 생략될 경로가 있습니다. 프로덕션 결함이 아니라 대화형 전환 시 고려해야 할 검증 driver 위험입니다.

### 3.3 비동기·Reload·중단

[DelegatedInputChecks](../Assets/PlayGroundAssets/PipelineDelegatedValidation/Editor/DelegatedInputChecks.cs)는 SessionState 플래그와 InitializeOnLoad의 playModeStateChanged로 Play 진입 후 검사합니다. 입력 장치·InputSystem 설정·Physics2D 설정을 변경하고 finally에서 복원한 뒤 EditorApplication.Exit를 호출합니다. 합성 입력 검사이지 일반 사용자의 열린 Play 세션에서 병행하는 도구가 아닙니다.

[GameplayTraceIntegrationChecks](../Assets/ExitLab/Editor/GameplayTraceIntegrationChecks.cs)는 RunLoad에서 Single 씬으로 바꾸고 Play 진입, StartLoad에서 EditorApplication.update를 구독합니다. targetFrameRate=60, vSyncCount=0, AttackLog/Unity logger 상태 변경, Trace 세션 교체, ProfilerRecorder 시작이 포함됩니다. CompleteLoad/Fail에서 update를 해제하고 파일 기록·Exit를 수행합니다. Fail 경로가 모든 profiler/fixture/기존 설정을 이전 값으로 복원하는 대화형 종료 계약은 아닙니다.

TemporaryAIPlayModeChecks는 stage와90초 deadline을 SessionState에 저장하고 Observe에서 timeout을 검사합니다. G5 Reload는 조합/이전 옵션/이전 파일을 SessionState로 보존하고 Restore를 호출합니다. 그러나 이들 사이의 전역 실행 잠금·일관된 cancellation·모든 Play 전환 timeout은 없습니다. 개별 플래그는 동일 프로젝트 내 모든 검사 중복 실행을 막는 lock이 아닙니다.

프로세스 crash/강제 종료에는 finally가 보장되지 않습니다. 지금의 설계에서는 사본을 폐기·재구성할 수 있는 격리가 이 위험을 제한합니다. 일반 Editor 툴로 전환하려면 dirty scene/asset, 이벤트/시계, 실패한 정리, 재컴파일/Reload 도중 진행 상태까지 추가 검증해야 합니다.

## 4. 실행 안전성 분류

아래 S1~S3는 이번 안전 분류이며 기존 Coverage A~D나 환경 E0~H와 별개입니다. E0라고 자동으로 일반 프로젝트에 안전한 것은 아닙니다. 모든 대화형 진단은 최소한 import/compile/Play 전환 중이 아닌 정상 Edit 상태를 전제로 합니다.

| 검사/도구 그룹 | 분류 | 근거·사전 조건 |
|---|---|---|
| EntityRelationChecks.Run | S1 일반 개발에서 사용 가능한 후보 | Preview Scene, close가 결과 I/O보다 먼저. 기존 gameplay 시계/씬 교체 없음. 실행 인증은 별도 |
| MonoSizeReport, MissingRefScanner, migration Preview | S1 읽기 진단 후보 | 원본 적용 없음. 출력/검출 범위의 한계는 유지; 계약 자동 검사와 별개 |
| TargetContractChecks.Run | S2 조건부 | 활성 씬에 임시 객체를 만들고 삭제. Preview 격리 아님, 메뉴도 없음. scene dirty 여부까지 안전하다고 단정하지 않음 |
| TemporaryEnemyChecks.Run 단독 | S2 조건부 | Edit, 명명된 씬, 다른 검증/게임 시계 활동 없음. static 복원·소유 객체 정리 있음. RunWithRegression과 구별 |
| RelativeTargetPipelineChecks.Run | S2 조건부, 평소에는 사본 권장 | 전역 Physics2D.Simulate가 다른 로드 씬의 Rigidbody에도 영향을 줄 수 있음. 명명된 씬 검사만으로 dirty 변경/물리 간섭을 막지 못함 |
| ExitLabBuilder.Validate | S2 조건부 | 생성된 씬 존재, 정상 Edit 상태, Additive 로드에 따른 사용자 ExecuteAlways 영향 검토 |
| Build/Open Playground/DependencyGraph Export | S2 명시적 생성/출력 작업 | 저장 선택·생성/덮어쓰기 범위 확인. 무변경 검사 묶음에 넣지 않음 |
| AttackTraceChecks.Run, TemporaryEnemyChecks.RunWithRegression, OriginCastPositionChecks.Run | S3 검증 사본 전용으로 취급 | 현재 Guard 유무와 무관하게 Single 씬/시계 교체 경로 존재 |
| BasePosition, TimeSystem, CastPreparation/Commit/Lifecycle, StackBaseline/Buff/Transition/Trigger/Lifecycle | S3 | batch+marker Guard, 시계·씬·singleton/물리 조작, wrapper의 Exit |
| G1/G2/G34/G5, DelegatedInputChecks, NamespaceMigrationChecks | S3 | 현재 Guard 유지. Namespace 검사가 상대적으로 가벼워도 Guard를 풀어 일반 메뉴에 연결하지 않음 |
| TargetMaskMigrationChecks.ApplyAndVerify/VerifyMigrated | S3 | 저장 asset migration/roundtrip/scratch 생성·삭제 또는 사본 Guard. 일반 회귀에 Apply를 자동 포함하지 않음 |
| Destination/MigratedSkill/RelativeTarget/TimeLifecycle Play launcher·runner, TravelRegressionRunner, TemporaryAIPlayModeChecks | S3 | Play/씬 전환·프로세스 종료. 일부 launcher는 batch만 검사하고 runner 자체에 독립 Guard 없음 |
| 신규 V1 확장 검사 | S3로 유지 | 기존 fixture/Guard를 재사용. 알고리즘 분리만으로 일반 Editor 안전 판정을 부여하지 않음 |
| 신규 V2/V3 및 V4 실행 | S3 | 물리·입력·씬·세션 전환과30주기 상태 보유. 기존 검증 사본 정책 유지 |
| Python JSONL 검증 | 닫힌 증거 파일에 대한 독립 실행 가능 | Unity 상태를 조작하지 않음. 입력 파일 불변·출력 경로 분리·불완전 기록 판정 필요 |

### Guard의 의미와 한계

대부분의 Guard는 `Application.isBatchMode && File.Exists("TargetMaskMigrationTestCopy.marker")`입니다. BasePositionChecks, Cast/Stack, G1~G5, DelegatedInputChecks 등에 적용됩니다. RelativeTargetPlayModeLauncher와 TemporaryAIPlayModeChecks는 batch 여부만 확인합니다. Travel 등 MonoBehaviour runner의 Start는 해당 컴포넌트를 잘못 배치해 실행할 경우 스스로 사본 경로를 입증하지 않습니다.

marker는 잘못된 진입을 줄이는 약속이며 프로젝트의 실물 복제 여부를 검증하는 보안 장벽이 아닙니다. 원본에 marker를 두고 batch로 여는 것은 격리가 아닙니다. C안을 선택하더라도 **원본과 다른 검증 사본 경로, 현재 사용 중이지 않은 사본, 고유 출력 경로를 확인한 별도 프로세스**가 필요합니다. Guard를 삭제하거나 일시적으로 우회하는 방안은 제외합니다.

기술적 격리 이유는 Single 씬 교체, 자연 Play/Reload, 전역 물리/시계 조작, asset migration 검사, 종료 코드 반환입니다. '테스트이므로 항상 위험'해서가 아니라 현재 실행 방식이 이런 상태를 소유하기 때문입니다.

## 5. 어떤 기능은 기존 구조로 충분한가

| 기능 | 현재 구조로 가능한 범위 | 추가 구현이 필요한 부분 |
|---|---|---|
| 개별·묶음 검사 선택 | public Run/RunWithRegression/RunPlayMode의 명시적 목록으로 Batch 선택 | 안전성 표시·중복 포함 목록·동일 run 증거 묶기 |
| Menu/Batch 로직 공유 | 일부 메뉴와 batch가 같은 Run 사용, fixture/하위 메서드 재사용 | 사본 전용 Run은 현재 Editor에서 직접 호출 불가. 신규 core는 결과/Exit를 분리 |
| 장시간/Play 전환 | Coroutine, update, SessionState driver가 이미 존재 | 사용자 중단·재실행·전역 잠금·일관된 timeout·파일 실패 처리 |
| 결과 저장 | 텍스트/JSONL/exit code 존재 | 고유 run 폴더, 완료/실패/판정 불가 명시, 사용자 접근 경로 |
| Python 연계 | Unity와 별도 프로세스에서 사후 JSONL 검사 가능 | G5 스크립트의 고정 폴더 검색 대신 명시 input/expected/output 인수. V02 계획에 이미 포함될 부분 |
| 공통/버전별 구분 | Buff/CC/Cast 계약 검사와 V02 전용 시나리오 파일이 구별됨 | 공통 파일에 모든 버전 분기 삽입을 피하면 충분. plugin/registry 불필요 |

**현재 필수 검증에는 공통 실행 계층이 필요하지 않습니다.** 동기 함수와 자연 프레임 driver를 하나의 추상 Runner로 통합하면 오히려 Reload 및 종료 경계를 숨길 수 있습니다. C안의 다중 프로세스 실행/상태 관리에는 작은 launcher가 필요할 수 있지만 이는 게임 검증 로직의 새 실행 계층이 아니라 외부 작업 시작·관측 기능입니다. EditorWindow도 필수는 아닙니다.

## 6. A·B·C안 독립 비교

기본 자동화 구현 비용은 기존 계획의 **4.75~9.5인일**입니다. 아래는 그 비용에 더해지는 추정입니다. 실측 견적이 아니며 단일 개발자, 기존 Unity/사본 사용 가능, 새 게임 결함 수정 없음이라는 가정입니다. Unity 실행 대기·사본 최초 import·사용자 H 시험·결함 수정은 별도입니다.

| 비교 | A 기존 계획 유지 | B 최소 책임 분리 | C 최소 메뉴 툴 동시 구현 |
|---|---|---|---|
| 추가 범위 | 없음 | 신규/수정 대상 메서드만 결과 전달·종료 격리·정리 경계·독립 CLI | B에 더해 메뉴에서 기존 사본 Batch를 시작하는 작은 launcher, 선택 profile·잠금·timeout/중단·결과 폴더 접근 |
| 추가 구현 | 0 | 약0.25~0.5일 | 약1.5~3일(B 포함) |
| 추가 검증 | 0 | 약0.25~0.5일 | 약1~2일(B 포함): 시작거부·실패·중단·재시작·원본불변·경로/출력오류 |
| 추가 총비용 | 0 | 약0.5~1일 | 약2.5~5일 |
| 기본 포함 총계 | 4.75~9.5일 | 5.25~10.5일 | 7.25~14.5일 |
| v0.2 일정 | 가장 짧음 | 소폭 추가, 상한 제한 가능 | 툴 자체의 안전성 검증이 새 선행 조건이 되어 지연 가능 |
| 기존 검사 호환 | 그대로 | public 진입점·Guard 유지. legacy 전체 이관 없음 | 자식 batch가 기존 진입점 사용. 일반 Editor 직접 실행으로 변경하지 않음 |
| 장기 활용 | 스크립트/Batch 중심으로 반복 가능 | 향후 UI가 결과를 받기 쉬워짐. v0.3에도 계약 검사 재사용 | Editor에서 시작/결과 접근이 쉬워지지만 Unity/Python/사본 경로 관리 비용 발생 |
| 일반 환경 안전성 | 기존 위험은 남아 사본 실행 준수 | 기존 위험 동일. 신규 코드의 오류 정리는 개선 | 원본 Editor는 실행 launcher로만 사용하면 위험을 제한. 동일 프로젝트에 자식 Unity를 띄우면 안 됨 |
| 미래 재작업 | 새 driver의 Exit/파일/상태 결합이 늘면 추출 필요 | 신규 코드 추출량 감소, 기존 legacy 위험은 그대로 | 최소 launcher는 남지만 사본 동기화/CI/UI 확장 시 추가 작업 |

### A안

기존 계획에도 fixture 재사용·단계별 JSONL·결과 manifest·사본 격리가 포함되어 있습니다. 따라서 A는 '일회용 검사 작성'과 동의어가 아닙니다. v0.2 종료 뒤 같은 batch 진입점으로 반복 실행할 수 있습니다. 시간 압박이 있거나 B가 과도한 이관으로 확대되면 A가 합리적입니다.

### B안

새 V02 core가 종료를 보고하고 바깥 Batch wrapper만 Exit하도록 합니다. 새 구조 전체를 공통 타입으로 묶기보다 기존 클래스 안의 `RunChecks/Finish/Restore` 정도로 나누면 됩니다. 기존 파일을 확장할 때도 과제와 무관한 모든 Run을 새 API로 바꾸지 않습니다. MenuItem·UI·프로세스 실행기·자동 사본 생성은 없습니다.

예상0.5~1일을 넘는 공통 기반 설계나 광범위한 legacy 변경이 필요하면 유보합니다. 실질적인 설계 변경이 있는 B는 사용자 요청에 따라 후속 설계 보완 대상이며 이번 보고서가 그 승인을 대신하지 않습니다.

### C안의 최소 실용 범위

Guard를 유지하면서 신규 V02 검사를 메뉴로 쓰려면 **현재 Editor→미리 준비한 별도 검증 사본의 Batch Unity→결과 폴더** 방식이 가장 작습니다. 준비된 사본과 Unity/Python 경로를 명시하고, `계약 회귀 / 통합 / 세션 / 전체`처럼 검증된 진입점 목록만 선택합니다. 로컬 Editor를 떠나지 않고 실행을 요청한다는 의미이지 같은 프로세스에서 게임 검사를 돌린다는 의미는 아닙니다.

사본 자동 생성·동기화, 모든 legacy 검사 안전 이관, 전용 EditorWindow, 통합 test discovery, 범용 async runner는 제외합니다. 사본 fingerprint가 원본 후보와 다르면 실행을 거부하거나 별도 후보임을 명시하며, 낡은 사본 결과를 현재 코드의 PASS로 표시하지 않습니다.

중복 실행 잠금은 사본/출력 경로 기준으로 적용하고, timeout/중단 시 자식 프로세스만 대상으로 합니다. 기존 driver에 협력적 중단 계약이 없으므로 '안전한 취소'를 즉시 보장할 수 없습니다. 강제 종료한 run은 Canceled/판정 불가로 보존하고 사본 상태가 불확실하면 재사용하지 않습니다. 원본의 작업 세션을 종료하거나 자동 저장하지 않습니다.

모든 검사를 **같은 일반 Editor 프로세스 안에서** 실행하려는 C안은 최소 도구 범위를 벗어납니다. 씬 복구, static/물리 격리, Play/Reload 중단 복구, 모든 Exit 제거/대체와 실패 주입 검증이 필요하여 위2.5~5일 추정에 포함되지 않습니다. 이런 요구라면 v0.2 이후 별도 조사·견적을 권장합니다.

### 지금과 나중의 비용 차이

같은 최소 launcher를 나중에 도입한다면 A 이후 약3~6일, B 이후 약2.5~5일 정도를 예비 범위로 볼 수 있습니다. 차이는 새 V02 driver의 결과/종료 추출량이며 **실측 절감액이 아닙니다**. 비용 범위가 크게 겹치므로 지금 툴화를 해야 총비용이 확실히 줄어든다고 결론 내릴 수 없습니다.

안전한 프로세스 관리, stale 사본 방지, 중단·파일 실패 검증은 어느 시점에도 필요합니다. B의 작은 분리만 미리 해두면 이 비용 대부분을 릴리스 이후로 넘길 수 있습니다. 지금 C를 선택할 근거는 v0.2 동안 사용자가 여러 번 직접 메뉴로 회귀를 돌려야 하는 구체적인 수요이며, 현재 필수 검사 수행만으로는 충분한 필요성이 확인되지 않았습니다.

## 7. 툴화를 유보할 때의 최소 조치

| 항목 | 현재 계획과의 관계 | 권장 수준 |
|---|---|---|
| fixture·scenario 재사용 | 이미 V1~V3 계획에 포함 | 그대로. 새 기반 클래스 불필요 |
| 공통 계약 vs V02 시나리오 | 기존 Stack/Cast 검사와 V02 신규 파일로 구별 | 숫자30주기/특정5 Entity를 공통 계약 코드에 강제로 넣지 않음 |
| 독립 기대값·도메인·Trace | 이미 필수 요구 | 툴화와 무관하게 유지 |
| 명시적 완료 결과 | manifest/conditions는 계획됨, core 반환 방식은 미확정 | 새 driver에서 결과/예외를 한 곳에 전달. PASS/FAIL/판정 불가/미완료와 정리 실패를 보존 |
| Batch Exit 격리 | 기존 legacy는 여러 위치에서 Exit | 신규 경로만 마지막 Batch wrapper에서 Exit. core/fixture/Python은 Editor 종료하지 않음 |
| 환경 준비·정리 | 기존 finally/Dispose 일부 존재 | 신규 변경 전 값을 저장, 소유 객체/구독을 명시, 실패해도 정리 시도. 증거 쓰기 실패가 정리를 막지 않도록 중첩 try/finally |
| 비동기 완료/상태 | SessionState 패턴 재사용 예정 | 필요한 runId/stage/deadline만 유지, 종료 후 자기 플래그 해제. 공유 범용 scheduler는 만들지 않음 |
| Python 독립 실행 | 계획상 신규 스크립트 예정 | 명시 input/expected/output·기계 판독 요약·exit code 계약을 문서화. 성공/도메인 실패/증거 부족·도구 오류를 구별하되 상세 원인은 JSON에 보존 |
| 공통 runner·전역 catalog·EditorWindow | 현재 필수 검증에는 없음 | 유보 |
| legacy 전수 안전화·marker 체계 재설계 | 원래 구현 범위 밖 | 유보. 알려진 위험 메뉴는 사용 지침에 명시하고 사본 실행 |

Fixture는 소유한 시험 객체/상태의 준비·정리, Scenario는 실행 순서와 기대 조건, Driver는 Tick/Play/프로세스 진행, Assertion은 비교, Evidence는 기록을 담당한다는 **책임 설명**이면 충분합니다. 각각을 별도 interface/class로 반드시 만들 필요는 없습니다. 기존 메서드 내부 책임 분리로 충분한 곳에서 다섯 계층을 새로 만들지 않습니다.

Python의 현재 G5 check-json.py는 특정 audit-results 하위 폴더를 검색하는 구조입니다. V02에서 명시적 파일 인수를 받게 하는 것은 재현 가능한 증거 검증을 위해 이미 가치가 있으며 메뉴 통합과 독립적으로 구현할 수 있습니다. Editor가 Python을 자동 설치하거나 실행 중인 JSONL을 읽도록 만드는 작업은 포함하지 않습니다.

## 8. V0~V4 및 승인 단위에 미치는 영향

| 단계 | A에서도 유지/확인할 내용 | B의 작은 보완 | C일 때만 추가 |
|---|---|---|---|
| V0 | 후보 hash·실행 목록·사본/출력 경로·중복 회귀 목록, 위험 메뉴 배제 | 신규 결과/종료 경계와 CLI 계약을 짧게 확정 | launcher profile·사본 확인·실행 잠금·도구 자체 안전성 기준 |
| V1 | 기존 fixture의 수치/반복/Trace 보강 | 새 assertion 결과를 마지막 wrapper에 전달, 정리와 출력 분리 | 메뉴의 계약 회귀 선택·결과 접근 연결 |
| V2 | 실제 충돌/AI/E3/자연 수명, V2 gate | 새 driver의 timeout·단계 종료·정리 책임 명시 | 자식 작업 실행/취소/프로세스 실패·경로 오류 검증 |
| V3 | 같은 실행30주기·세션3회, 용량 사전 gate | SessionState 최소 상태 및 완료/미완료 구분 | 장시간 진행 표시·중단된 증거 보존. 중단한30주기를 PASS로 재개 집계 금지 |
| V4 | 최신 후보 회귀·가이드/점검표·H 잔여 연결 | 독립 CLI/결과 계약·Batch 실행 문서 | 메뉴 사용 안내·툴 자체 안전 회귀·stale 사본 방지 검증 |

세 승인 단위 **V0+V1 / V2+V3(V2 통과 후 진입) / V4**는 A/B에서 그대로 유지할 수 있습니다. B에서 실질적 설계 변경이 필요하면 먼저 작은 보완안을 검토받습니다. C는 후속 설계에서 도구 부분의 승인 범위를 별도 표시해야 하며, 현재 계획의 승인을 도구 구현 승인으로 해석하지 않습니다.

T01~T13, A~D/E0~H, H1~H4, 과정·결과 독립 판정, Trace 부족 시 판정 불가 및 독립 FAIL 유지, 최종 릴리스 기준은 어느 안에서도 동일합니다. 실행 UI는 Coverage를 늘리지 않으며 메뉴 성공은 자동으로 게임 시험 성공을 뜻하지 않습니다. 툴화 실패를 이유로 필수 검증을 생략하지 않고 기존 사본 Batch 경로를 유지합니다.

## 9. 사용자 결정 사항

1. **A 또는 제한된 B 선택:** 권장 B는 신규 코드의 결과/종료/정리 경계만 대상으로 하며 추가0.5~1인일 상한을 둡니다. v0.2 일정이 더 중요하거나 이 범위를 넘으면 A로 진행할 수 있습니다.
2. **C가 필요한 사용 빈도:** v0.2 중 사용자가 직접 메뉴로 반복 실행할 필요가 실제로 있는 경우에만 C 후속 설계를 권장합니다. C 선택 시 '별도 사본 Batch를 메뉴에서 실행'하는 범위인지 확인이 필요합니다.
3. **기존 위험 메뉴 처리 시점:** Attack Trace의 내부 Single 씬 경로와 BasePosition 메뉴/Guard 불일치는 이번 보고서에서 확인된 사항입니다. 현재는 일반 작업 프로젝트에서 사용하지 않는 것으로 안내하고, 수정 여부는 별도 승인 대상으로 남깁니다.

이번 결론은 **v0.2 필수 검증을 먼저 끝내고, 신규 검사에서 저비용의 책임 분리만 확보한 뒤 실제 사용 경험을 바탕으로 툴화를 결정**하는 것입니다. 기존 계획서는 기본안으로 유지하며 이 보충 보고서가 구현 승인을 대신하지 않습니다.
