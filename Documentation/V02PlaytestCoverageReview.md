# v0.2 최종 플레이 시험 Coverage Mapping 및 자동·수동 분리안

작성일: 2026-11-30. 대상: 현재 `V02FinalPlaytestGuide.md` T01~T13 및 Gameplay Trace G5까지의 구현·검사.

## 1. 결론과 조사 범위

정량 반복 시험의 대부분은 사용자 대신 자동 검사로 수행할 수 있습니다. 그러나 현재 검사만으로 T01~T13 전체를 완료 처리할 수는 없습니다. 권장안은 **기존 도메인 검사를 재사용하고, 부족한 반복 조건과 실제 물리·수명 통합 시나리오만 보강한 뒤, 사용자는 실제 장치·표시·조작감 및 출시용 씬 자유 전투를 확인**하는 것입니다.

특히 다음 차이를 유지해야 합니다.

- DR 20주기 검사는 존재하지만 모든 Buff 종류의 20주기 검사는 아닙니다.
- CC의 같은 Key 256회 갱신은 강한 논리 회귀 근거입니다. 투사체 10회 명중·독립 Key 해제·20회 재획득/해제와는 다른 시험입니다.
- 실제 Projectile→Stack 검사가 있지만 현재 기준 사례의 명중은 2회입니다.
- G5의 10분 부하는 실제 출시 씬 자유 전투도, T12의 지정 순서 30주기 시험도 아닙니다.
- G5의 실제 Play 재진입 8회는 Trace 수명 검사입니다. 매 세션 T01/T05/T06/T07을 다시 수행하는 T13을 대체하지 않습니다.

이번 작업은 읽기 조사와 이 보고서 작성만 수행했습니다. Unity 실행, 자동 검사 재실행, 신규 자동화 구현, 기존 소스·애셋·가이드·점검표 수정, Git 작업을 하지 않았습니다. 아래의 '대체 가능'은 검증 범위에 대한 판단이며 신규 시험 PASS가 아닙니다.

기존 실행 근거는 [G5 완료 보고서](GameplayTraceG5Report.md)와 로컬 `audit-results/gameplay-trace-g5/` 산출물입니다. G5 최종 manifest에 기록된 파일을 현재 파일과 대조했을 때 차이는 가이드와 점검표 두 문서였으며, 기록된 기존 소스·애셋·설정은 일치했습니다. 이 비교는 새 Unity 실행이나 실제 씬 관측을 대신하지 않습니다. 최종 릴리스 후보의 소스·설정·시험 버전과 재실행 결과를 묶어 제출해야 합니다.

## 2. 분류와 환경

| 분류 | 의미 | 완료로 인정하려면 |
|---|---|---|
| A 기존 검사로 충분 | 아래 행의 좁은 조건을 기존 assertion과 실행 경로가 이미 검증 | 해당 검사 실행 근거 및 후보 버전 일치 확인. 다른 환경의 조건까지 확대하지 않음 |
| B 기존 검사 확장 | 같은 fixture·진입점을 유지하면서 수치, 반복, 경계 또는 assertion 추가 가능 | 확장 구현·실행 후 조건별 증거 제출 |
| C 별도 자동 통합 시나리오 | 기존 구성요소는 재사용하되 여러 경로·실제 수명·씬 연결을 함께 실행해야 함 | 새 시나리오와 실제 Unity 환경의 결과 필요 |
| D 사용자 직접 수행 | 물리 장치, 화면/조작감, 자유 전투 등 사람의 실제 관측이 필요 | 사용자 실행 기록 필요 |

A는 T 번호 전체의 PASS가 아닙니다. 한 T에 A/B/C/D가 함께 있는 것은 서로 다른 검증 조건을 분리했기 때문입니다. B/C가 구현되지 않거나 실행되지 않으면 원 가이드의 해당 수동 시험을 유지합니다.

| 환경 | 실제로 확인하는 범위 | 확인하지 못하는 범위 |
|---|---|---|
| E0 Unity Editor 메모리 fixture | 실제 StackManager/Stats/Attacker/Collector 등의 논리, 명시적 Tick, 통제된 예외와 수치 | 배포 씬의 직렬화 연결, 실제 입력 장치, 자연적인 MonoBehaviour/물리 순서 |
| E1 격리 PlayMode/컴포넌트 fixture | 실제 Player/Enemy, 합성 Input System 이벤트, Collider, Physics2D.Simulate, 활성·파괴 | OS 장치/포커스, 실제 씬 배치. 일부 fixture는 Start를 직접 호출하므로 자연 시작 순서 보장 아님 |
| E2 자연 프레임·물리·Play 수명 | 실제 Start/OnEnable, FixedUpdate, 지연 Destroy, 씬/Play 진입·종료 | 실제 출시 씬의 모든 설정·시각적 품질 |
| E3 기존 애셋/씬 연결 smoke | 실제 직렬화된 Skill/Spec/Prefab·관계·입력 연결 | 자유로운 전투의 체감과 모든 조합 |
| H 사람의 실제 플레이 | 입력 장치, 반응·화면·AI 체감, 실제 출시 씬의 자유 전투 | 반복 수치·소유 핸들·인과관계를 눈으로 완전 검증하기 어려움 |

E0도 Unity 타입과 GameObject를 사용합니다. Unity 없이 실행하는 순수 .NET 단위 검사와 같다고 보지 않습니다. `DelegatedInputChecks`는 Input System의 실제 콜백을 타지만 합성 Keyboard/Mouse 이벤트이고, 물리는 수동 진행하며 Enemy Start도 명시 호출합니다.

## 3. 코드 근거 색인

아래 기호를 Coverage 표에서 사용합니다. 검사 개수는 assertion 수이며 서로 다른 기능 수가 아닙니다.

