# Gain 3단계 구현과 사용자 실행 안내

이번 단계에서는 수신 API와 허용 정책을 연결했다. **작성 시점에 Unity 컴파일과 검사를 실행하지 않았다.** 아래 표는 실행 후 대조할 기대값이다.

## 실행

Windows PowerShell에서 NoWebGame 저장소 루트로 이동해 다음 명령 중 하나를 실행한다. 경로가 길면 프로젝트 외부에 짧은 출력 경로를 지정한다.

```powershell
# 기본 검사
.\Tools\Validation\Run-GainStage3.ps1

# 기본 검사와 확장 회귀를 한 번에 실행
.\Tools\Validation\Run-GainStage3.ps1 -Extended
```

PowerShell 스크립트를 사용할 수 없으면 실행 정책을 바꾸지 않고 Python으로 실행할 수 있다.

```powershell
python -B .\Tools\Validation\run_gain_stage3.py --extended
```

- Git, Python 3.10 이상, 프로젝트 버전과 동일한 Unity Editor 6000.3.10f1 및 사용 가능한 Unity 라이선스가 필요하다. Python 외부 패키지는 필요 없다. 첫 실행은 패키지 해석과 import로 시간이 걸릴 수 있다.
- 기본 Unity 설치 경로는 Program Files 아래 Unity Hub의 Editor 폴더다. 다른 설치 경로라면 PowerShell의 `-Unity "경로\Unity.exe"`, `-Python "경로\python.exe"` 또는 Python의 `--unity`를 쓴다. PowerShell은 로컬 Codex Python을 먼저 찾고, 없으면 PATH의 python.exe를 사용한다.
- 변경 사항을 저장한 뒤 실행한다. 기본 4건은 동기 검사와 Play Mode 검사로 묶어 Unity를 2회 기동한다. 확장 11건은 독립 시계 검사를 포함해 3회 기동한다. 그룹이 중단되면 미시작 사례를 개별 실행한다. 재시도와 후속 실행은 기동 횟수에 추가된다.
- 기본 저장 위치는 `$HOME\UnityValidation\Unity-<저장소 경로 해시>`다. 경로를 바꾸려면 매번 같은 `-OutputRoot "$HOME\GainRuns"`를 지정한다. 첫 실행은 전체 복사와 임포트 비용이 든다.
- 콘솔의 Project는 재사용하는 격리 사본이고 Output은 매번 새로 만드는 결과 폴더다. 먼저 Output의 `summary.md`를 연다. `summary.json`에 프로세스별 실행 시간, `sync.json`에 복사·삭제·복구 내역, `source.json`에 원본 입력 해시가 남는다.
- `-Separate`는 메서드마다 Unity를 따로 실행한다. `-Rehash`는 양쪽 파일의 SHA-256을 다시 계산한다. `-Clean`은 기존 사본과 결과를 보존하고 새 사본을 만든다. Python 옵션은 각각 `--separate`, `--rehash`, `--clean`이다. [공통 실행기 사용법](Unity-Validation.md)에서 비교 절차를 확인할 수 있다.

PowerShell의 `-EnvironmentRetries 0`부터 `-EnvironmentRetries 3`까지 환경 오류 재시도 횟수를 지정한다. 기본은 1회다. Python은 `--environment-retries`를 사용한다. 요약의 Attempts에서 최초 실행과 후속 실행을 비교한다.

## 결과 판단

| 상태 | 의미 |
|---|---|
| PASS · 종료 코드 0 | 선택한 모든 메서드와 해당 증빙 검사가 통과했다. |
| FAIL · 종료 코드 1 | Unity 비정상 종료, 단언 실패, 컴파일 오류 또는 증빙 판독 문제가 있다. 최초 오류부터 확인한다. |
| ENV_ERROR · 종료 코드 2 | 기능 판독은 성공했으나 Editor Search 예외가 남았다. 다른 항목이 실패하면 전체 FAIL이 우선한다. |
| INCOMPLETE · 종료 코드 2 | 환경 준비 실패 또는 프로세스당 20분 × 포함된 메서드 수 제한 초과 등으로 완료하지 못했다. 실행 중에도 임시 상태로 표시된다. |

