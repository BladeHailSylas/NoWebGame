using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Moves;

using NoWebGame.Combat.Targeting;
using NoWebGame.Diagnostics.Runtime;
using NoWebGame.Movement.Travel;
using NoWebGame.Systems.Data;
using System.Collections.Generic;



namespace NoWebGame.Combat.Casting
{
    public static class SkillUtils
    {
        public static void ActivateChain(IEnumerable<MechanismData> chains, CastContext ctx, SkillTarget? target = null, string trigger = "Unspecified", string gainId = null)
        {
            if (chains == null || !ctx.Caster) { AttackLog.Write(ctx.Trace, "ChainSkipped", $"trigger={trigger} reason={(chains == null ? "NoChildren" : "MissingCaster")}", true); return; }
            var childIndex = -1;
            foreach (var chain in chains)
            {
                childIndex++;
                if (chain?.mechanism is not { } mech) { AttackLog.Write(ctx.Trace, "ChainSkipped", "reason=MissingMechanism"); continue; }
                // 자식의 관계만 사용합니다. 미설정 노드는 부모 Mask를 물려받지 않습니다.
                if (!TargetPolicy.From(mech).AcceptsVersion("Chain"))
                { AttackLog.Write(ctx.Trace, "ChainSkipped", "reason=InvalidPolicy"); continue; }
                var next = target ?? ctx.Target;
                if (chain.requireRetarget) next = default;
                else if (chain.targetSource == ChainTargetSource.ExitPosition)
                {
                    if (!ctx.Exit.HasValue) { AttackLog.Write(ctx.Trace, "ChainSkipped", "reason=MissingExitPosition"); continue; }
                    next = SkillTarget.At(ctx.Exit.Value.Position);
                }
                AttackLog.Write(ctx.Trace, "Chain", $"trigger={trigger} child={mech.GetType().Name} retarget={chain.requireRetarget} source={chain.targetSource} target={next}");
                var child = new SkillCommand(ctx.Caster, chain.mode,
                    new FixedVector2(ctx.Caster.position), mech, ctx.Damage, next, ctx.Var, ctx.Exit,
                    ctx.OriginCastPosition, trace: ctx.Trace.Command(), source: $"{ctx.Source}/{trigger}[{childIndex}]");
                GameplayTraceHooks.Observe(TraceCategory.Mechanism,child.Trace,"ChainRequested",r=> {
                    if (gainId != null) r.links.receiptId = gainId;
                    r.values=new[]{TraceValue.Integer("childIndex",childIndex),TraceValue.Text("source",trigger),TraceValue.Boolean("retarget",chain.requireRetarget),
                        TraceValue.Text("targetSource",chain.targetSource.ToString()),TraceValue.Text("childCommandId",GameplayTraceHooks.Id(child.Trace.CommandId))};
                });
                CommandBridge.Enqueue(child);
            }
        }
    }

}
