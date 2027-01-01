# Gain 6단계 수동 검증 기록지

현재 모든 행은 미판정이다. 자동 검사와 별도로 실제 입력 장치, 화면, Play Mode 재진입, 장시간 메모리를 관찰한다.

## 준비와 안전한 종료

1. [6단계 실행 안내](Gain-Stage6.md)에 따라 별도 출력 루트로 `.\Tools\Validation\Run-GainStage6.ps1 -Extended -OutputRoot "$HOME\Gain6Manual"`을 실행한다. 종료 후 콘솔의 **Project** 경로를 Unity Hub에 추가하고 Unity 6000.3.10f1로 연다. Output은 결과 디렉터리다. 원본에는 검증 마커를 만들지 않는다.
2. Assets/Scenes/Battlefield.unity를 열고 현재 씬을 별도 이름으로 복제한다. Player가 참조하는 CharacterSpec을 복제해 해당 Player에만 연결한다. 복제본의 baseHp와 baseMana를 100, baseHpGen과 baseManaGen을 0으로 둔다. AllowHealthGain, AllowManaGain, AllowAllyBenefit이 각각 한 번씩 연결되어 있어야 한다. 보정 Buff는 제거한다. 자동 공격하는 Enemy들을 비활성화하고 TickerRunner 하나, 활성 PlayerEntity 한 명과 카메라를 확인한다.
3. Console의 Collapse를 끄고 Game 뷰와 Console을 함께 녹화한다. Play 후 **ExitLab → Gain** 메뉴가 작동해야 한다. 메뉴의 20은 내부 자원 단위다. 로그의 before, received, next를 요청 번호별로 대조한다. S는 Shield, SS는 SpecialShield다. 각 조작 뒤 next 로그를 기다린다. 화면 프레임과 전투 Tick을 같은 단위로 취급하지 않는다.
4. 각 M 항목은 별도의 Play로 시작한다. 관련 없는 전투, 초기 오류, 유실된 입력이나 로그가 있으면 원인을 적고 미판정으로 남긴다. 검증 후 Play를 종료하고 Editor를 닫는다. 수동 변경 사본을 자동 회귀에 재사용하려면 해당 출력 루트에 -Clean을 지정해 새 사본을 만든다. 필요한 자료는 Results에 별도로 보관한다.

## M1. 실제 입력과 회복 화면

1. Game 뷰를 클릭하고 WASD 또는 방향키로 움직인다. 좌클릭을 눌렀다가 놓아 평상시의 공격 동작을 기록한다.
2. **ExitLab → Damage → Player hit 20**을 한 번 실행한다. HP가 100에서 80으로 바뀐 뒤 **ExitLab → Gain → Health 20**을 한 번 실행한다.
3. 다시 이동과 공격을 반복한다. HP 표시가 있다면 최소 다섯 프레임 이상 녹화해 수치와 표시가 수렴하는지 확인한다.
4. 만피에서 Health 20을 한 번 더 실행한다.

기대 결과는 HP 80 → 접수 80 → 다음 Tick 100이다. 만피 요청은 queued=True이고 다음 Tick도 100이다. 이동·공격 입력이 사라지거나 중복되지 않아야 한다. HP 표시 자체가 없으면 수치와 입력만 판정하고 표시 항목은 미판정으로 남긴다.

## M2. 보호막 적용 순서와 소진 표시

1. HP 100, S 0, SS 0에서 **Gain → Shield 20 and hit 20**을 선택한다. 하나의 메뉴 호출이 같은 Tick에 보호막과 피해를 접수한다.
2. 다음 Tick에 HP 80, S 20, SS 0을 확인한다. **Gain → SpecialShield 20**으로 SS 20을 만든다.
3. **Damage → Player hit 20**을 세 번 실행한다. 매번 다음 Tick의 로그를 확인하고 나서 다음 조작을 한다.

기대값은 순서대로 (HP, S, SS) = (80,20,0), (80,0,0), (60,0,0)이다. 보호막 표시가 있다면 차감 순서와 잔상이 남는지 확인한다. 해당 표시가 없을 때는 수치만 판정한다.

## M3. 키보드 시전과 Mana

