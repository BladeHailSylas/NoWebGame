# v0.2 Version Bump 준비 상태 최종 확인

> **최신 버전 상태:** 최종 검증 및 사용자 승인에 따라 2026-12-11 v0.2 (`Alpha 0.2`) Version Bump를 완료했습니다. [릴리스 노트](V02ReleaseNotes.md) 참조. 아래 보류·승인 대기 상태는 이전 점검 이력이며 현재 차단 상태가 아닙니다. Git 커밋·push·배포는 수행하지 않았습니다.

> **2026-12-11 후속 검증 완료:** 사용자 TraceOwner 수정과 승인된 AI 검사 갱신을 반영하여 FINAL-01/02를 해소했습니다. R1·R3·R5·T12 사망 포함30주기/Drain 통과, 선택34프로필/8,908 assertions 과정·결과 PASS입니다. 현재는 **Version Bump 별도 승인 가능** 상태이며 실행하지 않았습니다. [후속 수정·검증 보고서](V02FinalRegressionFixReport.md)가 현재 판정입니다. 아래 보류 결론과 실패는 해소 전 이력으로 보존합니다.

작성일: 2026-12-11. 범위: H1~H4 사용자 결과 반영, 최신 변경과 기존 자동 근거 대조, 관련 추가 검증. Git 작업·Version Bump·배포는 수행하지 않았습니다. 이번 작업은 원본 프로덕션 코드·검사·애셋·설정을 수정하지 않았으며 문서와 별도 검증 증거만 작성했습니다.

## 결론

**H1~H4는 사용자 확인 PASS입니다. 그러나 현재 후보의 Version Bump는 보류합니다.** 최신 사망 로그의 null 참조로 기존 필수 회귀가 실제 실패했고, 임시 AI의 확률 정책에 맞지 않는 기존 검사도 발견했습니다. 플레이 시험 성공과 자동 회귀 실패를 상쇄하지 않습니다.

| gate | 현재 상태 |
|---|---|
| H1~H4 사용자 직접 시험 | PASS: 아래 사용자 관측과 Trace를 결합 |
| 최신 Stack·자연 AI·V2·대표 애셋 관련 회귀 | 실행 exit0, 21프로필 / 6,031 assertions / 과정·결과 PASS |
| 사망 경로 | FAIL: StatsContainer의 진단용 소유자 null 참조가 Died 콜백보다 먼저 발생 |
| 기존 확정 공격 AI 검사 | FAIL: 새 확률 정책에 맞춰 검사 갱신 필요. 게임 동작 결함과 구분 |
| Version Bump | NOT READY. 수정 및 필요한 재검증 후 별도 승인 |

## H1~H4 결과 및 근거 구분

사용자는 이전 시험에서 H1/H2를 확인했다고 보고했고, 후속 시험에서 입력 재개 후 예상과 다른 동작이 없었음을 확인했습니다. 보존형 Switch와 Triggerable은 기존 확인에 더해 이번 자유 전투 이후 각각 추가 확인했으며 의도와 같았습니다. 유한 효과의 정의를 설명한 뒤 사용자께서 정리 상태도 실제 관측했음을 확인했습니다. 영상·스크린샷·세부 marker를 새로 제출받았다는 뜻은 아닙니다.

| 항목 | 과정 근거 | 결과 근거 | 판정 |
|---|---|---|---|
| H1 | 실제 입력 시험 완료 사용자 진술 | 정상 입력·거부 후 복귀 사용자 관측 | PASS |
| H2 | 기존 공간·CC·Buff/DR 시험 완료 진술, 후속 정상 동작 확인 | 조작·표시 사용자 관측 | PASS |
| H3 | 네 AI·효과 실행 Trace, 보존형 Switch/Triggerable 별도 대표 시행 | 화면 동작이 의도와 같다는 사용자 확인 | PASS |
| H4 | 동일 세션 자유 전투 Trace, PC 타이머로 10분 이상 측정, 입력 중단/재개 | 재개 후 정상 및 유한 효과 정리 사용자 확인 | PASS |

