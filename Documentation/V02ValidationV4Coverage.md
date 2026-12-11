# V4 조건별 검증 근거 대조표

> 버전 상태 갱신: 2026-12-11 최종 검증 검토 및 사용자 승인 후 **Alpha 0.2 Version Bump 완료**. [릴리스 노트](V02ReleaseNotes.md) 참조. 아래 승인 가능 표기는 검증 당시 이력이며 자동 검증 범위와 판정은 변경하지 않았습니다.

## 2026-12-11 최신 판정 보완

아래 본문의 V4 당시 자동 PASS 66 / H_PENDING 9 집계와 행은 이력으로 보존합니다. 현재 사용자 9조건은 다음과 같이 PASS 갱신합니다. 후속 검증으로 사망 로그 및 AI 검사 차단 항목이 해소되었으며, 자동66조건은 재실행 및 영향 분석에 따른 기존 근거 재사용을 결합합니다. **전수 새 실행이라는 뜻은 아닙니다.** [후속 검증 보고서](V02FinalRegressionFixReport.md)의 선택34프로필/8,908 assertions 과정·결과 PASS와 근거 범위에 따라 Version Bump 별도 승인이 가능한 상태입니다.

| 조건 ID | 현재 판정 | 근거 |
|---|---|---|
| T01.06 | H1 PASS | 실제 입력 시험 완료에 대한 사용자 확인 |
| T02.05 / T03.05 / T04.07 / T05.08 / T06.06 | H2 PASS | 기존 공간·표시·CC 복귀 시험 완료 및 후속 정상 동작 사용자 확인 |
| T10.04 / T11.05 | H3 PASS | 네 AI·효과 실행 Trace 및 화면 관측, 보존형 Switch/Triggerable 별도 재확인 |
| T13.06 | H4 PASS | PC 타이머 10분 이상, 입력 재개 정상, 유한 효과 정리 사용자 관측 |

시간·화면·게임 Drain을 Trace 단독으로 입증한 것으로 표시하지 않습니다. 과거 사망 경로 FAIL과 AI 검사 불일치는 사용자 PASS로 덮지 않고 별도 수정·회귀 성공 근거로 해소했습니다.

## V4 당시 조건별 근거

작성일: 2026-12-04. 원 조사표의 A(기존 충분), B(확장), C(통합 필요), D(사용자) 분류는 변경하지 않습니다. 분류는 조사 당시의 작업 성격이며 현재 PASS 여부와 별개입니다.
E0 메모리 fixture, E1 실제 컴포넌트·통제 Tick/물리, E2 자연 프레임/Unity 수명, E3 실제 대표 직렬화 연결, H 사람 관측을 구분합니다. 한 행의 환경/근거 묶음이 모든 세부 경로를 같은 환경에서 실행했다는 뜻은 아닙니다.
전체 source SHA256은 `audit-results/v02-validation/v4-20261204/source-baseline.json`, 개별 case/run/JSONL/과정·결과·assertion 수는 `selected-evidence.json`, 기존 회귀는 `regression-summary.json`에 연결합니다. 경로 기준은 저장소 상위 작업 폴더입니다.
기존 메서드 약어와 경로는 [원 조사표 §3](V02PlaytestCoverageReview.md)에, 확장 메서드·횟수는 [V1](V02ValidationV1Report.md), [V2](V02ValidationV2Report.md), [V3](V02ValidationV3Report.md)에 명시되어 있습니다. 아래에 원 조건과 원 근거를 모두 보존했습니다. A의 직접 도메인/제어 흐름 assertion을 신규 JSONL 전수검사인 것처럼 집계하지 않습니다.

## T01

**추가 과정/결과 프로필:** `T01.Requests`, `T01.Inputs`.

