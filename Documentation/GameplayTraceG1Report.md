# Gameplay Trace G1 완료 보고서

작성일: 2026-11-25. **G1 독립 기록 기반을 완료했습니다.** G2의 전투 기록 지점 연결은 시작하지 않았으며 단계 완료 후 대기합니다. 커밋·push·Version Bump는 수행하지 않았습니다.

## 구현 범위

기존 게임 소스는 수정하지 않고 C#7개 및 meta8개(폴더 meta 포함)를 추가했습니다.

| 새 파일 | 책임 |
|---|---|
| Diagnostics/Runtime/GameplayTrace/TraceRecord.cs | category, 고정 DTO, ID/시계 표현, 설정/health 데이터 |
| 같은 폴더 TraceSession.cs | 세션, 비차단 수집 큐, 단일 IO worker, 실패/누락 집계, 배출·종료 |
| 같은 폴더 TraceRecorder.cs | 예외 격리 facade, config/marker, Play 시작 static 정리 |
| 같은 폴더 TraceIdentityRegistry.cs | reference identity 기반 제한된 weak registry. 게임 Equals/GetHashCode 미호출 |
| 같은 폴더 GameplayTraceSettings.cs | 기본 OFF의 Inspector 설정, 실제 경로/health, 시험 marker 메뉴 |
| Assets/Editor/GameplayTraceEditorLifecycle.cs | Editor Play 종료/reload/종료 시 writer 정리 |
| Assets/ExitLab/Editor/GameplayTraceChecks.cs | 격리 사본 전용 G1 fault/수명/형식 회귀 |

위 표의 Diagnostics 경로 앞에는 `Assets/Scripts/`가 붙습니다. 실제 사용법은 [GameplayTraceUsage](GameplayTraceUsage.md)에 있습니다. 씬에 설정 컴포넌트를 자동 추가하거나 PlayGroundAssets를 수정하지 않았습니다.

## 주요 동작과 경계

- 세션별 UTC+GUID JSONL, CreateNew, UTF-8 BOM 없음. Console 수집에 의존하지 않습니다. 기존 AttackTrace/Console 동작은 그대로입니다.
- JsonUtility는 producer 스레드에서 고정 DTO를 encoding하며 worker에는 이미 완성한 문자열만 전달합니다. 뒤에 DTO가 바뀌어도 큐의 기록은 바뀌지 않습니다. worker에서 Unity API를 호출하지 않습니다.
- record 수/UTF-8 byte 상한, record 크기, 파일 한도를 각각 검사합니다. 큐 포화는 drop-newest이며 producer에 디스크 대기나 종료 Join을 넣지 않습니다. 동기 대기는 명시적인 Close/Play 종료의 최대250ms 범위입니다.
- 필터/configEpoch/coverage, seq gap, encoder/IO 실패, write와 flush 고수위를 분리합니다. 필터 집계는 Record 호출 범위이며 사전 IsEnabled gate로 생성하지 않은 이벤트 수를 추정하지 않습니다.
- footer는 큐를 배출한 뒤 생성하며 health는 BeforeFooter snapshot입니다. 최종 live health는 footer까지 write/flush한 상태를 표시합니다. 오류/전원 장애까지 파일 하나만으로 완전성을 보장한다고 표현하지 않습니다.
- 실제 파일 실패가 gameplay 예외로 전파되지 않습니다. 이전 worker가 닫히지 않았으면 새 writer를 무한히 만들지 않고 WriterUnavailable로 표시합니다. session/path가 달라져 과거 worker가 새 파일에 쓰지 않습니다.
- 한도/미상/중간 활성화 상태를 명시합니다. weak registry는 게임 객체를 강하게 유지하지 않으며 explicit Release 전까지 개수를 보수적으로 셉니다. 실제 게임 생애 연결은 아직 없습니다.

G1의 ScenarioSnapshot은 marker 또는 호출자가 넘긴 scalar만 기록합니다. **HP/DR/Stack/Pending의 자동 snapshot이나 Cast 인과관계 기록은 아직 구현하지 않았습니다.** marker에 이 coverage를 명시하여 데이터가 없는 것을 정상 판정으로 오인하지 않게 했습니다.

## 검증 결과

Unity 6000.3.10f1 격리 사본에서 검증했습니다. 최초 G1 검사65개 통과 후 손실 heartbeat·불변 snapshot·시작 실패 등의 확인을 추가했습니다. 최종 결과는 다음과 같습니다.

| 검사 | 결과 |
|---|---|
| G1 EditMode 전용 | 72 PASS |
| G1 실제 Play 진입/종료 | 3 PASS |
| 독립 JSON reader | 생성된19개 JSONL 형식·session·증가 seq 확인. 의도적으로 비JSON인 충돌 보존 fixture는 제외 |
| 기존 EditMode 통합 | 874 PASS |
| namespace/Editor 도구 | 229 PASS |
| CastLifecycle PlayMode | 68 PASS |
| Stack 주요 / 기준선 | 313 PASS / 24 정상 PASS |
| Travel | 96 PASS |
| 입력·AI·Switch·Trigger | 30 PASS |

최종 여섯 실행(g1/g1-play/stack/cast-play/travel/input)은 모두 종료0입니다. queue record/byte 제한, oversized record, file capacity, startup encoder 실패, 일반 encoder 실패 후 회복, wrong-thread 거부, file path/충돌, write/flush/dispose 실패, close timeout, 이전 worker lease, 주기 flush/health gap, DTO 변경 후 snapshot 불변성을 검사했습니다. 오류를 실제 게임 상태 oracle로 대체하지 않았으며 게임 시계가 바뀌거나 진행되지 않는지도 확인했습니다.

테스트는 실제 디스크 고갈/장치 제거 대신 Stream 실패 주입과 실제 경로/파일 충돌을 조합했습니다. 실제 Play 정상 종료는 확인했지만 Domain Reload ON/OFF 전체 조합에서 장시간 stall과 재시작을 결합한 시험은 G5에 남습니다. G1 hook이 아직 게임에 붙지 않았으므로 전체 gameplay 기록 ON/OFF 동등성과5 Entity10분 성능 통과를 주장하지 않습니다. 기존 초기화 로그와 의도적인 회귀 예외도 전체 로그 무오류 주장과 구분합니다.

## 변경 보존과 근거

시작 기준 기존 Assets/Packages/ProjectSettings 1,083개 파일은 모두 동일 해시로 보존했습니다. 새 파일15개만 추가됐습니다. 원본 C#187개가 검증 사본과 일치하고 meta586개 GUID는 중복 없이 사본 import 결과와 일치합니다. 기존 PlayGroundAssets·씬·프로젝트 설정을 수정하지 않았습니다.

근거는 저장소 상위 `audit-results/gameplay-trace-g1/`의 source-baseline, new-file-manifest, source-verification, initial-g1 로그/결과, 최종 g1-results(72), g1-play-results(3), independent-json-check, regression-results 및 각 실행 로그/종료 코드입니다. 이전 단계 결과 파일은 백업 후 복원했습니다.

원본 Unity는 실행하지 않았습니다. **다음 원본 Unity 실행 시 새 코드의 import·컴파일이 필요합니다.** 현재 씬에 컴포넌트를 붙이지 않았으므로 파일 기록이 자동으로 켜지지는 않습니다. 일반 실행은 OFF를 유지합니다.

G1 완료 후 정지합니다. 다음 작업은 승인 후 **G2 Cast/Commit·공간·효과·피해 기록 연결**입니다.
