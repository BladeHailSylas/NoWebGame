# V3 연속 전투·Play 재진입 검증 보고서

작성일: 2026-12-03. 승인 범위: V3 및 제한적 B 실행 계약.

## 완료 결과

**사용자가 승인한 명시적 파괴 정책을 적용하여 V3를 완료했습니다.** T12의 동일 실행30주기·302Tick Drain과 T13의 실제 Play 진입·종료3회가 도메인/과정 모두 PASS입니다. 본시험 assertion은 T12 2,171개, T13 24×3=72개입니다. 용량 pilot248개와 관련 회귀 근거는 별도로 집계합니다.

자동 사망→비활성화/파괴는 **미검증·후속 정책 항목**으로 유지합니다. V3 성공을 자동 사망·파괴 성공으로 확대하지 않습니다. V4, H1~H4, 릴리스 승인 및 Version Bump는 완료 처리하지 않았습니다. 커밋·push·배포는 하지 않았습니다.

## 승인 중 확정한 사망 정책

사전 검사에서 실제 Enemy는 치명 피해 후 HP0/IsDead=true와 Pending 취소·비환급을 처리하지만 자동 Destroy는 하지 않음을 확인했습니다. 사용자께서 **시험 Driver의 명시적 파괴를 허용하고 자동 사망·파괴는 별도 미검증으로 남기는 방향**을 선택하셨습니다.

이에 T12의 10·20주기는 `실제 치명 피해 → 사망·취소 확인 → Driver가 Object.Destroy 요청 → 자연 OnDestroy 정리 → 새 Enemy 생성`으로 실행합니다. 파괴 전에 Dispose/Clear로 상태를 지우지 않으며, 다른 네 Entity와 시계·세션은 유지합니다. 이 결정이 기존 계획서 §6.3의 자동 파괴 가정을 대체하는 국소 보완입니다. 프로덕션 사망 코드를 변경하지 않았습니다.

최초 불일치와 진단은 [V3 사전 검사 보고서](V02ValidationV3PreflightReport.md)에 남겼습니다. `death-final`의 exit1은 **최초 자연 파괴 가정에 대한 예상 진단 FAIL**이며, 새 T12의 실패 또는 숨겨진 PASS가 아닙니다. 치명 피해 Tick4→관측 Tick34까지 활성 Enemy/Buff1/예약1을 관측했고, 관측 marker 이후의 정리 Destroy는 사망 동작으로 세지 않았습니다.

## 실제 환경과 구현 범위

Windows / Unity6000.3.10f1 / Python3.9. 원본 Editor를 열지 않고 작업 폴더의 `audit-results/v1c` 검증 사본에서 실행했습니다. 증거 루트는 `audit-results/v02-validation/v3-20261203`입니다. 원본 기존 씬·애셋·프로젝트 설정, 사용자 점검표, TickerRunner 및 미커밋 V1/V2 작업을 보존했습니다.

| 파일 | 변경 목적 |
|---|---|
| `Assets/ExitLab/Editor/V02CombatCycleChecks.cs` 및 meta | T12 전용 E1 통합 시나리오, pilot/본시험, 독립 ledger, 실제 파괴 완료 대기 |
| `Assets/ExitLab/Editor/V02SessionChecks.cs` 및 meta | T13 복제 씬 준비·실제3회 Play 전환·세션별 대표 계약·결과 전달 |
| `Assets/ExitLab/Editor/V03DeathPreflight.cs` 및 meta | 최초 사망 수명 가정의 독립 재현. 일반 성공 검사의 일부가 아닌 진단 진입점 |
| `Assets/ExitLab/Editor/V02IntegrationChecks.cs` | 기존 테스트 전용 World를 internal로 노출하여 재사용. 게임 동작 변경 없음 |
| `Tools/Validation/v02_trace_checks.py` | 시험별 T12/T13 과정 assertion. scope가 중간 Snapshot을 허용하되 시작/종료 경계는 정확히1쌍 요구 |
| `Tools/Validation/test_v03_trace_checks.py` | 성공 증거 복사본에 대한 V3 음성9개 |

