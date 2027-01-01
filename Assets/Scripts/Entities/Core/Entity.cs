using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Moves;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Interaction;
using NoWebGame.Systems.Data;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Entities.Relations;
using System;
using JetBrains.Annotations;



using UnityEngine;

namespace NoWebGame.Entities.Core
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Systems.Data", "Assembly-CSharp", "Entity")]
    public abstract class Entity : MonoBehaviour, IEntity
    {
        // 진단 snapshot만 사용합니다. 미지원 Entity는 null을 반환하며 게임 제어 API가 아닙니다.
        internal virtual Combat.Runtime.Context TraceContext => null;
        public bool targetable = true;
        [CanBeNull] public Transform Owner;
        [SerializeField, Tooltip("관계 판정의 정보 출처입니다. 기존 Entity는 LegacyLayer를 사용합니다.")]
        private EntityRelationProfile relationProfile = EntityRelationProfile.LegacyLayer;

        /// <summary>소속 정보의 지정 방식. targetable 및 Owner와 독립적으로 사용합니다.</summary>
        public EntityRelationProfile RelationProfile
        {
            get => relationProfile;
            set => relationProfile = value;
        }
        public void ApplyStack(StackKey key, long tick, int amount = 1, StackMetadata metadata = default)
        {
        }

        public void RemoveStack(StackKey key, long tick, int amount = 0)
        {
        }

        // 지원하는 구현체만 수신 필터를 연결한다. 인터페이스와 Entity 참조 모두 이 경로를 사용한다.
        internal virtual InteractionFilter GainFilter => null;
        internal GainReceipt ReceiveGain(Entity source, GainResource resource, int amount, TargetRelationMask relations, GainFollowUp follow = null)
        {
            var filter = GainFilter;
            if (filter == null)
                return GainEvents.Reject(new GainData(resource, amount,
                    sourceId: source ? source.GetInstanceID() : 0, follow: follow),
                    GainReason.Unsupported, this ? transform : null);
            if (filter.TargetDead) return filter.RejectDead(resource, amount, follow);
            return filter.FilterGain(source, resource, amount, relations, follow);
        }

        public GainReceipt GainHealth(Entity source, int amount, TargetRelationMask relations = TargetRelationMask.Self | TargetRelationMask.Ally) =>
            ReceiveGain(source, GainResource.Health, amount, relations);
        public GainReceipt GainShield(Entity source, int amount, TargetRelationMask relations = TargetRelationMask.Self | TargetRelationMask.Ally) =>
            ReceiveGain(source, GainResource.Shield, amount, relations);
        public GainReceipt GainSpecialShield(Entity source, int amount, TargetRelationMask relations = TargetRelationMask.Self | TargetRelationMask.Ally) =>
            ReceiveGain(source, GainResource.SpecialShield, amount, relations);

        public void TakeDamage(DamageData data)
        {
        }
        public void TryRemoveStack(SwitchVariable sv)
        {
            
        }

        public void Die() {}
    }
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Systems.Data", "Assembly-CSharp", "EntityEvents")]
    public sealed class EntityEvents
    {
        public event Action<StackKey, int> OnStackApplied;
        public event Action<StackKey, int> OnStackRemoved;
        public event Action<DamageData> OnDamaged;

        public void RaiseStackApplied(StackKey key, int amount)
            => OnStackApplied?.Invoke(key, amount);

        public void RaiseStackRemoved(StackKey key, int amount)
            => OnStackRemoved?.Invoke(key, amount);

        public void RaiseDamaged(DamageData delta)
            => OnDamaged?.Invoke(delta);
    }

}