Unity가 컴파일에 실패하면 뒤의 동일한 실행을 중단한다. `unity-번호-모드.log`의 첫 `error CS`를 확인한다. 프로세스별 로그가 없으면 Output 경로의 `runner-error.txt`와 콘솔을 확인한다. 결과 공유 시 summary와 실패한 메서드의 로그·단언 파일을 함께 제공하면 원인 확인에 도움이 된다.

## 검사 범위

| 기본 메서드 | 기대 결과 |
|---|---|
| DamageBoundaryChecks.RunGain | 1·2단계 수치, 재진입, 사망, 폐기 검사 34개 이상 |
| V02IntegrationChecks.RunGainReceivers | 신규 3단계 Play Mode 검사. Self·다른 Ally × 네 자원 × 세 허용 키의 8조합을 나타내는 서로 다른 64개 단언과 생명주기 사례가 모두 성공 |
| DamageBoundaryChecks.RunApplication | Damage.Batch의 동시 사망과 지연 반영 등 기존 결과 유지 |
| V02IntegrationChecks.RunDeathWindow | 300 행동 허용, 301 사망 및 대기 시전 취소 후 Gain 경계 진입, 새 행동 거부 |

확장 모드는 위 네 메서드에 피해 계산, 시계 Play Mode, Player·소환체, 투사체, Area 중첩, 대량 피해, V2 통합 15개 시나리오를 더한다. 0단계의 30주기·기존 외부 씬 3세션 검사를 포함하는 전체 재현은 아니다. 3단계 판독기는 Unity의 수신 단언과 기존 Damage Trace의 두 치명타 순서·누락 여부를 확인한다. 정식 Gain Trace는 4단계 범위다.

## 구현 계약

- `IVulnerable.GainHealth / GainShield / GainSpecialShield`와 `IResourceHolder.GainMana`가 시전자 Entity, 기본량, 선택적 관계 마스크를 받아 GainReceipt를 반환한다. 기본 마스크는 Self와 Ally다. Enemy, Neutral, Unrelated는 명시해야 한다. 시전자와의 관계를 판정할 수 없으면 거부한다.
- `receipt.Queued`는 접수 성공만 의미한다. 미지원 Entity는 Unsupported로 거부한다. 대상 사망은 Entity 수신 경로와 Filter에서 모두 검사한다. 접수 이후 시전자가 사망하거나 파괴돼도 접수 당시 관계를 유지한다. 수신자의 생명주기가 바뀌면 이전 요청을 폐기한다.
- Health에는 AllowHealthGain, Mana에는 AllowManaGain이 필요하다. 다른 Ally에게서 받는 네 자원 모두 AllowAllyBenefit이 추가로 필요하다. Self의 두 보호막에는 추가 키가 없다. 적용 전에 키가 제거되거나 대상 지정이 해제되면 증가가 없다. 적용 전에 키를 지급해도 거부된 요청이 되살아나지 않는다.
- 기존 두 CharacterSpec의 CharacterVariables에 세 정의를 연결했다. 새 CharacterSpec이나 런타임 생성 Spec에는 필요한 정의를 명시한다. 키가 없는 Spec은 해당 수신을 허용하지 않는다. Player는 Awake, Enemy는 의존성 초기화가 끝나는 Start에서 Gain 키만 즉시 공개한다. 일반 Stack과 AllowEnemyDamage의 기존 큐 순서는 유지한다. 소환체는 초기화할 때 Resources/GainPermissions에서 기본 키를 읽는다.
- 아직 초기화되지 않은 Entity의 필터가 없으면 Unsupported다. 기본량 0과 음수는 거부한다. 유효 요청이 상한 때문에 증가하지 않으면 AcceptedZero다. 스킬 노드, 성공 Chain, 실제 Buff 보정과 전용 Trace는 이번 단계에 포함하지 않는다.