| 기호 | 파일·주요 근거 | 재사용 범위와 제한 |
|---|---|---|
| IN | [DelegatedInputChecks](../Assets/PlayGroundAssets/PipelineDelegatedValidation/Editor/DelegatedInputChecks.cs): NormalInputs, EmptyInputs, MovementAndCC, SwitchChain, EnemyInput, StackCycles | 실제 입력 콜백→Player/Enemy→Collector→실제 DamageProbe/Stack 경로. 30 assertion. 물리 장치와 영구 시험 씬 없음 |
| CP | [CastPreparationChecks](../Assets/ExitLab/Editor/CastPreparationChecks.cs): InputAndSpatial, InvalidTargets, ExplicitAI, DetectAndChain, RootModeSource | 선택 시점, 준비된 Target, 실행 시 Origin, Entity의 현재 위치/Position 고정, 재선택 금지. 기본 지연 2 Tick 사례 |
| OC | [OriginCastPositionChecks](../Assets/ExitLab/Editor/OriginCastPositionChecks.cs) 및 [RelativeTargetPipelineChecks](../Assets/ExitLab/Editor/RelativeTargetPipelineChecks.cs) | Origin·Exit·Target 전파, 관계와 피해 수신 정책. 실제 장치·배포 씬 전체 경로와 구별 |
| CM | [CastCommitChecks](../Assets/ExitLab/Editor/CastCommitChecks.cs): PipelineBaseline, ManaAndLocks, Timing, SwitchCosts, FailureAndObservers | 루트 비용/CD/Pending, 정확한 Variable Key/캡처량, 중첩·보존·기본 분기, 확정/보상. 57 assertion |
| CL | [CastLifecycleChecks](../Assets/ExitLab/Editor/CastLifecycleChecks.cs): CrowdControl, DeathAndSuspend, PlayerLifecycle, EnemyAndSummonLifecycle, ActiveAreaLifetime, ActiveProjectileLifetime | Pending 취소·비환급, 실제 활성 변경, 실행된 효과의 독립 수명. Edit/Play 경로 구별 필요 |
| BU | [StackBuffChecks](../Assets/ExitLab/Editor/StackBuffChecks.cs): DamageReduction(107행 이후), Scalars, Percentages, OwnershipAndReset, FailuresAndRollback | 143 assertion. 스칼라·AP/DR 총량·기여 소유·원자성. DR 20주기는 있으나 다른 종류의 20주기 아님 |
| CC | [StackTransitionChecks](../Assets/ExitLab/Editor/StackTransitionChecks.cs): Transitions, Ownership, Failures, Reentrancy, TriggerDirectContract, Pending | 101 assertion. 네 CC 종류, 동일 Key 256회 갱신, 독립 기여, 예약·예외, 직접 Trigger 계약 |
| TR | [StackTriggerChecks](../Assets/ExitLab/Editor/StackTriggerChecks.cs): AccumulateAndConsume, RetryAndExpiry, Failures, Reentry | 46 assertion. payload 확보→소비→실행, 준비 실패·0/상한 재시도·만료·예외·새 주기 |
| SB | [StackBaselineChecks](../Assets/ExitLab/Editor/StackBaselineChecks.cs): Buffs, ProjectileCC(194행 이후), Characteristics | 24 assertion. 실제 Collider 명중 2회→Chain→Stack 큐→CC/Buff/Trigger, 적용자 이름/비활성 정책 |
| SL | [StackLifecycleChecks](../Assets/ExitLab/Editor/StackLifecycleChecks.cs): Lifetime, DisablePolicy, ReentrantDisposal, OppositeContributions | 23 assertion. Player/Enemy의 DestroyImmediate 및 Dispose, 기여·큐·payload·receipt 정리, 다른 소유자 보존. 자연 프레임의 지연 Destroy와는 구별 |
| TM | [TimeSystemChecks](../Assets/ExitLab/Editor/TimeSystemChecks.cs): Variable와 시간 경계 사례 | 유한/영구, 주기 2·상한 2의 충전·소비 후 재충전, 큰 Tick 경계. 가이드의 period120/max3 전체 조합 아님 |
| AI | [TemporaryEnemyChecks](../Assets/ExitLab/Editor/TemporaryEnemyChecks.cs), [TemporaryAIPlayModeChecks](../Assets/ExitLab/Editor/TemporaryAIPlayModeChecks.cs) | 전자는 명시 대상/취소/공유 큐, 후자는 실제 Start·60 Tick 결정·물리 이동·비활성 5 assertion 코드. HitCount 관측은 실제 Stats HP oracle과 다름. 후자의 최신 실행 성공은 이 조사에서 새로 확인하지 않음 |
| TV | [TravelRegressionRunner](../Assets/ExitLab/TravelRegressionRunner.cs): ChainChecks, PlayerIntegration, PrefabExecution, ProductionChecks | 96 assertion의 기존 회귀. 수동 물리뿐 아니라 ProductionChecks의 FixedUpdate·프레임·씬 unload 포함. 실제 출시 씬 자유 전투는 아님 |
| G1/G2 | [GameplayTraceChecks](../Assets/ExitLab/Editor/GameplayTraceChecks.cs), [GameplayTraceCastChecks](../Assets/ExitLab/Editor/GameplayTraceCastChecks.cs) | recorder 실패·Everything·손실, OFF/ON 도메인 결과 비교, Cast/Chain/피해 ID와 취소·실패 근거 |
| G34 | [GameplayTraceStackChecks](../Assets/ExitLab/Editor/GameplayTraceStackChecks.cs): Evidence, SwitchProfiles, CoverageRestart | Stack 수명·기여·발동/소비 기록 및 도메인 비교. 일부 `.Any` 존재 검사는 모든 요청의 무중복을 증명하지 않음 |
| G5 | [GameplayTraceIntegrationChecks](../Assets/ExitLab/Editor/GameplayTraceIntegrationChecks.cs), [GameplayTraceReloadChecks](../Assets/ExitLab/Editor/GameplayTraceReloadChecks.cs) | snapshot·장시간·OFF/ON·Play 재시작. 아래 T12/T13의 미검증 차이를 유지 |

## 4. T01~T13 세부 Coverage Mapping

각 행은 독립 판정 단위입니다. '제안' 열의 추가 작업은 아직 수행하지 않았습니다. 과정 evidence 추가가 필요한 경우 결과 assertion의 A와 별개로 B/C로 표시했습니다.

### T01 입력·거부·재사용

