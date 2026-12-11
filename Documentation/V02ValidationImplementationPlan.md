# v0.2 자동·통합 검증 구현 계획서

작성일: 2026-11-30. 근거: [Coverage 조사](V02PlaytestCoverageReview.md), [최종 플레이 가이드](V02FinalPlaytestGuide.md), [G5 보고서](GameplayTraceG5Report.md). 상태: **계획 검토용. 구현 미승인·미실행**.

## 1. 승인 단위와 공통 계약

| 승인 단위 | 작업 | 종료/진입 조건 |
|---|---|---|
| 1차 | V0 + V1: 기준 고정과 기존 검사 확장 | 조건별 결과·근거·미완료 목록을 보고하고 대기 |
| 2차 | V2 + V3: 실제 경로와 복합 통합 | V2 필수 검증 PASS 후에만 V3 진입. V2 실패/판정 불가는 보고하며 V3로 우회하지 않음 |
| 3차 | V4: 최종 회귀·증거 통합·가이드/점검표 개정 | 자동 검증 완료와 사용자 H1~H4 완료를 분리하여 보고 |

각 시험의 도메인 assertion과 JSONL 검증 함수는 해당 V1/V2/V3 구현에 포함합니다. V4는 새 판정기를 만드는 단계가 아닙니다. 기존 fixture, batch guard, 실행 진입점, 단순 assertion과 Python JSON reader를 재사용합니다. 테스트 전용 코드에는 사전 조건·기대값 계산 이유·게임 계약과의 경계를 설명하는 주석을 붙입니다.

Coverage 분류는 A(기존 검사 충분), B(기존 검사 확장), C(새 통합 시나리오), D(사용자 직접 수행)를 유지합니다. 환경은 E0(Unity 메모리 fixture), E1(실제 컴포넌트/합성 입력/통제 물리), E2(자연 프레임·물리·Unity 수명), E3(실제 직렬화 연결), H(사용자 플레이)입니다. 한 환경의 PASS를 다른 환경의 PASS로 확대하지 않습니다.

T01~T13의 횟수·경계·검증 요구와 릴리스 기준은 유지합니다. 특히 T02 10회, T04 종류별20주기/상한 재적용10회, T06 Projectile10명중/20주기, T07 20주기/임시 자기 피해10발동, T12 동일 실행30주기, T13 Play 재진입3회와 대표 통합 씬10분 이상을 유지합니다.

새 게임 결함 또는 계약 변경 필요가 발견되면 재현 조건·독립 기대값·실제 상태·Trace·영향 조건을 보고합니다. 테스트를 기대 결과에 맞춰 느슨하게 만들거나 프로덕션 로직을 함께 고치지 않습니다. sentinel, 비활성 요청, 적용자 이름 기반 Key, Cast 비용/공간/Pending, Stack 직접 실행 계약은 변경하지 않습니다. Git·Version Bump·push·배포는 별도 요청/승인 대상입니다.

## 2. 대표 씬 및 Reload 확인 결과

### 2.1 PGBattlefield: 대표 통합 씬의 기반으로 채택 권장

읽기 조사한 [PGBattlefield](../Assets/PlayGroundAssets/Scenes/PGBattlefield.unity)에는 다음 구성이 존재합니다.

| 확인 항목 | 현재 저장 상태 | 계획상 처리 |
|---|---|---|
| Player / DummyAlly / CasterEnemy1·2 / DummyEnemy | 5개 모두 존재. Player·Ally는 BlueTeam, Enemy들은 RedTeam | 고정 이름·서로 다른 적용자 및 진영 시험에 활용 |
| Enemy AI | CasterEnemy1·2 활성, Dummy 둘은 비활성; 임시 Trigger는 꺼짐 | 정량 시험은 AI를 통제하고 전용 AI case에서만 활성 |
| 전투 서비스 | TickerRunner, Collector, Resolver, 카메라, CursorResolver, 벽/장애물, DebugOverlay | 자연 시작·입력·물리·화면 smoke의 기반 |
| Player 스크립트 | YAML의 옛 PlayerScript 표시가 남지만 script GUID는 현재 PlayerEntity.cs.meta에 연결 | 표시 문자열만으로 Missing Script를 단정하지 않음. V2에서 실제 로드 타입 확인 |
| CharacterSpec | Player/Dummy는 New Challenger, Caster는 PGChallenger2. 높은 HP/공격/방어 및 HP·Mana 재생 포함 | 정량 oracle에 그대로 사용하지 않음. 복제 Spec의 재생0/통제 수치로 시험 |
| Trace | enabled, categories=-1(Everything), actorFilter 공란. Source=AI_ON, testId=T01, runId=1 | 실행 목적에 맞는 식별자로 복제 씬에서 설정 |
| Snapshot Targets | 현재 YAML에 저장 목록 없음 | 검증용 복제 씬에 5개 대상 지정; 기본값을 완전한 관측으로 가정하지 않음 |
| 일부 Enemy resolver/collector | null 참조가 저장된 객체도 있음 | 해당 역할에 필요한지 초기화/공격 실행으로 확인. null만으로 결함 단정 또는 임의 수정 금지 |

**결론:** 코어 안정화 마일스톤의 최종 대표 전투 환경으로 적합한 기반입니다. 다만 정적 조사만으로 현재 연결 전체의 정상 동작을 승인하지 않습니다. V2의 실제 로드·Missing Script/managed reference·스킬 연결·AI 피해·자연 Tick smoke 통과를 최종 채택 조건으로 둡니다.

최종 H 환경은 원본에서 복제한 `Assets/PlayGroundAssets/ReleaseValidation/PGBattlefield_ReleaseValidation.unity`를 제안합니다. 원본 PGBattlefield와 공유 Spec/하위 Definition을 덮어쓰지 않습니다. V2 보고서에 원본/복제 씬 경로, 참조 GUID·Spec 목록, 변경한 시험 설정을 제출하고 **H 시작 전에 사용할 씬을 명시적으로 확정**합니다. 자동 T12의 통제 fixture 성공과 이 씬의 실제 연결 성공을 각각 기록합니다.

### 2.2 현재 Reload 설정

[EditorSettings.asset](../ProjectSettings/EditorSettings.asset)에 `m_EnterPlayModeOptionsEnabled: 1`, `m_EnterPlayModeOptions: 0`이 저장되어 있습니다. 현재 DisableDomainReload/DisableSceneReload 비트가 모두 없으므로 **Domain Reload ON / Scene Reload ON**입니다. 기존 G5 Reload 코드의 비트 구성과도 대조했습니다.

T13은 이 설정을 기본으로 하고 변경하지 않습니다. V0에서 API 조회 값과 설정 파일 해시를 기록하고 V2/V3 실행 직전에 재확인합니다. 달라져 있으면 사용자가 변경한 설정을 덮어쓰지 않고 기준을 다시 확인합니다. 다른 네 조합 전수 반복은 기본 T13의 일부로 추가하지 않습니다. 기존 G5 결과를 인용하되, Trace 정적 초기화/수명 관련 검증 코드 변경으로 영향이 생기면 검증 사본에서 G5 회귀를 실행하고 설정을 복원합니다.

