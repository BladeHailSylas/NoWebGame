# Gain M5 장시간 검사와 Unity Profiler 사용법

Unity 6000.3.10f1 기준. [자동 검사 코드](../../Assets/ExitLab/Editor/GainM5Checks.cs)는 실제 Play Mode의 Player와 전투 시계를 사용한다. **스크립트 PASS는 반복 동작의 판정이다. M5는 성능과 잔여 참조를 검토한 뒤 기록한다.**

## 1. 검증 사본 준비

1. 원본 프로젝트 루트에서 PowerShell로 아래 명령을 실행한다. 사용자 변경이 남아 있는 기존 사본과 구분된 출력 루트를 쓴다. 이 명령은 기존 회귀 검사와 동기화를 실행한다. 22분 검사는 별도 메뉴에서 시작한다.

   ~~~powershell
   .\Tools\Validation\Run-GainStage6.ps1 -Extended -OutputRoot "$HOME\GainM5Manual"
   ~~~

2. 종료 후 콘솔의 Project 경로를 Unity Hub에서 연다. Editor 버전을 확인하고 컴파일 오류가 없을 때 진행한다. 검증 마커를 원본에 추가하지 않는다.
3. Edit Mode에서 저장된 Battlefield만 열고 **ExitLab → Stats → Create Player Check Scene**을 선택한다. 새 StatsPlayerCheck 씬에서 활성 Player와 TickerRunner 각 1개, 활성 EnemyEntity 0개, HP·MP 100, 재생 0, 보정 Buff 없음을 확인한다. Stats Debug Overlay 컴포넌트와 Gameplay Trace 기록은 끄고 씬을 저장한다.
4. Play 진입 후 초기화가 끝나면 **ExitLab → Gain → M5 → Quick check**를 실행한다. 짧은 모드도 40세트를 실행하되 준비·휴지 시간을 단축한다. Console에 `[M5] PASS actions=160`이 나오면 Play를 종료한다. Quick은 장시간 검사로 집계하지 않는다.

## 2. Profiler를 열고 본검사 실행

1. **Window → Analysis → Profiler**를 연다. 상단 대상 선택에서 **Play Mode**를 선택한다. Editor 자체를 측정하는 설정과 섞지 않는다. Profiler Modules에서 CPU Usage와 Memory를 표시한다. Deep Profile과 할당 Call Stacks는 끈다. 실행 중 창 크기, Game 뷰 해상도와 포커스 조건을 유지한다.
2. 다시 Play에 진입한다. 초기 오류가 없음을 확인한 뒤 Console을 정리한다. Profiler의 Record를 켜고 **ExitLab → Gain → M5 → Run 22 minutes**를 한 번 누른다. 시작 로그의 출력 경로와 시각을 기록한다. 캐릭터 입력, 다른 검사 메뉴, 스크립트 수정, Editor 일시정지를 피한다.
3. 2분 준비 뒤 baseline, 이후 5분마다 rest가 남는다. 각 구간 4분 20초 지점부터 10세트가 실행된다. 한 조작마다 N의 즉시값과 N+1 결과를 검사하고 다음 조작까지 약 0.2초를 둔다. 마지막 조작 뒤 최소 30초를 쉰다. 느린 환경에서는 22분을 넘을 수 있다.
4. Profiler의 프레임 이력은 유한하다. 22분 전체가 보존된다고 가정하지 않는다. 아래 시점에 짧게 Record를 켜고 끄며 각 구간의 화면 또는 Save로 저장한 데이터를 별도로 보존한다. **Profiler Record 중지와 Unity Play 일시정지를 구분한다.** Play를 멈추지 않는다. 저장 작업이 전투를 방해한다면 측정 회차를 분리한다.

| 검사 시작 후 | 권장 관찰 |
|---|---|
| 1:50~2:00 | 준비 종료 직전 유휴 상태 |
| 6:20, 11:20, 16:20, 21:20 부근 | 각 10세트 실행 중 CPU와 할당 |
| 7:00, 12:00, 17:00, 22:00 직전 | 마지막 유휴 프레임과 CSV의 rest 1~4 대조 |

CSV 쓰기와 Console 출력 자체가 할당을 만든다. 표본 로그가 찍힌 프레임보다 그 직전의 안정된 프레임들을 우선 비교한다. 작업 구간과 유휴 구간을 같은 기준으로 비교하지 않는다.

## 3. 결과 파일 읽기

검증 프로젝트 루트의 `M5Results`에 UTC 시각으로 시작하는 `-full.csv`와 동명 `.txt`가 생성된다. 검사 완료 후 두 파일을 사본 밖에 보관한다.

- 정상 본검사의 CSV는 baseline 1행과 rest 4행이다. actions는 0 → 40 → 80 → 120 → 160이다. 모든 표본에서 HP 100, shield와 ss 및 pending 0, 활성 Player와 TickerRunner 각 1개를 요구한다. 활성 수는 해당 시점의 검사 통과값이며 비활성 객체와 관리 객체의 생존 수를 의미하지 않는다.
- 한 세트의 (HP, Shield)는 (100,0) → 피해 (80,0) → 회복 (100,0) → 보호막 (100,20) → 피해 (100,0)이다. SS는 계속 0이다. 정상 Gain 접수 직후 대기 1건, 다음 Tick에 0건이다.
- monoUsedBytes와 monoHeapBytes는 관리 메모리 사용량과 힙 크기의 표본이다. MiB 환산은 1,048,576으로 나눈다. meanFrameMs와 maxFrameMs는 준비 또는 휴지 중 Editor 업데이트가 관찰한 프레임의 참고치다. 전체 프레임의 정밀 CPU 시간, GC Alloc 또는 Gain 전용 메모리로 해석하지 않는다.
- PASS는 전체 동작 완료, FAIL은 수치·대기열·장면 조건 위반 또는 실행 중 오류다. 최초 오류의 Console 스택을 보존한다. INCOMPLETE는 Stop 메뉴, Play 종료, 리로드, 일시정지 또는 시계 정지 등이다. 결과 txt가 없거나 필수 표본이 빠져도 미완료다. 중단 후에는 새 Play에서 다시 시작한다.