1. 테스트용 SkillData를 복제해 Player의 Skill1에 연결한다. ManaCost 30, TowardsSelf, Self 허용, 지연과 재사용 대기 0으로 설정한다. 루트에 GainMechanism을 지정하고 Shield 1, 빈 onSuccess를 사용한다.
2. Play 직후 Game 뷰에서 왼쪽 Shift를 한 번 눌렀다가 놓는다. 시전이 완료된 뒤 **Gain → Mana 20**을 선택한다.
3. 다음 Tick을 기다려 Mana 20을 다시 실행한다. 동일 키를 한 번 더 눌렀다가 놓고 이전과 같은 방식으로 수치를 기록한다.

첫 Mana 요청 로그의 before는 MP 70, S 1이다. 접수 직후 MP 70, 다음 Tick 90이다. 두 번째 요청 후 100에서 멈춘다. 재시전 후에는 MP 70, S 2가 된다. 키 설정이 다른 환경에서는 현재 Input Actions의 Player/Skill1 바인딩을 기록한다.

## M4. 사망 직후와 세션 재시작

1. 원래 준비 상태에서 Shield 20을 지급한다. **Damage → Player lethal**을 실행해 사망을 확인한다.
2. 객체가 남아 있으면 Health 20을 실행한다. 이동·공격·스킬 입력을 각각 시도한다. 객체가 이미 제거되었다면 메뉴 호출을 생략하고 파괴 프레임을 기록한다.
3. Play를 종료하고 같은 씬에서 다시 시작한다. M2의 첫 조작으로 초기 상태와 첫 결과를 확인한다. 총 3회 반복한다.

사망한 대상은 Gain으로 부활하지 않으며 새 행동을 시작하지 않는다. 객체가 남은 경우 사망 거부를 확인한다. 파괴된 경우 직접 거부 확인은 미판정이다. 매 재시작의 before는 HP 100, MP 100, S 0, SS 0이며 다음 Tick은 HP 80, S 20이다. 이전 회차의 예약, 중복 실행, Ticker 중복 오류가 없어야 한다. 초기 AllowEnemyDamage 공개 전의 적 피해 거부는 합의된 허용 동작이다.

## M5. 장시간 성능과 잔여 참조

1. 별도 Play에서 Profiler의 CPU Usage와 Memory를 켜고 Deep Profile은 끈다. 2분 준비 후 Console을 정리하고 동일한 정지 장면에서 초기 사용량을 기록한다.
2. 20분 동안 5분 간격으로 같은 작업을 반복한다. Player hit 20 → Health 20 → Shield 20 → Player hit 20을 한 묶음으로 10회 수행한다. 각 조작은 다음 Tick 이후 진행한다. 마지막에 HP 100과 보호막 0을 확인한다.
3. 각 구간 종료 후 30초간 입력을 멈춘 상태에서 GC Alloc, 관리 힙 사용량, 프레임 시간, 오류 개수 및 살아 있는 Player·Ticker 수를 기록한다. 로그 버퍼와 Profiler 자체 사용량을 구분한다. 가능하면 Memory Profiler 스냅샷의 참조 경로를 비교한다.
4. Play 종료와 재진입을 3회 반복한다. 같은 장면으로 돌아온 뒤 이전 캐릭터, 후속 명령, Gain 대기 항목의 참조가 남는지 확인한다.

반복마다 같은 자원 상태로 복귀하고 중복 지급이나 누적 지연이 없어야 한다. 이전 월드의 객체가 계속 늘면 참조 경로와 스냅샷을 보관한다. 단순한 예약 메모리 증가만으로 누수를 확정하지 않는다. 수집 자료가 부족하면 장기 메모리 판정은 보류한다.

## 결과표

날짜, Unity 버전, 장치, Project와 Output 경로, 실행 조건 및 영상 파일명을 함께 기록한다. 실패는 재현 순서와 최초 오류를 포함한다.

| 항목 | 판정 | 실제값·관찰 | 증빙 경로 |
|---|---|---|---|
| M1 입력·회복 | 미판정 | | |
| M1 HP 표시 | 미판정 | | |
| M2 보호막 수치 | 미판정 | | |
| M2 보호막 표시 | 미판정 | | |
| M3 키 시전·Mana | 미판정 | | |
| M4 사망·재시작 | 미판정 | | |
| M5 시간·메모리 | 미판정 | | |