## 3. 파일·진입점·증거 구조

아래 신규 파일명과 신규 메서드명은 계획명입니다. 구현 시 같은 책임을 유지하는 범위에서 기존 코드에 맞게 조정하고 완료 보고서에 실제 이름을 기록합니다. 이 문서에 적힌 신규 진입점은 아직 실행할 수 없습니다.

| 종류 | 대상 | 처리 원칙 |
|---|---|---|
| V1 기존 검사 | `Assets/ExitLab/Editor/`의 CastPreparationChecks, CastCommitChecks, StackBuffChecks, StackTransitionChecks, StackTriggerChecks, TimeSystemChecks, GameplayTraceCastChecks, GameplayTraceStackChecks | 기존 fixture와 Run/RunPlayMode 유지, 전용 메서드 추가·기존 assertion 보존 |
| V1/V2 입력·실제 경로 | `Assets/PlayGroundAssets/PipelineDelegatedValidation/Editor/DelegatedInputChecks.cs`, `Assets/ExitLab/Editor/StackBaselineChecks.cs` | 기존 실제 Input 콜백·충돌 루트 재사용 |
| V2 신규 통합 | `Assets/ExitLab/Editor/V02IntegrationChecks.cs` | 자연 프레임/AI/지연 Destroy/E3 전용 Begin 및 시나리오; 프로덕션에 테스트 제어 훅 추가하지 않음 |
| V3 신규 통합 | `Assets/ExitLab/Editor/V02CombatCycleChecks.cs`, `V02SessionChecks.cs` | 30주기 및 실제 Play 재진입 driver. G5의 batch guard/SessionState 패턴 재사용 |
| 필요한 경우에만 | `Assets/ExitLab/V02ValidationScenario.cs` | 자연 Start/Update/Coroutine을 위해 MonoBehaviour가 필요한 경우에 한정. 기존 패턴으로 충분하면 생성하지 않음 |
| 테스트 전용 JSONL 검사 | `Tools/Validation/v02_trace_checks.py` | G5 check-json.py의 JSON reader를 참고해 테스트별 함수·단순 CLI 구성. 범용 그래프/룰 엔진 없음 |
| 영구 애셋 | `Assets/PlayGroundAssets/ReleaseValidation/` | 대표 복제 씬·필수 Spec/Skill만. 그 외 조합은 런타임 생성/복제 |
| V4 문서 | V02FinalPlaytestGuide.md, V02PlaytestChecklist.md 및 신규 V02ValidationReport.md | 기존 사용자 기록 보존, 자동 근거 연결과 H 가이드만 승인 범위에서 개정 |

현재 `ReleaseValidation/`은 존재하지 않습니다. 신규 스크립트/애셋을 만드는 후속 단계에서는 Unity meta도 포함하여 참조 안정성을 확인합니다. AssetDatabase 변경과 import는 검증 사본을 먼저 사용하고 원본 Editor/사용자 씬을 자동 저장하지 않습니다.

### 실행 방식

- Unity 6000.3.10f1의 별도 검증 사본에서 기존 `TargetMaskMigrationTestCopy.marker` guard를 충족시킵니다. 원본 경로·사본 경로·출력 경로를 실행 manifest에 기록합니다.
- 기존 E0: `ExitLab.CastLifecycleChecks.RunWithRegression`의 포함 호출 관계를 먼저 펼친 뒤 미포함 검사를 별도 실행합니다. 같은 회귀를 이름만 바꿔 중복 실행하지 않습니다.
- 기존 Stack Play wrapper: `ExitLab.StackBuffChecks.RunPlayMode`, `StackTransitionChecks.RunPlayMode`, `StackTriggerChecks.RunPlayMode`, `StackLifecycleChecks.RunPlayMode`, `StackBaselineChecks.RunPlayMode`를 재사용합니다.
- 입력: `PipelineDelegatedValidation.DelegatedInputChecks.Run`. Trace: `ExitLab.GameplayTraceChecks.RunPlayMode`, `GameplayTraceCastChecks.Run`, `GameplayTraceStackChecks.RunPlayMode`. 환경 guard/출력 파일 설정은 각 기존 코드에 맞춥니다.
- 자연 프레임 신규 진입점은 `ExitLab.V02IntegrationChecks.Begin`, `V02CombatCycleChecks.Begin`, `V02SessionChecks.Begin`을 제안합니다. batch에서 Play 종료와 파일 종료를 기다린 뒤 결과를 반환합니다. 시작 직후 프로세스를 종료하는 실행 옵션을 섞지 않습니다.
- Travel은 기존 TravelRegressionRunner의 ProductionChecks까지 포함하는 현재 실행 방식으로 수행합니다. E2 물리 검증에는 nographics가 영향을 주는지 확인하고 화면이 필요한 H를 batch 결과로 대신하지 않습니다.
- 테스트 전용 runner는 timeout·종료 코드·예상 예외와 예기치 않은 오류를 구분합니다. 실패 시 정리 전에 상태와 Trace를 보존하고, 정리가 PASS를 만드는 수단이 되지 않게 합니다.

### 공통 산출물

`audit-results/v02-validation/<candidate>/<stage>/<run>/`에 다음을 보관합니다(실행 산출물이며 모두 저장소에 커밋할 필요는 없음).

- `manifest.json`: 소스/애셋/설정·검사 버전 해시, Unity, 씬/Spec, Reload, 입력·물리 진행 방식, Trace 옵션, 시간/Tick, seed.
- `conditions.json`: 조건 ID, A~D/E0~H, 메서드, 사전값/독립 기대값/실제값, 과정 판정/결과 판정, 실행 횟수, 증거 경로.
- 도메인 assertion 결과, Unity 로그, 실제 JSONL, JSONL 검사 결과, 시작/중간/종료 snapshot, T12 cycle ledger 및 용량 사전측정.
- `summary.md`: PASS/FAIL/판정 불가/미실시, 결함, 수동 대체가 여전히 필요한 조건, 다음 단계 gate.

조건 ID는 기존 조사 표의 T번호+조건 의미를 고정한 명칭으로 사용합니다(예: `T04.BuffTotals20`, `T12.CycleDrain`). 아래 표의 ID와 조사 표의 해당 행을 1:1 또는 명시적 다대1로 연결하고 누락 여부를 V0에서 검토합니다.

## 4. 1차 승인: V0 + V1

### V0 — 기준 고정

목적은 과거 G5 성공과 이번 릴리스 후보 검증을 구별하고, 이미 충분한 A 조건을 재사용할 수 있는 근거를 확보하는 것입니다.

