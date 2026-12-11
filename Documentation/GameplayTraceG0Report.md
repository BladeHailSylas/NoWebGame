# Gameplay Trace G0 완료 보고서

작성일: 2026-11-25. **G0 계약 확정과 사본 실험을 완료했습니다.** 작업 흐름은 G0 → G1 → G2 → G3+G4 → G5입니다. 이번에는 G1 recorder 및 원본 게임 hook을 구현하지 않았습니다. 커밋·push·Version Bump도 수행하지 않았습니다.

## 확정 산출물

- [G0 구현 기준](GameplayTraceG0Contract.md): 세션·파일·한도·실패·encoding·ID/시계·Stack 진단 context 및 단계별 변경 경로
- [이벤트 카탈로그](GameplayTraceEventCatalog.csv): 54개 eventName, category, producer, 필수 추가 필드, 관련 T01~T13
- [상위 설계](GameplayTraceDesign.md): 승인 상태와 G3+G4 통합 흐름 갱신

권장 정책은 사용자 승인에 따라 채택했습니다. 초기 수치 예산은 큐8,192건/8MiB, 레코드16KiB, 파일256MiB, flush 목표1초입니다. G1 구현의 실제 한도·실패 검사와 G5 게임 부하 검증을 거쳐야 하며, 이번 microbenchmark만으로 성능 완료를 판정하지 않습니다.

## 원본과 검증 사본

설계 조사 이후 `Assets/PlayGroundAssets/ObjectInstances/PGTestSpec1.asset`의 변경을 발견했습니다. 현재 파일을 사용자 변경으로 보존하고 이번 기준에 포함했습니다. 이전 검증 사본과 달랐던 해당 Spec/meta, PGBattlefield 씬, Physics2D 설정은 원본 내용으로 맞췄습니다. 사본의 이전 회귀가 생성한 NestedExitContract 복제본2개와 meta는 사본 밖으로 격리했습니다.

원본 Assets/Packages/ProjectSettings 1,083개 파일을 백업·해시 기준으로 확보하고 종료 시 동일함을 확인했습니다. 원본 C#180개는 검증 사본과 일치하며 원본 meta578개의 GUID도 사본 import 후 일치했습니다. 원본 Unity는 실행하지 않았습니다. 사본 전용 G0TraceProbe와 로그는 저장소 상위 audit-results 아래에만 추가했습니다.

## 직렬화 실험과 선택

첫 JsonUtility 왕복 시험에서 일반 DR 값은 정확했지만 double.Epsilon의 FromJson 결과가 원 비트값과 달라 실패했습니다. 이를 출력 오류라고 단정하지 않고, 실제 JSON을 독립 PowerShell JSON 파서로 다시 읽었습니다.

독립 reader에서는 JsonUtility가 출력한9개 값(0,0.15,0.8,0.36,0.405,1/3,2^53,double.Epsilon,double.MaxValue)이 모두 원 double의 비트값과 일치했습니다. 비교용 invariant G17 writer도 같은9개를 보존했습니다. 따라서 문제는 확인한 극소수의 Unity 역직렬화 경로이며, 파일 출력 정밀도 결함으로 보고하지 않습니다.

최소안은 **고정 DTO를 JsonUtility.ToJson으로 기록하고 독립 reader로 검증**하는 것입니다. 불필요한 새 범용 serializer나 외부 패키지는 추가하지 않습니다. 비교용 writer는 실험 자료로만 보관합니다. 비유한 값은 valid=false 및 이유로 표시하고 JSON 숫자에는0 placeholder를 사용합니다. 실제 G1에는 invalidReason을 포함해야 합니다. G0 helper는 invalid flag/숫자 유효성만 시험했습니다.

## 검증 결과

