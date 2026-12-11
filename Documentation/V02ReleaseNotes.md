# NoWebGame v0.2 — 코어 시스템 안정화

버전 갱신일: 2026-12-11. 사용자 승인에 따라 Unity `PlayerSettings.bundleVersion`을 **Alpha 0.1 → Alpha 0.2**로 갱신했습니다. 기존 Alpha 표기 규칙을 유지하며 마일스톤 명칭은 v0.2입니다. Git 커밋·태그·push, 실행 파일 빌드·배포는 수행하지 않았습니다.

## 주요 변경

- Cast 준비·확정과 Target/Origin/Destination, 루트 Mana/CD, Pending 취소 및 Switch 소비 계약 정리.
- StackKey 총량 기반 Buff, Key별 CC 기여, Triggerable 준비·전체 소비·직접 실행 및 수명 정리 개선.
- 기술 입력·실행 파이프라인 정리, 파일 분리·디렉터리 및 NoWebGame namespace 이관.
- DR 소수점 절삭 수정. 기존 곱셈 합성과 잔여 피해 배율 하한0.15 유지.
- Gameplay Trace의 구조화 JSONL·실행/상태 식별자·기록 건전성 관측 및 자동 회귀 자산 확보.
- Dash의 기본 볼록 Collider 시작 벽 접촉에서 이탈·평행 이동 허용. 벽 진입 차단과 Projectile 계약 유지.
- 임시 AI의 대상 보유 시 공격75%/이동25% 선택과 관련 검사 갱신. 진단용 TraceOwner 부재·파괴 시 사망 콜백 안전성 확인.

## 최종 검증

- H1~H4: 사용자 확인 PASS. 실제 입력·화면·조작, 보존형 Switch/Triggerable 대표 시행, PC 타이머 기준10분 이상 복합 전투, 입력 재개 및 유한 효과 정리 관측을 포함합니다.
- 선택34프로필 / 8,908 assertions: 과정·결과 모두 PASS. 마지막 검증에서10프로필 재실행, 직전21프로필 및 기존 T13 3프로필을 영향 분석에 따라 재사용하고 JSONL을 다시 대조했습니다. 전수 새 실행이나 단순 Trace 단독 판정은 아닙니다.
- AI 검사51 assertions, 소유자 null/정상/파괴의 사망 콜백, Cast·입력, 사망 구간 포함 연속30주기 및302Tick Drain 통과. Dash 최종197항목 근거 유지.
- [최종 수정·검증 보고서](V02FinalRegressionFixReport.md), [최종 점검표](V02PlaytestChecklist.md), [Coverage](V02ValidationV4Coverage.md)에 상세 범위와 근거를 연결합니다. 이전 실패 이력은 삭제하지 않았습니다.

검증 후보 fingerprint는 `7ece9ad32f88c62e8ed50d72274f3a4d034c38b577596838e490745a9ddc380a`입니다. 갱신 직전 파일 hash를 대조해 해당 후보 이후 추가 변경이 없음을 확인했습니다. 이번에는 버전 문자열과 문서만 변경했으며, 코드·애셋·기타 프로젝트 설정은 보존했습니다. 그 차이는 `audit-results/v02-version-bump-20261211/final-integrity.json`에 기록합니다. 메타데이터 변경에 따른 전체 게임 회귀나 Unity Editor 실행·빌드는 반복하지 않았습니다.

기존 Trace의 `applicationVersion: Alpha 0.1`은 시험 당시 사실이므로 수정하지 않습니다. Unity가 새 설정을 로드한 이후 생성하는 Trace는 기존 `Application.version` 기록 경로를 통해 Alpha 0.2를 사용합니다. 새 버전의 Trace를 실제 생성·검증한 것으로 간주하지 않습니다.

## 알려진 한계와 후속 범위

- 사망 표시/Pending 취소와 자동 비활성화·파괴는 별개입니다. T12는 승인된 Driver 명시 파괴를 사용하며 자동 사망→파괴 정책을 새로 보장하지 않습니다.
- Dash의 깊은 시작 겹침 및 Polygon/Composite/Edge 접촉은 보수적으로 차단합니다. 복합 지형 탈출·벽 슬라이딩은 포함하지 않습니다.
- 임시 AI는 지원하는 Attack 구성에 한정됩니다. Player 외 Variable 소비·공유 Spec 독립성은 이번 수동 시험에서 관측하지 않았으며, 실행하지 않은 조건을 수동 PASS로 확대하지 않습니다.
- Trace footer는 출력 큐 정리이며 게임 상태 전체 Drain의 증거가 아닙니다. 화면·입력 및 종료 정리는 사용자 관측과 구분합니다.
- 자동 검사는 검증 사본에서 실행합니다. 기존 일부 메뉴의 씬 교체·Guard 불일치 위험은 남아 있으며, 일반 작업 Editor용 검증 툴화는 후속 과제입니다.

버전 갱신 이후 새로운 코드·애셋·설정 변경은 별도 영향 검토 대상입니다. Git 커밋·push·배포는 사용자의 후속 요청 범위에서 진행합니다.