1. 소스·Packages·ProjectSettings·애셋·문서 해시와 사용자 변경 목록을 읽기 방식으로 저장합니다. Git 조작 없이 콘텐츠 fingerprint를 기준으로 사용할 수 있습니다.
2. 기존 회귀 진입점의 포함 관계·환경·출력·최근 성공 근거를 목록화합니다. CM/CP/CL, BU/CC/TR/SL/SB/TM, IN, 관계/공간/Travel, G1/G2/G34/G5를 누락 없이 배정합니다.
3. 각 A 조건은 최신 후보에서 관련 회귀 재실행 대상으로 지정합니다. 기존 보고서는 비교 기준이며 현재 실행 성공을 대신하지 않습니다. 기준 실패가 나면 확장 assertion을 섞기 전에 원인을 분리하여 보고합니다.
4. PGBattlefield/Reload 기준과 V1 기대값 표를 확정합니다. 실행 환경 부족은 BLOCKED로 기록합니다.

완료 기준: baseline manifest, 전체 조건 대응표, 실행 목록, 기존 실패/미확인 목록 제출. V1의 해당 기반 검사 실패 시 그 부분 확장을 진행하여 실패를 숨기지 않습니다.

### V1 — 기존 fixture에 추가할 검사

표의 '신규 메서드'는 기존 파일 내부 추가이며 새 테스트 프레임워크를 뜻하지 않습니다.

| 조건 ID / Coverage | 재사용 → 제안 메서드 | 환경·절차 | 독립 기대값·결과 assertion | 과정 assertion/JSONL 함수 |
|---|---|---|---|---|
| T01.InputAndRejection / A+B | IN.NormalInputs/EmptyInputs, CM.ManaAndLocks → RequestEvidenceMatrix | E0/E1, 정상·빈3종·Mana부족·CD/Pending·재사용 | 유효 root Mana-10/실행1, 거부0, Pending/CD 전후 | `check_cast_requests`: 모든 request의 admit/거부·cost·execute/cancel 연결; 존재 여부만 검사하지 않음 |
| T02.Spatial10 / B | CP.InputAndSpatial/ExplicitAI, OC → SpatialTenCycles | delay120, 매회 시전자/마우스/대상 좌표 변경, Entity/Position별10회 | Target identity 고정, Origin 실행 위치, Entity live/Position fixed, query1, 비용1, 이전 Context 비재사용 | root/child ID·공간 값·순서 대조. 실제 화면은 H |
| T03.CancelAndLifetime / A+B | CL 기존 취소/효과 수명, G2 → CancellationEvidence | CC/disable/death 및 이미 실행된 Projectile/Area | 확정 비용 비환급, Pending 해제, 늦은 실행0, 새 Cast 가능 | 취소 root와 독립 effect의 수명 분리 |
| T04.BuffTotals20 / B | BU.Scalars/Percentages/OwnershipAndReset → BuffTotalCycles | 각 종류20주기, +1+1/+2, max3에서10재적용, -1/Clear/만료 별도 | 100→120→130→100, 기준5→6→5, AP 총량, handle 및 예약·타Key 보존 | `check_buff_contributions`: 요청값/실제delta/기여 수정·해제 횟수; 매주기 직접 상태 |
| T05.DamageMatrix / A+B | BU.DamageReduction, IN.NormalInputs/G2 → DamageMechanismMatrix | 실제 Normal/Fixed Mechanism까지 실행, AP/방어/증폭/Shield/재생0 | Normal100의 HP차100/80/60/15/15, .8와.81 구별, cap/감소/해제/만료, 작은 정수화0 별도 | `check_damage`: 실행→수신→HP ID/수치; Trace 값이 정답의 출처가 아님 |
| T06.CCOwnership20 / B | CC.Transitions/Ownership → CCOwnershipCycles | 네종류20획득·갱신·독립해제, 다른Key 잔존 구간 포함 | 동일Key 기여1, 부분 종료 제한 유지, 모두 종료0·이동/공격 복귀 | `check_cc`: state별 acquire1/release1, refresh 중복 acquire0 |
| T07.Trigger20 / B | TR.AccumulateAndConsume/Reentry → TriggerTwentyCycles | threshold3의 +1,+1,+1/new+1, +3,+5를20주기 | 실행1·전체소비·초과0·payload신규·root비용불변 | `check_trigger`: 준비/소비/실행·새state; 정당한 같은Tick 새주기를 중복으로 세지 않음 |
| T08.TriggerRetry / A+B | TR.RetryAndExpiry/Failures → TriggerGuideRetry | 실제 실패 구성,300Tick,0재시도, 상한 재시도, 예외기존검사 | 실패 유지/자동재시도0/만료payload0/실행예외후복구0 | 실패 attempt와 새 request 구별, consume 전후 경계 |
| T09.Variable120 / B | TM Variable, CM.SwitchCosts → Variable120Boundaries | max3/period120, 충전/상한/0소비 및 경계 전후 | 양·due·예약 수, 119/120/121 부근 결과를 게임 Tick 단계와 함께 명시 | `check_variable`: request와 periodic change 구별 |
| T09.SwitchReceipt / A+B | CM.SwitchCosts, IN.SwitchChain, G34.SwitchProfiles → ReceiptEvidenceMatrix | 소비/보존/기본/중첩, 새 수량, 실패보상 | 정확한Key·캡처량·분기1회·새량보존·root비용1·늦은부활0 | `check_receipts`: 모든receipt/command의 허용 단계·횟수·금지후속 확인 |
| T10~T13의 기존 A 조건 | AI/관계/TV/SL/CL/G5 관련 기존 메서드 | 기존 환경 그대로 재실행 배정 | 조사 표의 좁은 조건만 채택 | V2/V3 미실행 조건과 별도 표기 |

각 반복 검사에서는 실행 종료의 기준값만 보지 않고 각 주기의 시작·갱신·종료 값을 확인합니다. 숫자 epsilon은 부동소수 비율에만 명시하고 정수 비용/수량/횟수에는 정확한 equality를 사용합니다. 테스트가 실행한 실제 입력/수락 Tick을 도메인에서 기록하여 기대 due를 계산하되, 실제 만료 결과를 역산하여 정답으로 사용하지 않습니다.

기존 A 조건의 세부 연결은 다음 메서드를 그대로 유지합니다. V0 대응표에는 조사 보고서의 각 행을 이 목록 또는 위 확장 메서드에 연결합니다.