| 조건 ID / 원 요구 | A~D | 환경 | 기존 메서드 근거 | V4 판정 및 잔여 |
|---|---|---|---|---|
| T01.01 Enter/왼쪽 클릭 및 세 슬롯의 performed/canceled→실행, 해제 전 미실행 | A | E0/E1 | IN.NormalInputs / E1 합성 입력, 실제 HP·실행 횟수 | 자동 범위 PASS |
| T01.02 정상 루트 비용 10·실행 1회, CD/Pending 차단과 재사용 | A | E0/E1 | IN의 Mana100→90, CM.ManaAndLocks/Timing / E0~E1 | 자동 범위 PASS |
| T01.03 Skill/MechanismData/Mechanism 빈 설정에서 비용·CD·Pending·명령 없음 | A | E0/E1 | IN.EmptyInputs, CM.PipelineBaseline | 자동 범위 PASS |
| T01.04 Mana 부족 및 수락 전 거부에서 소비·예약 없음 | A | E0/E1 | CM.ManaAndLocks/SwitchCosts | 자동 범위 PASS |
| T01.05 모든 정상·거부 요청의 Trace ID별 비용/실행 0 또는 1 확인 | B | E0/E1 | G2.StructuredEvidence | 자동 범위 PASS |
| T01.06 실제 키·마우스, Game 뷰 포커스, 누름/해제 반응과 화면 | D | H | 합성 입력으로 대체 불가 | 사용자 미실시: H1 |

## T02

**추가 과정/결과 프로필:** `T02.Spatial10`.

| 조건 ID / 원 요구 | A~D | 환경 | 기존 메서드 근거 | V4 판정 및 잔여 |
|---|---|---|---|---|
| T02.01 Tick에서 한 번 Target 선택, 준비/입력 큐 단계의 조기 탐색 없음 | A | E0 | CP.InputAndSpatial / E0 | 자동 범위 PASS |
| T02.02 지연 중 마우스/대상 이동에도 Entity identity 고정, 단순 사거리 이탈은 재탐색/CC 취소 아님 | A | E0 | CP.InputAndSpatial/ExplicitAI | 자동 범위 PASS |
| T02.03 Origin은 실행 시 시전자 위치, Entity Destination은 동일 대상의 현재 위치, Position은 고정 | A | E0 | CP, OC; IN.MovementAndCC의 실제 이동 | 자동 범위 PASS |
| T02.04 delay120·10회 반복, 매회 Context/ID·비용·대상/위치 독립 | B | E0 | CP fixture·IN 이동 재사용 | 자동 범위 PASS |
| T02.05 실제 스킬 이펙트 방향·위치와 움직임의 시각적 일치 | D | H | 좌표 assertion과 별도 | 사용자 미실시: H2 |

## T03

**추가 과정/결과 프로필:** `T03.CancellationEdit`, `T03.CancellationPlay`, `T12.Compound30`.

| 조건 ID / 원 요구 | A~D | 환경 | 기존 메서드 근거 | V4 판정 및 잔여 |
|---|---|---|---|---|
| T03.01 비용 확정 후 Suppressed/Stunned·비활성·사망으로 Pending 취소, 비환급, 늦은 실행 없음 | A | E0/E1/E2 | CL.CrowdControl/DeathAndSuspend/PlayerLifecycle, CC.Pending | 자동 범위 PASS |
| T03.02 재활성 후 새 Cast 수락, CD 경계 유지 | A | E0/E1/E2 | CL.PlayerLifecycle, IN.MovementAndCC | 자동 범위 PASS |
| T03.03 실행 완료 후 Projectile/Area는 자체 수명·종료 후속 유지 | A | E0/E1/E2 | CL.ActiveAreaLifetime/ActiveProjectileLifetime, TV | 자동 범위 PASS |
| T03.04 실제 구성의 다른 시전자 CC 명중→지연 Cast 취소→재생성 후 새 Cast | C | E0/E1/E2 | SB+CL 구성요소 재사용 | 자동 범위 PASS |
| T03.05 취소 후 조작이 자연스럽게 복귀하고 화면에 유령 효과가 없음 | D | H | H | 사용자 미실시: H2 |

## T04

**추가 과정/결과 프로필:** `T04.BuffTotals20`, `V2.AssetSmoke`.