| 검사 | 결과 및 한계 |
|---|---|
| G0 helper | 40 PASS; 최종 Unity 종료0 |
| ID/Tick | long.MaxValue 문자열 보존, unknown/0 구분, 같은 Tick의 다른 clock ID 구분 |
| 문자열 | 한글·emoji·따옴표·역슬래시·개행/제어문자 왕복, 한 레코드 한 물리 줄 |
| 숫자 | 독립 reader에서 native9/비교writer9 모두 정확; 비유한 값 valid=false |
| 세션/IO | 두 세션씩 비교/최종 실행으로4개 파일. 각4행, session 분리·seq1~4·header/footer, UTF-8 BOM 없음, CreateNew 덮어쓰기 거부 |
| worker | 메인 thread1과 다른 worker에서 파일 쓰기, Unity 객체/API는 worker에 전달하지 않음 |
| IO 실패 | 디렉터리를 파일 경로로 사용하는 실패를 관측·격리. 실제 디스크 고갈/ACL/worker stall/큐 포화 검사는 G1에 남음 |
| 중단 파일 | 완전한3개 JSON 행과 손상된 마지막1개를 독립 reader에서 구분 |
| 시계 비간섭 | helper가 실제 게임 Ticker를 교체하거나 진행시키지 않음 |
| 기존 EditMode | 874 PASS |
| namespace/Editor 도구 | 229 PASS |

기존 회귀는 비교 실험 실행에서 수행했고 종료0입니다. 마지막 선택된 encoder의 세션 재검증은 helper40개만 실행했으며 기존 회귀를 불필요하게 반복하지 않았습니다. PlayMode 회귀는 원본 게임 코드가 바뀌지 않아 이번에 재실행하지 않았습니다. 실제 Domain Reload ON/OFF·scene/Play lifecycle hook 검증은 G1/G5의 recorder 구현을 대상으로 해야 합니다. G0의 세션 파일 실험을 그 시험의 완료로 대신하지 않습니다.

## 비용 관측

선택된 JsonUtility의 작은 고정 DTO(직렬화254 UTF-8 bytes)를 워밍업 후5,000회 encoding했습니다. 이번 Windows Unity 사본 실행에서 중앙값4.4μs, p95 6.1μs, 최대924.4μs였습니다. 샘플은 실제 모든 payload, 큐/identity 조회, 다중 Entity 부하, 디스크 처리 및 frame 누적 비용을 포함하지 않습니다. 이 숫자를 이벤트당 고정 비용이나 성능 합격으로 사용하지 않습니다.

런타임 allocation counter는 문자열 생성이 존재하는데도0을 반환했습니다. 해당 측정은 유효하지 않으며 **무할당이라는 뜻이 아닙니다.** G1/G5에서 Unity Profiler로 allocation/frame·GC·생산자 누적 시간·writer backlog를 측정합니다. G0 helper의 Task 완료 대기는 실험 결과를 기다리기 위한 것이며 실제 producer 설계에 복사하지 않습니다.

## G3+G4 통합 판단

통합 단위를 채택합니다. Stack 요청·상태 생애를 추가할 때 Variable의0 상태·소비 증표·Trigger 소비 후 새 주기를 함께 정의해야 ID가 일관됩니다. 개별 구현 대비 중간 diff는 커지므로 내부 순서는 요청 context→Buff/CC→Variable/receipt→Trigger로 두고 각 부분의 회귀를 수행합니다. 최종적으로 전체 Stack313+기준24, Cast/입력/Travel과 off/on/fault 비교가 필요합니다.

새 ITracedStackReceiver/TraceRequestContext 후보는 기존 IStackable을 유지하는 보조 경로입니다. Key 동등성, StackMetadata payload, 게임 Tick/예약 및 Trigger의 직접 실행 계약을 바꾸지 않는 조건으로 후속 구현합니다.

## 근거와 다음 단계

근거는 `audit-results/gameplay-trace-g0/`에 있습니다. source-baseline/baseline, changes-since-design, copy-before-differences/validation-extra-files/quarantine, probe-jsonutility-initial 로그(예상하지 못한 왕복 실패), comparison-probe 로그(40+874+229 성공), 최종 probe 로그(40 성공), external-numeric-validation, external-reader-results, encoder-benchmark/benchmark-interpretation, final-verification, regression-results를 구분하여 보관했습니다.

다음은 **G1 독립 recorder 구현**입니다. G0만으로 아직 플레이에서 Gameplay Trace 파일이 자동 생성되지는 않습니다. G0는 원본 소스·애셋을 바꾸지 않았으므로 이번 작업 때문에 원본 Unity import를 새로 수행할 필요는 없습니다. 단계 완료 상태로 대기합니다.
