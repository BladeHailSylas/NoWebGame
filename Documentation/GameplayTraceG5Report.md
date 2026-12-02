# Gameplay Trace G5 완료 보고서

작성일: 2026-11-27. 승인된 G5의 snapshot·사용 안내·통합 회귀·재시작·통제 부하 검증을 완료했습니다. **사용자 최종 전투 플레이와 v0.2 릴리스 판정은 아직 별도입니다.** Git·push·Version Bump는 수행하지 않았습니다.

## 사용자 변경 보존

작업 시작 시 전체 소스·애셋·설정·문서의 해시를 보존했습니다. 말씀하신 PGBattlefield 변경을 기존 사용자 시험 구성으로 취급했습니다. G3+G4 시작 기준에서 기존 구현 변경 목록을 제외하고 추가 확인된 애셋 차이는 `Assets/PlayGroundAssets/Scenes/PGBattlefield.unity`였습니다. G3+G4의 이미 수정된 파일까지 과거 최종 해시와 완전히 재대조했다고 주장하지 않습니다.

이번 G5에서는 PGBattlefield 및 PlayGroundAssets 전체, Packages, ProjectSettings, TickerRunner, 기존 meta를 변경하지 않았습니다. 사용자 점검표의 기존 내용·체크·관측 기록은 바이트 그대로 보존하고 추가 증거표만 뒤에 붙였습니다. 원본 Unity는 실행하지 않았습니다.

## 구현 범위

- GameplayTraceSettings에 `Snapshot Targets`를 추가했습니다. 기존 씬의 기본값은 빈 배열이며 자동 배치하지 않습니다. 시작/관측/종료 scenario 메뉴에서 선택 Entity의 실제 현재 상태를 읽습니다.
- entity/Stats/CC, 슬롯별 Pending·CD, Stack 수량·payload·raw/public·예약·기여, 큐·소비 중 상태를 같은 snapshotId로 연결합니다. Player/Enemy의 기존 Context를 읽는 내부 진단 접근점만 추가했습니다.
- 미지원 Entity/미초기화 모듈은 Known 필드로 구분합니다. 최대 32 Target, Entity당 64 Stack을 초과하면 생략 표시를 남깁니다. `complete`는 capture 순회 종료이며 증거 완전성이나 게임 정리를 의미하지 않습니다.
- Scenario는 기존 IsEnabled 정책처럼 category/actor 필터와 독립적인 명시 관측입니다. `CanObserve`도 같은 정책을 따르도록 정렬했습니다. 필터 구간의 과정 기록까지 완전하다고 판단하지 않습니다.
- `GameplayTrace.Producer` Profiler marker를 추가했습니다. Observe의 DTO 캡처·encoding·enqueue를 측정하고 중첩 관측을 중복 합산하지 않습니다. 꺼진 경로는 marker를 시작하지 않습니다.
- 최종 가이드·점검표에 T01~T13 증거 연결과 과정/결과 각각의 부합·불일치·판정 불가를 추가했습니다. 자동 판정 엔진이나 전용 뷰어는 구현하지 않았습니다.

Snapshot은 명시적 marker에서만 읽으며 매 프레임 Entity를 순회하지 않습니다. 게임 Tick, 난수, 대상 선택, 예약, 자원 확정/보상 및 예외 계약을 변경하지 않습니다. `sharedSchedulerReservations`는 소유 Entity만의 예약 수가 아니라 공유 Scheduler 전체 수입니다. collector/effect 전수 수명 목록을 새로 보장하지 않습니다.

## 자동 검증 결과

Unity 6000.3.10f1의 기존 검증 사본에서 실행했습니다. 원본 씬을 대신 플레이하거나 사용자의 수동 항목을 PASS로 갱신하지 않았습니다.

| 검사 | 통과 |
|---|---:|
| G5 10분 부하·snapshot 기본 비교 | 9 |
| G5 snapshot 정상·미지원·상한·OFF | 15 |
| G5 실제 Reload/Play/설정 수명 조합 | 96 |
| G5 양수 피해·메모리·관측 상태 잔류 | 26 |
| G3+G4 상태·소비 기록 회귀 | 121 |
| G2 Cast 기록 | 62 |
| G1 recorder·Everything·실패 경계 | 80 |
| Namespace | 229 |
| Cast 및 관련 EditMode | 874 |
| Cast lifecycle PlayMode | 68 |
| Stack 전이/Buff/Trigger/수명 + 기준 검사 | 313 + 24 |
| Travel | 96 |
| 실제 입력 경로 위임 검사 | 30 |

