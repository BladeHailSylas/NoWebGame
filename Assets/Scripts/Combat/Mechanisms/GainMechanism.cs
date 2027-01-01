using System;
using System.Collections.Generic;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Targeting;
using NoWebGame.Entities.Relations;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using UnityEngine;

namespace NoWebGame.Combat.Mechanisms
{
    [Serializable]
    public sealed class GainMechanism : NewMechanism
    {
        public GainResource resource = GainResource.Health;
        [Min(1)] public int amount = 1;
        [SerializeReference] public List<MechanismData> onSuccess = new();

        public GainMechanism() => ConfigureRelativeTargets(TargetRelationMask.Self | TargetRelationMask.Ally);

        protected override void ExecuteCore(CastContext ctx)
        {
            var target = ctx.Target.Entity;
            var source = TargetPolicy.EntityOf(ctx.Caster);
            var follow = new GainFollowUp(ctx, onSuccess);
            if (!TargetPolicy.AllowEffect(ctx) || !target || (resource == GainResource.Mana && target is not IResourceHolder))
            {
                var reason = !EntityIdentity.IsValid(target) ? GainReason.InvalidTarget : !source ? GainReason.MissingSource :
                    resource == GainResource.Mana && target is not IResourceHolder ? GainReason.Unsupported : GainReason.RelationDenied;
                GainEvents.Reject(new GainData(resource, amount, sourceId: source ? source.GetInstanceID() : 0,
                    follow: follow), reason, target ? target.transform : null);
                return;
            }
            // 수치와 후속 처리는 동일한 수신 경로에서 접수한다. 시전 시점에는 성공을 확정하지 않는다.
            target.ReceiveGain(source, resource, amount, Targeting.Relations, follow);
        }
    }
}
