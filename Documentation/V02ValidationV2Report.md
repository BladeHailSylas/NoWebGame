# v0.2 V2 실제 실행 경로 검증 보고서

작성일: 2026-12-03. 승인 범위: V2 및 제한적 B 실행 계약. V3는 실행하지 않았습니다.

**V2 완료:** 최종16개 사례의 도메인 assertion 3,245개 및 독립 과정 판정이 모두 PASS입니다. 관련 기존 회귀와 검증기 음성 시험도 통과했습니다. 이번 범위에서 확인된 릴리스 차단 게임 결함은 없습니다. 이는 v0.2 전체 릴리스 완료 판정이 아닙니다.

## 범위와 실행 기준

V1 미커밋 변경은 그대로 보존하고 V2를 추가했습니다. 커밋, push, Version Bump, 프로덕션 게임 로직 변경은 하지 않았습니다. 원본 PGBattlefield, PlayGroundAssets의 기존 애셋, 사용자 점검표, TickerRunner와 프로젝트 설정도 보존했습니다.

Windows / Unity 6000.3.10f1 / Python 3.9에서 별도 검증 사본 `audit-results/v1c`를 사용했습니다. 원본 Editor를 열지 않았습니다. 증거 루트는 프로젝트 작업 폴더의 `audit-results/v02-validation/v2-20261203`입니다. 저장소의 상위 디렉터리에 있으며 Git에 포함하지 않았습니다. 각 실행의 PID, Unity 로그, 종료 코드, 도메인 JSON, JSONL 및 외부 판정을 보존합니다.

Reload 실제 설정은 `enterPlayModeOptionsEnabled=False`, `enterPlayModeOptions=None`입니다. 즉 기본 Domain/Scene Reload를 모두 사용하며 설정을 바꾸지 않았습니다. V2의 실행별 Play 진입은 V3의 T13 연속 3세션 시험을 대체하지 않습니다.

## 구현과 Coverage 연결

| 세부 조건 / 기존 분류 | 구현·환경 | 독립 결과 및 과정 검증 |
|---|---|---|
| T06.Projectile10x20 / B | `StackBaselineChecks.ProjectileCCMatrix`, E1 | Rooted/Suppressed/Stunned/Tumbled 각각 20주기. 주기마다 같은 시전자 10명중, 다른 시전자 1명중: 종류별 220, 총 880 실제 Collider 명중. 각 Key 기여1, 마지막 적용+180Tick 만료, 독립 해제, 카운터·예약0. effect→Chain→Stack 및 수명별 횟수 대조 |
| T06.NaturalPhysics / C | `NaturalProjectileCC`, E2 | 자연 물리의 동일 Key 2회/독립 Key 1회 명중. 실제 적용 Tick 기준 만료와 제한 해제. 수동 Simulate 없음 |
| T07.EnemySelfDamage10 / C | `EnemyTemporaryTrigger`, E2 | 실제 Enemy Tick의 60Tick 간격 요청30회, 다음 Tick 처리, threshold3 발동10회. Fixed 자기 피해3×10, HP1000→970, Mana100 유지, 루트 Commit0, 잔여 payload/Stack0 |
| T10.AITargetAndPolicy / C | `AIExplicitTargetMatrix`, E2, 4사례 | 실제 AI의 두 후보 선택. 허용 시 선택 대상만 HP900, 거부 시 두 대상 HP1000. 지연 중 선택 대상 disable/destroy는 재선택·피해0, Mana90/Pending0. 동률의 특정 승자를 가정하지 않음 |
| T11.ConcurrentChains / C | `ConcurrentMechanisms`, E2, 4사례 | Projectile와 별도 Switch 요청 동시 실행. hit/미명중 시간 만료/targetDestroy/시전자CC. 실제 명중 수, Buff 수신자·적용자 Key, 후속 caster/Origin/Exit, Switch 소비1·비용10, 종료 후속1 및 재실행0 |
| T13.NaturalLifetime / C | `NaturalDestroyAndDisable`, E2 | 자연 OnDisable은 Pending 취소·Stack 보유, 재활성 후 정상 만료. 지연 Destroy 뒤 소유 기여·큐·payload·receipt 정리, 늦은 rollback/요청으로 부활0, 다른 소유자 기여 보존 |
| T04/T05/T07/T09/T11.AssetSmoke / C | `Smoke`, E3 | 실제 대표 Spec/Skill/Prefab: DamageBoost +2→120, AP +2→0.2, DR +2→0.8 및 Normal100 실제 HP1000→920, Trigger→Dummy→Buff, Variable 소비·보존·중첩 Switch, 커서 Projectile→Suppressed |