| 조건 ID / 원 요구 | A~D | 환경 | 기존 메서드 근거 | V4 판정 및 잔여 |
|---|---|---|---|---|
| T04.01 스칼라 네 종류의 +1+1=+2, 기준5의 총량 반올림, 일부 감소·0·만료 | A | E0/E3 | BU.Scalars / E0 실제 Stats 기여 | 자동 범위 PASS |
| T04.02 AP 총량, 다른 Key/기존 목록 기여 보존, 해제 후 잔류 없음 | A | E0/E3 | BU.Percentages/OwnershipAndReset | 자동 범위 PASS |
| T04.03 기여 갱신 실패의 원자성·예약 실패 보상·다른 소유자 비침범 | A | E0/E3 | BU.FailuresAndRollback | 자동 범위 PASS |
| T04.04 가이드 값100→120→130→100, 기준5→6→5, max3 후10회 재적용 | B | E0/E3 | BU+SB.Buffs | 자동 범위 PASS |
| T04.05 Damage/Armor/Haste/Slow/AP 및 반올림 사례 각각20주기 | B | E0/E3 | BU.Scalars/Percentages 확장 | 자동 범위 PASS |
| T04.06 실제 애셋의 Buff 입력→StackMechanism→Entity 큐 연결 | C | E0/E3 | IN.StackCycles/SB가 일부 경로 검증 | 자동 범위 PASS |
| T04.07 Buff 표시와 이동·공격 체감 | D | H | H | 사용자 미실시: H2 |

## T05

**추가 과정/결과 프로필:** `T05.DamageMatrix`, `V2.AssetSmoke`.

| 조건 ID / 원 요구 | A~D | 환경 | 기존 메서드 근거 | V4 판정 및 잔여 |
|---|---|---|---|---|
| T05.01 단일 .8, 독립 .6, 하한 .15와 100% 입력에서도 하한 유지 | A | E0/E1/E3 | BU.DamageReduction / 실제 StatsContainer | 자동 범위 PASS |
| T05.02 Normal 피해100 기준 HP 감소100/80/60/15, Fixed100은 DR 우회 | A | E0/E1/E3 | BU.DamageReduction / Stats 적용 경로 | 자동 범위 PASS |
| T05.03 같은 Key 10%×2=.8, 독립10% 두 개=.81, cap·감소·소유자 제거·만료 | A | E0/E1/E3 | BU.DamageReduction/Percentages | 자동 범위 PASS |
| T05.04 DR 획득/해제20주기 .8→1 및 owned 기여0 | A | E0/E1/E3 | BU.DamageReduction의20회 loop | 자동 범위 PASS |
| T05.05 전체 지정 DR 행렬을 실제 Cast→DamageMechanism→수신정책→HP에 연결 | B | E0/E1/E3 | IN.NormalInputs, G2 실제 Damage 경로에 표 추가 | 자동 범위 PASS |
| T05.06 작은 피해의 정수화0과 DR 결함을 구별 | B | E0/E1/E3 | BU 피해 oracle 확장 | 자동 범위 PASS |
| T05.07 실제 DR Spec/Skill의 직렬화 연결 | C | E0/E1/E3 | E3 smoke를 T04/T10과 공유 | 자동 범위 PASS |
| T05.08 실제 HP 표시가 피해 전후 값과 일치 | D | H | 사람이 화면과 실제 Stats 값을 비교 | 사용자 미실시: H2 |

## T06

**추가 과정/결과 프로필:** `T06.CCOwnership20`, `V2.Projectile.Rooted`, `V2.Projectile.Suppressed`, `V2.Projectile.Stunned`, `V2.Projectile.Tumbled`, `V2.NaturalCC`.

| 조건 ID / 원 요구 | A~D | 환경 | 기존 메서드 근거 | V4 판정 및 잔여 |
|---|---|---|---|---|
| T06.01 네 CC의 CanMove/CanAttack 및 같은 Key 활성 기여1개 | A | E0/E1/E2 | CC.Transitions의256회 직접 갱신 / E0 | 자동 범위 PASS |
| T06.02 서로 다른 Key·종류의 독립 해제, 오래된 handle이 새 주기를 해제하지 않음 | A | E0/E1/E2 | CC.Ownership | 자동 범위 PASS |
| T06.03 갱신·만료·재진입·실패에서 기여 횟수와 상태 일관성 | A | E0/E1/E2 | CC.Failures/Reentrancy | 자동 범위 PASS |
| T06.04 각 종류20회 획득→갱신→부분 종료→전체 해제 | B | E0/E1/E2 | CC fixture 확장 | 자동 범위 PASS |
| T06.05 같은 시전자 Projectile10명중, 마지막부터180 Tick, 두 이름 시전자 독립 만료,20주기 | B | E0/E1/E2 | SB.ProjectileCC 실제 충돌 fixture 확장 | 자동 범위 PASS |
| T06.06 실제 이동/공격 정지·복귀 체감 | D | H | IN은 합성 이동으로 일부 보완 | 사용자 미실시: H2 |