| 조건 | 분류 | 기존 근거/환경 | 남은 범위 또는 제안 |
|---|---|---|---|
| Enter/왼쪽 클릭 및 세 슬롯의 performed/canceled→실행, 해제 전 미실행 | A | IN.NormalInputs / E1 합성 입력, 실제 HP·실행 횟수 | 논리 콜백 검증만 채택 |
| 정상 루트 비용 10·실행 1회, CD/Pending 차단과 재사용 | A | IN의 Mana100→90, CM.ManaAndLocks/Timing / E0~E1 | 동일 요청/시간의 비용·실행·Pending assertion 재사용 |
| Skill/MechanismData/Mechanism 빈 설정에서 비용·CD·Pending·명령 없음 | A | IN.EmptyInputs, CM.PipelineBaseline | 실제 슬롯 null 조합 검사 존재 |
| Mana 부족 및 수락 전 거부에서 소비·예약 없음 | A | CM.ManaAndLocks/SwitchCosts | 비용 확정 이후 취소와 구별 |
| 모든 정상·거부 요청의 Trace ID별 비용/실행 0 또는 1 확인 | B | G2.StructuredEvidence | 일부 존재 확인을 요청별 전체 개수·부재 assertion으로 확장 |
| 실제 키·마우스, Game 뷰 포커스, 누름/해제 반응과 화면 | D | 합성 입력으로 대체 불가 | 사람은 정상 각 바인딩·한 번의 거부/복구 smoke만 수행 |

### T02 공간 및 대상

| 조건 | 분류 | 기존 근거/환경 | 남은 범위 또는 제안 |
|---|---|---|---|
| Tick에서 한 번 Target 선택, 준비/입력 큐 단계의 조기 탐색 없음 | A | CP.InputAndSpatial / E0 | query 횟수·CommandId assertion 존재 |
| 지연 중 마우스/대상 이동에도 Entity identity 고정, 단순 사거리 이탈은 재탐색/CC 취소 아님 | A | CP.InputAndSpatial/ExplicitAI | 대상 이동 후 사거리 밖에서도 같은 대상 실행 |
| Origin은 실행 시 시전자 위치, Entity Destination은 동일 대상의 현재 위치, Position은 고정 | A | CP, OC; IN.MovementAndCC의 실제 이동 | 지원 모드별 oracle을 유지; 모든 모드가 같은 규칙이라는 일반화 금지 |
| delay120·10회 반복, 매회 Context/ID·비용·대상/위치 독립 | B | CP fixture·IN 이동 재사용 | 움직임을 매회 다르게 주고 이전 요청 값의 재사용까지 assert. 루트/후속 공간 모드는 별도 case |
| 실제 스킬 이펙트 방향·위치와 움직임의 시각적 일치 | D | 좌표 assertion과 별도 | 대표 Entity/Position 스킬만 실제 씬에서 관찰 |

### T03 취소 및 독립 수명

| 조건 | 분류 | 기존 근거/환경 | 남은 범위 또는 제안 |
|---|---|---|---|
| 비용 확정 후 Suppressed/Stunned·비활성·사망으로 Pending 취소, 비환급, 늦은 실행 없음 | A | CL.CrowdControl/DeathAndSuspend/PlayerLifecycle, CC.Pending | CC별 차이 유지: Rooted만으로 공격 취소를 기대하지 않음 |
| 재활성 후 새 Cast 수락, CD 경계 유지 | A | CL.PlayerLifecycle, IN.MovementAndCC | 이전 Pending 제거를 자원 초기화와 혼동하지 않음 |
| 실행 완료 후 Projectile/Area는 자체 수명·종료 후속 유지 | A | CL.ActiveAreaLifetime/ActiveProjectileLifetime, TV | 직접 수명 진행과 실제 물리/씬 unload 사례를 함께 채택 |
| 실제 구성의 다른 시전자 CC 명중→지연 Cast 취소→재생성 후 새 Cast | C | SB+CL 구성요소 재사용 | T12 통합 시나리오에 포함. 개별 모듈 검사를 연결 경로 완료로 보지 않음 |
| 취소 후 조작이 자연스럽게 복귀하고 화면에 유령 효과가 없음 | D | H | 정량 반복 대신 대표 1회 및 자유 전투 |

### T04 Buff

| 조건 | 분류 | 기존 근거/환경 | 남은 범위 또는 제안 |
|---|---|---|---|
| 스칼라 네 종류의 +1+1=+2, 기준5의 총량 반올림, 일부 감소·0·만료 | A | BU.Scalars / E0 실제 Stats 기여 | 상한10 등 기존 fixture 조건의 논리 검증 |
| AP 총량, 다른 Key/기존 목록 기여 보존, 해제 후 잔류 없음 | A | BU.Percentages/OwnershipAndReset | 목록 개수 대신 최종 AP와 소유 기여 handle 확인 |
| 기여 갱신 실패의 원자성·예약 실패 보상·다른 소유자 비침범 | A | BU.FailuresAndRollback | 사람이 예외를 주입할 필요 없음 |
| 가이드 값100→120→130→100, 기준5→6→5, max3 후10회 재적용 | B | BU+SB.Buffs | 실제 Definition 값으로 표 기반 case. Clear/감소/자연 만료 각각 종료 검사 |
| Damage/Armor/Haste/Slow/AP 및 반올림 사례 각각20주기 | B | BU.Scalars/Percentages 확장 | 매 주기 기준값·소유 기여 수·Stack·예약 검사. 최종 한 번 reset으로 중간 누수 숨기지 않음 |
| 실제 애셋의 Buff 입력→StackMechanism→Entity 큐 연결 | C | IN.StackCycles/SB가 일부 경로 검증 | 실제 직렬화된 대표 스칼라/AP 애셋 smoke. 수학 전 조합은 E0에서 수행 |
| Buff 표시와 이동·공격 체감 | D | H | 수치20주기 반복을 사람이 다시 수행하지 않음 |

### T05 DR 및 실제 피해