계획서의 `SerializedAssetSmoke`는 구현에서 `Smoke`라는 이름을 사용합니다. 실질 범위는 위 표와 같습니다. E1은 기존 수동 Tick·Physics2D.Simulate fixture를 재사용하며 자연 초기화의 증거로 표시하지 않습니다. E2는 자연 Start/OnEnable, TickerRunner, 프레임·물리 및 지연 Destroy를 사용합니다.

## 복제 씬과 직렬화 범위

`RunSmoke`는 사본 Guard 안에서 PGBattlefield를 고유 경로 `Assets/PlayGroundAssets/ReleaseValidation/V2Battlefield-<id>.unity`에 복제합니다. 이 영구 파일은 검증 사본에만 있으며 원본 저장소에는 추가하지 않았습니다.

- Player, DummyAlly, DummyEnemy, CasterEnemy1, CasterEnemy2의 실제 타입·Spec GUID를 기록하고 복제 씬의 Snapshot Targets에 연결했습니다. 활성 combat clock은1개입니다.
- 실제 씬의 DummyEnemy 컴포넌트 하나를 런타임 복제 Spec으로 자연 초기화합니다. 나머지 수치 시험 Entity는 런타임 생성하며 원래 씬의 자동 AI·입력은 간섭하지 않도록 비활성화합니다. 원래 다섯 Entity 모두의 자유 전투 성공을 주장하지 않습니다.
- 실제 CharacterSpec, SkillData의 managed reference, Projectile prefab 및 Stack 정의를 사용합니다. 수치 통제는 Spec 복제본, Switch 변형은 SkillData 복제본에만 적용합니다.
- 원본 커서 기술을 AI Entity-target 기술로 바꾸지 않았습니다. 시험 카메라로 커서 좌표만 통제하여 일반 요청 경로로 발사합니다. 따라서 이 애셋의 정상 종료 원인은 `EnemyHit`입니다. Entity-target fixture의 `TargetHit`과 구분합니다.
- 복제 씬의 GameplayTraceSettings는 비활성화하고 시험이 recorder를 소유합니다. Settings.Update가 매 프레임 수동 recorder 설정을 덮어쓰지 않게 하기 위한 시험 구성입니다. 기본 Trace 한도·프로덕션 계측은 변경하지 않았습니다.

`scene-actor-bindings.txt`, `smoke-assets.txt`, `smoke-scene.txt`, `reload-settings.txt`와 무결성 manifest가 연결 근거입니다. PGBattlefield는 대표 애셋 연결 smoke에 사용할 수 있지만 H1~H4용 최종 구성 확정은 V4에 남습니다.

## 판정 및 실행 증거

최종 판정 목록은 `selected-evidence.json`과 `judgments/*.json`입니다. C# JSON은 실제 도메인 상태·독립 기대값을 기록하고, Python은 동일 run/session의 Trace를 별도로 판정합니다. `processVerdict=PendingExternalTrace`는 C# 단독으로 과정 PASS를 주장하지 않는 표시입니다. 최종 결과는 외부 judgment를 확인해야 합니다. 기존 DTO를 재사용하므로 V2 결과도 각 실행의 `v1/` 하위에 저장됩니다.

