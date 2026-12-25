#if UNITY_EDITOR
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Entities.Core;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Combat.Actions;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Movement;





using UnityEngine;

namespace ExitLab
{
    /// <summary>검증 전용 수신체입니다. 실제 정책 검사는 InteractionFilter를 별도로 통과시킵니다.</summary>
    public sealed class RelativeTargetTestEntity : Entity, IVulnerable, IStackable, IDashable, IMovementInputSource
    {
        public Vector2? MovementInput { get; set; }
        public int HitCount, StackCount;
        public Transform LastApplier;
        public DamageData LastDamage;
        public ActBridge Act;
        public new void TakeDamage(DamageData damage) { HitCount++; LastDamage = damage; }
        public new void ApplyStack(StackKey key, long tick, int amount = 1, StackMetadata metadata = default) { LastApplier = key.applier; StackCount += amount; }
        public void AddDashContract(DashContract contract) => Act.AddDashContract(contract);
        public void AddTeleportContract(TeleportContract contract) => Act.AddTeleportContract(contract);
    }
}
#endif