| 조건 | 분류 | 기존 근거/환경 | 남은 범위 또는 제안 |
|---|---|---|---|
| 단일 .8, 독립 .6, 하한 .15와 100% 입력에서도 하한 유지 | A | BU.DamageReduction / 실제 StatsContainer | 곱셈 합성과 하한 직접 assertion |
| Normal 피해100 기준 HP 감소100/80/60/15, Fixed100은 DR 우회 | A | BU.DamageReduction / Stats 적용 경로 | '실제 HP 감소'는 이미 검사함. 입력→DamageMechanism 전체 경로와는 다름 |
| 같은 Key 10%×2=.8, 독립10% 두 개=.81, cap·감소·소유자 제거·만료 | A | BU.DamageReduction/Percentages | 기존 목록 기여와 owned 기여의 혼합도 포함 |
| DR 획득/해제20주기 .8→1 및 owned 기여0 | A | BU.DamageReduction의20회 loop | 다른 종류 Buff의20주기로 확대하지 않음 |
| 전체 지정 DR 행렬을 실제 Cast→DamageMechanism→수신정책→HP에 연결 | B | IN.NormalInputs, G2 실제 Damage 경로에 표 추가 | Normal/Fixed를 명시하고 AP·방어·증폭·Shield·재생0. HP 차이와 Trace damage 값을 독립 비교 |
| 작은 피해의 정수화0과 DR 결함을 구별 | B | BU 피해 oracle 확장 | 배율은 양수인데 최종 정수 피해0인 사례를 양수 피해 사례와 병기 |
| 실제 DR Spec/Skill의 직렬화 연결 | C | E3 smoke를 T04/T10과 공유 | 하나의 성공 피해만으로 모든 DR 행렬 완료 처리하지 않음 |
| 실제 HP 표시가 피해 전후 값과 일치 | D | 사람이 화면과 실제 Stats 값을 비교 | 수치 계산 전체 행렬을 화면에서 재시험할 필요는 없음 |

### T06 CC

| 조건 | 분류 | 기존 근거/환경 | 남은 범위 또는 제안 |
|---|---|---|---|
| 네 CC의 CanMove/CanAttack 및 같은 Key 활성 기여1개 | A | CC.Transitions의256회 직접 갱신 / E0 | 수량 증가와 제한 중복을 분리 |
| 서로 다른 Key·종류의 독립 해제, 오래된 handle이 새 주기를 해제하지 않음 | A | CC.Ownership | 다른 소유자의 제한/예약 보존 assertion |
| 갱신·만료·재진입·실패에서 기여 횟수와 상태 일관성 | A | CC.Failures/Reentrancy | 256회 적용은 256회 acquire/release가 아님 |
| 각 종류20회 획득→갱신→부분 종료→전체 해제 | B | CC fixture 확장 | 주기마다 제한·owned 기여·예약·새 Cast 가능 여부 확인 |
| 같은 시전자 Projectile10명중, 마지막부터180 Tick, 두 이름 시전자 독립 만료,20주기 | B | SB.ProjectileCC 실제 충돌 fixture 확장 | 2명중/단일 Suppressed/120Tick에서 지정 행렬로 확장. 각 발사·명중·적용·기여 횟수 연결, 자연 물리 대표 smoke 병행 |
| 실제 이동/공격 정지·복귀 체감 | D | IN은 합성 이동으로 일부 보완 | 각 제한 유형 대표 확인 후 정량 반복은 자동화에 위임 |

### T07 Trigger 정상 발동

| 조건 | 분류 | 기존 근거/환경 | 남은 범위 또는 제안 |
|---|---|---|---|
| 임계값 미만 유지, 도달/초과1회 발동·전체 소비·이월 없음 | A | TR.AccumulateAndConsume | probe가 실행 진입 때 이미 old state가 비었음을 확인 |
| payload 확보 후 소비, 새 요청은 새 주기·새 payload | A | TR.AccumulateAndConsume/Reentry | 같은 Tick의 정당한 두 주기를 중복 발동으로 오판하지 않음 |
| 직접 실행에 루트 Mana/CD/Pending 추가 없음 | A | CC.TriggerDirectContract, TR | 기존 유료 Pending/CD를 유지한 채 직접 실행하는 assertion |
| threshold3의 +1,+1,+1/new+1/+3/+5를20주기 | B | TR 및 IN.StackCycles 확장 | 매 주기 실제 효과 실행 횟수·payload·상태·새 수명 ID 확인 |
| 실제 성공 애셋 Trigger→Dummy→Buff 경로 | C | SB의 실제 Projectile→Trigger 후속 일부 존재 | T11 직렬화 smoke와 공유; 관측 Buff cap으로 실행 수를 숨기지 않음 |
| Enemy 임시 자기 피해10발동, payload3·Fixed HP-3씩 | C | 기존 Enemy Tick과 임시 Trigger의 실제 통합 | AI/재생/Shield 차단, 실제 Tick180 간격 및 HP 총감소30과 발동10 확인. Probe 검사로 대체하지 않음 |

### T08 Trigger 준비 실패·재시도

| 조건 | 분류 | 기존 근거/환경 | 남은 범위 또는 제안 |
|---|---|---|---|
| 준비 실패 후 수량/payload 유지, 조건만 고쳐도 Tick 자동 발동 없음 | A | TR.RetryAndExpiry | 실제 공간 준비 실패를 유도 |
| 실제 증가0/상한 상태의 새 요청으로 재시도, 성공 시1회 소비 | A | TR.RetryAndExpiry | 실패 중 누적 payload와 마지막 준비 데이터 구분 |
| 실패 상태 만료 후 payload 제거, 빈 상태0 요청은 미발동 | A | TR.RetryAndExpiry/AccumulateAndConsume | 종료 후 새 수명과 혼동하지 않음 |
| 준비 예외는 유지, 소비 확정 후 실행 예외는 무복구·자동 재실행 없음, 재진입은 새 주기 | A | TR.Failures/Reentry, G34 | 수동 코드 변경/예외 주입 불필요 |
| 가이드의300Tick·실제0 요청 Skill과 실패 Definition 연결 | B | IN/TR fixture에 실제 적용 데이터·진입 경로 추가 | 실패 수정 전후 시험은 런타임 복제 Definition으로 수행; 원본 애셋 편집 불필요 |

### T09 Variable·Switch