범용 Runner·MenuItem·새 테스트 프레임워크·Trace 실행 제어 계층을 만들지 않았습니다. Python은 Unity와 독립 실행합니다. 신규 영구 시험 씬은 **사본 내부** `Assets/PlayGroundAssets/ReleaseValidation/V3Sessions-<id>.unity`에만 생성했고 원본 PGBattlefield를 덮어쓰지 않았습니다.

## T12 — 연속30주기 및 허용 상태

`V02CombatCycleChecks.ThirtyCycles`는 실제 PlayerEntity1개와 EnemyEntity4개, 기존 Ticker/Collector/StackManager/Stats/Mechanism/Projectile을 사용합니다. Awake/Start 후 TickerRunner를 일시 정지하고 같은 시계에 명시적 Tick·Physics2D.Simulate를 적용하는 **E1**입니다. 자연 물리의 증거는 V2와 구분합니다. 중간 Reset/새 씬/세션 분할은 없습니다.

각600Tick 주기에서 다음을 검증합니다.

- DamageBoost +1,+1→공격120, DR20%→잔여배율.8. 실제 CC Projectile4명중(시전자A Rooted2, B Rooted1, A Suppressed1), 동일 Key 기여1 및 독립 해제.
- Mana10·delay120·CD180의 Pending을 Suppressed로 취소하고 환급/늦은 실행이 없음을 확인합니다.
- 별도 Mana10 Switch는 Variable3을 소비합니다. 새+1 이후 지연된 중첩 Switch는 기존 receipt를 재사용하여 효과1회이며 새 수량을 재소비하지 않습니다. 재충전+120/+240Tick의 직전/정확한 경계를 확인합니다.
- Trigger +1/+1/+1은 payload3을 확보하여 상태 전체를 소비하고 실제 Fixed 자기 피해3을 적용합니다. 이어 Player의 실제 피해 수신 경로 Normal100은 활성 DR로80 피해를 줍니다.
- 주기500·종료599·전체30주기 직후·Drain 후에 기대 HP/Mana, 수량·기여·예약·큐·Pending·receipt·CD를 대조합니다. 매 주기 HP-83/Mana-20이며 10·20주기의 별도 사망 준비 Mana10은 새 세대와 분리합니다.
- 10·20주기는 살아 있는 Buff/Rooted/Trigger payload2/유료 Pending을 먼저 만든 뒤 치명 피해와 승인된 명시적 Destroy를 수행합니다. 파괴된 owner의 raw/public Variable, 상태·payload·큐·receipt가 비었음을 새 세대 생성 전에 확인합니다.

주기 시작은 Tick3, 마지막 주기 직후는18003, Drain 완료는18305입니다. 최종 세대3의 HP9170/Mana800/충전Variable3, 상태2(충전 Variable와 AllowEnemyDamage), 전역 예약0입니다. Trigger30회·Fixed피해90·Normal피해2400, 유료 root62회(일반취소30/Switch30/사망준비2), Switch receipt 결제30회가 과정에서도 확인되었습니다. 네 Projectile씩 총120명중입니다.

허용 상태는 구체적으로 다음과 같습니다.

| 소유자 | 허용 상태 | 종료/Drain oracle |
|---|---|---|
| Player | `P.Permanent` 비주기·duration65535·수량2·예약0 | HP10000/Mana1000, 동일 수량 유지 |
| DummyAlly | `A.Recharge` +120/+240에1→2→3, 상한 후예약0 | 수량3, HP10000/Mana1000 |
| DummyAlly | 별도10% Buff1, 처음 적용+300까지 예약1 | 그 이후 공격100·기여0·예약0 |
| 생존 DummyEnemy | `AllowEnemyDamage`1, `D.SwitchCharge`3 | 두 상태만 유지, 유한 효과/Pending/payload/receipt/큐0 |
| CasterEnemy1/2 | 시험 외 상태 없음 | HP10000/Mana1000, Stack0 |
| 파괴된 DummyEnemy | 없음 | 상태·raw/public·payload·큐·receipt0, 이후 StackChanged 없음 |