| 조사 표의 A 조건 | 기존 메서드 |
|---|---|
| T03 취소·재활성·독립 효과 | CastLifecycleChecks.CrowdControl/DeathAndSuspend/PlayerLifecycle/ActiveAreaLifetime/ActiveProjectileLifetime |
| T04~T05 원자성·목록 소유·DR20주기 | StackBuffChecks.FailuresAndRollback/OwnershipAndReset/Percentages/DamageReduction |
| T06 기여 획득·갱신·실패·재진입 | StackTransitionChecks.Transitions/Ownership/Failures/Reentrancy/Pending |
| T07~T08 직접 실행·실패·재진입 | StackTransitionChecks.TriggerDirectContract, StackTriggerChecks.AccumulateAndConsume/RetryAndExpiry/Failures/Reentry |
| T09 소비·보상·늦은 부활 방지 | CastCommitChecks.SwitchCosts/FailureAndObservers, StackLifecycleChecks.Lifetime |
| T10 선택·수신 정책 | CastPreparationChecks.ExplicitAI, DelegatedInputChecks.EnemyInput, RelativeTargetPipelineChecks.PolicyChecks 및 TemporaryEnemyChecks.Run의 기존 사례 |
| T11 실제 명중·후속 공간·수명 | StackBaselineChecks.ProjectileCC, CastPreparationChecks.DetectAndChain, OriginCastPositionChecks.Run, TravelRegressionRunner.ChainChecks/ProductionChecks |
| T12 관측 비간섭성 | GameplayTraceCastChecks.Run, GameplayTraceStackChecks.Run, GameplayTraceIntegrationChecks.RunMemory의 기존 도메인 비교 |
| T13 disable/파괴·Trace 세션 | StackLifecycleChecks.DisablePolicy/Lifetime, GameplayTraceReloadChecks.Run의 기존 결과/필요 회귀 |

이 목록의 private 메서드를 외부 진입점으로 노출할 필요는 없습니다. 기존 public Run이 호출하도록 유지합니다. T12/T13의 새 통합 조건은 위 A 조건으로 완료 처리하지 않습니다.

V1 완료: 새 조건·기존 관련 회귀 통과, JSONL 정상/의도적 불완전 표본의 판정 구분, OFF/ON 핵심 도메인 signature 일치, 미완료 E2/E3/H 표기. V2로 자동 진행하지 않고 1차 보고 후 대기합니다. 예상 V0 0.25~0.5일, V1 1~2일. 주요 위험은 fixture의 수동 초기화 범위를 자연 수명으로 오인하는 것과 테스트가 프로덕션 계산식을 그대로 복사하여 같은 결함을 공유하는 것입니다.

## 5. 2차 승인 전반: V2 실제 경로

| 조건 ID | 재사용/신규 메서드·파일 | 시험 경로와 환경 | 완료 assertion 및 증거 |
|---|---|---|---|
| T06.Projectile10x20 / B | SB.ProjectileCC → ProjectileCCMatrix (기존 파일) | E1 실제 Collider→onHit→Chain→Stack 큐, 네CC·이름다른2시전자. 각20주기, 동일시전자10명중, 마지막명중부터180Tick | 발사/uniquehit/적용 횟수 일치, 각Key기여1·부분만료·모두해제. 매 명중·마지막due·주기종료 도메인/Trace |
| T06.NaturalPhysics / C | V02IntegrationChecks.NaturalProjectileCC | E2 자연 FixedUpdate로 대표 동일/독립Key 갱신 | 수동 Simulate의 성공만으로 대체 금지. 실제 명중Tick 기준 due, 물리 frame와Tick을 구별 |
| T07.EnemySelfDamage10 / C | V02IntegrationChecks.EnemyTemporaryTrigger | 실제 Enemy 자연 Tick, 임시 Trigger ON, AI/재생/Shield OFF | +1/payload1 요청30, threshold3 발동10, Fixed 자기 피해3씩 총30, root비용0. 마지막발동 후추가요청 차단·증거보존 |
| T10.AITargetAndPolicy / C | AI/IN 기반 V02IntegrationChecks.AIExplicitTargetMatrix | E2 실제 Start/AI 선택, 두후보, 지연 중 선택대상 disable/destroy 각각, AllowEnemyDamage 유/무 | 선택된identity 외피해0, 무효대상재탐색0, 비용비환급/Pending0, 허용/거부실제HP. 특정동률승자 가정 금지 |
| T11.ConcurrentChains / C | V02IntegrationChecks.ConcurrentMechanisms, SB/IN/TV 재사용 | 실제Projectile+다른슬롯Buff/Switch, hit/miss/timeout/targetDestroy/시전자CC | 설정별onHit/onExpire 수, target/applier/Origin 격리, root추가비용0, 종료효과재실행0 |
| T13.NaturalLifetime / C | V02IntegrationChecks.NaturalDestroyAndDisable, SL/CL 재사용 | E2 활성 Buff/CC/Trigger/Pending 중 SetActive와 지연 Destroy를 별도 시행 | 자연 OnDisable/OnDestroy 이후 owned정리·늦은보상/유령실행0·타Entity보존. DestroyImmediate만으로 대체 금지 |
| T04/T05/T07/T09/T11.AssetSmoke / C | V02IntegrationChecks.SerializedAssetSmoke | E3 복제PGBattlefield, 실제 대표Spec/Skill/Prefab | 로드타입·참조·슬롯·Mask·실제효과/HP·Snapshot Targets·시계단일성. 실제 씬파일/GUID/구성 해시 증거 |

E3는 대표 스칼라/AP/DR, Projectile→CC, Trigger→Dummy→Buff, Variable→소비·보존·중첩 Switch만 포함합니다. 전 조합의 영구 애셋을 만들지 않습니다. 유료 지연 스킬/Normal 자기 피해/Trigger+5/Switch 변형은 필요한 것만 복제하고 원본 하위 ScriptableObject 공유를 끊습니다. 런타임 생성 Definition은 Play 종료 시 사라지며 원본 asset에 값을 쓰지 않습니다.

실행 절차: 사본 import→환경manifest→E1 반복→E2 자연 수명/AI→E3 실제 씬 연결→각 시행 Trace 정상종료/JSONL검사→관련 V1 회귀. 각 검사 시작 전 영향을 줄 AI·임시 Trigger·재생을 명시합니다. 인간 화면 판독과 AI 자연스러움은 제외합니다.

V2에서 함께 추가할 JSONL 함수는 `check_projectile_cc`(hit→Stack Key·갱신·해제), `check_ai_damage_policy`(선택 identity→수신 허용/거부→피해), `check_effect_chains`(후속 원인·적용자·대상·횟수), `check_lifetime_cleanup`(소유자 종료·유령 실행 부재)입니다. 각 함수는 같은 시행의 직접 assertion과 대응하는 ID 목록을 입력받습니다. 직렬화 smoke에는 추가로 로드된 실제 타입/asset GUID/managed reference 및 효과 수신 결과를 저장합니다.

**V2 gate:** 위 필수 조건이 모두 결과/과정 부합이고 기존 회귀가 정상이어야 V3에 진입합니다. 결함·누락참조·필수증거부족이 있으면 V2 보고 후 중단합니다. 2차 일괄 승인이 있어도 이 gate는 생략하지 않습니다. 예상 1.5~3일. 물리 도달 시간 변동은 bounded wait와 실제 hitTick을 사용하되 명중 자체가 안 되면 실패/설정오류로 명확히 분류합니다.

