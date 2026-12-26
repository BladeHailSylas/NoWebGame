using NoWebGame.Entities.Core;
using NoWebGame.Moves;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Targeting;
using NoWebGame.Diagnostics.Runtime;
using System.Collections.Generic;

using UnityEngine;

namespace NoWebGame.Combat.Mechanisms
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Moves.Mechanisms", "Assembly-CSharp", "RayMechanism")]
    [System.Serializable]
    public class RayMechanism : NewMechanism, INewMechanism
    {
        [Header("Ray")]
        [SerializeReference] public float rangeMultiplier = 1f;
        [SerializeReference] public List<MechanismData> onHit;

        protected override void ExecuteCore(CastContext ctx)
        {
            if (ctx.Mech is not RayMechanism mech) return;

            Vector2 origin = ctx.Caster.position;
            if (!ctx.TryGetSpatialPosition(out var target)) return;
            var dist = target - origin;
            var distance = dist.magnitude * mech.rangeMultiplier;

            if (mech.Targeting.AcceptsVersion("Ray")) RelativeHitQueries.Ray(ctx, distance, false, mech.onHit);
        }
    }
}