| 조건 | 분류 | 기존 근거/환경 | 남은 범위 또는 제안 |
|---|---|---|---|
| 주기 충전·상한·소비 후 재충전의 기본 시간 계약 | A | TM / period2,max2 | 큰 Tick 경계도 검증하지만 period120 행렬은 별도 |
| max3/period120의 +1,+3,상한 대기,0 소비 후 재충전 Tick | B | TM 확장 | 119/120/121 등 경계와 예약 수·다음 due 확인 |
| 정확한 Key·캡처 수량 소비, 수락 후 분기 고정, 다른 Key 보존 | A | CM.SwitchCosts | 다른 적용자 Key와 낡은 receipt 경쟁 포함 |
| Consume=false 보존, 중첩 후속의 새 누적량 재소비 금지, 루트 비용1회 | A | CM.SwitchCosts, IN.SwitchChain | 실제 입력 중첩 경로까지 있음 |
| Variable 없는 기본 분기, 비용 거부 시 미소비, 늦은 보상으로 종료 상태 부활 없음 | A | CM.SwitchCosts/FailureAndObservers, SL.Lifetime, G34 | 각 경계의 서로 다른 fixture 근거를 보존 |
| 모든 선택/기본 분기의 실행1회·동시 분기 없음·receipt 단계와 도메인 소비량 대응 | B | G34.SwitchProfiles + CM | `.Any`를 전체 receipt/Command 단위 개수·전후 수량 대조로 확장 |
| 실제 소비형/보존형/중첩 애셋의 연결과 후속 효과 | C | T11과 통합 | 기존 probe의 분기 검증과 직렬화된 스킬 연결을 구별 |

### T10 AI 및 피해 수신

| 조건 | 분류 | 기존 근거/환경 | 남은 범위 또는 제안 |
|---|---|---|---|
| AI 명시 대상 준비, 무효 대상 재탐색 금지, 확정 비용 유지·Pending 정리 | A | CP.ExplicitAI, AI, IN.EnemyInput | 실제 Enemy 입력 경로의 비활성 대상 사례 포함 |
| 관계·Self/Owner/Ally/Enemy 및 AllowEnemyDamage의 실제 정의 이름 정책 | A | OC의 RelativeTargetPipelineChecks.PolicyChecks | Stats HP까지 확인하나 AI 전체 흐름의 긍정/부정 쌍은 아님 |
| 두 후보를 둔 실제 AI: 선택 대상 비활성/파괴 별도, 허용 Variable 유/무, 실제 HP | C | AI+IN+수신정책 fixture 결합 | 동일 거리의 특정 승자를 임의 가정하지 말고 선택된 identity를 캡처하여 나머지 무피해 검사 |
| 실제 씬의 AI 목표/이동/공격 표시와 납득 가능한 반응 | D | AIPlayMode의 이동 assertion은 보완 근거 | 랜덤 경로 전체 자동 oracle은 비용 대비 이득 작음 |

### T11 후속 Mechanism

| 조건 | 분류 | 기존 근거/환경 | 남은 범위 또는 제안 |
|---|---|---|---|
| 실제 Projectile 명중→onHit→Stack 큐→CC/Buff/Trigger 후속 | A | SB.ProjectileCC / E1 실제 충돌 | 기존 구성과2명중 조건에 한함 |
| 후속 Target/Origin/Exit 전파, 효과 수명·종료 분류·중복 방지 | A | CP.DetectAndChain, OC, TV, CL | 명중/미명중·벽·timeout 등의 개별 계약 회귀 |
| 다른 슬롯 Buff/Switch와 명중이 겹치는 구성, 대상 파괴·시전자 CC·미명중 조합 | C | SB+IN+TV 재사용 | 요청별 Context/적용자/대상, root 비용, onHit/onExpire의 설정별 후속 횟수 확인 |
| 직렬화된 Projectile→Stack, Trigger→Dummy→Buff, Variable→Switch→후속 | C | E3 smoke를 T04/T07/T09와 공유 | StackMechanism.onExpire를 Stack duration 종료 이벤트로 해석하지 않음 |
| 명중 위치·효과 표시·화면상 중복 및 실제 전투 흐름 | D | H | 반복 정량 검증과 구별 |

### T12 복합30주기

| 조건 | 분류 | 기존 근거/환경 | 남은 범위 또는 제안 |
|---|---|---|---|
| 관측 OFF/ON/필터/실패에 따른 기존 도메인 결과 동등성 | A | G2/G34/G5 | 동일하게 틀릴 수도 있으므로 개별 기대값 oracle도 필요 |
| Buff→CC갱신→대기 Cast 취소→Variable/Switch 소비→Trigger의30주기 | C | G5.Battle/Step를 출발점으로 전용 시나리오 | 기존 G5의 CC 시점은 delay2 실행 후이며 Switch 분기/정확한 취소 순서 전체를 재현하지 않음 |
| 중간 사망·재생성, 타 Entity 효과 보존, 새 Cast 가능 | C | CL/SL 재사용 | 죽기 직전 실행·예약의 소유자와 새 Entity를 구별; 같은 이름 재사용도 identity와 분리 |
| 매 주기 및 마지막 drain 뒤 stats/DR/CC/Pending/Trigger/payload/큐/예약 복귀 | C | G5 snapshot와 직접 필드 assertion 확장 | AI·입력·자동 Trigger 중단→가장 긴 유한기간+2Tick. 의도된 periodic/영구/타 소유자 상태는 허용 목록 |
| 동일 시작 조건의 HP/Mana·실행/소비 횟수 재현, 과정과 결과 독립 판정 | C | G2/G34 패턴 재사용 | 주기별 기대값과 Trace를 대조. Dispose/reset 후 값만 비교하지 않음 |

기존 G5의 600초 부하는 종료 시 정상 활성 Buff/periodic/Pending을 포함한 뒤 Dispose했습니다. 장시간 기본 피해는 정수화0 경로였고, 별도 양수 피해 OFF/ON 36,000Tick 검사가 보완했습니다. 후자는 Null sink를 사용한 메모리 검사입니다. 이 근거들을 T12의 drain 완료·30주기·실제 파일·물리 전투를 모두 검증한 것으로 합치지 않습니다.

### T13 비활성·파괴·세션

