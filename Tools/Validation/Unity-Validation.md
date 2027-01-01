# Unity 격리 검사 실행기

## 반복 실행과 부하 비교

Windows PowerShell에서 저장소 루트로 이동한다. Git, Python 3.10 이상, ProjectVersion.txt에 지정된 Unity와 라이선스가 필요하다. 검사 도중에는 입력 파일을 편집하거나 격리 사본을 직접 열지 않는다.

```powershell
# 최초 준비 후 같은 입력으로 재사용 여부 확인
.\Tools\Validation\Run-GainStage3.ps1
.\Tools\Validation\Run-GainStage3.ps1

# 필요할 때만 프로세스 격리와 새 사본을 각각 비교
.\Tools\Validation\Run-GainStage3.ps1 -Separate
.\Tools\Validation\Run-GainStage3.ps1 -Clean -Separate
```

1. 처음 두 실행의 Project 경로가 같고 Output 경로가 다른지 확인한다. 두 번째 sync.json의 reused가 true이고 원본과 사본의 내용이 유지됐다면 copied와 removed는 빈 배열이다. Unity가 입력을 다시 썼다면 repaired에 복구한 파일이 나타날 수 있다.
2. summary.md에서 네 항목의 판정과 단언 수를 비교한다. 후속 실행이 없을 때 기본 실행의 jobs는 2개, 별도 실행은 4개가 기대값이다. 확장 비교에는 모든 명령에 `-Extended`를 붙인다. 이때 3개와 11개가 기대값이다. 그룹에서만 실패하면 공유 정적 상태와 Trace 종료 처리를 먼저 확인한다.
3. 작업 관리자에서 같은 검사 구간의 MsMpEng.exe CPU 사용률과 summary.json의 jobs별 seconds를 비교한다. 최초 임포트와 반복 실행을 구분한다. 실행기는 Defender 설정을 건드리지 않으며 CPU 감소 폭을 보장하지 않는다.

## 사본과 기록 관리

기본 루트는 `$HOME\UnityValidation\Unity-<경로 해시>`다. 같은 저장소와 출력 루트를 쓰는 검사들은 Projects의 현재 사본과 Library를 공유한다. 실행 잠금으로 동시 사용을 차단한다. 별도 캐시가 필요할 때는 저장소 외부의 다른 `-OutputRoot`를 쓴다. Results 아래에는 실행마다 별도 폴더를 만든다.

- Git 추적 파일과 무시되지 않은 미추적 파일 중 Assets, Packages, ProjectSettings, Tools/Validation만 동기화한다. 원본에서 사라진 파일은 이전 기록에 있는 사본 파일만 제거한다. Library와 Temp를 순회하거나 복제하지 않는다.
- 파일 크기, 시각, 파일 식별 정보가 같으면 이전 해시를 쓴다. 타임스탬프를 보존하는 도구로 복원한 후에는 `-Rehash`로 관리 대상 파일을 전부 읽어 비교한다. 차이가 있는 파일만 복사한다.
- 관리 대상 밖에서 생성된 파일은 남을 수 있다. 사본 오염이나 동기화 중단이 의심되면 Unity를 닫고 `-Clean`을 사용한다. Unity 프로젝트 버전 변경 시에도 새 사본을 만든다. 이전 사본과 증빙은 자동 삭제하지 않는다. 공간을 정리할 때는 모든 검사를 종료하고 current.json의 project와 일치하는 현재 사본을 보존한다.

## 새 Mechanism 검사 추가

Tools/Validation에 전용 Python 파일을 둔다. 아래는 기존 동기 검사를 독립 실행하는 예시다. 새 검사에서는 메서드, 증빙 이름과 판정 조건을 함께 교체한다.

```python
from unity_runner import Case, run_suite
from unity_workspace import require

def inspect_case(folder, expected):
    # 누락, 빈 결과, 단언 실패를 성공으로 처리하지 않는다.
    rows = (folder / expected).read_text(encoding="utf-8-sig").splitlines()
    require(len(rows) >= 34 and all(x.startswith("PASS ") for x in rows), expected)
    return len(rows)

if __name__ == "__main__":
    basic = [Case("DamageBoundaryChecks.RunGain", "gain.txt", "quit")]
    raise SystemExit(run_suite("Example", basic, [], inspect_case))
```

`run_suite`의 세 번째 인자는 확장 검사 목록이다. C# 진입점은 ExitLab 네임스페이스의 public static 메서드로 작성한다. 격리 마커와 배치 모드를 확인하고 프로젝트 루트의 g1-output-path.txt가 가리키는 폴더에 증빙을 쓴다. 원본 경로에 결과를 쓰지 않는다.

