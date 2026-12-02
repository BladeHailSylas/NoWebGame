using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using global::NoWebGame.Moves;

using global::NoWebGame.Combat.Targeting;
using global::NoWebGame.Diagnostics.Runtime;
using global::NoWebGame.Movement.Travel;
using global::NoWebGame.Systems.Data;
using System.Collections.Generic;



namespace NoWebGame.Combat.Casting
{
    public static class SkillUtils
    {
        public static void ActivateChain(IEnumerable<MechanismData> chains, CastContext ctx, SkillTarget? target = null, string trigger = "Unspecified")
        {
            if (chains == null || !ctx.Caster) { AttackLog.Write(ctx.Trace, "ChainSkipped", $"trigger={trigger} reason={(chains == null ? "NoChildren" : "MissingCaster")}", true); return; }
            var childIndex = -1;
            foreach (var chain in chains)
            {
                childIndex++;
                if (chain?.mechanism is not { } mech) { AttackLog.Write(ctx.Trace, "ChainSkipped", "reason=MissingMechanism"); continue; }
                var next = target ?? ctx.Target;
                if (chain.requireRetarget) next = default;
                else if (chain.targetSource == ChainTargetSource.ExitPosition)
                {
                    if (!ctx.Exit.HasValue) { AttackLog.Write(ctx.Trace, "ChainSkipped", "reason=MissingExitPosition"); continue; }
                    next = SkillTarget.At(ctx.Exit.Value.Position);
                }
                AttackLog.Write(ctx.Trace, "Chain", $"trigger={trigger} child={mech.GetType().Name} retarget={chain.requireRetarget} source={chain.targetSource} target={next}");
                var child = new SkillCommand(ctx.Caster, chain.mode,
                    new FixedVector2(ctx.Caster.position), mech, ctx.Damage, next, ctx.Var, TargetPolicy.From(mech).IsRelative ? mech.Mask : ctx.Mech.Mask, ctx.Exit,
                    ctx.OriginCastPosition, trace: ctx.Trace.Command(), source: $"{ctx.Source}/{trigger}[{childIndex}]");
                GameplayTraceHooks.Observe(TraceCategory.Mechanism,child.Trace,"ChainRequested",r=> {
                    r.values=new[]{TraceValue.Integer("childIndex",childIndex),TraceValue.Text("source",trigger),TraceValue.Boolean("retarget",chain.requireRetarget),
                        TraceValue.Text("targetSource",chain.targetSource.ToString()),TraceValue.Text("childCommandId",GameplayTraceHooks.Id(child.Trace.CommandId))};
                });
                CommandBridge.Enqueue(child);
            }
        }
    }

}
