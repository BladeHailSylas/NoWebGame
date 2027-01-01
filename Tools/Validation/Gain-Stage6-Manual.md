# Gain 6단계 수동 검증 기록지

**2027-01-01 최종 판정은 M1~M5 총 7개 행 PASS다.** 아래 절차는 재현 기준이며 실제 실행 조건과 근거는 결과표에 구분했다. Gain 6단계와 전체 구현·검증을 완료했다.

## 준비와 안전한 종료

1. [6단계 실행 안내](Gain-Stage6.md)에 따라 별도 출력 루트로 `.\Tools\Validation\Run-GainStage6.ps1 -Extended -OutputRoot "$HOME\Gain6Manual"`을 실행한다. 종료 후 콘솔의 **Project** 경로를 Unity Hub에 추가하고 Unity 6000.3.10f1로 연다. Output은 결과 디렉터리다. 원본에는 검증 마커를 만들지 않는다.
2. 검증 사본의 Edit Mode에서 `Assets/Scenes/Battlefield.unity`만 열고 미저장 변경이 없는 상태에서 **ExitLab → Stats → Create Player Check Scene**을 선택한다. 새로 열린 StatsPlayerCheck 씬에서 Player 전용 StatsPlayerSpec의 HP·MP 100, 재생 0과 EnemyEntity 비활성화를 확인한다. 메뉴는 활성 Player와 TickerRunner 각 하나, 활성 카메라 및 AllowHealthGain·AllowManaGain·AllowAllyBenefit 각 한 개를 확인한다. 보정 Buff가 있다면 사본에서 제거한다. M3용 스킬 변경도 이 사본에서만 한다.
3. Console의 Collapse를 끄고 Game 뷰와 Console을 함께 녹화한다. Play 후 **ExitLab → Gain** 메뉴가 작동해야 한다. 메뉴의 20은 내부 자원 단위다. 로그의 before, received, next를 요청 번호별로 대조한다. S는 Shield, SS는 SpecialShield다. 각 조작 뒤 next 로그를 기다린다. 화면 프레임과 전투 Tick을 같은 단위로 취급하지 않는다.
4. 각 M 항목은 별도의 Play로 시작한다. 관련 없는 전투, 초기 오류, 유실된 입력이나 로그가 있으면 원인을 적고 미판정으로 남긴다. 검증 후 Play를 종료하고 Editor를 닫는다. 수동 변경 사본을 자동 회귀에 재사용하려면 해당 출력 루트에 -Clean을 지정해 새 사본을 만든다. 필요한 자료는 Results에 별도로 보관한다.

## Game 뷰의 Stats 표시

- Play 후 좌측 상단에서 Tick, HP와 MP의 현재량/상한, S와 SS, 생존 상태를 읽는다. 가장 최근 LateUpdate에서 읽은 현재값이다. 여러 Tick이 한 화면에 합쳐지면 접수 시점은 로그에서 확인한다. 1280×720과 1920×1080에서 숫자가 겹치지 않는지 확인하고, 표시를 관찰하지 못한 행은 미판정으로 둔다.
- 여러 대상을 보려면 Play 종료 후 다시 Battlefield 원본을 검증 사본에서 열고 **ExitLab → Stats → Create Battle View Scene**을 선택한다. StatsBattleView는 Player와 EnemyEntity 5개를 등록하며 기존 전투 배치와 능력치를 유지한다. 이 씬에는 아래의 HP 100 기준을 적용하지 않는다. 두 메뉴 모두 실행할 때마다 고유한 경로에 새 사본을 만든다.
- **Stats Debug Overlay → Targets**에서 대상과 순서를 바꿀 수 있다. Missing은 참조 소실, Inactive는 비활성, Waiting은 초기화 대기, N/A는 미지원이다. Dead는 사망한 객체가 활성 상태로 남아 있을 때 표시된다. 이전 수치가 남는지 확인한다.
- 컴포넌트 체크를 해제하면 표시를 끌 수 있다. M5는 끈 상태를 기준으로 측정하고 켠 상태의 비용을 별도 기록한다. M1·M2의 표시 판정은 이 검사용 UI에 한정한다.

## M1. 실제 입력과 회복 화면