| 실행 증거 디렉터리 | 결과 | 범위 |
|---|---|---|
| `accepted-main` | exit0, 결과/과정 모두 PASS | E1 4사례 + E2 11사례, assertion3,220 |
| `accepted-smoke` | exit0, 결과/과정 모두 PASS | E3 1사례, assertion25 |
| `accepted-timeout` | 예상 exit2, completed=false/status=Timeout | 의도된 deadline 주입, 게임 사례 PASS 집계 제외 |
| `verified-r1` | exit0 | R1 G2/G1 및 Cast/Commit/Preparation/namespace/Time 관련 회귀. G2 65/G1 80 assertion |
| `regression-r2` | exit0 | R2 G5 short snapshot/G34 및 기존 Stack 회귀 |
| `regression-r3` | exit0 | R3 Play 수명 기존68 assertion 및 V1 과정 대조 |
| `verified-r5` | exit0 | R5 실제 입력 콜백·피해 경로 기존30 assertion 및 V1 보강 |
| `travel-r1` | exit0 | R4 Travel 기존96 assertion, 자연 물리/ProductionChecks 포함 |
| `reader-common-tests.json`, `reader-v2-tests.json` | 15+9 통과 | 정상/누락/오류 로그 및 CLI 판정 경계 |

`regression-selected.json`에 재실행된 V1 12개 조건의 과정/결과 PASS를 별도로 연결했습니다. G5 장시간 부하, 다른 Reload 조합, V3의30주기/3세션은 이번 결과에 포함하지 않습니다.

`final-integrity.json`의 시작 해시 대조 결과, 기존 파일 중 V2에서 변경한 것은 `StackBaselineChecks.cs`와 `v02_trace_checks.py`뿐입니다. 신규 파일은 `V02IntegrationChecks.cs`/meta, V2 reader 음성 검사, 이 보고서입니다. 프로덕션·기존 PlayGroundAssets·Packages·ProjectSettings·사용자 점검표·TickerRunner는 동일합니다. 최종 시험 소스와 실행 사본의 해시도 일치합니다. 결과·과정 검증에 사용한 파일의 SHA256은 `evidence-manifest.json`에 기록합니다.

## 과정 대조 중 수정한 시험 구성

다음은 게임 결함 수정이 아니라 시험 준비·oracle·실행 인수 수정입니다. 이전 실패 증거를 삭제하지 않았습니다.

1. Classified callback을 시험하면서 legacy onExpire에 Probe를 연결했던 부분을 onCompleted/onInterrupted로 수정했습니다.
2. 속도0은 시간 만료 전에 MovementBlocked가 될 수 있습니다. 시간 만료 시험은 낮은 양수 속도와 짧은 수명으로 구성하고 도메인에서도 정확한 ExitCause를 검사합니다.
3. 빠른 Projectile은 Switch 후 CC를 적용하기 전에 종료될 수 있었습니다. CC 사례에는 충분한 비행 시간과 `still in flight` 사전 assertion을 두고, Trace sequence에서도 CC 획득이 종료보다 앞서는지 확인합니다.
4. 실제 커서 애셋의 EnemyHit과 Entity-target fixture의 TargetHit을 구분했습니다. 결과 HP만 정상이라고 과정 PASS로 처리하지 않았습니다.
5. 시험 소유 TickerRunner 파괴 후 정리 대기는 게임 Tick에 의존할 수 없습니다. 실시간 deadline으로 Unity 객체가 실제 파괴되었음을 확인한 뒤 증거 완료를 기록합니다.
6. 동기 R1 실행에는 `-quit`, 비동기 Play 검사에는 자체 종료 경계를 사용합니다. R5의 실제 namespace는 `PipelineDelegatedValidation`입니다. 잘못된 실행 인수의 시도는 최종 PASS 근거에서 제외했습니다.

## 제한적 B 계약과 검증기

