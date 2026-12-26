using NoWebGame.Combat.Presentation;
using NoWebGame.Moves;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Targeting;
using NoWebGame.Diagnostics.Runtime;
using System;
using System.Collections.Generic;

using UnityEngine;

namespace NoWebGame.Combat.Mechanisms
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Moves.Mechanisms", "Assembly-CSharp", "MeleeMechanism")]
    [Serializable]
    public class MeleeMechanism : NewMechanism, INewMechanism
    {
        [Header("Area")]
        [Range(0, 360)] public float angleDeg = 120f;
        [InspectorName("Legacy Melee Hit Layers"), Tooltip("Legacy 모드 전용입니다. Relative 모드는 Target Relations를 사용합니다.")] public LayerMask enemyMask;
        public MeleeEffectEntity effectPrefab;

        [Header("Callbacks")]
        [SerializeReference] public List<MechanismData> onHit = new();
        [SerializeReference] public List<MechanismData> onExpire = new();

        protected override void ExecuteCore(CastContext ctx)
        {

            if (ctx.Mech is not MeleeMechanism mech)
                return;

            if (mech.Targeting.AcceptsVersion("Melee")) RelativeHitQueries.Melee(ctx, mech);
        }
    }
}
