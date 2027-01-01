# Gain 6단계 통합 회귀

5단계 Extended 15건과 6단계 Extended 재검사 26건이 모두 PASS다. [수동 기록지](Gain-Stage6-Manual.md)의 M1~M5 총 7개 행도 PASS로 확정해 2027-01-01 Gain 구현 및 검증을 완료했다. 아래는 재현 절차다.

## 실행

NoWebGame 루트에서 실행한다. 기존 사본을 재사용한다.

```powershell
# 전체 회귀 26건
.\Tools\Validation\Run-GainStage6.ps1 -Extended

# 기본 12건
.\Tools\Validation\Run-GainStage6.ps1

# 묶음 실행의 영향을 비교할 때만 사용
.\Tools\Validation\Run-GainStage6.ps1 -Extended -Separate
```

Python은 `python -B .\Tools\Validation\run_gain_stage6.py --extended`를 사용한다. [공통 실행기](Unity-Validation.md)의 캐시, 재시도 및 미실행 항목 복구 정책을 따른다. 세션 비교와 과거 검사 진입점은 정적 상태 공유를 피하기 위해 독립 프로세스에서 실행하므로 5단계보다 시간이 더 걸린다.

## 완료 조건 대조

| 범위 | 검사 및 기대 결과 |
|---|---|
| 6.3 순서 역전 | Gain.Order에서 동일·상이 시전자 × 정순·역순 × 지연 0·2의 8조합을 검사한다. 명령 수집 후 실제 접수 Tick을 피해와 Gain 양쪽 Trace로 대조한다. 매 조합에서 HP 30은 40 피해 후 사망하고 20 회복을 거부한다. 만피 100은 40 피해 후 80이다. Shield 30은 피해 이후 HP 60 위에 남는다. |
| 자원 순서 | HP 80에서 15 → 20은 실제 15와 5, 초과 15다. 역순은 실제 20과 0, 초과 15다. MP 5에서 10 회복 접수 직후 비용 10은 실패하고 다음 Tick MP 15에서 성공한다. |
| 정지와 재시작 | Gain.Restart가 한 Play Mode에서 TickerRunner와 전투 월드를 세 번 생성·파괴한다. 정지 중 두 번의 업데이트를 지나도 변화가 없다. HP 90에서 25 회복은 실제 10·초과 15, 후속 1회다. 허용 키 없는 대상은 거부한다. 종료 시 대기 중인 Mana 1건은 폐기되고 다음 세션으로 넘어가지 않는다. |
| 간접 전달 | Gain.Paths에서 Area가 두 대상에게 생성 시와 15 Tick 뒤에 각각 Shield 11을 지급한다. 각 대상은 22가 된다. 자기 재탐색은 7, Owner 부재와 ExitPosition 점 대상은 지급 0이다. 기존 Gain.Delivery에서 투사체와 Detect 양쪽 분기를 확인한다. |
| Trace 동등성과 대량 처리 | Gain.Sessions는 Trace 꺼짐·켜짐 각각 독립 시계 30개를 만든다. 29 × 16건과 마지막 32대상 × 4회 × 4자원으로 976건을 확정하고 종료 직전 요청을 매회 1건씩 폐기한다. 모드별 1,006개 결과가 순서까지 일치하고 매번 대기 0이어야 한다. |
| 기존 행렬 | [3단계](Gain-Stage3.md)의 64개 권한 조합·수명, [4단계](Gain-Stage4.md)의 수치·성공 후속·시전자 파괴, [5단계](Gain-Stage5.md)의 보정·만료·자연 재생을 재사용한다. RunGain에서 Died 재진입, 예외와 세션 종료, 수치 경계, 보호막 소진 순서를 다시 판독한다. |
| 기존 계약 | Extended는 기존 15건과 6단계 4건에 EntityRelationChecks, TargetContractChecks, RelativeTargetPipelineChecks, CastCommitChecks, StackBuffChecks, StackTriggerChecks의 Run 및 GameplayTraceIntegrationChecks.RunShort를 더한다. 기존 검사 중 에셋을 쓰는 항목도 격리 사본에서만 동작한다. |

## 증빙과 결과 구분

1. Output의 summary.md와 summary.json에서 26건의 최종 상태와 종료 코드 0을 확인한다. Attempts에서 resume·retry를 구분한다. 기능 실패와 환경 오류가 남으면 통과로 기록하지 않는다.
2. 각 항목의 v1 아래 단언 JSON과 Trace, 상위 폴더의 verdict JSON을 함께 확인한다. 기존 검사 어댑터는 legacy.txt 또는 g5-short-results.txt와 g34-results.txt를 보관한다.
3. GainRegressionChecks.RunSessions의 off-results.csv와 on-results.csv 열은 세션, 순번, 접수 Tick, 자원, 요청량, 상태, 사유, 전후값, 실제량, 초과량 순서다. 두 cost.csv에서 stepStopwatchTicks × 1000 / frequency로 Step 소요 ms를 비교한다. 요청 생성과 파일 기록은 제외한다. 다른 사양의 절대 시간을 합격 기준으로 삼지 않는다.
4. 기본 검사에는 test_v02_trace_checks.py가 포함된다. Extended의 V02IntegrationChecks.Run은 해당 실행의 15개 통합 증빙으로 test_v02_integration_trace_checks.py를 실행한다. Attempts의 마지막 증빙 폴더에서 reader-manifest.json과 각 py.log를 확인한다.
5. 같은 폴더의 archive-status.json은 기존 보관본을 이용한 판독기 회귀만 나타낸다. 저장소 상위 G0/logs의 T12·T13과 audit-results/v02-final-20261211/smoke/v1의 V4 증빙이 있을 때 각각 v03·v04 판독기 변조 검사를 실행한다. 해당 자료가 없으면 NOT_EVALUATED로 남긴다. 보관본 판독 실패는 FAIL이다. 이 결과로 현행 코드가 외부 씬의 30주기·3회 Play 재시작·Trigger 에셋 검사를 새로 통과했다고 판단할 수 없다.
6. [수동 검증 절차](Gain-Stage6-Manual.md)에서 실제 입력, 화면, Play 재시작 및 장시간 관찰을 별도 기록한다. 자동 결과와 수동 항목별 판정을 구분한다. 외부 PGBattlefield와 Trigger 검증 에셋은 현재 자동 동기화 대상에 없으며 새 실행 결과는 미판정이다.
