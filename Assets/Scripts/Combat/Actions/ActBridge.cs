using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Targeting;
using NoWebGame.Diagnostics.Runtime;
using NoWebGame.Movement;
using NoWebGame.Movement.Travel;
using NoWebGame.Systems.Data;
using NoWebGame.Systems.Time;
using System;




using UnityEngine;

namespace NoWebGame.Combat.Actions
{
    // 입력 공급자가 아직 초기화되지 않은 상태(null)와 정지 입력(0)을 구분합니다.
    public interface IMovementInputSource
    {
        Vector2? MovementInput { get; }
    }

    /// <summary>
    /// Pure C# binder that stores the latest player input values and routes them to
    /// the appropriate player modules. The actual Unity input callbacks are
    /// invoked from <see cref="PlayerEntity"/>, keeping this component free from
    /// Unity lifecycle dependencies for easier testing.
    /// </summary>
    public sealed class ActBridge
    {
        private readonly Mover _mover;
        private readonly Attacker _attacker;
        private Vector2 _inputVector;
        public Vector2 MovementInput => _inputVector;
        private int _innoxiousCount;
        private int _immovableCount;
        private int _ownedInnoxiousCount;
        private int _ownedImmovableCount;
        private long _tick;
        public bool CanAttack => _innoxiousCount == 0 && !(_mover?.PreventingActivation ?? false);
        public bool CanMove => _immovableCount == 0;
    
        public ActBridge(Mover mover, Attacker attacker)
        {
            _mover = mover;
            _attacker = attacker;
        }

        /// <summary>
        /// Records movement input from the player.
        /// </summary>
        public void SetMovementInput(Vector2 input)
        {
            _inputVector = input;
        }

        /// <summary>
        /// Clears the cached movement input, usually when the input action is cancelled.
        /// </summary>
        public void ClearMovementInput()
        {
            _inputVector = Vector2.zero;
        }

        public void AddDashContract(DashContract contract)
        {
            // 새로 생성된 Player는 아직 Tick을 받지 않았을 수 있습니다.
            var now = global::NoWebGame.Systems.Time.Time.Ticker?.TickCount ?? _tick;
            var dashContract = new DashContract(
                contract.Context, contract.EndTick + now, contract.Speed, contract.PreventActivation, contract.Penetrative,
                contract.OnHit, contract.OnExpire, contract.ExpireWhenUnexpected
            );
            _mover.StartDash(dashContract);
        }

        public void CancelDash(bool publish = true) => _mover.CancelDash(ExitCause.OwnerDisabled, publish);

        public void AddTeleportContract(TeleportContract tpc)
        {
            _mover.Teleport(tpc);
        }

        /// <summary>
        /// Called every tick by <see cref="PlayerEntity"/> to process movement.
        /// </summary>
        public void Tick(long tick)
        {
            _tick = tick;
            var immovable = _immovableCount > 0 ? (byte)1 : (byte)0;
            _mover.MakeMove(new FixedVector2(_inputVector), immovable);
            _mover.DashTick(tick, immovable);
            _attacker.Tick(tick, _innoxiousCount > 0 ? (byte)1 : (byte)0);
        }

        /// <summary>
        /// Prepares an attack for the specified slot. Preparation is separated from
        /// execution so we can later inject UI feedback or casting bars.
        /// </summary>
        public void PrepareAttack(SkillSlot slot)
        {
            _attacker.PrepareCast(slot, _innoxiousCount > 0 ? (byte)1 : (byte)0);
            //Preparing might be allowed, but block for now
        }

        /// <summary>
        /// Attempts to execute the attack bound to the provided slot.
        /// </summary>
        public void ExecuteAttack(SkillSlot slot) => ExecuteSlot(slot, null);

        /// <summary>호출자가 화면/로컬 좌표를 월드 XY로 변환한 뒤 전달합니다.</summary>
        public void ExecuteAttackAt(SkillSlot slot, Vector2 worldPoint) => ExecuteSlot(slot, worldPoint);

        private void ExecuteSlot(SkillSlot slot, Vector2? worldPoint)
        {
            var trace = _attacker.BeginInput(slot);
            if (_mover.PreventingActivation) { ObserveInputRejected(trace,"DashPreventsActivation"); AttackLog.Write(trace, "InputRejected", "reason=DashPreventsActivation"); return; }
            if (worldPoint.HasValue) _attacker.EnqueueCastAt(slot, worldPoint.Value, trace);
            else _attacker.EnqueueCast(slot, null, trace);
        }

        /// <summary>AI의 논리적 Attack 입력. 기존 Dash/행동 불가/지연 처리 경로를 그대로 통과합니다.</summary>
        public void ExecuteAttack(SkillSlot slot, ExplicitAttackTarget target)
        {
            var trace = _attacker.BeginInput(slot, target?.Trace ?? default);
            if (_mover.PreventingActivation || !CanAttack || target == null)
            { ObserveInputRejected(trace,_mover.PreventingActivation ? "DashPreventsActivation" : !CanAttack ? "CrowdControl" : "MissingExplicitTarget"); AttackLog.Write(trace, "InputRejected", $"reason={(_mover.PreventingActivation ? "DashPreventsActivation" : !CanAttack ? "CrowdControl" : "MissingExplicitTarget")}"); return; }
            _attacker.EnqueueCast(slot, target, trace);
        }