## 6. 2차 승인 후반: V3 T12의 구체적30주기

### 6.1 소유자와 시험 데이터

`V02CombatCycleChecks.ThirtyCycles`는 E1의 통제 Tick/물리 기반 실제 모듈 통합으로 구현합니다. 실제 Projectile 경로는 V2에서 검증한 구성을 재사용합니다. 별도 E2/E3 성공 근거를 함께 연결하며 이 fixture를 자연 프레임 시험이라고 표기하지 않습니다.

| 소유자 | 초기 조건·역할 |
|---|---|
| D = DummyEnemy | 주 시험 소유자. HP10000/Mana1000, 공격100/방어0, 재생0, Shield0. AI·임시자동Trigger OFF. 유료 지연 Cast 및 Switch, Variable max3/period120 초기3 |
| E1 = CasterEnemy1 | 재생0, 통제 CC Projectile 송신. 이름 고정. 시험 외 AI OFF |
| E2 = CasterEnemy2 | 다른 적용자 CC 송신 및 독립 상태 보존 관측. E1과 동일 Definition을 공유해 Key의 이름 구분 확인 |
| P = Player | 공격100, 재생0, 독립 영구 Variable `P.Permanent` 수량2/비주기 duration65535. 계획된 Normal 피해 외 임의 입력 없음 |
| A = DummyAlly | 독립 periodic Variable `A.Recharge` max3/period120, 초기1. 시험 중 소비하지 않음. 타 소유자 유한Buff10%는 시작 시1개/duration300 |

D의 Buff는 DamageBoost10% 총량2와 DR20% 총량1, 각각 유한180Tick입니다. Trigger는 threshold3/유한300Tick이며 요청마다 payload1을 더합니다. Fixed Damage로 payload3의100%를 자기 자신에게 적용합니다. 공통 Trigger의 Target은 unresolved인 계약을 유지하고, 기존 임시 자기 피해 예시처럼 **시험 전용 Mechanism 안에서만 Self Target을 구성해 실제 DamageMechanism을 호출**합니다. 이를 위해 StackTriggerExecutor나 게임 Target 계약을 수정하지 않습니다.

Variable의 exclusivity는 빈 목록입니다. Switch의 실제 분기는 기존 검사의 counted probe/Dummy 후속으로 실행 횟수만 남기고 HP를 바꾸지 않습니다. 실제 피해는 **BlueTeam P→RedTeam D의 Normal100**과 Trigger 자기 피해로 검증합니다. D에는 이름이 정확히 AllowEnemyDamage인 비주기 영구 Variable1을 정상 초기화로 부여합니다. AP/증폭/방어/Shield/재생은0입니다. CC는 E1/E2→D의 실제 Ally 관계를 허용하는 Stack 대상 Mask를 사용합니다. Ally 피해는 수신 정책에서 거부되므로 Enemy 이름만 보고 E1→D 피해가 허용된다고 가정하지 않습니다. 모든 시험 송신 스킬은 명시된 D의 두 유료 root 외에는 ManaCost0입니다.

모든 적용은 해당 시나리오에 정한 입력/Attacker/Collector/StackMechanism/Entity 큐 경로를 이용합니다. 검사 편의를 위해 실제 효과를 직접 Stats에 더하거나 Pending/상태 저장소를 초기화하지 않습니다. 초기 fixture 생성과 명시된 사망·재생성만 허용합니다.

### 6.2 1주기 이벤트 시간표

1주기는600Tick, `s_i = 시작Tick + 600×(i-1)`로 계획합니다. 각 작업은 기존 Tick 위상에 맞춰 요청하여 아래 처리 구간 안에 들어가야 합니다. 적용/수락의 정확한 Tick을 도메인 관측으로 저장하고 `due=acceptedTick+duration`을 독립 계산합니다. 예상 구간을 놓치면 다음 단계를 성공 상태로 건너뛰지 않고 실패를 남깁니다.

| 주기 내 Tick 구간 | 실행 | 즉시/경계 assertion |
|---|---|---|
| 0~5 | D에 DamageBoost +1,+1, DR+1 적용 | 공격120/DR.8, 소유 기여각1. 시작에 이전 finite상태/Pending 없음 |
| 10~20 | E1 Rooted Projectile을 처리 Tick10/14에 2명중시켜 갱신하고, E2의 동일 Rooted를 Tick20에 1명중. 이 시나리오 CC duration60 | 같은 Key 기여1, 두 Key 독립. Rooted 중 CanMove=false/CanAttack=true. V2의10명중×20을 여기서 다시 반복하지 않음 |
| 25~29 | D가 유료지연Cast 수락(Mana10,delay120,CD180) | 비용확정1, Pending1, 아직실행0. 기존 Rooted는 공격수락을 막지 않음 |
| 30~40 | E1 Suppressed Projectile 명중 | 확정된 대기Cast 취소, Mana비환급, Pending0. 이후원래due가 지나도실행0 |
| 74~110 | Rooted 두 Key의 서로 다른 due 및 Suppressed due 관측 | 먼저 끝난 Key만 해제하고 나머지 제한은 유지. 모두 종료 후 이동·공격 복귀. due와 실제 처리 위상 대조 |
| 120~125 | D의 별도슬롯 유료 Switch 수락(Mana10), Variable3 캡처·소비. 후속중첩은최소10Tick뒤 | Variable0, receipt확정1, root비용1, 재충전예약1 |
| 수락+2 | 같은 Variable에 새+1 요청 | 양1, 새로운충전due=적용Tick+120. 캡처량3은변경되지않음 |
| 후속due | 중첩후속분기 실행 | counted효과1, 새량1을재소비하지않음, root비용추가0 |
| 145~165 | D Trigger +1,+1,+1(서로구분되는요청) | payload1/2까지미발동; payload3확보→전체소비→Fixed자기피해3, 실행1 |
| 170~175 | P의 공격100 Normal을 D에1회 | DR이 아직.8인지 사전 확인, HP-80. Buff 시간을 놓쳐 DR1이면 시험 실패이며 기대값100으로 보정하지 않음 |
| 마지막유한Buff due 및 원래Cast due 이후 | 종료·유령실행 검사 | 공격100/DR1, ownedBuff0, 취소Cast실행0. CD는정상시간계산으로판정 |
| 500 | checkpoint: Variable충전완료·CD종료·모든finite종료 | D HP는주기당-83, Mana-20, Variable3/예약0, CC/Pending/Trigger/payload0, 큐0 |
| 510~540, 10·20주기만 | D에 파괴 검증용 Buff/CC/미발동 Trigger/유료 Pending을 추가한 뒤 lethal Fixed 피해→실제 Destroy→새 D 생성 | 아래 사망 규칙 적용. 다른4 Entity와 전역 시계/세션은 유지 |
| 600 직전 | 주기종료 직접상태 검사·간결한snapshot | 허용목록과정확히대조, 다음주기로같은시계/세션진행 |

