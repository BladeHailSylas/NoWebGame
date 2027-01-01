# Gain 4단계 구현 및 사용자 검사

Unity 컴파일과 자동 검사는 아직 실행하지 않았다. 아래 숫자는 판정에 사용할 기대값이다.

## 실행 방법

NoWebGame 루트에서 다음 명령 중 하나를 사용한다. 기존 격리 사본을 재사용할 수 있다.

```powershell
# 기본 6건
.\Tools\Validation\Run-GainStage4.ps1
# 기존 3단계 확장 회귀 11건과 신규 2건
.\Tools\Validation\Run-GainStage4.ps1 -Extended
# 프로세스 공유의 영향을 확인할 때
.\Tools\Validation\Run-GainStage4.ps1 -Extended -Separate
```

Python 직접 실행은 `python -B .\Tools\Validation\run_gain_stage4.py --extended`를 사용한다. 옵션과 환경 오류 처리는 [공통 안내서](Unity-Validation.md)를 따른다. 3단계 실행 명령은 기존 검사 범위를 유지한다.

## 4단계 계약

- GainMechanism은 단일 resource와 양의 정수 amount, onSuccess 목록을 사용한다. 기본 관계는 Self와 Ally이며 부모의 관계 마스크를 자식에게 복사하지 않는다. 자원별 허용 키는 [3단계 계약](Gain-Stage3.md)을 따른다.
- 실제 수신 Tick N에 접수한다. N+1의 Damage 처리와 사망 정리가 끝난 뒤 Gain을 판정한다. Applied와 AcceptedZero만 onSuccess를 한 번 처리한다. 자식은 SkillUtils와 CommandCollector의 기존 대상 선택 및 지연 정책에 따라 독립 실행한다. 자식 Gain도 자체 접수 Tick부터 계산한다.
- 접수한 수치는 시전자 사망이나 파괴로 취소하지 않는다. 사망 후 객체가 남으면 후속을 요청한다. 객체가 파괴되면 MissingCaster로 생략한다. 거부와 폐기는 성공 후속이 없다.
- 자원 계산은 기존 GainData와 StatsContainer가 담당한다. Buff 기반 보정 Stat 연결은 5단계에 남겨 두었다. 임시 AI의 지원 스킬 목록은 그대로 유지했다.

## 신규 시나리오와 판정

| 시나리오 | 확인할 결과 |
|---|---|
| Gain.Flow | Unity 직렬화 파일 gain-skill.asset에서 Health 25 → Mana 7을 다시 불러와 실행한다. 만피에서도 Mana 70 → 77, 같은 경계에서 피해 40 후 회복 25로 HP 985, Mana 84를 기대한다. |
| Gain.Flow 생명주기 | 기본량 0 거부, 수신자 파괴 폐기, 시전자 파괴 후 Shield 11 및 MissingCaster, 사망한 시전자 객체 유지 시 Shield 22와 Mana 91을 확인한다. Mana 자식이 거부돼도 SpecialShield 9가 남는다. |
| Gain.Delivery | Area가 Shield 13을 적용하고 이후 투사체가 SpecialShield 17을 적용한다. Detect 성공과 실패 분기가 각각 Shield 3과 5를 추가한다. |
| Gain.Receivers | 3단계의 권한·생명주기 단언과 함께 직접 수신 요청의 Trace도 판독한다. |

Gain.Flow의 기대 최종 결과는 Applied 7건, AcceptedZero 1건, Rejected 2건, Discarded 1건이다. 성공 후속 요청 4건과 시전자 파괴로 인한 생략 1건을 구분한다.

## 결과 확인

Output의 summary.md와 Attempts를 확인한다. 확장 실행은 13건이 모두 PASS여야 한다. 환경 오류나 미완료는 별도 상태로 남는다. Unity 단언 실패는 v2-driver-result.json과 v1의 시나리오 JSON을, Trace 판독 실패는 해당 메서드 폴더의 *-verdict.json과 v1/trace의 JSONL을 확인한다.

판독기는 gainId와 links.receiptId로 요청을 묶는다. GainRequested → GainDecision → 선택적 GainQueued 이후 GainApplied, GainRejected, GainDiscarded 중 하나만 허용한다. GainApplied의 status가 AcceptedZero이면 actual은 0이다. 성공 후속은 GainChainRequested → ChainRequested → 자식 GainRequested의 명령 ID를 대조한다. 시전자 파괴 시 GainChainSkipped의 reason이 MissingCaster여야 한다. 수신 시계가 없는 즉시 거부는 기존 0번 영수증을 유지하고 관측용 식별자로 구분한다.

이 단계의 자동 검사는 위 시나리오에 한정한다. 전체 대상 조합, 반복 세션, 대량 처리 및 Trace 설정 간 동등성은 6단계 통합 회귀 대상이다.
