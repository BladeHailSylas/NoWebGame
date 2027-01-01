using NoWebGame.Systems.Data;

using UnityEngine;

namespace NoWebGame.Combat.Stacks.Definitions
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Systems.Stacks.Definition", "Assembly-CSharp", "BuffDefinition")]
[CreateAssetMenu(menuName = "Stacks/BuffDefinition")]
    public class BuffDefinition : StackDefinition
    {
        public EffectType Type;
        public byte Value;
        [Tooltip("네 Gain 보정에만 적용합니다. 예를 들어 Value 25와 ReduceGain을 함께 설정하면 -25%입니다.")]
        public bool ReduceGain;

        // 기존 AP/DR 및 일반 Buff는 부호 옵션의 영향을 받지 않는다.
        internal int SignedValue => ReduceGain && Type is (EffectType.HealBoost or EffectType.HealthGainBoost
            or EffectType.ShieldBoost or EffectType.ShieldGainBoost) ? -Value : Value;
    }
}