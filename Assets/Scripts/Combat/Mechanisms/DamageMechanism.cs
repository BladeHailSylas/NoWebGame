using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Targeting;
using NoWebGame.Diagnostics.Runtime;
using System;
using System.Collections.Generic;

using UnityEngine;

namespace NoWebGame.Combat.Mechanisms
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Moves.Mechanisms", "Assembly-CSharp", "DamageMechanism")]
    [Serializable]
    public class DamageMechanism : NewMechanism, INewMechanism
    {
        public ushort damageValue;
        public byte defaultAPRatio;
        public byte defaultAmplitude;
        public DamageType type;
        // Range limits for this mechanism (world units).
        [SerializeReference] public List<MechanismData> onHit;
        [SerializeReference] public List<MechanismData> onExpire;
        protected override void ExecuteCore(CastContext ctx)
        {
            if (!TargetPolicy.AllowEffect(ctx)) return;
            var damageTrace = ctx.Trace.Damage();
            if (!ctx.Target.TryGetComponent(out IVulnerable vul))
            {
                GameplayTraceHooks.Observe(TraceCategory.Stats,damageTrace,"DamageDecision",r=> { r.reason="NoValidVulnerable";
                    r.values=new[]{TraceValue.Boolean("allowed",false)}; });
                AttackLog.Write(damageTrace, "DamageRejected", $"reason=NoValidVulnerable target={ctx.Target}");
                return;
            }
            var finalAP = 1 - (1 - ctx.Damage.APRatio) * (1 - defaultAPRatio / 100.0);
            var finalDA = ctx.Damage.Amplitude * (1 + defaultAmplitude / 100.0);
            //Debug.Log($"Now that we have {finalAP} = (1 - {ctx.Damage.APRatio}) * (1 - {param.defaultAPRatio / 100.0})");
            AttackLog.Write(damageTrace, "DamageDelivered", $"target={ctx.Target} receiver={vul.GetType().Name} type={type} attackPower={ctx.Damage.Attack} value={damageValue} ap={finalAP} amplitude={finalDA}");
            GameplayTraceHooks.Observe(TraceCategory.Stats,damageTrace,"DamageRequested",r=> {
                r.links.targetId=GameplayTraceHooks.Identity(ctx.Target.Entity ? ctx.Target.Entity.transform : null);
                r.values=new[]{TraceValue.Text("type",type.ToString()),TraceValue.Integer("attack",ctx.Damage.Attack),TraceValue.Integer("value",damageValue),
                    TraceValue.Number("ap",finalAP),TraceValue.Number("amplitude",finalDA)};
            });
            if (!Targeting.AcceptsVersion("Damage")) return;
            vul.TakeDamage(new DamageData(type, ctx.Damage.Attack, damageValue, finalAP, finalDA, ctx.Caster, damageTrace));
            AttackLog.Write(damageTrace, "DamageReceiverReturned", "hpChange=SeeDamageBatchAppliedOrReceiverImplementation");
            //Debug.Log($"I hit {ctx.Target.name} with DamageData({param.type}, {ctx.Damage.Attack}, {param.damageValue}, {ctx.Caster})");
            SkillUtils.ActivateChain(onHit, ctx, trigger: "onHit");
            //Debug.Log("Damage: OnHit FollowUps are cast");
        
            SkillUtils.ActivateChain(onExpire, ctx, trigger: "onExpire");
            //Debug.Log("Damage: OnExpire FollowUps are casted");
        }
    }
}