1. Game 뷰를 클릭하고 WASD 또는 방향키로 움직인다. 좌클릭을 눌렀다가 놓아 평상시의 공격 동작을 기록한다.
2. **ExitLab → Damage → Player hit 20**을 한 번 실행한다. HP가 100에서 80으로 바뀐 뒤 **ExitLab → Gain → Health 20**을 한 번 실행한다.
3. 다시 이동과 공격을 반복한다. HP 표시가 있다면 최소 다섯 프레임 이상 녹화해 수치와 표시가 수렴하는지 확인한다.
4. 만피에서 Health 20을 한 번 더 실행한다.

기대 결과는 HP 80 → 접수 80 → 다음 Tick 100이다. 만피 요청은 queued=True이고 다음 Tick도 100이다. 이동·공격 입력이 사라지거나 중복되지 않아야 한다. HP 표시 자체가 없으면 수치와 입력만 판정하고 표시 항목은 미판정으로 남긴다.

## M2. 보호막 적용 순서와 소진 표시

1. HP 100, S 0, SS 0에서 **Gain → Shield 20 and hit 20**을 선택한다. 하나의 메뉴 호출이 같은 Tick에 보호막과 피해를 접수한다.
2. 다음 Tick에 HP 80, S 20, SS 0을 확인한다. **Gain → SpecialShield 20**으로 SS 20을 만든다.
3. **Damage → Player hit 20**을 세 번 실행한다. 매번 다음 Tick의 로그를 확인하고 나서 다음 조작을 한다.

기대값은 순서대로 (HP, S, SS) = (80,20,0), (80,0,0), (60,0,0)이다. 보호막 표시가 있다면 차감 순서와 잔상이 남는지 확인한다. 해당 표시가 없을 때는 수치만 판정한다.

## M3. 키보드 시전과 Mana

1. 테스트용 SkillData를 복제해 Player의 Skill1에 연결한다. ManaCost 30, TowardsSelf, Self 허용, 지연과 재사용 대기 0으로 설정한다. 루트에 GainMechanism을 지정하고 Shield 1, 빈 onSuccess를 사용한다.
2. Play 직후 Game 뷰에서 왼쪽 Shift를 한 번 눌렀다가 놓는다. 시전이 완료된 뒤 **Gain → Mana 20**을 선택한다.
3. 다음 Tick을 기다려 Mana 20을 다시 실행한다. 동일 키를 한 번 더 눌렀다가 놓고 이전과 같은 방식으로 수치를 기록한다.

첫 Mana 요청 로그의 before는 MP 70, S 1이다. 접수 직후 MP 70, 다음 Tick 90이다. 두 번째 요청 후 100에서 멈춘다. 재시전 후에는 MP 70, S 2가 된다. 키 설정이 다른 환경에서는 현재 Input Actions의 Player/Skill1 바인딩을 기록한다.

## M4. 사망 직후와 세션 재시작

1. 원래 준비 상태에서 Shield 20을 지급한다. **Damage → Player lethal**을 실행해 사망을 확인한다.
2. 객체가 남아 있으면 Health 20을 실행한다. 이동·공격·스킬 입력을 각각 시도한다. 객체가 이미 제거되었다면 메뉴 호출을 생략하고 파괴 프레임을 기록한다.
3. Play를 종료하고 같은 씬에서 다시 시작한다. M2의 첫 조작으로 초기 상태와 첫 결과를 확인한다. 총 3회 반복한다.

사망한 대상은 Gain으로 부활하지 않으며 새 행동을 시작하지 않는다. 객체가 남은 경우 사망 거부를 확인한다. 파괴된 경우 직접 거부 확인은 미판정이다. 매 재시작의 before는 HP 100, MP 100, S 0, SS 0이며 다음 Tick은 HP 80, S 20이다. 이전 회차의 예약, 중복 실행, Ticker 중복 오류가 없어야 한다. 초기 AllowEnemyDamage 공개 전의 적 피해 거부는 합의된 허용 동작이다.

## M5. 장시간 성능과 잔여 참조

**PASS.** [M5 실행 및 Profiler 사용법](Gain-M5-Profiler.md)에 따라 반복 동작은 스크립트로 확인하고 Play 재진입과 메모리 비교는 별도 Quick 회차에서 수행했다. 아래는 재현 절차다.