수락 가능 여부 때문에 Rooted와 Suppressed를 구분했고 Switch는 제한이 모두 끝난 뒤 별도 슬롯으로 실행합니다. 투사체 비행이 구간을 넘지 않도록 거리를 짧게 고정하되 실제 Collider 명중을 생략하지 않습니다. V1/V2에서 확인한 Collector/Stack 큐 처리 위상에 따라 세부 요청 Tick을 확정하고 그 확정표를 실행 전에 산출물로 저장합니다. 600Tick 주기 및 위 경계·순서·수치 조건 자체를 실패 후 임의 변경하지 않습니다.

### 6.3 사망·재생성과 독립 기대값

10·20주기의510Tick 이후에는 D에 새 유한 Buff1, CC1, 미발동 Trigger2/payload2와 유료 Pending(Mana10)을 만듭니다. CC는 Rooted로 하여 Pending 수락을 방해하지 않게 합니다. 준비 완료 후 P에서 lethal Fixed 피해를 실제 수신 경로로 전달하고 자연 지연 Destroy를 진행합니다. 이 추가 비용/요청은 별도 `destruction` ledger에 기록합니다. 기존 피해 API의 백분율 계수를 절대 피해값으로 혼동하지 않도록, 기대 최종 피해9170을 만드는 입력 DamageData를 V1에서 검증한 방식으로 구성합니다.

- 일반 주기의 기대값은 해당 D 세대에서 완료한 주기 수 k에 대해 HP=`10000-83k`, Mana=`1000-20k`입니다. 10·20주기 death 준비 비용 후 Mana는790(해당 세대10주기 완료800에서10차감)입니다.
- lethal 요청의 독립 기대량은 누적 계획으로 계산한 남은HP9170 이상으로 고정합니다. 사망 콜백이 Stats를 재설정할 수 있으므로 사망 뒤 표시 HP만0이라고 가정하지 않습니다. 피해 적용 전후 기록, 사망/비활성 및 소유자 파괴를 함께 판정합니다.
- 새 D는 정상 생성 경로로 HP10000/Mana1000/Variable3으로 시작합니다. 같은 이름을 사용하더라도 새 Entity identity·Stack 수명을 가져야 합니다. 이 재생성은 요구된 사망 시험이며 전체fixture Reset과 다릅니다.
- 기존 D의 기여·큐·payload·예약·receipt가 정리된 것을 **새 D 생성 전에** 확인하고, 낡은 요청/보상으로 부활하지 않는지 다음주기에서도 확인합니다. 잔류를 없애려고 검사코드가 Dispose/컬렉션Clear를 먼저 호출하지 않습니다.
- 30주기 종료의 생존D는 3세대의10주기 완료 상태이므로 HP9170/Mana800입니다. 정상 Trigger30발동/피해90, Normal30회/피해2400, canceled 일반Cast30회, Switchroot30회/선택효과30회, 추가death용root2회가 전 실행의 기대 건수입니다. 다른Entity HP/Mana는 명시된 별도송신비용이0인 구성에서초기값을유지합니다.

### 6.4 허용 상태 목록 — owner/key/lifetime을 명시

| 상태 | 허용 소유자·수량 | 수명/예약 조건 | 주기500/종료 및 최종 Drain |
|---|---|---|---|
| 영구 Variable | P, P.Permanent, 정확히2 | 비주기 duration65535, 예약0, 처음의 state 수명 유지 | 계속2. 임의의 다른 영구 Stack은 불허 |
| 피해 허용 Variable | D, 실제 이름 AllowEnemyDamage인 정의, 수량1 | 비주기 duration65535, 예약0. 자기 세대에 속한 정상 CharacterVariable | 생존 D는1, 파괴된 D는0. 새 D는 정상 초기화로 새 상태1 |
| 독립 periodic | A, A.Recharge 초기1→2→3 | 적용Tick+120에2, +240에3. 미만이면 예약1/다음 due 일치, max에서는0 | 첫 주기500 이후3/예약0 |
| 타 소유자 유한 Buff | A, 초기10% Buff 정확히1 | 시작+300까지 기여1/예약1, 이후0 | 첫 주기500 이후 모두0. 타 소유자라는 이유로 만료 후 잔류를 허용하지 않음 |
| Switch Variable | 생존 D, D.SwitchCharge, max3 | 소비 후0, 새 적용 후1, 새 적용+120에2/+240에3. 충전 중 예약1, max에서0 | 3/예약0. 파괴된 D는 raw/public/storage 모두0 |
| 일반 Buff/DR | D의 해당 주기 Key, 총량2/1 | 마지막 적용+180까지 기여·예약 각각1 | 모두0, 공격100/DR1 |
| Rooted/Suppressed | D의 E1/E2 적용 Key, 명시 요청 수량 | 각 Key 기여1, 마지막 명중+60까지; 서로 독립 | 모두0, CanMove/CanAttack=true |
| Trigger | D의 해당 주기 Key, 발동 전 수량1/2·payload1/2 | 마지막 요청+300까지 예약1; 성공 소비 시 전체0 | 모두0. death용 미발동2도 파괴 시0 |
| Pending/후속/큐 | 해당 D와 해당 Command의 예정 작업만 | 정해진 commit/child due까지 한시 허용 | Pending0, 미처리 큐0, 미종결 receipt0, 일회성 예약0 |
| CD | 생존 D의 각 슬롯 | max(0, commitTick+CD-now). 취소가 환급하지 않음 | 일반 주기500 이후0. 새 D는 새 슬롯의 초기값 |
| HP/Mana | 세대별 D 및 나머지4 Entity | 계획 ledger로 독립 계산; 예상 외 회복/차감 불허 | 6.3의 값. 초기 수치 복귀를 요구하지 않음 |

시험 시작, 매 주기 시작·500·종료, 30주기 직후, Drain 후에 직접 assertion을 수행합니다. 공유 Scheduler 전체0을 강제하지 않고 owner/key/예약ID와 due를 대조합니다. 시험 외 예약은 사전 baseline의 구체적인 소유자와 수명이 입증될 때만 허용합니다. 설명할 수 없는 항목을 허용 목록에 자동 추가하지 않습니다.

30주기 뒤 입력·AI·임시 자동 Trigger·시험 송신을 중단하고 가장 긴 시험 유한기간300+2Tick 이상 진행합니다. periodic는 끄거나 삭제하지 않고 정상 진행을 검사합니다. Drain은 같은 세션·시계·생존 Entity에서 수행하며 Reset/새 씬/세션 분할/일괄 Dispose를 하지 않습니다. snapshot은 시작, 각 주기 종료30회, 30주기 직후, Drain 후를 기본으로 합니다. 중간 직접 assertion은 모두 유지하고, 주기500과 종료의 값은 ledger에 각각 기록하되 대형 snapshot의 불필요한 중복은 피합니다.

