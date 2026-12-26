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