1. 별도 Play에서 Profiler의 CPU Usage와 Memory를 켜고 Deep Profile은 끈다. 2분 준비 후 Console을 정리하고 동일한 정지 장면에서 초기 사용량을 기록한다.
2. 20분 동안 5분 간격으로 같은 작업을 반복한다. Player hit 20 → Health 20 → Shield 20 → Player hit 20을 한 묶음으로 10회 수행한다. 각 조작은 다음 Tick 이후 진행한다. 마지막에 HP 100과 보호막 0을 확인한다.
3. 각 구간 종료 후 30초간 입력을 멈춘 상태에서 GC Alloc, 관리 힙 사용량, 프레임 시간, 오류 개수 및 살아 있는 Player·Ticker 수를 기록한다. 로그 버퍼와 Profiler 자체 사용량을 구분한다. 가능하면 Memory Profiler 스냅샷의 참조 경로를 비교한다.
4. Play 종료와 재진입을 3회 반복한다. 같은 장면으로 돌아온 뒤 이전 캐릭터, 후속 명령, Gain 대기 항목의 참조가 남는지 확인한다.

반복마다 같은 자원 상태로 복귀하고 중복 지급이나 누적 지연이 없어야 한다. 이전 월드의 객체가 계속 늘면 참조 경로와 스냅샷을 보관한다. 단순한 예약 메모리 증가만으로 누수를 확정하지 않는다. 수집 자료가 부족하면 장기 메모리 판정은 보류한다.

## 결과표

날짜, Unity 버전, 장치, Project와 Output 경로, 실행 조건 및 영상 파일명을 함께 기록한다. 실패는 재현 순서와 최초 오류를 포함한다.

| 항목 | 판정 | 실제값·관찰 | 증빙 경로 |
|---|---|---|---|
| M1 입력·회복 | PASS | 실제 입력과 회복 정상 | Trace 시작 전 사용자 확인 |
| M1 HP 표시 | PASS | 회복 시 HP 표시 정상 | Trace 시작 전 사용자 화면 확인 |
| M2 보호막 수치 | PASS | 피해 9,680으로 SS 20 → 0, S 271,840 → 262,180, HP 128,000 유지 | 사용자 확인 및 GainTest seq 8411 |
| M2 보호막 표시 | PASS | 보호막 표시와 소진 정상 | Trace 시작 전 사용자 화면 확인 |
| M3 키 시전·Mana | PASS | Shift로 DashMechanism 시전 및 Mana 소모 후 AllyCasterHeal로 회복. Mana 48건 중 실제 증가 16건, 상한에서 정상 0 증가 32건 | 입력·소모는 사용자 확인, 회복은 GainTest의 Mana 결과 |
| M4 사망·재시작 | PASS | 사망 후 Gain으로 부활하지 않음을 3회 이상 확인. Player 사망 후 Health 20은 Dead, 공격 2회는 CasterDead로 거부 | 사용자 확인, GainTest seq 10346·10361·10374·10382 및 Gain.Restart·Gain.Sessions |
| M5 시간·메모리 | PASS | 22분 40세트 정상 복귀, Play 재진입 3회 후 핵심 관리 객체 4종 Unchanged | 아래 M5 실행 원장과 Memory Profiler 비교 |

### 증빙과 판정 범위

- Unity 6000.3.10f1, 2027-01-01 08:54:22 UTC 시작. 원본은 로컬 `%USERPROFILE%/AppData/LocalLow/DefaultCompany/NoWebGame/GameplayTraces/20270101T085422024Z_c716b2e77b8e439ea3b2143f5301f21e.jsonl`이다. SHA-256은 `7EF74153E4632307D744ABCD30608EF76F0C89A20F53BCBC310686C1F9244C1E`이다.
- M1·M2는 사용자 직접 관찰 후 Trace를 켜고 다시 전투한 기록이다. 후속 로그는 화면 증빙을 대신하지 않는다. 유일한 Health 요청은 사망 후 거부 사례다.
- M3은 비용 지불과 회복을 서로 다른 Mechanism이 수행했다. 예시의 ManaCost 30·Shield 1 조합은 재현하지 않았다. Shield 성공 후 Mana로 이어진 48건 모두 각 자원의 접수 다음 Tick에 확정됐다.
- M4는 [6단계 Extended](Gain-Stage6.md) 실행 `20261231-054421-Gain6-1g5b1_na`의 월드 3회 재생성과 Trace OFF·ON 각 30개 시계의 처리·폐기로 보완했다. 실제 Play 재진입 3회는 M5의 Quick 검사에서 별도로 확인했다.