| 조건 | 분류 | 기존 근거/환경 | 남은 범위 또는 제안 |
|---|---|---|---|
| 비활성 중 Stack 유지/큐, 재활성 Tick의 갱신 또는 만료 | A | SL.DisablePolicy, SB.Characteristics | 현행 정책 검증. disable를 Dispose로 바꾸지 않음 |
| 파괴 시 owned 기여·payload·양쪽 큐·receipt·예약 정리, 늦은 보상/낡은 참조 무효 | A | SL.Lifetime / 실제 DestroyImmediate 후 Dispose | 타 소유자·legacy 기여·무관 예약 보존 assertion 존재 |
| 실제 프레임의 Destroy와 Pending/충돌/예약 경합, 다른 Entity 보존 | C | SL+CL+TV 수명 기반 | DestroyImmediate만으로 같은 프레임 지연 파괴의 실행 순서를 보장하지 않음 |
| Trace의 새 세션 ID·registry·settings·정상 footer, Reload 조합 | A | G5 Reload 4조합×2회 기존 근거 | 게임 Stack/비용 초기화 전체를 대신하지 않음 |
| Play 종료·재시작3회마다 T01/T05/T06/T07 대표 게임 사례 재실행 | C | G5 Reload driver + IN/BU/CC/TR | 실제 프로젝트 Reload 설정 기록, 세션마다 새 actor/상태·Pending·비용 확인. 자연 초기화 후에 검사 |
| 실제 출시용 씬10분 이상 자유 전투, 누락 참조·조작·표시·AI 이상 | D | H | G5 10분 부하나 자동30주기와 별개로 그대로 유지 |

논리 결과가 PASS여도 화면/입력 또는 Trace 증거가 미확인이면 해당 범위는 별도로 남깁니다.

## 5. Gameplay Trace를 이용한 최소 검증 방식

### 5.1 세 가지 근거를 같은 시행에 연결

1. **독립 기대값**: 시험 데이터로 계산한 HP/Mana·배율·수량·횟수·예정 Tick. Trace에서 읽은 값을 정답으로 재사용하지 않습니다.
2. **도메인 관측**: 실제 Stats/CanMove/CanAttack/Pending, probe 또는 실제 피해 수신 횟수, 소유 기여/예약/큐, 시작·중간·drain 후 상태. snapshot도 같은 게임 필드를 읽으므로 별도 기대값 없이 독립 oracle이라고 부르지 않습니다.
3. **과정 기록**: session/test/run/cycle, Command/Root/Chain/Projectile의 연결, Stack state 수명, trigger attempt, receipt 등 실제 레코드의 식별자를 이용해 요청→판단→반영→종료를 대조합니다. 게임 Tick은 시점, seq는 세션 내 기록 순서입니다. 실행 ID와 독립 Stack 수명 ID를 같은 의미로 취급하지 않습니다.

시험 전 actor 목록·Key 정의/적용자·시작값·예상 시나리오를 고정합니다. 이름이 다른 적용자 정책을 유지하며, 런타임 identity는 세션과 함께 해석합니다. Entity 재생성 후 이름이 같아도 이전 객체/수명 ID와 합치지 않습니다.

### 5.2 테스트별 assertion 후보

| 항목 | 과정 assertion | 결과 oracle |
|---|---|---|
| T01~T03 | 수락된 root의 비용 확정1회, 거부는0회; execute 또는 cancel 경로 구별; Target identity 유지; 취소 이후 실행 없음; 정상 Child는 부모와 연결 | Mana/CD/Pending, 실제 probe/HP, 실행 좌표·대상, 재사용 |
| T04~T06 | 같은 state의 갱신, 기여 acquire/adjust/release; 상한 요청값과 실제delta 구별; 독립Key release 미침범 | 기준값·총량 계산, owned handle 수, DR/HP, CanMove/CanAttack |
| T07~T08 | attempt 준비 실패는 consume/execute 없음; 성공은 payload 확보→전체 소비→실행1회; 실패 후 새 request만 retry; 새 주기의 새 state | 실제 effect count/HP, payload/수량·큐·예약, 기존 루트 비용/CD 불변 |
| T09 | 캡처 Key/amount, 선택 분기 고정, consume/preserve/rollback/discard의 허용 경로, 동일 receipt 중복 확정 없음 | 전후 Variable 양·충전 due·각 분기 실행 수·Mana |
| T10~T11 | 명시 Target과 effect/피해 연결; 거부 이유; onHit/onExpire별 설정에 맞는 후속 수; 적용자/Origin 전달 | 실제 충돌·피해·Stack 수신 대상, 다른 대상 무피해, 실제 객체 수명 |
| T12~T13 | 주기/세션별 인과관계 분리, 이전 수명 종료 이후 유령 실행 없음; cleanup 및 보상 경계 | drain 전후 직접 상태, 타 소유자 보존, 새 세션 초기값·재실행 |

단순히 로그에 '실행' 한 줄이 존재하는지만 보지 않습니다. 선택된 모든 root/state/receipt에 대해 예상 횟수와 금지된 사건의 부재를 검사해야 합니다. 다만 event 총수를 무조건1로 강제하지 않습니다. 한 효과의 onHit와 onExpire, 동일 Tick의 서로 다른 Trigger 주기, periodic recharge 등 정상적인 복수 사건을 시나리오별로 허용합니다.

### 5.3 JSONL 검사 최소 확장

기존 로컬 `audit-results/gameplay-trace-g5/check-json.py`는 JSON 파싱, seq 증가, 시작/종료, truncated 없음, footer incomplete=false를 확인합니다. 인과관계와 모든 의미적 횟수를 검증하는 스크립트는 아닙니다. 후속 작업에서는 이 구조 검사에 **테스트별 작은 검증 함수**와 예상값 파일을 더하는 정도를 권장합니다.