후속 Trace 원본은 `C:/Users/jeongyoonman/AppData/LocalLow/DefaultCompany/NoWebGame/GameplayTraces/20261211T075603545Z_8244e147c72e4b9da0c0201c5a96bd39.jsonl`입니다. sessionId는 `8244e147c72e4b9da0c0201c5a96bd39`, Unity 6000.3.10f1, applicationVersion Alpha 0.1, sourceLabel AI_ON입니다.

- 28,985행 / 59,809,594bytes, 연속 seq, All/actorFilter 없음, 단일 configEpoch. dropped/encodeFailed/outputFailed/wrongThread/identityOverflow 모두 0, truncated/incomplete 없음, 정상 footer.
- Player, CasterAlly1/2, CasterEnemy1/2, DummyEnemy의 6개 수명 식별자가 관측됩니다. EntityObserved 중복 행을 새 Entity로 세지 않았습니다.
- 대상 보유 시 AI 공격 1,103회 / 확률 이동 371회(약74.8%/25.2%), 대상 부재 이동654회. 선택 확률의 관측이며 실제 이동 성공률은 아닙니다.
- Commit557개가 Executing535 / Cancelled22와 command별 대응. 계측 효과553개와 CC 기여351개는 각각 종료/해제와 ID별 대응합니다. 마지막 관측된 각 Entity의 CC 카운터는 이동·공격 모두0입니다.
- Player Variable 소비24건(1→0), 충전24건. Switch는 실행 기준 소비분기24 / 기본분기36이며 admitted/executing 중복 행을 합산하지 않습니다. 보존형 Switch와 Triggerable은 이 로그 대신 별도 사용자 시행 근거입니다.
- 피해 판정·계산·반영395개 ID가 대응하며 deadAfter=true는0건입니다. 따라서 이번 사망 로그 회귀 결함을 이 자유 전투가 배제할 수 없습니다.
- HealthCheckpoint598회와 마지막Tick31920은 약10분 실행과 부합하지만 정확한600초 입증값은 아닙니다. 시간 조건은 PC 타이머 사용자 측정으로 충족합니다. 코루틴 Tick을 실제 경과 시간과 등치하지 않습니다.
- 기술 입력 이벤트의 큰 공백 뒤 재개가 기록됩니다. 이동 입력 전체의 중단까지 Trace가 입증하지는 않습니다.
- 마지막 AI 판단31920 / Player Dash 실행31860. footer DrainComplete는 writer 정리입니다. 게임 Drain은 사용자 관측으로 채택하며 전역 예약0을 Trace로 입증했다고 쓰지 않습니다. 마지막 CD 예약1개에 완료 기록이 없다는 사실 자체는 누수 판정이 아닙니다.

Player 외 Variable 소비·공유 CharacterSpec 간 상태 독립성, 자동 사망→파괴는 이번 수동 시험의 검증 범위가 아닙니다. H의 정확한 저장 씬 경로·당시 Reload·전체 Spec 표는 별도 제출되지 않았으므로 로그만으로 추정해 채우지 않습니다. 기존 가이드의 통합 전투 환경에서 시행했다는 대화 맥락과 사용자 관측을 사용합니다.

## 후보 변경과 기존 근거 대조

이번 시작 기준은 `audit-results/v02-final-20261211/source-baseline.json`입니다. 원본을 검증 사본으로 되돌리지 않았습니다. 검증은 기존 격리 사본 `audit-results/v1c`에서 수행했습니다.