### M5 실행 원장과 최종 판정

Unity 6000.3.10f1 Editor 검증 사본은 `%USERPROFILE%/GainM5Manual/Unity-09c00cb52468/Projects/afa4851b5203`이다. 아래 파일명은 이 경로를 기준으로 한다.

- 본검사 증빙은 `M5Results/20270101-103017-9351477-full.csv`와 동명 txt다. 1,320.06초 동안 준비 2분과 5분씩 4구간을 수행했다. 종료 기록은 `PASS actions=160 sentTick=62862 tick=64415`다.
- 앞선 10:25:14 UTC 실행은 INCOMPLETE, 10:27:59 UTC 실행은 중복 시작으로 FAIL이었다. 모두 actions=0이므로 최종 실행 통계에서 제외했다.
- 40세트에서 피해 → 회복 → 보호막 → 피해의 접수 직후와 다음 Tick을 대조했다. 다섯 표본 모두 HP 100, S·SS·대기 Gain 0, 활성 Player·TickerRunner 각 1개였다.

| 표본 | 누적 조작 | 관리 사용량 MiB | 관리 힙 MiB | 관측 평균 ms | 최대 ms |
|---|---:|---:|---:|---:|---:|
| 준비 종료 | 0 | 799.84 | 859.17 | 5.999 | 5772.170 |
| 5분 | 40 | 822.36 | 907.17 | 5.552 | 66.921 |
| 10분 | 80 | 780.23 | 971.17 | 5.352 | 337.183 |
| 15분 | 120 | 872.84 | 971.17 | 5.316 | 77.333 |
| 20분 | 160 | 860.85 | 971.17 | 5.300 | 87.653 |

관리 사용량은 처음보다 61.01 MiB 높았으나 구간별로 오르내렸고 힙 크기는 10분 이후 일정했다. 프레임 통계는 준비 및 각 세트 묶음 종료 후 휴지 구간에서 수집했다. 반복 후 평균이 지속적으로 악화되지 않았다. 준비 중 5,772.170 ms와 두 번째 휴지 구간 337.183 ms 피크의 원인은 확인되지 않았다. 작업 중 개별 Gain의 CPU 비용이나 GC Alloc을 이 수치로 추정하지 않는다.

### Memory Profiler 재진입 비교

별도 Play 4회에서 각 Quick 검사 160동작이 PASS였다. `M5Results`의 Quick 파일 시각은 UTC이며 `MemoryCaptures/NoWebGame_2027-01-01_HH-MM-SS.snap`의 시각은 현지 기준이다.

| 회차 | Quick 파일 시각 | 스냅샷 시각 | Resident |
|---|---|---|---:|
| 최초 B | 12:12:35 | 21:13:23 | 3.38 GB |
| 재진입 1 | 12:13:57 | 21:14:45 | 3.38 GB |
| 재진입 2 | 12:15:13 | 21:16:00 | 3.37 GB |
| 재진입 3, 최종 A | 12:16:21 | 21:17:10 | 3.38 GB |

사용자가 제공한 Summary에서 최초 B → 최종 A 순으로 읽었다. 전체 할당은 4.46 → 4.45 GB, Resident는 표시 정밀도 기준 1.5 MB 감소했다. Managed 전체는 4.3 MB 감소했으나 그중 Objects는 47.4 → 52.5 MB로 5.1 MB 증가했다. 이 증가분의 원인은 특정되지 않았다. 본검사 CSV와 스냅샷은 서로 다른 회차와 지표다.

사용자가 All Of Memory에서 직접 검색한 GainBatchProcessor, StatsContainer, StatsBridge, Ticker는 모두 Unchanged였다. 비교한 네 타입에서 세션마다 누적되는 징후가 없었다. 개별 인스턴스의 동일성이나 모든 참조의 해제까지 입증하는 결과는 아니다.

**M5 PASS.** 위 Editor 시나리오에서 기능 이상, 지속적인 성능 악화 또는 Gain 핵심 객체 누적을 의심할 근거가 확인되지 않았다. 목표 하드웨어의 대규모 전투 성능과 모든 메모리 누수의 부재는 판정 범위 밖이다.