## T07

**추가 과정/결과 프로필:** `T07.Trigger20`, `V2.AssetSmoke`, `V2.EnemySelfDamage10`.

| 조건 ID / 원 요구 | A~D | 환경 | 기존 메서드 근거 | V4 판정 및 잔여 |
|---|---|---|---|---|
| T07.01 임계값 미만 유지, 도달/초과1회 발동·전체 소비·이월 없음 | A | E0/E2/E3 | TR.AccumulateAndConsume | 자동 범위 PASS |
| T07.02 payload 확보 후 소비, 새 요청은 새 주기·새 payload | A | E0/E2/E3 | TR.AccumulateAndConsume/Reentry | 자동 범위 PASS |
| T07.03 직접 실행에 루트 Mana/CD/Pending 추가 없음 | A | E0/E2/E3 | CC.TriggerDirectContract, TR | 자동 범위 PASS |
| T07.04 threshold3의 +1,+1,+1/new+1/+3/+5를20주기 | B | E0/E2/E3 | TR 및 IN.StackCycles 확장 | 자동 범위 PASS |
| T07.05 실제 성공 애셋 Trigger→Dummy→Buff 경로 | C | E0/E2/E3 | SB의 실제 Projectile→Trigger 후속 일부 존재 | 자동 범위 PASS |
| T07.06 Enemy 임시 자기 피해10발동, payload3·Fixed HP-3씩 | C | E0/E2/E3 | 기존 Enemy Tick과 임시 Trigger의 실제 통합 | 자동 범위 PASS |

## T08

**추가 과정/결과 프로필:** `T08.TriggerRetry300`, `V4.TriggerRetryAsset` (`V02IntegrationChecks.TriggerRetryAsset`, `check_trigger_retry_asset`). 보완 증거와 최신 source hash는 `audit-results/v02-validation/v4-t08-20261204/selected-evidence.json`, `candidate-and-integrity.json`에 연결합니다.

| 조건 ID / 원 요구 | A~D | 환경 | 기존 메서드 근거 | V4 판정 및 잔여 |
|---|---|---|---|---|
| T08.01 준비 실패 후 수량/payload 유지, 조건만 고쳐도 Tick 자동 발동 없음 | A | E0 | TR.RetryAndExpiry | 자동 범위 PASS |
| T08.02 실제 증가0/상한 상태의 새 요청으로 재시도, 성공 시1회 소비 | A | E0 | TR.RetryAndExpiry | 자동 범위 PASS |
| T08.03 실패 상태 만료 후 payload 제거, 빈 상태0 요청은 미발동 | A | E0 | TR.RetryAndExpiry/AccumulateAndConsume | 자동 범위 PASS |
| T08.04 준비 예외는 유지, 소비 확정 후 실행 예외는 무복구·자동 재실행 없음, 재진입은 새 주기 | A | E0 | TR.Failures/Reentry, G34 | 자동 범위 PASS |
| T08.05 가이드의300Tick·실제0 요청 Skill과 실패 Definition 연결 | B | E0/E2/E3 | TR.TriggerGuideRetry + V02IntegrationChecks.TriggerRetryAsset | 자동 범위 PASS: 실제 +3/0 슬롯, 준비 실패 유지·설정 수정만으로 미발동·전체 소비1회·자연300Tick 만료 후0 미발동 |

## T09

**추가 과정/결과 프로필:** `T09.Variable120`, `T09.Receipts`, `V2.AssetSmoke`.

