# 최종 AI 검사 갱신 및 사망 경로 재검증

> 2026-12-11 후속 승인: 최종 검증 검토 후 사용자가 v0.2 Version Bump를 승인하여 `bundleVersion: Alpha 0.2`로 갱신했습니다. [릴리스 노트](V02ReleaseNotes.md)를 현재 버전 상태로 참조하십시오. 아래 승인 대기·Alpha 0.1 표기는 검증 당시 이력이며, Git 커밋·push·배포는 수행하지 않았습니다.

작성일: 2026-12-11. 승인 범위: 임시 AI 검사 갱신, 사용자 TraceOwner 수정 검토 및 필요한 회귀 검증. Git 작업·Version Bump·push·배포는 수행하지 않았습니다.

## 최종 판정

**FINAL-01/FINAL-02는 해소되었습니다. 현재 확인한 후보는 v0.2 Version Bump의 별도 승인을 요청할 수 있는 상태입니다.** H1~H4 사용자 PASS는 유지하며, 이번 작업에서 Version Bump를 실행하거나 승인받은 것으로 해석하지 않습니다. 이전 실패 증거는 삭제하지 않았습니다.

## 수정 및 보존 범위

- `StatsContainer.cs`: 사용자가 적용한 `TraceOwner ? TraceOwner.name : "Unknown"`을 확인했습니다. Unity의 객체 유효성 검사로 null 및 파괴된 Transform을 처리하는 적절한 최소 수정이므로 추가 변경하지 않았습니다. 사망 상태·관측·Died 호출 계약은 보존됩니다.
- `TemporaryEnemyChecks.cs`: seed777의 공격→이동→공격 순서를 실제 요청·지연 피해·이동 입력으로 확인합니다. 이동 중 요청 부재, 다음 공격의 이동 해제, 대기 공격 취소, 재활성화의 새 판단 주기, 같은 seed/상황의 재현, 진영 변경, 무대상 배회·비활성화를 검증합니다. seed23/46의 첫 난수74/75로 75% 경계를 검사합니다. 기존 explicit target의 범위·수명·관계 검사를 삭제하지 않았습니다.
- `GameplayTraceCastChecks.cs`: 사망 콜백 검사를 소유자 null/정상/파괴의 세 경우로 확장했습니다. 각 경우 콜백 정확히1회, 동기 ResetToBase, 피해 반영 기록→Reset 순서 및 Fixed 피해 계약을 검사합니다. 시험 객체는 finally에서 정리합니다.
- 프로덕션 AI의75%/25% 정책, 원본 씬·애셋·프로젝트 설정은 수정하지 않았습니다. 원본 Unity Editor를 실행하지 않고 기존 검증 사본을 사용했습니다.

## 실제 회귀 결과

| 실행 | 결과 | 핵심 근거 |
|---|---|---|
| R1 GameplayTraceCastChecks.Run 전체 | exit0 | 소유자3종 사망 검사 및 기존 Cast/준비/관계/AI 등 연결 회귀 |
| 갱신 TemporaryEnemyChecks (R1 내부) | 51 assertions PASS | 확률·경계·실제 요청/피해·취소·재활성화·관계 |
| R3 CastLifecycleChecks.RunPlayMode | exit0 | 실제 Play 수명·사망/Pending 취소 관련 회귀 |
| R5 DelegatedInputChecks.Run | exit0 | 입력→Cast→실제 효과 및 DR 피해 행렬 |
| T12 CapacityPilot | 248 assertions, 과정/결과 PASS | 사망 구간 포함 사전 용량 측정 |
| T12 Compound30 | 2,171 assertions, 과정/결과 PASS | 같은 실행30주기, 중간 Reset 없음,10·20주기 사망 및 승인된 Driver 명시 파괴,302Tick Drain |

T12 예상량은20,656,565bytes,25%여유 포함25,820,707bytes/identity889로 기존256MiB/8,192 한도 이내입니다. 본시험은19,753,761bytes / 8,228records이며 표본 queue peak33,112bytes/15records입니다. 기본 한도를 변경하지 않았고 실제 파일의 손실·종료 건전성 및 독립 도메인 상태를 함께 판정했습니다.

새 검사 최초 컴파일에서 `Object` 타입명 충돌이 발견되어 `UnityEngine.Object`로 명시한 뒤 다시 실행했습니다. 초기 실패는 `compile-attempt`에 보존하며 성공 근거로 세지 않습니다. 이후 검사 소스 변경 없이 위 실행이 모두 통과했습니다.

## 기존 근거 재사용과 판정 범위

최종 `selected-evidence.json`에는 **34프로필 / 8,908 assertions, 과정·결과 모두 PASS**를 연결했습니다. 모든 Unity 시험을 이번에 재실행했다는 뜻은 아닙니다.

- 이번 재실행10프로필: T01.Inputs/Requests, T02.Spatial10, T03.CancellationEdit/Play, T05.DamageMatrix, T09.Receipts/Variable120, T12.CapacityPilot/Compound30.
- 직전 최종 확인에서 성공한21프로필: R2의4개 Stack·Buff·CC·Trigger 정량 검사와 V2/Smoke의17개 실제 연결 검사. 그 이후 프로덕션 변경은 진단 소유자 안전 처리뿐이며 이번 소유자3종·사망 콜백·T12에서 그 영향을 확인했습니다. AI의 실행 정책은 당시와 동일합니다.
- V4/T08 근거의 T13 실제 Play3세션3프로필을 재사용했습니다. 세션 전환·초기화·정리·Driver의 구현은 이번 수정 대상이 아니며 최신 죽음/정리 경계는 R3/T12로 확인했습니다. T13을 다시 실행했다고 표시하지 않습니다.
- 직전 Dash 최종197항목, 자연 AI R11, Reload 및 장시간 Trace의 기존 근거는 해당 범위를 유지합니다. 새 테스트 전용 코드 변경을 이유로 무관한 장시간 시험까지 반복하지 않았습니다.
- 34프로필의 JSONL은 모두 현재 검증기로 다시 대조했습니다. 기존 Python 음성 검사의 구현·검증기는 변경하지 않았으므로 이전 성공 근거를 유지합니다.

H1~H4의 화면·입력·10분 시간·게임 Drain은 기존 사용자 확인을 유지합니다. Trace만으로 사람 관측을 대체하지 않습니다. 자동 사망→파괴, Player 외 Variable 소비의 이번 수동 미관측, 깊은/복합 형상 Dash 시작 겹침의 보수적 차단 등 기존 범위 한계는 새로 검증한 것으로 바꾸지 않습니다.

## 산출물 및 다음 단계

증거 루트: `audit-results/v02-final-fix-20261211`. `source-baseline.json`, `selected-evidence.json`, `judgments`, `capacity-review.json`, 각 run의 로그·exit 및 `final-integrity.json`/`evidence-manifest.json`이 코드와 판정을 연결합니다. 기존 H 결과와 차단 이력은 [최종 확인 보고서](V02ReleaseReadinessReport.md), [점검표](V02PlaytestChecklist.md), [V4 보고서](V02ValidationV4Report.md), [Coverage](V02ValidationV4Coverage.md)에 최신 상태를 반영했습니다.

현재 bundleVersion은 Alpha 0.1로 보존했습니다. 이후 코드·애셋·설정이 변경되면 영향 대조가 필요하며, 별도 Version Bump 승인 전에는 버전을 바꾸지 않습니다.