- 정상 종료 파일을 대상으로 schema/필수 필드·세션 일관성·seq·health를 확인합니다. seq의 연속성을 무조건 요구하기보다 현재 기록 정책과 손실 카운터를 함께 봅니다.
- 필요한 category/actor가 시험 구간 내 활성인지, state originKnown과 snapshot Known/생략 여부가 충분한지 확인합니다. 필터로 빠진 event의 부재를 실행 부재라고 판정하지 않습니다.
- domain assertion 결과의 test/run/cycle와 JSONL 범위를 연결합니다. 현재 snapshot에 없는 collector/effect 전수 목록은 테스트 fixture의 소유 객체/호출 횟수로 보완합니다.
- sharedSchedulerReservations는 공유 전체 수입니다. 다른 Entity 예약을 누수로 세지 않도록 시작 기준 및 owned 예약과 구분합니다.
- IO/encoding/drop/identity 상한·truncation·미종료·필수 category 누락은 해당 과정 증거를 판정 불가로 처리합니다. 파일이 없거나 파싱에 실패해도 게임 결과를 자동 FAIL로 바꾸지 않습니다.

G5 10분 파일은 약220MiB, identity 최대8,032로 기본256MiB/보수적8,192 상한에 가깝습니다. 짧은 단독 시험은 세션을 나누되 **T12 30주기는 같은 실행의 상태 누수를 검증해야 하므로 reset/재시작으로 분할하면 안 됩니다.** 먼저 예상량을 산정하고 불필요한 반복 snapshot을 줄이며 필요한 category는 유지합니다. 그래도 한도를 넘으면 별도 승인된 기록 용량 조정 또는 관측 범위 재설계가 필요합니다. 손실이 있는 파일을 완전한 과정 근거로 채택하지 않습니다.

### 5.4 독립 판정과 근거 부족

| 과정 | 결과 | 판정 |
|---|---|---|
| 부합 | 부합 | 해당 조건 PASS 후보 |
| 부합 | 불일치 | 결과 결함 FAIL |
| 불일치 | 부합 | 우연히 결과가 맞은 과정 결함 FAIL |
| 불일치 | 불일치 | FAIL |
| 판정 불가 | 부합/미확정 | 결과 관측은 보존하되 전체 PASS 금지 |
| 부합 | 판정 불가 | 결과 근거 보완 전 PASS 금지 |

독립적으로 확인된 실패는 기록 일부가 부족해도 실패로 유지합니다. 반대로 로그만 정상이고 실제 HP/기여/상태를 확인하지 못했다면 결과 PASS를 부여하지 않습니다. 건강한 footer와 snapshot `complete`는 게임 상태 정리 완료를 뜻하지 않습니다.

## 6. 필요한 환경·애셋과 수동 범위 분리

### 자동화 준비

- Unity 6000.3.10f1의 별도 검증 사본을 사용합니다. 원본 PGBattlefield·사용자 애셋을 덮어쓰지 않습니다. batch 전용 검사 중에는 프로세스를 종료하는 진입점도 있으므로 사용자의 대화형 Editor에 호출하지 않습니다.
- 기존 ExitLab 및 PipelineDelegatedValidation fixture를 재사용합니다. E0 반복은 런타임 생성 ScriptableObject와 실제 모듈로 충분하며 모든 조합을 영구 애셋으로 만들 필요가 없습니다.
- E1 물리 반복은 실제 Collider→Projectile→Chain→Stack 큐를 유지합니다. 직접 ApplyStack 호출만으로 물리 통합 성공을 주장하지 않습니다. E2 대표 사례는 자연 FixedUpdate와 지연 Destroy를 포함합니다.
- E3는 기존 StackValidation의 Skill/Stacks/Prefabs와 실제 PGBattlefield 연결을 검증합니다. 현재 `Assets/PlayGroundAssets/ReleaseValidation/`은 존재하지 않습니다. 가이드의 추가 구성이 모두 이미 마련되었다고 가정하지 않습니다.
- 후속 승인 시 필요한 최소 복제 구성: 유료 delay120/CD180/Mana10 스킬, Normal 자기 피해100·DR 조합, Trigger +5, Switch 보존/중첩, 두 다른 이름 시전자의 CC Projectile, AllowEnemyDamage 유/무 Spec. 가능한 것은 메모리 구성으로 만들고 직렬화 smoke용만 `PlayGroundAssets/ReleaseValidation/`에 둡니다.
- E3의 기본 Entity는 Player, DummyAlly, CasterEnemy1/2, DummyEnemy 구성을 재사용합니다. 정량 시험에서는 AI/임시 자기 피해/회복 등 외부 변화원을 끄고 전용 case에서만 켭니다. 실제 출시용 씬은 별도로 특정해야 합니다.

### 사용자가 남겨 수행할 권장 범위

| 수동 묶음 | 포함 조건 | 반복 수치 검사와의 분리 |
|---|---|---|
| H1 실제 입력 smoke | T01 각 바인딩·해제 시점·포커스, 빈 슬롯/거부 후 복구 | 비용 계산·정량 반복은 자동 근거 참조 |
| H2 공간·제한·표시 smoke | T02 대표 Entity/Position, T03 취소 복귀, T04/T05 수치 표시, T06 제한별 조작 복구 | 좌표10회/Buff20주기/CC20주기 재수행 불필요 — 자동화가 실제 통과한 경우에만 |
| H3 실제 구성·AI 관찰 | T07~T11 효과 표시·분기 구별·AI 목표/움직임·충돌 느낌 | 발동/소비/후속 횟수는 assertion·Trace 근거 참조 |
| H4 출시 씬 자유 전투 | T13의 실제 출시용 씬10분 이상, 복수 시전자·피격·이동·연속 기술 | 자동 T12 30주기와 별도; 오류·누락 참조·조작/화면 이상 기록 |

자동화 완료 뒤 사람의 순수 조작 시간은 준비·실패 재현을 제외하고 대략20~35분의 한 묶음으로 구성할 수 있다는 추정입니다. 측정된 소요시간이나 보장치는 아닙니다. E3를 자동화하지 않는 비용 절감안을 선택하면 실제 애셋 연결 smoke 일부를 사람이 추가 수행합니다. 모든 T를 동일 횟수로 다시 수동 반복하는 방식은 권장하지 않습니다.

## 7. 추가 작업량·위험 및 단계 계획

아래는 코드 조사에 기반한 1인 작업일 추정입니다. Unity import/불안정한 물리 재현/실패 수정으로 늘어날 수 있으며, 결함 수정 시간은 포함하지 않습니다. 구현 승인 요청이나 실행 약속이 아니라 검토용 계획입니다.

