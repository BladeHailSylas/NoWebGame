# Gain 5단계 보정 Stat과 Buff 수명

작성 시점에는 4단계까지 사용자가 통과를 확인했다. 이번 단계의 Unity 컴파일과 자동 검사는 아직 실행하지 않았다.

## 실행

NoWebGame 루트에서 실행한다. 4단계와 같은 격리 사본을 재사용할 수 있다. 신규 검사를 실행하려면 5단계 진입점을 사용한다.

```powershell
# 기본 8건
.\Tools\Validation\Run-GainStage5.ps1
# 4단계 확장 13건과 신규 2건
.\Tools\Validation\Run-GainStage5.ps1 -Extended
# 묶음 실행과 비교할 때
.\Tools\Validation\Run-GainStage5.ps1 -Extended -Separate
```

Python은 `python -B .\Tools\Validation\run_gain_stage5.py --extended`를 사용한다. 옵션과 예외 재시도는 [공통 안내서](Unity-Validation.md)를 따른다. Output의 summary.md에서 15건 모두 PASS인지 확인한다. Attempts는 재시도와 미실행 항목 복구를 포함하므로 15줄을 넘을 수 있다.

## 콘텐츠 설정

기존 BuffDefinition의 Type을 선택하고 Value에 한 Stack당 정수 백분율의 크기를 입력한다. 감소 효과는 ReduceGain을 선택한다. 기존 byte 필드와 EffectType 번호를 보존했다. 감소 옵션은 아래 네 종류에만 작동한다.

| Type | 적용 대상 | 예시 |
|---|---|---|
| HealBoost | 제공자가 주는 Health | Value 20은 +20% |
| HealthGainBoost | 수신자가 받는 Health | Value 25와 ReduceGain은 −25% |
| ShieldBoost | 제공자가 주는 Shield | Value 50은 +50% |
| ShieldGainBoost | 수신자가 받는 Shield | Value 10과 ReduceGain은 −10% |

실제 콘텐츠에는 StackMechanism과 BuffDefinition을 사용한다. 지속 시간과 수량은 기존 Stack 예약과 maxStacks를 따른다. 같은 Key를 갱신하면 저장된 기여를 교체한다. 만료와 제거는 기록된 기여만 사라지게 한다. Reset은 살아 있는 Stack을 보존한다. 별도의 Gain 타이머는 생성하지 않는다. Stack을 거치지 않는 직접 보정은 격리 배치 Editor의 테스트용으로만 등록한다.

제공자와 수신자의 각 활성 기여를 접수 시 합산해 P와 R로 저장한다. Self에도 두 역할을 적용한다. 보정량은 `floor(기본량 × max(0,100+P) × max(0,100+R) / 10000)`이다. 중간 반올림은 없다. 합산 보정률 또는 결과가 int 표현 범위를 넘으면 OutOfRange로 거부한다. 보정 후 0은 AcceptedZero다. SpecialShield와 Mana, 자연 재생은 보정 대상에서 제외한다.

## 완료 조건별 기대값

| 시나리오 | 확인할 결과 |
|---|---|
| Gain.Boosts | 격리 결과 폴더에 health-gain-reduction.asset을 저장하고 재로드한다. 실제 StackMechanism으로 지급한 제공 +20%와 수신 −25%가 기본량 100에 대해 Health와 Shield 모두 90으로 적용된다. |
| 역할 분리 | 제공만 적용하면 120, 수신만 적용하면 75, Self에 두 역할을 적용하면 90이다. SpecialShield와 Mana는 각각 100이다. |
| 재생과 성공 후속 | 테스트 객체의 재생량을 8과 3으로 설정해 TickRegen을 호출한다. HP와 MP가 그대로 8과 3 증가한다. 수신 −25%와 −75%를 합산한 회복은 실제 0이며 Mana 7 후속을 한 번 요청한다. |
| Gain.BuffLifetime | ShieldBoost +50%의 만료 Tick에 만료 처리보다 먼저 접수한 100은 다음 Tick에 150이 된다. 이후 보정 없이 접수한 100은 접수 뒤 Buff를 추가해도 100이다. 최종 Shield는 250이다. |
| 네 Stat의 공통 수명 | 12 → 24 갱신, 예약 1개 유지, Reset 후 24 유지, 이전 만료 시각 통과, 갱신된 만료 시각에 0을 확인한다. 다시 24 → 15로 교체한 뒤 정의 값이 바뀌어도 제거 시 0이 된다. 직접 효과 −10의 추가·제거도 확인한다. |
| AP·DR | AP 20%와 DR 30%가 각각 관통률 0.2와 잔여 피해 배율 0.7을 유지한다. |

Unity 수치 단언과 별도로 Trace에서 요청별 providerPercent와 receiverPercent가 바뀌지 않는지, 최종 결과가 하나인지, 적용량과 초과량이 보존되는지 확인한다. Stack 이벤트의 gainBefore와 gainAfter로 기여 변화도 비교한다. 실패 시 해당 메서드의 v2-driver-result.json, v1의 단언 JSON, *-verdict.json과 Trace를 함께 확인한다.

이번 검사는 5단계의 동작과 기존 회귀 항목에 한정한다. 6단계의 반복 세션·대량 처리 및 Trace 설정별 동등성 판정은 별도로 진행한다.