G5 합계 146건은 반복 조건의 assertion을 포함하며 서로 다른 146개 기능을 뜻하지 않습니다. OFF/ON/필터/출력 실패/큐 초과의 기존 도메인 결과 비교도 재실행했습니다. 정상 JSONL 21개, 116,088개 레코드를 별도 Python reader로 파싱하여 순번, 시작/종료, 잘림 없음, footer incomplete=false를 확인했습니다. 의도적 truncation·fault·overflow 시험 파일은 이 정상 표본에서 제외했습니다.

Reload 검사는 Domain Reload ON/OFF × Scene Reload ON/OFF 네 조합마다 2회, 총 8회 실제 Play 진입/종료를 수행했습니다. 세션 ID 재발급, registry 사용/명시 해제, 설정의 Inspector 경로·health, scene 내 설정 객체 교체, disable/enable, 정상 footer를 확인했습니다. 검증 사본의 Editor 설정은 검사 전 값으로 복원했습니다.

초기 검증 harness에서 TraceOptions 이름 충돌과 필수 Logger 누락이 발견되어 harness를 수정한 뒤 재검증했습니다. 최종 모든 실행은 exit 0입니다. 기존 검증 사본의 Visual Scripting package 경로 경고와 예외 주입 로그는 실제 검사 실패와 구분했습니다. 별도 게임 로직 결함을 Trace 작업에 섞어 수정하지 않았습니다.

## 5 Entity · 10분 측정

환경: Intel Core i5-8500 3.00GHz, 6 logical processors, Windows 11 build 26300, Unity 6000.3.10f1 Editor batch/nographics. 5개의 검증 Entity가 실제 Context·Attacker·Collector·StackManager·StatsBridge·ActBridge를 사용합니다. 공통 clock을 60 Tick/s 목표로 진행하고 120 Tick마다 Entity별 위상을 달리하여 Cast, Buff, CC, Trigger 누적, Variable 소비/회복을 반복했습니다.

**실제 PGBattlefield의 AI·입력 장치·렌더링·물리 전투 성능 측정은 아닙니다.** 장시간 부하는 낮은 피해 계수 1%로 정수화 후 HP 변화가 0인 경로를 사용했습니다. 실제 HP 감소의 의미적 동등성은 별도 계수 100% · 36,000 Tick OFF/ON 검사로 보완했고 통과했습니다. Trigger는 직접 실행 경계를 포함하지만 이 fixture의 모든 Trigger가 실제 HP 피해까지 성공했다고 일반화하지 않습니다.

| 측정 | 결과 |
|---|---:|
| 시간 / Tick / 관측 frame | 600.021초 / 36,000 / 35,951 |
| 평균 관측 frame rate | 약 59.92 fps |
| Observe producer p95 | 0.6534 ms/frame |
| 전체 시험 작업 p95 | 0.7709 ms/frame |
| frame interval p95 | 16.964 ms |
| 60fps 비교 예산 | 0.8333 ms (frame budget의 5%) |
| 실제 파일 레코드 | 104,147 |
| 파일 크기 | 230,902,264 bytes, 약 220.21 MiB |
| drop/encoding/IO/identity 오류 | 모두 0 |
| 최종 상태 | Closed, incomplete=false, queuedRecords/Bytes=0 |

OFF와 ON의 최종 HP·Mana·피해 수신 횟수·CC 허용 상태·DR·Variable 수량·예약 수·Tick signature가 일치했습니다. 종료 직전 일부 Buff·periodic 상태와 마지막 Pending은 의도된 활성 상태입니다. 이를 잔류 결함으로 세지 않고 snapshot 뒤 명시적 Dispose를 수행했습니다.

생산 시간 기준은 이 통제 부하에서 통과했습니다. Profiler marker는 사전 scalar 캡처·직접 marker·health·worker IO를 모두 포괄하지 않으므로 전체 시험 작업 시간과 함께 해석합니다. 파일 쓰기는 worker가 담당하며 게임 경로에 동기 디스크 쓰기/flush를 추가하지 않았습니다. 종료 대기는 기존 상한 정책을 유지합니다.

### 메모리와 한도 해석