| 조건 ID / 원 요구 | A~D | 환경 | 기존 메서드 근거 | V4 판정 및 잔여 |
|---|---|---|---|---|
| T09.01 주기 충전·상한·소비 후 재충전의 기본 시간 계약 | A | E0/E1/E3 | TM / period2,max2 | 자동 범위 PASS |
| T09.02 max3/period120의 +1,+3,상한 대기,0 소비 후 재충전 Tick | B | E0/E1/E3 | TM 확장 | 자동 범위 PASS |
| T09.03 정확한 Key·캡처 수량 소비, 수락 후 분기 고정, 다른 Key 보존 | A | E0/E1/E3 | CM.SwitchCosts | 자동 범위 PASS |
| T09.04 Consume=false 보존, 중첩 후속의 새 누적량 재소비 금지, 루트 비용1회 | A | E0/E1/E3 | CM.SwitchCosts, IN.SwitchChain | 자동 범위 PASS |
| T09.05 Variable 없는 기본 분기, 비용 거부 시 미소비, 늦은 보상으로 종료 상태 부활 없음 | A | E0/E1/E3 | CM.SwitchCosts/FailureAndObservers, SL.Lifetime, G34 | 자동 범위 PASS |
| T09.06 모든 선택/기본 분기의 실행1회·동시 분기 없음·receipt 단계와 도메인 소비량 대응 | B | E0/E1/E3 | G34.SwitchProfiles + CM | 자동 범위 PASS |
| T09.07 실제 소비형/보존형/중첩 애셋의 연결과 후속 효과 | C | E0/E1/E3 | T11과 통합 | 자동 범위 PASS |

## T10

**추가 과정/결과 프로필:** `V2.AI.Allow`, `V2.AI.Deny`, `V2.AI.Disable`, `V2.AI.Destroy`.

| 조건 ID / 원 요구 | A~D | 환경 | 기존 메서드 근거 | V4 판정 및 잔여 |
|---|---|---|---|---|
| T10.01 AI 명시 대상 준비, 무효 대상 재탐색 금지, 확정 비용 유지·Pending 정리 | A | E0/E2 | CP.ExplicitAI, AI, IN.EnemyInput | 자동 범위 PASS |
| T10.02 관계·Self/Owner/Ally/Enemy 및 AllowEnemyDamage의 실제 정의 이름 정책 | A | E0/E2 | OC의 RelativeTargetPipelineChecks.PolicyChecks | 자동 범위 PASS |
| T10.03 두 후보를 둔 실제 AI: 선택 대상 비활성/파괴 별도, 허용 Variable 유/무, 실제 HP | C | E0/E2 | AI+IN+수신정책 fixture 결합 | 자동 범위 PASS |
| T10.04 실제 씬의 AI 목표/이동/공격 표시와 납득 가능한 반응 | D | H | AIPlayMode의 이동 assertion은 보완 근거 | 사용자 미실시: H3 |

## T11

**추가 과정/결과 프로필:** `V2.Chains.Hit`, `V2.Chains.Miss`, `V2.Chains.TargetDestroy`, `V2.Chains.CasterCC`, `V2.AssetSmoke`.

| 조건 ID / 원 요구 | A~D | 환경 | 기존 메서드 근거 | V4 판정 및 잔여 |
|---|---|---|---|---|
| T11.01 실제 Projectile 명중→onHit→Stack 큐→CC/Buff/Trigger 후속 | A | E1/E2/E3 | SB.ProjectileCC / E1 실제 충돌 | 자동 범위 PASS |
| T11.02 후속 Target/Origin/Exit 전파, 효과 수명·종료 분류·중복 방지 | A | E1/E2/E3 | CP.DetectAndChain, OC, TV, CL | 자동 범위 PASS |
| T11.03 다른 슬롯 Buff/Switch와 명중이 겹치는 구성, 대상 파괴·시전자 CC·미명중 조합 | C | E1/E2/E3 | SB+IN+TV 재사용 | 자동 범위 PASS |
| T11.04 직렬화된 Projectile→Stack, Trigger→Dummy→Buff, Variable→Switch→후속 | C | E1/E2/E3 | E3 smoke를 T04/T07/T09와 공유 | 자동 범위 PASS |
| T11.05 명중 위치·효과 표시·화면상 중복 및 실제 전투 흐름 | D | H | H | 사용자 미실시: H3 |