CD 사전은 만료 슬롯을 삭제하지 않고 `default DelayId`로 남기는 기존 구현입니다. 따라서 사전 Count0을 잘못 요구하지 않고 모든 값의 비활성 및 Scheduler 예약0을 확인합니다. 이 표현을 프로덕션 코드에서 변경하지 않았습니다.

## Trace 용량 사전 gate

본시험 전에 `Pilot`로 일반2주기와 명시 파괴·재생성1주기, 초기화·Drain/정리 오버헤드를 따로 측정했습니다. 일반 구간의 더 큰 값으로 `초기 + 28×일반상한 + 2×파괴구간 + Drain/정리`를 계산했습니다.

| 항목 | 예상30주기 | 25% 여유 포함 | 기본 한도 |
|---|---:|---:|---:|
| 파일 bytes | 20,656,573 | 25,820,716 | 268,435,456 |
| Identity 누적 증가 상한 | 711 | 888 | 8,192 |
| 레코드 | 8,658 | 비교용 | 파일/큐 한도로 관리 |

pilot의 Tick 후 표본에서 관측한 최대 queue는4,352bytes/2records입니다. 이는 샘플링 최대값이며 모든 순간의 절대 최대라고 주장하지 않습니다. 손실·identity overflow·불완전 footer도 별도로 검사했습니다. 기본 한도·필수 Category·actor 범위는 바꾸지 않았습니다.

실제30주기 파일은 **19,753,769bytes / 8,228records**, 정상 footer이며 손실 없이 예상량 이내였습니다. `capacity-review.json`, `runtime-capacity.json`, 원본 JSONL을 연결했습니다. T12 본시험 진입점은 사전 검토 후 준비하는 `capacity-approved.json`을 요구합니다. 자동 사본 생성/Batch launcher는 제공하지 않습니다.

## T13 — 자연 초기화와 실제3회 재진입

실제 Reload 설정은 `enterPlayModeOptionsEnabled=False`, `enterPlayModeOptions=None`이며 Domain/Scene Reload를 모두 유지했습니다. 다른 조합은 이번 범위가 아닙니다.

PGBattlefield 복제본의 원래 다섯 Entity 타입·Spec 참조를 확인하고, 매 세션 런타임 Spec 복제본을 독립 HP1000/Mana100 기준으로 초기화했습니다. 실제 Awake/OnEnable/Start를 호출하도록 활성화하며, private 초기화 메서드나 게임 static Reset은 호출하지 않았습니다. AI·재생·임시 Trigger는 통제하여 시험 외 요청을 막았습니다.

각 세션에서 다음을 다시 수행했습니다.

1. 활성 시계1, 다섯 Entity의 독립 Spec 초기값, 기본 AllowEnemyDamage1 외 이전 Stack/Pending/CC/payload 없음.
2. 합성 Keyboard의 Shift/Space release를 실제 Player InputAction에 전달하여 유료 Skill1 실행1·Mana90 및 빈 Skill2 거부·추가비용0 확인. V1의 Batch 입력 focus/manual 설정을 해당 구간에만 사용하고 finally에서 원복.
3. 실제 Normal100→HP920의 DR20% 및 만료·배율1 복귀.
4. Rooted 같은 Key 갱신, 다른 Key 독립 만료·모두 해제.
5. Trigger3 소비·실행1, 새+1은 새 state 수명으로 누적.
6. 종료 직전에 유한 DR Buff/Rooted/미발동 Trigger1/payload1/유료 Pending을 남기고 snapshot. 게임 상태를 미리 정리하지 않고 실제 ExitPlaymode.
7. EnteredEditMode에서 Trace footer·새 sessionId·증거 완료를 확인하고 다음 Play로 진입. runtime Definition 정리는 게임 Play 종료 뒤에만 수행.

세 sessionId는 서로 다르며 각 세션 domain/Trace 모두 PASS입니다. 현재 Trace Editor lifecycle은 ExitingPlayMode에서 recorder를 닫으므로 이후 모든 OnDestroy 사건이 파일에 남는다고 주장하지 않습니다. 이전 상태가 다음 세션에 이월되지 않는지는 **다음 자연 초기 상태의 독립 domain assertion**으로 함께 검증합니다.

## 실행 증거와 회귀