        private static void ObserveInputRejected(AttackTrace trace,string reason) => GameplayTraceHooks.Observe(TraceCategory.CastCommit,trace,"CastRejected",r=> {r.phase="inputGate";r.reason=reason;});
        public void ApplyCC(CCData cc)
        {
            var before=TraceCounters;
            switch (cc.Type)
            {
                case EffectType.Rooted:
                    Immovable();
                    break;
                case EffectType.Suppressed:
                    Innoxious();
                    break;
                case EffectType.Stunned:
                case EffectType.Tumbled:
                    Immovable();
                    Innoxious();
                    break;
            }
            ObserveOrdinaryCC(before,"apply");
        }

        /// <summary>한 Stack 주기가 소유한 제한입니다. 종료된 증표는 새 주기에 재사용하지 않습니다.</summary>
        // 진단용 순수 값 복사입니다. 제한을 획득/해제하거나 Pending을 변경하지 않습니다.
        internal (int movement,int attack,int ownedMovement,int ownedAttack) TraceCounters =>
            (_immovableCount,_innoxiousCount,_ownedImmovableCount,_ownedInnoxiousCount);
        internal sealed class CCContribution
        {
            internal readonly ActBridge Owner;
            internal readonly bool Movement, Attack;
            internal bool Active = true;
            internal CCContribution(ActBridge owner, bool movement, bool attack)
            { Owner = owner; Movement = movement; Attack = attack; }
        }

        // 상태 반영 중에는 Pending 취소 등 외부 코드를 호출하지 않습니다.
        internal CCContribution AcquireCC(CCData cc)
        {
            var movement = cc.Type is EffectType.Rooted or EffectType.Stunned or EffectType.Tumbled;
            var attack = cc.Type is EffectType.Suppressed or EffectType.Stunned or EffectType.Tumbled;
            if (!movement && !attack) throw new ArgumentException("Unsupported CC type", nameof(cc));
            var nextMovement = checked(_immovableCount + (movement ? 1 : 0));
            var nextAttack = checked(_innoxiousCount + (attack ? 1 : 0));
            var contribution = new CCContribution(this, movement, attack);
            _immovableCount = nextMovement; _innoxiousCount = nextAttack;
            if (movement) _ownedImmovableCount++;
            if (attack) _ownedInnoxiousCount++;
            return contribution;
        }

        internal void ReleaseCC(CCContribution contribution)
        {
            if (contribution == null || !ReferenceEquals(contribution.Owner, this) || !contribution.Active) return;
            contribution.Active = false;
            if (contribution.Movement) { _ownedImmovableCount--; _immovableCount--; }
            if (contribution.Attack) { _ownedInnoxiousCount--; _innoxiousCount--; }
        }

        // StackManager가 수량/예약/증표를 확정한 이후에만 호출합니다.
        internal void NotifyCCCommitted(CCContribution contribution)
        {
            if (contribution != null && ReferenceEquals(contribution.Owner, this) && contribution.Active && contribution.Attack)
                _attacker?.CancelPending("AttackDisabledByCC");
        }
        public void RemoveCC(CCData cc)
        {
            var before=TraceCounters;
            switch (cc.Type)
            {
                case EffectType.Rooted:
                    _immovableCount = Mathf.Max(_ownedImmovableCount, _immovableCount - 1);
                    break;
                case EffectType.Suppressed:
                    _innoxiousCount = Mathf.Max(_ownedInnoxiousCount, _innoxiousCount - 1);
                    break;
                case EffectType.Stunned:
                case EffectType.Tumbled:
                    _innoxiousCount = Mathf.Max(_ownedInnoxiousCount, _innoxiousCount - 1);
                    _immovableCount = Mathf.Max(_ownedImmovableCount, _immovableCount - 1);
                    break;
            }
            ObserveOrdinaryCC(before,"remove");
        }
        private void ObserveOrdinaryCC((int movement,int attack,int ownedMovement,int ownedAttack) before,string action)
        {
            GameplayTraceHooks.Observe(TraceCategory.CC,default,"CCContributionChanged",r=> {
                r.links.ownerId=GameplayTraceHooks.Identity(this);r.phase="ordinary";
                r.values=new[]{TraceValue.Text("action",action),TraceValue.Integer("movementBefore",before.movement),TraceValue.Integer("movementAfter",_immovableCount),
                    TraceValue.Integer("attackBefore",before.attack),TraceValue.Integer("attackAfter",_innoxiousCount),TraceValue.Integer("ownedMovementAfter",_ownedImmovableCount),TraceValue.Integer("ownedAttackAfter",_ownedInnoxiousCount),
                    TraceValue.Boolean("canMove",CanMove),TraceValue.Boolean("canAttack",CanAttack)};
            });
        }
        private void Immovable()
        {
            _immovableCount += 1;
        }

        private void Innoxious()
        {
            _innoxiousCount += 1;
            _attacker?.CancelPending("AttackDisabledByCC");
        }
    }

    public readonly struct CCData
    {
        public readonly EffectType Type;
        public readonly byte Value;

        public CCData(EffectType type, byte value)
        {
            Type = type;
            Value = value;
        }
    }
}