| 단계 | 작업·완료 기준 | 예상 작업량 | 일괄 가능성/위험 |
|---|---|---:|---|
| V0 근거 고정 | 릴리스 후보 fingerprint·검사 실행 목록·조건 ID·기대값 확정, 기존 관련 회귀 재실행 계획 | 0.25~0.5일 | V1과 묶기 적합. 현재 소스 일치와 새 실행 성공 구별 |
| V1 기존 fixture 확장 | T02×10, Buff별×20/cap×10, DR 실제 Mechanism 행렬, CC 도메인20주기, Trigger×20, Variable120Tick, receipt별 Trace assertions | 1~2일 | 같은 fixture 기반으로 일괄 가능. 범용 프레임워크를 만들지 않음 |
| V2 실제 경로 확대 | Projectile10명중×20주기·두 적용자·네CC, Enemy 자기 피해10회, AI 무효/허용 쌍, 최소 직렬화 smoke, 자연 물리/Destroy 대표 | 1.5~3일 | 연관 fixture는 묶되 E1/E2/E3 결과 분리. 물리 타이밍·잘못된 애셋 설정 위험 |
| V3 복합 및 재시작 | T12 지정30주기·죽음/재생성·drain, T13 실제3재시작마다 대표 게임 사례 | 1.5~3일 | V1/V2 안정 후 권장. 종료 순서·periodic 허용 목록·관측 용량 위험 |
| V4 근거 통합·문서 개정 | 간단한 JSONL 조건별 검사, 과정/결과 표, 관련 회귀·OFF/ON 확인, 승인된 가이드/점검표 개정 | 0.5~1일 | 각 단계에서 assertion/JSONL 함수를 함께 작성하고 마지막에 묶어 검증 |

전체 약4.75~9.5인일입니다. 별도 실행 시간과 사용자 smoke는 제외합니다. 단순 횟수 loop만 추가하는 것보다 시나리오별 oracle·실제 씬 수명·누락 증거 처리를 만드는 비용이 큽니다.

비용을 최소화하려면 V0+V1을 먼저 시행하고, V2는 CC 물리 반복/Enemy 자기 피해처럼 반복 부담이 큰 것부터, V3는 릴리스 필수30주기/3재시작을 우선합니다. 전체 직렬화 조합의 자동 생성·랜덤 AI 행동 oracle·화면 판독·장치 포커스 자동화는 단발 수동 smoke보다 비쌀 가능성이 높으므로 v0.2에서는 권장하지 않습니다. 반면 숫자 계산·소유자 정리·30주기의 자동화는 이후 회귀에서도 반복 사용할 수 있어 가치가 큽니다.

일괄 작업은 V0+V1, 이후 V2+V3의 순서를 권장합니다. V2+V3는 규모가 크므로 중간 완료 기준을 유지하고 결함이 나오면 관련 범위부터 멈춰 보고합니다. 같은 검증 사본에서 여러 Unity 프로세스를 동시에 돌리거나 사용자 씬을 함께 편집하지 않습니다. 자동화가 검증을 위해 프로덕션 제어 흐름을 바꾸거나 새로운 Trace 실행 제어 계층을 도입하면 안 됩니다.

## 8. 완료 기준과 사용자 결정 항목

릴리스 기준은 완화하지 않습니다.

1. 각 세부 조건에 환경·후보 버전·실행 시각·사전값·실제값·과정/결과 판정·증거 경로를 기록합니다. 상위 T는 필수 하위 조건이 모두 충족되어야 완료입니다.
2. 기존 DR/Cast/Stack/Variable/Switch/입력/이동 및 Trace 회귀를 최신 후보에서 통과해야 합니다. 자동화 가능, 코드 존재, 과거 PASS만으로 신규 조건을 완료 처리하지 않습니다.
3. 10회/20주기/30주기/Play 재시작3회/출시 씬10분의 횟수·시간은 유지합니다. 수행 주체만 자동화로 옮깁니다. 시험 중 reset으로 검증하려던 잔류 상태를 지우지 않습니다.
4. 과정/결과 불일치, 비용·소비 중복, HP 오류, 유령 실행, 영구 CC/Pending, 설명 불가능한 owned 상태 잔류, 새 예외/누락 참조는 차단 후보입니다. 추가 결함 수정은 별도 범위 협의 대상입니다.
5. 필수 과정 또는 결과가 판정 불가이면 보완 전 릴리스 가능 판정을 내리지 않습니다. 예외적인 제외는 사용자와 근거를 합의해야 하며 이 보고서에서 승인하지 않습니다.
6. 최종 표시는 기존대로 `자동 검증 완료 / 사용자 플레이 결과 대기`, `차단 결함 있음`, `테스트 완료·릴리스 승인 대기`를 사용합니다. Version Bump/push/배포는 별도 승인입니다.

후속 구현 전에 결정할 사항은 다음과 같습니다.

- **구현 범위:** V0+V1 우선 후 필요한 V2/V3를 진행할지, 전체 묶음을 승인할지. 권장: 단계적 승인, 테스트별 assertion은 각 단계에 함께 작성.
- **직렬화 smoke의 담당:** 최소 대표 애셋만 자동화할지, 기존 실제 씬에서 사용자가 1회 확인할지. 권장: 논리/반복은 자동, 애셋 전 조합 자동 생성은 생략.
- **실제 출시용 씬과 Reload 설정:** 최종 H4 및 T13의 기준을 실행 전에 명시. PGBattlefield가 출시 씬이라는 가정은 하지 않음.
- **T12 허용 상태 목록:** 의도된 periodic/영구·다른 소유자 예약과 시험 소유 일회성 상태를 구체화. 영구 sentinel·비활성 요청·적용자 이름 식별의 기존 정책은 변경하지 않음.
- **Trace 용량:** 30주기를 한 실행으로 유지할 때 기록 예산을 사전 확인. 필요 시 한도 조정만 별도 합의하고 기록 손실을 성공으로 인정하지 않음.

현재 결론은 **수동 반복을 상당 부분 줄일 수 있으나, 부족한 자동 통합 근거를 구현·실행하기 전에는 기존 시험 의무가 남는다**는 것입니다. 이 보고서는 기존 가이드와 사용자 점검 결과를 대체하거나 수정하지 않습니다.
