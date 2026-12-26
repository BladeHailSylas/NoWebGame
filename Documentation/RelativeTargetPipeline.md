# v0.3 상대 관계 기반 타깃 선택

## 실행 계약

`NewMechanism`은 버전 1과 유효한 `targetRelations`를 요구합니다. 버전이 누락된 데이터는 0으로 읽히며 실행을 거절합니다. 관계 값 0인 `None`은 유효한 정책입니다. 구형 YAML은 [에셋 이행 안내](TargetMaskMigration.md)를 참고하십시오.

런타임에서 새 객체를 만들면 `ConfigureRelativeTargets(TargetRelationMask.Enemy)`처럼 각 노드의 관계를 명시합니다. 부모 설정을 자동으로 상속하지 않습니다. `INewMechanism`을 직접 구현하는 경우 `IRelativeTargeting`으로 유효한 정책을 제공해야 합니다.

`INewMechanism.Mask`, `SkillCommand.Mask`, `TargetRequest.TargetMask` 및 관련 생성자 인수는 제거됐습니다. 새 코드는 `TargetPolicy`를 사용합니다. 지형 및 이동 장애물의 물리 LayerMask는 유지됩니다.

## 선택과 명중

- 커서의 모든 Collider 후보를 찾고 가장 가까운 부모 Entity로 정규화합니다. 관계·targetable·활성·사거리를 검사한 뒤 적합 후보를 고릅니다. 후보가 겹쳐도 첫 부적합 Collider 때문에 탐색을 끝내지 않습니다. 같은 거리에서는 Entity 인스턴스 번호로 순서를 정합니다.
- 물리 검색은 AllLayers로 넓게 수집하고 Caster 기준 관계 필터를 적용합니다. 전역 Physics2D Trigger 설정은 유지합니다. 관계 Flags를 Physics2D LayerMask 인자로 사용하지 않습니다.
- requireRetarget 자식은 자신의 TargetPolicy로 재탐색합니다. 상속 Target은 다시 탐색하지 않으며 Damage/Stack의 실제 적용 시 자식 관계 Mask를 검사합니다. Detect 관계 실패는 onNotFound로 전달합니다.
- TowardsSelf 선택은 Self 비트가 필요합니다. None이어도 좌표 이동/연출 및 Dummy/Switch 같은 제어 흐름은 가능합니다. Entity에 직접 적용할 효과와 물리 명중은 발생하지 않습니다.
- Area는 한 활성 주기당 Entity 한 번, Ray/Melee는 한 실행당 한 번 명중합니다. Hitscan은 벽 이전의 첫 허용 Entity를 선택합니다. 거부 Entity는 뒤의 적을 가리지 않습니다.
- Projectile/Dash는 이동 중 Cast와 도착 Overlap 모두 같은 관계 판정을 사용합니다. 벽이 같은 거리에 있으면 벽이 우선합니다. 이동체 본체는 제외하지만 별도 투사체의 Caster는 Self 설정에 따라 명중 가능합니다.
- 거부된 지정 Entity 위치에 도달해도 관계 거부 자체로 명중/종료를 만들지 않습니다. 수명 종료·취소·대상 소실 등 기존 계약으로 종료합니다. 허용된 Entity인데 실제 Collider 접촉이 없으면 TargetNotHit입니다.
- 일반 이동/Teleport의 차단 규칙은 유지합니다. 물리 충돌 매트릭스나 Collider 설정에 의한 실제 이동 제한은 관계 Mask와 별도입니다.
- 기존 `ExitCause.EnemyHit` 숫자와 이름은 호환성을 위해 유지합니다. 새 경로에서는 지정 대상 외의 **허용 Entity 명중**을 뜻하므로 Ally/Neutral도 이 사유가 될 수 있습니다. 지정 대상은 TargetHit입니다.

## 피해·소환

InteractionFilter는 직접 피해와 스킬 피해에 공용 관계 API를 사용하고, Owner 수신 허용은 별도 우선 조건으로 유지합니다. Self는 허용, Ally/Unrelated는 차단, Enemy/Neutral/Owner는 기존 허용 변수를 요구합니다. 정보가 부족한 Entity는 Unknown으로 거부하고, 출처 없음/비Entity 환경 피해만 AllowNeutralDamage 호환 분기로 처리합니다.

새 SummonMechanism은 생성 시 소환자의 Layer와 관계 프로필을 복사합니다. Owner는 원래 소환자이며 Entity 정체성은 별개입니다. 이후 소환자의 소속 변경을 추종하지 않습니다. 독립 기술의 Caster는 그 기술을 실행한 소환체이며 Owner로 치환하지 않습니다.

## 로그와 검증

AttackTrace의 `targetVersion`, `relations`, 실제 `queryLayers`를 함께 확인하세요. 미설정 자식은 등록하지 않으며 정상 미발견과 구분합니다.

- Edit Mode 메뉴: `Tools > ExitLab > Check Relative Target Pipeline`
- batch 메서드: `ExitLab.RelativeTargetPipelineChecks.Run`
- Play Mode 전용 batch: `ExitLab.RelativeTargetPlayModeLauncher.Run` (`-quit` 없이 실행)

검사는 저장된 Scene 옆의 임시 Scene 또는 별도 검증 사본에서 수행하며, 원본 에셋을 저장하지 않습니다. Play Mode batch는 분리된 검증 사본에서만 실행합니다. 결과 파일은 프로젝트 상위의 `target-stage2-tests.txt`, `target-stage2-playmode-tests.txt`입니다.

구형 물리 비트는 런타임에서 해석하지 않습니다. 기존 0→None을 지켜야 하므로, 부모만 명중하더라도 None인 자식 효과는 실행되지 않을 수 있습니다.