- B01: V1 증거 DTO를 재사용합니다. assertion FAIL, 완료 여부, 정리 실패, 출력/Trace 오류를 별도로 유지합니다. Driver 결과의 Completed/Failed/Timeout/Incomplete/CleanupFailed는 게임의 과정 판정을 대신하지 않습니다.
- B02: 시나리오/fixture/개별 assertion은 Editor 종료를 하지 않습니다. Batch callback의 `Finish`가 최종 결과를 받고 종료합니다. 일반 개발 Editor에서 실행하는 MenuItem은 없습니다.
- B03: 소유 객체·Definition·이벤트 구독·카메라 복구를 정리합니다. 자원별 정리 실패가 다음 시도를 막지 않으며 증거 저장보다 먼저 시도합니다. 정상 종료는 자연 Destroy 완료까지 확인합니다. 비상 종료에서는 후속 프레임 정리를 관측하지 못했음을 evidenceErrors에 남겨 PASS를 금지합니다.
- B04: 기존 SessionState와 Play callback을 사용합니다. 전체300초, 조건 대기20초 및 논리 Tick 한도를 사용하고, 정리 대기는 실시간만 사용합니다. `RunTimeoutProbe`는 같은 Update deadline에서 Timeout을 유발하며 미완료·exit2를 확인합니다. 외부 강제 종료 또는 진입 전 crash는 완료 산출물 부재로 미완료입니다.
- B05: 독립 CLI와 명시 domain/expected/trace/output 계약을 유지합니다. Unity에서 Python을 호출·설치하지 않습니다.

`test_v02_trace_checks.py`의 기존15개와 `test_v02_integration_trace_checks.py`의 V2 음성9개를 사용합니다. V2 음성 검사는 성공 증거의 임시 복사본만 변형합니다. 잘못된 parent, 누락/중복 요청, 늦은 CC 만료, 대상 교체, 잘못된 종료 원인, Trigger 피해 인과관계 및 불완전 footer를 검사합니다. 근거 누락은 Inconclusive, 입증된 불일치는 Fail이며 독립 도메인 FAIL은 기록 부족으로 낮추지 않습니다.

B 순수 추가 비용은 실측 인시가 아닌 기존 예산 추정입니다. V0 0.75h + V1 2h + V2 연결·추가검증1.25h + 남은 V3 1.25h + V4 0.75h + 여유1h = 7h 추정을 유지합니다. V2 시나리오·물리 시험·JSONL 구현 자체는 원래 자동화 비용이며 B 비용으로 중복 계산하지 않았습니다. 8h 상한·기존 Guard·검증 사본 정책을 유지합니다.

## 재실행 방법과 남은 승인 범위

검증 사본에 기존 marker와 `g1-output-path.txt`를 준비한 후 Unity Batch의 executeMethod로 `ExitLab.V02IntegrationChecks.Run` 및 `ExitLab.V02IntegrationChecks.RunSmoke`를 별도 실행합니다. 두 비동기 진입점에는 `-quit`을 붙이지 않습니다. `RunNatural`, `RunChains`는 원인 분리를 위한 좁은 재실행이며 전체 V2를 대체하지 않습니다. 개발 중인 원본 프로젝트에서 실행하지 않습니다.

```text
python Tools/Validation/v02_trace_checks.py --domain <domain.json> --expected V2.Projectile.Rooted --trace <session.jsonl> --output <judgment.json>
python Tools/Validation/test_v02_trace_checks.py
python Tools/Validation/test_v02_integration_trace_checks.py --manifest <selected-evidence.json>
```

T12의 동일 실행30주기·Drain·용량 pilot, T13의 실제3회 Play 재진입은 V3에 남습니다. H1~H4, 최종 통합 가이드·점검표 개정, 릴리스 완료 판정은 선행 완료로 표시하지 않았습니다. 기존 가이드 및 사용자 체크 내용은 수정하지 않았습니다. V3는 별도 승인 후 진행합니다.
