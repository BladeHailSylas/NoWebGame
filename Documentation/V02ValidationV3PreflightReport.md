# V3 사전 검사 — 치명 피해 이후 Enemy 수명 계약 불일치

작성일: 2026-12-03. **사전 불일치 재현 기록. 이후 사용자 정책 결정에 따라 V3 진행을 재개했습니다.**

사용자 결정: 치명 피해·사망 상태·Pending 취소를 확인한 뒤 시험 Driver의 명시적 Destroy를 허용합니다. 자동 사망→파괴는 별도 미검증 항목으로 유지합니다. 아래 자연 파괴 FAIL은 최초 계획 가정의 진단이며, 승인된 새 T12의 요구사항으로 적용하지 않습니다.

## 발견 내용

`V02ValidationImplementationPlan.md` §6.3은 10·20주기에서 치명 피해를 받은 DummyEnemy가 자연 파괴되고, 기존 소유 상태 정리를 확인한 뒤 새 세대를 생성하는 경로를 요구합니다. 현재 Enemy는 치명 피해 후 사망 상태와 Pending 취소까지 처리하지만 자동 비활성화·Destroy가 연결되어 있지 않습니다.

이는 우선 **승인된 시험 계획의 사전 조건과 구현의 불일치**입니다. 사망 시 자동 파괴가 게임의 확정 정책인지 결정하지 않은 상태에서 새 프로덕션 결함 또는 수정 방식을 단정하지 않습니다. 현재 동작을 시험 성공으로 간주하거나 검사 코드에서 몰래 Destroy하여 요구사항을 충족했다고 표시하지 않았습니다.

## 실제 재현

신규 `Assets/ExitLab/Editor/V03DeathPreflight.cs`는 V2의 사본 전용 World fixture를 재사용합니다. Unity 6000.3.10f1 검증 사본 `audit-results/v1c`의 실제 PlayMode, 자연 Start/TickerRunner에서 실행했습니다. 원본 Editor·씬·애셋·설정은 변경하지 않았습니다.

1. HP1000/Mana100/기본 공격100의 실제 Enemy를 생성합니다. AI·재생은 없습니다.
2. 유한 DamageBoost10%/duration600을 적용하고 Mana10·delay120의 Pending을 정상 수락시킵니다. 공격110/Mana90/Pending=true를 확인합니다.
3. 실제 `EnemyEntity.TakeDamage → InteractionFilter → StatsBridge → StatsContainer` 경로로 자기 자신에게 Fixed1000 피해를 전달합니다. DamageData의 Value는100%로 지정합니다.
4. HP0/IsDead=true/Pending=false/Mana90을 확인하고 **시험용 파괴 호출 없이** 자연30Tick을 기다립니다.
5. 관측 JSON과 `ScenarioSnapshot(checkpoint=AfterLethalBeforeCleanup)`을 기록한 뒤, 그 이후에만 시험 객체를 정리합니다.

| 관측 항목 | 실제 값 |
|---|---|
| 치명 피해 Tick / 관측 Tick | 4 / 34 |
| Enemy 존재 / 활성 | true / true |
| HP / IsDead | 0 / true |
| Pending / Mana | false / 90 |
| 공격 / Stack 상태 / 예약 | 110 / 1 / 1 |

30Tick 내 자연 파괴라는 사전 assertion은 FAIL입니다. 사망 상태·즉시 Pending 취소·비환급 assertion은 통과했습니다. 유한 Buff가 아직 기간 내인 살아 있는 GameObject에 남은 사실만으로 메모리 누수를 단정하지 않습니다. 현재 상태에서는 계획이 기대한 `OnDestroy` 정리 경계에 도달하지 못한다는 뜻입니다.

최종 실행 근거는 작업 폴더의 `audit-results/v02-validation/v3-20261203/death-final/`에 있습니다. `death-observation.json`, `v1/V3.DeathPreflight-*.json`, 해당 JSON의 `traceFile`, `unity.log`, `exit.txt`를 함께 확인합니다. 종료 코드1은 이 사전 조건 실패이며 컴파일 오류와 구별합니다. 앞선 참조 누락 시행과 marker 보완 전 시행도 별도 디렉터리에 보존했습니다.

## 코드 근거

- `StatsContainer.cs`의 치명 피해 분기: Health=0, IsDead=true, DamageApplied 관측 후 `Died?.Invoke()`.
- `StatsBridge.cs` 생성자: Died 구독은 `Attacker.CancelPending("CasterDead")`입니다. 현재 소스에서 다른 Died 구독은 찾지 못했습니다.
- `EnemyEntity.cs`의 `Die()`: GameObject 비활성화만 구현되어 있으며 위 Died 경로에서 호출되지 않습니다. 이 메서드를 연결하더라도 Destroy까지 자동으로 생기지는 않습니다.
- `EnemyEntity.OnDestroy()`: Attacker/StackManager Dispose를 수행합니다. V2에서는 **명시적 Object.Destroy** 후 이 정리를 검증했습니다. 그 성공은 치명 피해가 자동으로 Destroy를 일으킨다는 증거가 아닙니다.

관측 이후 시험 정리의 disabled/destroyed 기록은 사망 성공으로 세지 않습니다. 정상 Trace footer 역시 게임 수명 요구사항 성공을 의미하지 않습니다.

## 발견 당시 진행 상태와 선택지 — 이후2안 승인

V2의16개 PASS 근거를 확인하고 V3 시작 소스 해시를 고정했습니다. 이번에는 위 사전 검사와 재현 근거만 추가했습니다. T12 용량 pilot·연속30주기·Drain, T13 실제3회 Play 재진입은 아직 실행하지 않았고 완료로 집계하지 않습니다. V4·Git 커밋·push·Version Bump도 수행하지 않았습니다.

발견 당시 제시한 선택지는 다음과 같으며, 이후 사용자가2안을 승인했습니다.

1. **사망 처리 정책 및 수정 범위를 먼저 검토:** Enemy가 사망 시 비활성 상태로 남는지, 파괴되는지, 재사용/부활 대상인지 결정하고 별도 승인된 게임 변경 후 V3를 재개합니다. 원 계획의 자연 파괴 요구를 유지하려면 이 방향이 필요합니다.
2. **시험 수명과 자동 사망 경로를 분리:** 치명 피해/사망 상태/취소를 확인한 뒤 시험 Driver가 명시적 Destroy를 요청하도록 시험 계획을 변경합니다. 실제 OnDestroy 정리와 세대 교체는 검증하되 자동 사망→파괴는 별도 미검증·정책 항목으로 남깁니다. 이는 기존 요구와 다르므로 사용자 승인 없이 채택하지 않습니다.

두 방향 모두 Buff·CC·Trigger·Pending 소유 정리 및 T12 연속30주기·Drain 요구를 생략할 수 없습니다. 이번 V3 승인은 프로덕션 사망 동작 변경까지 포함하지 않으므로 현재는 게임 코드를 수정하지 않았습니다.
