using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Systems.Data;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Spatial;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Targeting;
using NoWebGame.Diagnostics.Runtime;
using NoWebGame.Entities.Relations;
using NoWebGame.Movement.Travel;
using System;
using System.Collections.Generic;




using UnityEngine;

namespace NoWebGame.Moves
{
    /// <summary>
    /// Encapsulates damage configuration for hitscan or projectile skills.
    /// DamageType Type, int Value, int Attack, double APRatio, double Amplitude, (Optional) Transform Attacker
    /// </summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Moves", "Assembly-CSharp", "DamageData")]
    public readonly struct DamageData
    {
        public readonly AttackTrace Trace;
        public readonly DamageType Type;
        public readonly int Value;
        public readonly int Attack;
        public readonly double APRatio;
        public readonly double Amplitude;
        public readonly Transform Attacker;

        public DamageData(DamageType type, int attack, int value = 1, double apRatio = 0, double amplitude = 1, Transform attacker = null, AttackTrace trace = default)
        {
            Trace = trace;
            Type = type;
            Attack = attack;
            Value = value;
            APRatio = apRatio;
            Amplitude = amplitude;
            Attacker = attacker;
        }
    }
// DamageType Normal, Fixed, MaxPercent, CurrentPercent, LostPercent

    public interface INewMechanism
    {
        public short CooldownTicks { get; }
        public byte DelayTicks { get; }
        public float MinRange { get; }
        public float MaxRange { get; }
        public LayerMask Mask { get; }
        void Execute(CastContext ctx);
    }

    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Moves", "Assembly-CSharp", "NewMechanism")]
    [Serializable]
    public abstract class NewMechanism : INewMechanism, IRelativeTargeting
    {
        public void Execute(CastContext ctx)
        {
            TryExecute(ctx);
        }
        [SerializeField] private DestinationSettings destination;
        public DestinationSettings Destination => destination;
        public void ConfigureDestination(DestinationSettings value) => destination = value;
        public bool TryExecute(CastContext ctx)
        {
            if (!ReferenceEquals(ctx.Mech, this))
            { GameplayTraceHooks.Execution(ctx,"rejected","MechanismMismatch"); AttackLog.Write(ctx.Trace, "ExecutionAborted", "reason=MechanismMismatch"); return false; }
            // 직접 호출과 Stack 트리거도 공간 계산이나 효과 생성 전에 검증합니다.
            if (!Targeting.IsValid)
            { GameplayTraceHooks.Execution(ctx, "rejected", "InvalidPolicy"); return false; }
            if (!SpatialExecution.TryPrepare(ctx, out var prepared, out var failure)) { GameplayTraceHooks.Execution(ctx,"rejected",failure.ToString()); return false; }
            GameplayTraceHooks.Execution(prepared,"started");
            try { ExecuteCore(prepared); }
            catch (Exception error) { GameplayTraceHooks.Execution(prepared,"exception",error.GetType().Name); throw; }
            GameplayTraceHooks.Execution(prepared,"returned");
            return true;
        }
        protected virtual void ExecuteCore(CastContext ctx) => Debug.LogError("Mechanism has no implementation.");
        [SerializeField] private short cooldownTicks;
        [SerializeField] private byte delayTicks;
        [SerializeField] private int minRange;
        [SerializeField] private int maxRange;
        [SerializeField, InspectorName("Legacy Physics Mask"), Tooltip("버전 0에서만 사용합니다. Relative 모드의 관계 설정으로 해석하지 않습니다.")] private LayerMask mask;
        [TargetMaskVersion, SerializeField, Tooltip("0: 기존 LayerMask, 1: 상대 관계. 에셋 변환은 별도 승인 후 수행합니다.")] private int targetMaskVersion;
        [SerializeField, Tooltip("상대 관계 모드 전용. None은 어떤 Entity 효과도 허용하지 않습니다.")] private TargetRelationMask targetRelations;
        public TargetPolicy Targeting => new(targetMaskVersion, targetRelations);
        /// <summary>새 런타임 객체는 사용 전에 관계를 명시합니다. 저장 데이터는 승인된 이행 과정에서만 변경합니다. 구 Mask를 자동 해석하지 않습니다.</summary>
        public void ConfigureRelativeTargets(TargetRelationMask relations)
        {
            if (!TargetRelationMasks.IsValid(relations)) throw new ArgumentOutOfRangeException(nameof(relations));
            targetRelations = relations;
            targetMaskVersion = TargetPolicy.CurrentVersion;
        }
        public short CooldownTicks => cooldownTicks;
        public byte DelayTicks => delayTicks;
        public float MinRange => minRange / 1000f;
        public float MaxRange => maxRange / 1000f;
        public LayerMask Mask => mask;
    }

    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Moves", "Assembly-CSharp", "ObjectGeneratingMechanism")]
    public abstract class ObjectGeneratingMechanism
    {
        
    }

    public interface ISystemMechanism : INewMechanism
    {
    
    }

    public enum TargetMode
    {
        TowardsEntity, 
        TowardsCursor, 
        TowardsMovement, 
        TowardsCoordinate,
        TowardsSelf,
        TowardsCaster,
        AutoDetection,
        // 기존 에셋의 직렬화 값(0~6)을 유지합니다.
        TowardsOwner = 7,
    }
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Moves", "Assembly-CSharp", "SwitchVariable")]
    public readonly struct SwitchVariable
    {
        public readonly VariableConsumption Consumption;
        public readonly VariableDefinition Variable;
        public readonly int Amount;

        public SwitchVariable(VariableDefinition va, int amount, VariableConsumption consumption = null)
        {
            Consumption = consumption;
            Variable = va;
            Amount = amount;
        }
    }

    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Moves", "Assembly-CSharp", "MechanismData")]
    [Serializable]
    public class MechanismData
    {
        [SerializeReference] public INewMechanism mechanism;
        public TargetMode mode;
        public bool requireRetarget;
        public bool respectBusy;
        public ChainTargetSource targetSource;
    }

}