### 6.5 Trace 용량 사전 gate

본시험과 분리된 pilot에서 일반 주기와 death 주기를 측정합니다. 실제 파일 bytes, record 수, identity high-water 증가, snapshot 크기, queue peak, health를 기록합니다. 단순1주기 외삽 대신 cold start·후속 일반 주기·death/recreate·Drain/종료 오버헤드를 분리합니다.

예상량은 **초기 오버헤드 + 28×일반 주기 상한 + 2×death 주기 상한 + Drain/종료 + 필수 snapshot**으로 산정합니다. snapshot을 주기 측정량에 포함했다면 다시 더하지 않습니다. bytes/identity 모두 최소25% 여유를 목표로 기본256MiB/보수적8192 identity 및 실제 옵션과 대조합니다. 순간 queue 비용은 전체 합이 아니라 pilot 최대와 처리 속도로 평가합니다.

필수 category/actor는 유지합니다. 부족이 예상되면 불필요한 snapshot만 줄이고 재산정합니다. 그래도 부족하면 **시험 전용 한도값·디스크/메모리 비용·예상 여유·원복 방법을 제안하고 별도 승인 전에는 본시험을 진행하지 않습니다.** 기본값을 미리 올리거나 Trace 아키텍처/회전 파일을 새로 만들지 않습니다. pilot의 새 세션은 준비 측정일 뿐 본시험30주기의 세션 분할이 아닙니다.

`T12.Compound30/OwnerRecreation/CycleDrain` 조건은 `ThirtyCycles`의 구간별 직접 assertion과 `check_compound_cycles`에 연결합니다. JSONL 함수는 30개 cycle marker, 일반/파괴용 root 구분, 소유자 세대, 효과·비용·소비 건수 및 종료 뒤 금지 사건을 확인합니다. `cycle-ledger.json`에는 모든 checkpoint의 기대값/실제값과 owned 예약 목록을 저장합니다. 관측 근거가 일부 사라져 금지 사건의 부재를 증명할 수 없으면 과정은 판정 불가입니다.

## 7. V3 T13: 자연 초기화와3회 Play 재진입

`V02SessionChecks.ThreeSessionGameplay`는 G5의 Editor playModeStateChanged/SessionState 패턴을 재사용합니다. Reload 옵션을 조합별로 변경하는 G5.Next를 그대로 호출하지 않습니다.

1. 검증 사본의 확정 대표 복제 씬을 저장하고 Reload ON/ON·씬 hash를 기록합니다. driver 진행 번호와 파일 경로만 SessionState에 보관하며 게임 객체·수량을 재사용하지 않습니다.
2. Play 진입 후 자연 Awake/OnEnable/Start 및 첫 Tick을 기다립니다. 해당 콜백을 reflection으로 대신 호출하거나 GameTime/Stack/Trace static을 강제 Reset하지 않습니다. 초기화 timeout은 실패입니다.
3. 매 세션 초기 oracle은 실제 Player/Enemy 타입, 시계 owner1, Spec 기준 HP/Mana/기본 Variable, 초기 Pending/CC/Trigger0 및 이전 세션의 유령 요청 없음입니다. Start 관측까지 몇 Tick 진행할 수 있으므로 초기 Tick을 무조건0으로 가정하지 않습니다.
4. 매 세션 T01의 대표 유료 입력1회·빈 슬롯 거부, T05의 DR20%에서 Normal100→HP-80 및 해제, T06의 같은 Key 갱신·다른 Key 부분 만료·모두 해제, T07의 threshold3 발동·새+1 누적을 실제 게임 경로로 수행합니다. 간섭하는 자원/상태는 ledger에 합산하고 중간 전체 Reset은 하지 않습니다.
5. 세션 종료 직전에는 의도적으로 유한 Buff/CC/미발동 Trigger/Pending을 남깁니다. Rooted를 사용하고 Pending을 먼저 수락하는 등 구성 순서를 정해 실제로 이 상태들이 만들어졌는지 확인합니다. 종료 전 snapshot 뒤 실제 ExitPlaymode하며, 시험 코드가 미리 정리해 종료 누수를 숨기지 않습니다.
6. EnteredEditMode 후 writer 종료를 bounded wait로 확인하고 JSONL/footer/손실/세션ID를 검사합니다. 다음 Play의 새 sessionId·초기 도메인 상태와 대조합니다.
7. 진입·시험·종료를3회 수행합니다. 매회 대표 사례의 독립 결과가 같아야 하며 이전 미완료 상태가 이월되면 FAIL입니다. 종료 후 사용자 설정/원본 씬이 변하지 않았는지 확인합니다.

기록 ID의 숫자가 새 세션에서 다시 시작할 수 있으므로 `(sessionId,id)`로 비교합니다. 다른 Reload 조합은 G5 근거로 별도 연결하고 필요한 회귀만 실행합니다. 매 세션의 도메인 결과와 Trace 정상 종료가 모두 확인되어야 T13 자동 범위 PASS입니다.

`T13.ThreeGameplaySessions`는 `ThreeSessionGameplay` 및 `check_gameplay_sessions`에 연결합니다. 산출물은 세션3개의 독립 초기값·대표 사례 결과, 이전 종료 직전 상태, 세션ID/JSONL 경로, 초기화 대기·종료 상태, Reload 설정 hash입니다. 이전 세션이 남긴 상태와 새 세션의 값이 다르다는 것뿐 아니라 새 Spec의 독립 초기 기대값에 정확히 맞는지도 검사합니다.

V3 완료 기준은 T12 pilot·30주기·Drain, T13 실제3재진입 및 관련 V1/V2 회귀와 JSONL 검사 통과입니다. 필수 과정/결과가 판정 불가이면 미완료입니다. 예상1.5~3일입니다. 통제 fixture를 자연 물리 시험으로 오인하거나 정상적인 사망 초기화를 검사 편의상의 Reset과 혼동하지 않도록 주의합니다. 2차 완료 보고 후 V4 승인을 기다립니다.

## 8. 과정·결과 판정과 JSONL 최소 구현

각 단계의 함수는 JSONL을 읽어 해당 시험의 예상 case 및 domain ledger와 대조합니다. 공통부는 파싱·세션·seq·health·필수 field 검사만 공유합니다. event명/field명은 현재 TraceRecord와 producer에서 확인합니다. 정보가 부족하면 직접 fixture 관측으로 보완하고, 필수 근거를 얻을 수 없는 경우 미확정으로 보고합니다. 이 작업을 이유로 프로덕션 계측을 무조건 확장하지 않습니다.