Unity Profiler의 `GC Allocated In Frame` p95는 684,106 bytes였고, 측정 프로세스의 Gen0 GC는 172회였습니다. 이 값에는 Editor·게임·검사·worker 비용이 함께 포함되며 순수 Trace 할당량이라고 해석하지 않습니다. `GC.GetAllocatedBytesForCurrentThread` 기반 별도 p95는 0으로 나와 무할당의 증거로 사용하지 않았습니다.

장시간 측정의 Mono 사용량은 시작 GC 직후 648,847,360 bytes, 종료 직전 721,948,672 bytes였습니다. 두 시점의 GC 조건이 다르므로 이 차이를 그대로 누수라고 판단하지 않았습니다. 별도 보완 검사에서 동일 5 Entity를 양수 피해 조건으로 OFF/ON 각각 36,000 Tick 실행하고 매 3,600 Tick마다 queue를 비운 뒤 강제 GC 후 관리 메모리를 관측했습니다. 이 검사는 실제 encoding/queue를 사용하되 파일 IO를 Null sink로 대체한 **격리된 메모리 검사**입니다. 프로덕션에 강제 GC나 Null sink를 넣지 않았습니다.

- OFF: 첫 표본 648,224,768 → 마지막 648,196,096 bytes.
- ON: 첫 표본 648,228,864 → 마지막 648,204,288 bytes.
- 관측용 Stack state registry: OFF 0개, ON은 매 표본 활성 상태와 같은 9개. 종료된 수명의 누적 보유는 관측되지 않았습니다.
- 이 표본에서 지속 증가 추세가 없었지만 모든 workload·Native/OS 메모리 누수의 일반적 부재를 입증하는 것은 아닙니다.

기존 상한은 유지했습니다. 이번 파일은 256 MiB 상한의 약 86%를 사용했고, 세션 identity 최대 번호는 8,032로 보수적인 8,192개 상한에 가깝습니다. 이 registry는 GC 회수량을 추측하여 상한을 자동 해제하지 않습니다. 더 길거나 밀도 높은 시험의 무손실은 보장하지 않습니다. **시험 항목별 세션을 분리**하고 health를 확인하십시오. 상한 초과는 게임 실패가 아니라 기록 불완전으로 표시되며 조용한 샘플링으로 숨기지 않습니다.

## 사용자 최종 플레이 준비

1. 원본 Unity에서 이번 코드의 import·컴파일을 완료합니다.
2. 기존 PGBattlefield의 GameplayTraceSettings에서 Snapshot Targets에 원하는 5개 Entity를 지정합니다. 씬의 기존 사용자 구성을 자동 변경하지 않았으므로 이 지정은 사용자 작업입니다.
3. 새 Play부터 Everything, actorFilter 비움으로 기록하고 시험별 testId/runId와 시작·종료 marker를 사용합니다.
4. [최종 가이드](V02FinalPlaytestGuide.md), [점검표](V02PlaytestChecklist.md), [Trace 사용 안내](GameplayTraceUsage.md)에 따라 과정·결과를 별도로 판정합니다. 손실·미상·생략이 있으면 판정 불가로 남깁니다.

플레이 종료 footer만으로 모든 게임 효과의 종료를 판단하지 마십시오. 만료·비활성·소유자 제거는 Play 중 명시적으로 유발하여 기록합니다. 최종 사용자 전투 플레이, 실제 화면/조작감, 개발 빌드·다른 플랫폼은 이번 자동 검증 범위 밖입니다.

## 파일·증거

기존 소스 10개 수정, 새 C# 5개 및 meta 추가입니다. 새 파일은 snapshot/Profiler 도구 2개와 검증 코드 3개입니다. 기존 소스의 BOM·줄바꿈을 보존했습니다. 기존 파일 삭제·이동·meta 변경 없음, GUID 596개 중 중복 없음, 최종 원본 C#/meta와 검증 사본 일치를 확인했습니다.

증거는 `audit-results/gameplay-trace-g5/`의 `source-baseline.json`, `source-delta.json`, `load-metrics.json`, `load-progress.json`, `memory-samples.jsonl`, `*-results.txt`, `independent-json-check.json`, `regression-results/` 및 실행 로그에 있습니다. 기존 단계의 공유 검사 결과는 이번 증거로 별도 보존한 뒤 원래 이력으로 복원했습니다.

G5를 완료하고 대기합니다. 다음 작업은 사용자 최종 플레이 결과 검토이며, 커밋·push·Version Bump는 별도 요청/승인 대상입니다.