| 최신 변경 | 영향 및 이번 처리 |
|---|---|
| TravelMotion / FixedMotor / TravelRegressionRunner | Dash 시작 벽 접촉 수정. 직전 최종 Travel197 PASS와 Cast/Projectile 관련 회귀 근거 보존. 이번에 소스를 다시 수정하지 않음 |
| TemporaryEnemyBrain | 대상 보유 시75/25확률 및 RandomMovement Trace. 최신 R11 자연 AI와 V2 AI4개 프로필 재실행 PASS. 기존 확정 공격 검사는 별도 실패 |
| StatsBridge | 생성자 호출 후 TraceOwner 대입을 object initializer로 변경. 실행 순서·객체는 동일한 표현 변경으로 판단 |
| StatsContainer | 사망 로그를 `TraceOwner.name` 참조로 변경. 실제 회귀 FAIL이므로 기존 사망 관련 근거 재사용 불가 |
| SkillData 3.asset | mode 0→1 및 기본 Destination/ManaCost 직렬화 필드 추가. 최신 사본에 반영하여 import/대표 애셋 smoke 및 관련 파이프라인 실행 |
| PGSkillData 2.asset | Destination mode 0→1. 최신 사본 반영 및 V2/Smoke 실행. 모든 임의 콘텐츠 조합의 완전성 검사라는 의미는 아님 |
| V4 이후 namespace using 표현 변경 | 파일별 변경 목록 보존. 일부는 global:: using 복원 후 과거 SHA256와 일치함을 확인. 나머지를 모두 무변경이라고 단정하지 않음. Dash 당시 동기 회귀 및 이번 컴파일/관련 실행을 구분해 연결 |
| 설정·씬 | 원본의 현재 Assets/Packages/ProjectSettings hash 고정. 사본과 다른 Editor 설정 파일2개는 줄바꿈 차이, Physics2D는 Unity import 형식 차이. 원본 설정 수정 없음 |

현재 저장 설정은 EnterPlayModeOptionsEnabled=1 / Options=0으로, **Domain/Scene Reload 모두 ON**입니다. V4 문서의 enabled=false 표기와 숫자는 다르지만 실질 Reload 조합은 같습니다. 현재 bundleVersion은 Alpha 0.1이며 바꾸지 않았습니다.

V4/T08 보완의34프로필 / 8,908 assertions와 증거 파일은 남아 있습니다. 최신 파일 hash가 다른 항목을 과거 PASS로 자동 승격하지 않습니다. 이번21프로필과 직전 Dash 관련23프로필은 서로 중복되는 범위가 있으므로 숫자를 합산하지 않습니다. T12 연속30주기·T13 실제3세션·R7 Reload·R8/R9 장기 부하는 이번에 다시 수행하지 않았습니다. 특히 사망 경로 수정 후에는 이전 T12/사망 결과를 그대로 최종 후보 PASS로 취급하지 않고 영향 검증을 갱신해야 합니다.

## 추가 자동 검증 결과

| 실행 | 결과 | 해석 |
|---|---|---|
| R1 GameplayTraceCastChecks.Run | exit1 | DeathCallback의 null TraceOwner 사망 로그 예외. 후속 검사 묶음은 도달하지 못했으므로 미실행 |
| R2 GameplayTraceIntegrationChecks.RunShort | exit0 | Buff·CC·Trigger·Stack/Trace 회귀, 4개 정량 프로필 포함 |
| R11 TemporaryAIPlayModeChecks.Begin | exit0 | 실제 자연 초기화·공격·이동·비활성화 5 assertions |
| V02IntegrationChecks.Run | exit0 | 실제 Projectile/CC/AI/피해·수명·Chain 15프로필 |
| V02IntegrationChecks.RunSmoke | exit0 | 실제 대표 애셋 smoke + TriggerRetryAsset 2프로필 |
| TemporaryEnemyChecks.Run 단독 | exit1 | tick120 두 번째 판단에서 반드시 두 번째 Attack 요청이 있어야 한다는 과거 가정 실패 |

R2/V2/Smoke의21개 프로필은 독립 Python 검증기로 각각 다시 평가했으며 **6,031 assertions, 과정·결과 모두 PASS**입니다. 실패한 R1/AI 검사를 이 합계에 포함하지 않았습니다. R1 로그의 G2ExpectedObserverFailure는 기존 의도된 실패 주입이며 새 null 참조와 구분합니다. Unity 시작의 PackageCache DLL 진단은 성공 run에도 나타나는 환경 로그이므로 assertion 실패와 혼동하지 않습니다.

## 차단 사유와 최소 후속 작업

### FINAL-01 — 사망 로그가 도메인 콜백을 차단