| 디렉터리 | 결과 | 의미 |
|---|---|---|
| `pilot-r6` | exit0, domain/process PASS | 용량 사전 실행248 assertion |
| `compound-r2` | exit0, domain/process PASS | 연속30주기·Drain 2,171 assertion |
| `sessions-r5` | exit0, 세 세션 domain/process PASS | 실제 입력 콜백 포함24×3 assertion |
| `regression-v2-r2` | exit0, 15조건 domain/process PASS | V2 E1/E2 전체3,220 assertion 재실행 |
| `regression-lifetime-r2` | exit0, domain/process PASS | 기존 Play 수명68 및 V1 cancellation evidence67 assertion |
| `death-final` | 예상 exit1 | 최초 자동 파괴 가정 진단. 승인된 명시적 파괴 gate에서 제외 |

`selected-evidence.json`은 최종 선택한21개 domain/process 결과를 연결합니다. V2 E3 smoke와 변경 없는 기존 검사 전수는 V2 근거를 유지하며 최신 재실행으로 잘못 표시하지 않습니다. V4에서 최신 후보 전체 근거를 다시 통합합니다.

`final-integrity.json`에서 V3 시작 이후 기존 파일 변경은 테스트 World 접근 범위와 Python 검사기뿐이며, 프로덕션·기존 애셋·설정은 동일함을 확인했습니다. 실행 사본의 네 관련 테스트 소스도 원본 작업물과 일치합니다. `evidence-manifest.json`에 선택한 결과·JSONL·로그의 SHA256을 보존했습니다.

기존 reader15개, V2 reader9개, V3 reader9개의 음성 검사를 수행합니다. clock 교체,600Tick 순서 위반, 잘못된 HP·비용·Trigger 소비, CC 갱신 중 제한 증가, 중복 경계, 불완전 footer를 정상 결과로 통과시키지 않도록 검사합니다. 과정과 결과는 별도로 판정하며 독립 FAIL은 로그 부족으로 낮추지 않습니다.

실행 중 수정한 것은 시험 코드의 참조/이름 충돌, HashSet Count 읽기, Trigger 적용자 지정, 기존 CD의 default 값 해석, marker의 명시 clock, Batch 합성 입력 focus입니다. 실패 시행도 보존하고 최종 PASS 근거와 분리했습니다. 시험 기대값을 실패 결과에 맞춰 HP·주기·소비 횟수로 보정하지 않았습니다.

## 제한적 B 및 남은 사항

V1 결과 DTO와 V2 World를 재사용했습니다. 시나리오/fixture는 Editor 종료를 하지 않고 전용 Batch callback만 종료를 담당합니다. 결과·정리·출력 오류를 별도로 유지하며, 정상 종료와 Timeout/미완료를 구분합니다. T13은 최소 진행 번호/증거 경로·DTO·runtime Definition 정리 ID만 SessionState에 보관합니다. 일반 개발 Editor의 완전 복구나 범용 취소 UI는 보장하지 않고 사본 Guard를 유지합니다.

B 순수 추가 작업량은 기존 **전체7h 추정/8h 상한**을 유지합니다. V2/V3 연결·검증 합계2.5h라는 인력 환산 추정이며 실측 인시가 아닙니다. 실제 시나리오·용량 측정·반복 실행·JSONL assertion 비용은 기본 자동화 비용으로 분리합니다.

추가로 확인한 관측 주의점: Attacker의 snapshot `cooldown`은 현재 사전 키 존재 여부를 기록하므로 default DelayId가 남은 만료 슬롯도 true로 보일 수 있습니다. 실제 실행 제한의 oracle로 이 boolean만 사용하지 않았습니다. 직접 DelayId·예약·실제 재사용과 함께 판정했고, 프로덕션 Trace 수정은 범위 확대 없이 후속 항목으로 남깁니다.

남은 작업은 V4의 최신 후보 회귀·가이드/점검표 연계, H1~H4 사용자 관측, 자동 사망·파괴 정책 및 최종 릴리스 승인입니다. 이번 작업에서 기존 가이드/사용자 체크 내용을 바꾸거나 릴리스 기준을 임의로 완화하지 않았습니다. **V4는 별도 승인 전까지 시작하지 않습니다.**