## 4. CPU와 메모리 판독

1. **CPU Usage** 차트에서 평소 프레임과 피크 프레임을 각각 클릭한다. Timeline에서 Main Thread의 PlayerLoop를 펼쳐 긴 구간과 GC 관련 구간을 확인한다. Hierarchy로 바꿔 Time ms와 GC Alloc 열을 정렬한다. 동일 구간에서 여러 프레임의 평소 값과 최대값을 적는다. GC Alloc은 해당 프레임의 할당량이며 살아 있는 객체의 총량과 다르다.
2. 일반 캡처에 Gain 메서드 이름이 나타나지 않을 수 있다. 반복 할당의 원인이 불명확하면 별도의 Quick 회차에서 Call Stacks의 GC.Alloc을 켜고 새로 기록한다. 할당 샘플의 호출 경로에서 게임 코드, M5Run, Debug.Log, Editor 및 Stats UI를 구분한다. 이 회차의 시간은 기준값에 합산하지 않는다.
3. **Memory** 모듈에서 같은 유휴 구간의 GC Used Memory, GC Reserved Memory 및 전체 사용량을 기록한다. 증가 후 회수되는 패턴과 회수 후에도 계속 높아지는 최저점을 구분한다. 예약량만 증가하거나 단발성 피크가 있다는 이유로 누수를 확정하지 않는다. 강제 GC 없이 먼저 관찰한다.
4. UI 비용이 의심되면 별도 회차에서 Stats Debug Overlay만 켜고 동일 조건으로 비교한다. 측정 중 발생한 오류와 Profiler 저장 등 외부 요인을 기록한다.

## 5. Play 재진입과 참조 추적

1. 본검사와 별도 회차에서 진행한다. **Window → Package Manager**의 Unity Registry에서 Memory Profiler 설치 여부를 확인한다. 없으면 검증 사본에만 호환 버전을 설치한다. 패키지 변경 시 재컴파일이 끝난 뒤 기준 스냅샷부터 새로 찍는다. 패키지와 Editor 버전, Enter Play Mode의 Domain Reload·Scene Reload 설정을 남긴다.
2. **Window → Analysis → Memory Profiler**에서 대상이 현재 Editor인지 확인한다. StatsPlayerCheck에서 Quick 완료 후 30초 유휴 상태로 두고 Capture로 A를 찍는다. 캡처 중 일시적 정지와 할당이 발생할 수 있어 장시간 측정 중에는 찍지 않는다.
3. Play 종료 → 동일 씬 재진입 → 초기값 확인 → Quick → 30초 유휴 → 캡처를 세 번 반복하여 B·C·D를 만든다. 각 회차의 txt와 CSV를 남긴다. 매번 현재 Player와 TickerRunner는 각 하나이고 최초 대기열은 0이어야 한다.
4. Compare에서 A와 D를 비교하고 B·C로 추세를 확인한다. Unity Objects에서 PlayerEntity와 TickerRunner, 관리 객체 보기에서 Ticker, GainBatchProcessor, StatsContainer, GainFollowUp, M5Run을 검색한다. 현재 세션 객체와 이전 세션 객체를 구별한다. 이전 객체가 늘면 해당 인스턴스를 선택하고 References의 **Referenced By** 방향으로 정적 필드, 이벤트 구독자, 예약 콜백, 컬렉션 등 보유 경로를 추적한다. 패키지 버전에 따라 보기 이름이 다를 수 있다.
5. Editor 선택 기록이나 검사 도구가 붙잡은 객체와 전투 시스템의 참조를 구분한다. 재현 시 스냅샷 쌍과 보유 경로를 보관한다. 스냅샷에는 메모리 내용이 포함될 수 있으므로 외부 공유 전에 검토한다.

## 6. 수동 판정

| 표본 | 경과 초·프레임 | GC Alloc B/프레임 | GC 사용/예약 MiB | 프레임 ms 평소/최대 | 오류·증빙 |
|---|---|---|---|---|---|
| baseline | | | | | |
| rest 1 | | | | | |
| rest 2 | | | | | |
| rest 3 | | | | | |
| rest 4 | | | | | |

- PASS 후보는 본검사 정상 완료, 반복 후 원상 복귀, 비교 가능한 구간에서 지속적 성능 악화가 없고 재진입 후 이전 월드 참조가 누적되지 않는 경우다.
- 중복 지급·지연·잔여 대기 또는 게임 코드가 이전 월드를 계속 보유하는 현상을 재현하면 실패 근거를 남긴다. 검사 환경 오류나 불충분한 참조 자료는 미판정으로 둔다.
- [수동 검증 기록지](Gain-Stage6-Manual.md)에 장치, 실행 경로, 결과 파일, Profiler 자료, A~D 비교와 판단 근거를 기록한다.

Unity 공식 참고 문서는 [Profiler 창](https://docs.unity3d.com/6000.3/Documentation/Manual/ProfilerWindow.html), [CPU Usage](https://docs.unity3d.com/6000.3/Documentation/Manual/ProfilerCPU.html), [Memory](https://docs.unity3d.com/6000.3/Documentation/Manual/ProfilerMemory.html), [Memory Profiler 패키지](https://docs.unity3d.com/Packages/com.unity.memoryprofiler@1.1/manual/index.html)다.