## T12

**추가 과정/결과 프로필:** `T12.Compound30`.

| 조건 ID / 원 요구 | A~D | 환경 | 기존 메서드 근거 | V4 판정 및 잔여 |
|---|---|---|---|---|
| T12.01 관측 OFF/ON/필터/실패에 따른 기존 도메인 결과 동등성 | A | E1 | G2/G34/G5 | 자동 범위 PASS (R1/R2 직접 OFF/ON 비교; G5 장시간은 hash 대조 재사용) |
| T12.02 Buff→CC갱신→대기 Cast 취소→Variable/Switch 소비→Trigger의30주기 | C | E1 | G5.Battle/Step를 출발점으로 전용 시나리오 | 자동 범위 PASS |
| T12.03 중간 사망·재생성, 타 Entity 효과 보존, 새 Cast 가능 | C | E1 | CL/SL 재사용 | 자동 범위 PASS (승인된 Driver 명시 Destroy; 자동 사망·파괴 제외) |
| T12.04 매 주기 및 마지막 drain 뒤 stats/DR/CC/Pending/Trigger/payload/큐/예약 복귀 | C | E1 | G5 snapshot와 직접 필드 assertion 확장 | 자동 범위 PASS |
| T12.05 동일 시작 조건의 HP/Mana·실행/소비 횟수 재현, 과정과 결과 독립 판정 | C | E1 | G2/G34 패턴 재사용 | 자동 범위 PASS |

## T13

**추가 과정/결과 프로필:** `V2.NaturalLifetime`, `T13.GameplaySession1`, `T13.GameplaySession2`, `T13.GameplaySession3`.

| 조건 ID / 원 요구 | A~D | 환경 | 기존 메서드 근거 | V4 판정 및 잔여 |
|---|---|---|---|---|
| T13.01 비활성 중 Stack 유지/큐, 재활성 Tick의 갱신 또는 만료 | A | E0/E2/E3 | SL.DisablePolicy, SB.Characteristics | 자동 범위 PASS |
| T13.02 파괴 시 owned 기여·payload·양쪽 큐·receipt·예약 정리, 늦은 보상/낡은 참조 무효 | A | E0/E2/E3 | SL.Lifetime / 실제 DestroyImmediate 후 Dispose | 자동 범위 PASS |
| T13.03 실제 프레임의 Destroy와 Pending/충돌/예약 경합, 다른 Entity 보존 | C | E0/E2/E3 | SL+CL+TV 수명 기반 | 자동 범위 PASS |
| T13.04 Trace의 새 세션 ID·registry·settings·정상 footer, Reload 조합 | A | E0/E2/E3 | G5 Reload 4조합×2회 기존 근거 | 자동 범위 PASS (R7 4조합×2, 게임3세션은 ON/ON 별도) |
| T13.05 Play 종료·재시작3회마다 T01/T05/T06/T07 대표 게임 사례 재실행 | C | E0/E2/E3 | G5 Reload driver + IN/BU/CC/TR | 자동 범위 PASS |
| T13.06 실제 출시용 씬10분 이상 자유 전투, 누락 참조·조작·표시·AI 이상 | D | H | H | 사용자 미실시: H4 |

## 집계와 사용 제한

{'PASS': 66, 'H_PENDING': 9, 'PARTIAL': 0}

T08.05는 승인된 추가 smoke로 로직과 실제 연결 모두 검증했습니다. 최초 부분 검증 이력은 V4 보고서와 이전 evidence에 보존합니다. 다른 조건의 미변경 코드/시험 근거는 영향 분석에 따라 재사용하며 최신 Python으로 다시 대조했습니다.
D 조건의 관측과 H4 최소10분 자유 전투는 유지합니다. 본 대조표의 자동 PASS는 해당 고정 후보 및 시험 설정에 한정합니다. 변경된 Spec/씬/소스는 영향 범위를 재검사해야 합니다. 자동 사망·파괴 정책은 별도 미검증이며 T12의 명시 파괴와 합치지 않습니다.