- 요청/root/child/effect의 실행 식별자와 Stack state 수명 식별자를 분리하고 범위 내 모든 ID를 검사합니다. 한 줄의 존재만 확인하는 `.Any`로 무중복을 입증하지 않습니다.
- cost/receipt/기여/Trigger의 확정·보상·해제를 허용 경로와 횟수로 대조합니다. 정상 onHit+onExpire 또는 같은 Tick의 새 Trigger 주기는 시나리오에 따라 허용합니다.
- 독립 기대값 파일은 시험 설정·수학·계획된 요청에서 만들며 Trace/실제 결과를 복사하지 않습니다. 직접 Stats/probe/owned 상태와 JSONL을 각각 비교합니다. OFF/ON 동등성은 추가 기준입니다.
- 과정과 결과는 각각 부합/불일치/판정 불가를 갖습니다. 둘 다 부합일 때만 PASS이며 어느 쪽이든 입증된 불일치는 FAIL입니다.
- drop/IO/encoding/identity 한도, truncation, 필수 category/actor 누락, 미종료 세션, Known 부족은 관련 과정의 판정 불가입니다. 독립 도메인 FAIL은 유지합니다. snapshot complete나 정상 footer는 게임 정리 완료를 뜻하지 않습니다.
- 정상 파일 외에도 필수 event 누락·중복·잘못된 parent·불완전 footer를 가진 테스트용 JSONL 복사본으로 검사 함수가 오판하지 않는지 확인합니다. 원본 증거 파일은 수정하지 않습니다.

## 9. 3차 승인: V4 최종 회귀·문서 연계

자동화 구현 후 최신 후보에 증거를 묶고 사용자에게 남은 시험만 정확히 제시합니다.

1. 최종 fingerprint와 V0 기준을 대조하고 전체 기존 관련 회귀 및 V1~V3를 실행합니다. G5 장시간 부하/다른 Reload 조합은 변경 영향과 기존 근거를 대조하여 재실행 여부·이유를 명시합니다. 필수 T12/T13의 대체물로 사용하지 않습니다.
2. 조건별 A~D/E0~H, 메서드·source hash·case·횟수·과정/결과·증거 경로를 통합합니다. 구현했지만 실행하지 않은 case와 누락된 검증 함수를 확인합니다.
3. V02FinalPlaytestGuide.md의 기존 요구를 삭제하지 않고 자동 검증 근거와 H 절차를 분리합니다. 세부 조건→자동 보고서→수동 잔여의 연결을 남깁니다.
4. V02PlaytestChecklist.md의 사용자 체크/관측을 보존합니다. 자동 PASS를 사용자 플레이 PASS로 덮어쓰지 않고 별도 자동 완료 열과 H 미실시·근거 부족을 기록합니다.
5. 필수 조건 미완료·판정 불가·차단 결함을 먼저 보고합니다. 자동 완료 후 H가 남으면 `자동 검증 완료 / 사용자 플레이 결과 대기`입니다.

완료 기준은 최신 후보 관련 회귀 성공, 필수 자동 조건 전수 판정, 사용자 기록 보존 및 수동 잔여의 명확화입니다. 예상0.5~1일이며 V4 승인은 게임 코드 수정이나 Version Bump 승인이 아닙니다.

## 10. 자동화 이후 사용자의 H1~H4

| 묶음 | 사전 조건·절차 | 기대/실패 기준과 기록 |
|---|---|---|
| H1 입력(약3~5분) | 확정 대표 씬, Game 뷰 포커스. Enter/왼쪽 클릭/Shift/Space/오른쪽 클릭을 누르고 유지·해제. 빈 슬롯·자원 거부 후 정상 복귀1회 | 장치 입력 누락/중복, 해제 전 실행, 복귀 불가를 기록. 비용 행렬은 자동 근거 참조 |
| H2 공간·제한·표시(약5~8분) | 대표 Entity/Position 지연 스킬 중 이동. 네 CC의 제한·해제와 취소 복귀, Buff/DR 표시의 대표값 확인 | 대상/방향/표시 불일치, 이동·공격 복귀 이상을 기록. 10회·20주기 반복은 자동 PASS가 있는 조건만 생략 |
| H3 통합 구성·AI(약3~7분) | 두 Caster AI 활성, 대표 Projectile·Trigger·소비/보존 Switch 사용, 명중/미명중·효과 종료 관찰 | 목표·움직임·연출의 설명 불가능한 현상과 화면 중복/누락 기록. 정량 횟수·계약은 자동/Trace와 연결 |
| H4 대표 통합 전투(최소10분) | 확정 PGBattlefield 복제 구성에서 자유 이동·연속 기술·피격·복수 시전자·사망/재생성, 종료 후 상태 확인 | 새 예외/누락 참조/영구 제한/유령 효과/입력 불가/표시 불일치 보고. 자동30주기나 G5 부하로 대체 불가 |

순수 조작은 약21~30분으로 추정하며 준비·실패 재현은 별도입니다. 최소10분 자유 전투는 유지합니다. test/run과 시작/종료 marker·필요 snapshot을 남기고 실제 관측값·영상 또는 메모를 함께 제출합니다. H용 기록량도 사전 검토 대상이며 손실이 있으면 화면 정상만으로 과정 PASS를 부여하지 않습니다.

## 11. 미완료 시 수동 시험 유지와 최종 gate

- B/C의 구현·실행·과정/결과 증거 중 하나라도 미완료이면 원 가이드의 해당 세부 수동 절차와 횟수를 유지합니다. 상위 T 전체를 자동 대체로 표시하지 않습니다.
- 수동 대체에도 같은 사전 조건·횟수·과정/결과 근거가 필요합니다. 예외/receipt/소유 예약처럼 수동 관측이 충분하지 않은 조건은 BLOCKED로 남깁니다.
- Trace 근거 부족은 재측정·보완 대상입니다. 도메인 FAIL을 로그 실패로 낮추지 않습니다. 반복 중 실패한 경우 증거를 보존하고 수정 승인·재시험 전에는 완료로 집계하지 않습니다.
- 필수 자동/수동 조건을 모두 충족한 뒤 사용자 결과 검토를 거쳐 `테스트 완료·릴리스 승인 대기`로 보고합니다. 기존 차단 기준은 유지합니다.

총 예상 작업량은 V0~V4 약4.75~9.5인일이며 Unity 실행 대기·발견 결함 수정·사용자 플레이는 별도입니다. 우선순위는 기존 검사 확장→반복 부담이 큰 실제 경로→30주기/3재시작입니다. 영구 애셋 전 조합 생성, 화면 자동 판독, AI 자연스러움 oracle, 범용 판정 엔진은 제외합니다.

실행 전에 확정할 항목은 대표 씬/Spec manifest, 실제 Reload 설정 재확인, V2에서 검증한 Tick 위상에 따른 T12 요청 시점표입니다. Trace 한도 변경은 pilot 결과가 요구할 때만 별도 승인을 요청합니다. 이 문서 작성은 어느 구현 단계의 착수 승인도 대신하지 않습니다.