| 모드 | 실행 계약 |
|---|---|
| quit | 동기 메서드가 반환하면 Unity가 -quit으로 종료한다. |
| standalone | 자체 Play Mode 전환과 종료를 처리한다. 독립 시계처럼 공유할 수 없는 검사에 쓴다. |
| edit | 동기 검사 여러 개를 ValidationBatch.RunEdit에서 실행한다. |
| play | V02IntegrationChecks.RunPlan에서 시나리오별로 실행하고 월드와 Trace를 정리한다. |

처음에는 독립 모드를 사용한다. 묶음 실행을 추가할 때는 [ValidationBatch.cs](../../Assets/ExitLab/Editor/ValidationBatch.cs)의 해당 switch에도 등록한다. 같은 모드가 한 건이거나 별도 실행을 요청하면 원래 메서드를 직접 호출하므로 독립 진입점을 유지한다. 묶음은 edit, play 순이며 각 그룹에서 order가 작은 항목을 먼저 실행한다. 같은 우선순위는 등록 순서다. 그룹 내부에서 Unity를 직접 종료하지 않는다.

## 초기 Variable이 필요한 Play Mode 검사

`V02IntegrationChecks`의 EnemyEntity 시나리오에서는 동작을 시작하기 전에 필요한 Variable의 공개 여부를 기다릴 수 있다.

```csharp
// 실제 피해 허용 키가 공개된 후에만 Area를 생성한다.
foreach (var step in WaitForVariable(target, "AllowEnemyDamage"))
    yield return step;
```

게임 시계가 진행되는 환경에서 사용한다. 이미 공개된 경우 즉시 진행한다. 기본 대기 한도는 90 Tick과 실시간 20초이며 한도를 초과하면 대상과 키 이름을 포함한 시간 초과를 보고한다. 키를 직접 지급하지 않는다.

초기 지급 키가 공개되기 전의 피해 거부는 현재 허용되는 동작이다. 초기화 경계 자체를 검사할 때는 이 대기를 생략한다. RunOverlap에서는 공개 후 Area 피해 100과 직접 피해 40을 같은 Tick에 접수하고 다음 Tick에 HP가 1000에서 860으로 한 번만 감소하는지 확인한다.

## 예외 분류와 후속 실행

V02 Play Mode 드라이버는 `v2-driver-result.json`의 diagnostics에 메시지, 유형, 호출 스택과 분류를 보존한다. 새 Mechanism은 같은 드라이버를 사용하거나 같은 결과 형식을 제공해야 이 분류를 사용할 수 있다. 실행 로그 전체에서 특정 문자열 하나만 발견했다고 환경 오류로 처리하지 않는다.

- EditorSearchStartup은 ArgumentOutOfRangeException 중 Editor 내부의 SearchDatabase.GetDefaultSearchDatabase → SearchInit.IndexationOnStartup → Internal_CallDelayFunctions 경로가 확인된 경우다. 기능 단언과 Trace까지 계속 판독한다.
- 프로젝트 프레임, 다른 예외, 스택 누락 등은 RuntimeOrUnknown으로 보수적으로 처리한다. 기능 단언이나 증빙 판독까지 실패하면 FAIL이 우선하며 자동 재시도하지 않는다.
- 기능 검사가 끝나고 환경 오류만 남은 항목은 ENV_ERROR다. 기본적으로 별도 Unity 프로세스에서 한 번 더 검사한다. 재시도에서는 Editor 지연 콜백 두 차례를 거친 뒤 Play Mode에 진입한다. 오류가 사라지고 판독까지 성공해야 PASS다. 반복되면 ENV_ERROR와 확인한 단언 수를 남긴다.
- 묶음이 중단되면 started.flag가 없는 항목을 각각 독립 프로세스에서 이어서 실행한다. 먼저 발생한 실패를 보존한다. 컴파일 오류, 시간 초과, 사용자 중단 또는 실행기 자체 오류에서는 후속 실행을 중단한다.
- summary.md의 Attempts와 summary.json의 cases[].attempts에 initial, resume, retry 이력이 남는다. 후속 증빙은 attempt-번호 아래에 분리한다. jobs는 실제 기동 횟수이므로 최초 계획보다 늘어날 수 있다.

종료 코드 0은 전체 통과, 1은 검사 또는 Unity 프로세스 실패, 2는 환경 오류 잔존 또는 실행 미완료다.

## 사용자 확인 절차

1. 기존 확장 명령을 실행한다. 같은 예외가 재현되면 해당 항목의 첫 시도에 ENV_ERROR가 기록되고 다른 항목이 계속 실행되는지 확인한다.
2. retry 결과와 최초 결과의 diagnostics를 비교한다. 재시도도 동일하면 전체 통과로 표시되지 않아야 한다. `-EnvironmentRetries 0`으로 비교하면 retry만 생략하고 resume은 유지한다.
3. 묶음이 실제로 중단된 경우 이미 완료된 항목은 다시 실행되지 않고 미시작 항목만 resume으로 나타나는지 확인한다. 일반 단언 실패를 retry가 덮어쓰면 안 된다.