`Assets/Scripts/Combat/Stats/StatsContainer.cs:183`은 `Debug.Log($"{TraceOwner.name}: I died")`를 실행한 뒤 `Died?.Invoke()`를 호출합니다. `TraceOwner`는 진단 식별용 optional Transform이며 기본 null인 `new StatsContainer(...)`는 유효한 기존 사용법입니다.

기존 `GameplayTraceCastChecks.DeathCallback`은 직접 만든 StatsContainer에 치명 피해를 주고 동기 Died 콜백의 ResetToBase를 검증합니다. 현재는 HP0/IsDead=true 반영 후 로그에서 NullReferenceException이 나므로 콜백·그 이후 로직에 도달하지 못합니다. 이는 검사 환경만 바꾸어 숨길 문제가 아니라 진단이 게임 동작에 간섭하는 실제 회귀입니다. 파괴된 Unity Transform도 같은 경계의 후속 검증 대상입니다.

권장 수정은 Unity 객체 유효성을 확인해 이름을 얻고 없으면 고정 fallback을 사용하는 최소 변경 또는 이름 출력 제거입니다. `?.`만으로 파괴된 Unity 객체까지 처리된다고 가정하지 않습니다. 기존 Died 호출 순서·비용·Pending 계약은 유지해야 합니다. 이번에는 수정하지 않았습니다.

수정 후 R1 전체, 소유자 null/정상/파괴 경우와 동기 Died 호출·상태 갱신, 관련 Cast 사망/Pending 회귀를 확인해야 합니다. T12의 사망 포함30주기 및 연관 최신 후보 통합 근거도 갱신하는 것이 안전합니다. 성공한 H1~H4를 무조건 다시10분 수행할 필요는 없으며 수정 영향에 맞춰 추가 범위를 정합니다.

### FINAL-02 — AI 확률 변경과 기존 검사의 가정 불일치

`TemporaryEnemyChecks.Run`은 seed777, tick60과120에 항상 공격할 것으로 기대합니다. 실제 난수 첫 두 값은65와80이며75미만만 공격하는 새 정책상 두 번째 선택은 이동입니다. 따라서 `second decision at tick 120` 실패는 승인된 기능의 오동작을 의미하지 않습니다.

검사는 공격 결정 시 기존 explicit target·지연·비용·취소 계약을 검증하고, 이동 결정 시 공격 요청 부재·정규화 이동·같은 seed 재현을 검증하도록 조정해야 합니다. 매번 공격하도록 프로덕션 확률을 되돌리거나 assertion을 삭제해 통과시키지 않습니다. 이후 disable/reenable·진영 변경·무대상 배회에서도 RNG 소비량 변화에 맞는 기대값을 사용해야 합니다. 이번에는 기존 검사 변경 없이 실패를 증거로 남겼습니다. 자연 AI/V2 성공과 이 legacy 검사 실패는 동시에 유지합니다.

## 증거 및 문서 반영

- `audit-results/v02-final-20261211/`: source-baseline, copy-differences, v4-change-classification, prior-evidence-availability, run별 unity.log/exit, selected-evidence 및 judgments, user-trace-review, final-integrity, evidence-manifest.
- [점검표](V02PlaytestChecklist.md): H1~H4 PASS와 사용자 관측 범위, 최신 후보 보류 반영. 기존 기록은 보존.
- [V4 보고서](V02ValidationV4Report.md), [Coverage 대조표](V02ValidationV4Coverage.md): 최신 상태 우선 절 추가. 과거 자동66 PASS와 사용자9 대기를 최신 전체75 PASS로 바꾸지 않음.
- 원본 코드·애셋·프로젝트 설정 보존 및 문서만 변경했는지는 final-integrity의 hash 대조로 확인합니다.

다음 승인 대상은 FINAL-01 최소 수정과 FINAL-02 검사 정합화 및 관련 재검증입니다. 해소 전에는 Version Bump 가능으로 보고하지 않으며, 해소 후에도 Git/Version Bump/push/배포는 별도 요청 범위에서만 수행합니다.
