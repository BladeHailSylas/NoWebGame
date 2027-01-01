using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Entities.Core;
using NoWebGame.Moves;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Targeting;
using NoWebGame.Diagnostics.Runtime;
using NoWebGame.Entities.Relations;






using UnityEngine;

namespace NoWebGame.Combat.Interaction
{
    public class InteractionFilter
    {
        // NamespaceTypeMap이 과거 타입 이름을 해석할 수 있도록 선언만 보존합니다.
        // 실제 피해 판정은 EntityRelationResolver를 사용합니다.
        private enum RelationType { Self, Owner, Ally, Enemy, Neutral }

        private readonly Entity _entity;
        private readonly StatsBridge _stats;
        private readonly StackManager _stack;
        private readonly VariableStorage _storage;

        public InteractionFilter(Entity entity, StatsBridge stats, StackManager stack)
        {
            _entity = entity;
            _stats = stats;
            _stack = stack;
            _storage = _stack.Storage;
            _stats.GainPolicy = this;
        }

        internal bool TargetDead => _stats.IsDead;

        internal GainReceipt RejectDead(GainResource resource, int amount, GainFollowUp follow = null) =>
            _stats.RequestGain(new GainData(resource, amount, follow: follow), GainReason.Dead);

        // 직접 수신도 관계 검사를 건너뛰지 않는다. Self와 다른 Ally는 별개다.
        internal GainReceipt FilterGain(Entity source, GainResource resource, int amount, TargetRelationMask relations, GainFollowUp follow = null)
        {
            if (TargetDead) return RejectDead(resource, amount, follow);
            var relation = EntityRelationResolver.Resolve(source, _entity);
            var reason = !source ? GainReason.MissingSource :
                !TargetRelationMasks.Allows(relations, relation) ? GainReason.RelationDenied : GainReason.None;
            // 수신 시점에 두 역할을 독립적으로 읽는다. Self도 제공·수신 보정을 모두 적용한다.
            long provider = 0, receiver = 0;
            if (reason == GainReason.None && amount > 0)
            {
                var origin = source.GainFilter?._stats.Stats;
                if (resource == GainResource.Health)
                {
                    provider = origin?.HealBoost ?? 0;
                    receiver = _stats.Stats.HealthGainBoost;
                }
                else if (resource == GainResource.Shield)
                {
                    provider = origin?.ShieldBoost ?? 0;
                    receiver = _stats.Stats.ShieldGainBoost;
                }
                if (provider < int.MinValue || provider > int.MaxValue || receiver < int.MinValue || receiver > int.MaxValue)
                {
                    reason = GainReason.OutOfRange;
                    provider = receiver = 0;
                }
            }
            var data = new GainData(resource, amount, (int)provider, (int)receiver, relation,
                source ? source.GetInstanceID() : 0, follow);
            return _stats.RequestGain(data, reason);
        }

        // 접수 및 적용 시 같은 키를 확인한다. 시전자 파괴 후에도 접수 당시 관계를 유지한다.
        internal GainReason CheckGain(in GainData data)
        {
            if (TargetDead) return GainReason.Dead;
            if (!_entity || !_entity.isActiveAndEnabled || !_entity.targetable) return GainReason.InvalidTarget;
            if (data.Relation == EntityRelation.Unknown) return GainReason.MissingSource;
            if (data.Relation == EntityRelation.Ally && !_storage.HasNameOf(GainPermissions.Ally))
                return GainReason.PermissionDenied;
            if (data.Resource == GainResource.Health && !_storage.HasNameOf(GainPermissions.Health))
                return GainReason.PermissionDenied;
            if (data.Resource == GainResource.Mana && !_storage.HasNameOf(GainPermissions.Mana))
                return GainReason.PermissionDenied;
            return GainReason.None;
        }

        public void FilterDamage(in DamageData dmg)
        {
            // 직접 피해와 스킬 피해에 동일한 수신 정책을 적용합니다.
            var source = TargetPolicy.EntityOf(dmg.Attacker);
            var relation = EntityRelationResolver.Resolve(source, _entity);
            // Owner는 관계 enum이 아니라 수신 정책입니다. Self가 먼저입니다.
            var owner = relation != EntityRelation.Self && source && _entity.Owner &&
                source == TargetPolicy.EntityOf(_entity.Owner);
            var environmental = !source;
            var policy = relation == EntityRelation.Self ? "Self" : owner ? "AllowOwnerDamage" :
                environmental || relation == EntityRelation.Neutral ? "AllowNeutralDamage" :
                relation == EntityRelation.Enemy ? "AllowEnemyDamage" : "Denied";
            var allowed = policy == "Self" || (policy != "Denied" && _storage.HasNameOf(policy));
            ObserveDamageDecision(dmg.Trace,relation.ToString(),policy,allowed);
            AttackLog.Write(dmg.Trace, "DamagePolicy", $"target={AttackLog.Identity(_entity)} damagePolicyRelation={relation} owner={owner} environmentalCompatibility={environmental} policy={policy} allowed={allowed}");
            if (allowed) _stats.TakeDamage(dmg);
            else AttackLog.Write(dmg.Trace, "DamageRejected", "reason=DamagePolicyDenied");
        }
        private void ObserveDamageDecision(AttackTrace trace,string relation,string policy,bool allowed)
        {
            GameplayTraceHooks.Observe(TraceCategory.Stats,trace,"DamageDecision",r=> {
                r.links.targetId=GameplayTraceHooks.Identity(_entity ? _entity.transform : null);
                r.reason=allowed?"Allowed":"DamagePolicyDenied";
                r.values=new[]{TraceValue.Text("relation",relation),TraceValue.Text("policy",policy),TraceValue.Boolean("allowed",allowed)};
            });
        }
    }
}
