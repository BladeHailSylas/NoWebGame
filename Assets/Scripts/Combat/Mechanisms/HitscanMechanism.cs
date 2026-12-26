using NoWebGame.Moves;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Targeting;
using NoWebGame.Diagnostics.Runtime;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace NoWebGame.Combat.Mechanisms
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Moves.Mechanisms", "Assembly-CSharp", "HitscanMechanism")]
    [Serializable]
    /// <summary>
    /// Defines how hitscan-based skills behave — instant ray-based hit detection.
    /// </summary>
    public class HitscanMechanism : NewMechanism, INewMechanism
    {
        [Header("Entity Settings")]
        public GameObject hitEffectPrefab;   // Placeholder — not used yet.

        [Header("FollowUp")]
        [SerializeReference] public List<MechanismData> onHit;
        [SerializeReference] public List<MechanismData> onExpire;

        [Header("Debug")]
        public bool debugDraw = true;

        protected override void ExecuteCore(CastContext ctx)
        {
            if (ctx.Mech is not HitscanMechanism mech) return;
            if (!ctx.TryGetSpatialPosition(out _) || !mech.Targeting.AcceptsVersion("Hitscan")) return;
            RelativeHitQueries.Ray(ctx, mech.MaxRange, true, mech.onHit);
            SkillUtils.ActivateChain(mech.onExpire, ctx, trigger: "onExpire");
        }
    }
}
