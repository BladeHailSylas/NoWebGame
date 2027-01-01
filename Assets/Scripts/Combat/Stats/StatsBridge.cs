using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Combat.Runtime;
using NoWebGame.Diagnostics.Runtime;



using UnityEngine;

namespace NoWebGame.Combat.Stats
{
    /// <summary>
    /// Maintains the player's runtime statistics and exposes helper methods for
    /// other modules. This bridge keeps the heavy lifting out of MonoBehaviours,
    /// improving testability.
    /// </summary>
    public sealed class StatsBridge
    {
        public StatsContainer Stats { get; }
        private readonly Context _context;
        private bool _targetableBeforeDeath;

        public StatsBridge(Context context, BaseStatsContainer baseStats)
        {
            _context = context;
            Stats = new StatsContainer(baseStats)
            {
                Receiver = this,
                TraceOwner = context.Owner ? context.Owner.transform : null
            };
            Stats.Revived += () =>
            {
                // 사망 전부터 선택 불가였던 대상은 초기화로 활성화하지 않습니다.
                if (_context.Owner) _context.Owner.targetable = _targetableBeforeDeath;
            };
        }

        internal DamageBatchProcessor Batches => _context.DamageBatches;
        internal bool Active => _context.Owner && _context.Owner.isActiveAndEnabled;
        internal Interaction.InteractionFilter GainPolicy { get; set; }
        internal GainReason CheckGain(in GainData data) => GainPolicy?.CheckGain(data) ?? GainReason.Unsupported;
        internal GainReceipt RequestGain(GainData data, GainReason reason) =>
            Gains?.Enqueue(Stats, data, reason) ?? GainEvents.Reject(data, GainReason.WrongClock, Stats?.TraceOwner);

        internal GainBatchProcessor Gains => _context.Gains;
        internal void InvalidatePendingStats()
        {
            Stats.InvalidateGains();
            Batches?.Discard(Stats, "OwnerDisabled");
        }

        internal void ExcludeDeadTarget()
        {
            var owner = _context.Owner;
            if (!owner) return;
            _targetableBeforeDeath = owner.targetable;
            owner.targetable = false;
        }

        internal void CancelDeadCaster()
        {
            _context.Attacker?.CancelPending("CasterDead");
            _context.Act?.ClearMovementInput();
        }

        public void Tick(long tick)
        {
            Stats.TickRegen(tick);
        }
        public double AP => Stats.TotalArmorPenetration();
        public double DR => Stats.TotalDamageReduction();
        public double DA => Stats.TotalDamageAmplitude();
        public bool IsDead => Stats.IsDead;
        public bool CanSpendMana(int amount) => Stats.CanSpendMana(amount);
        public bool TrySpendMana(int amount) => Stats.TrySpendMana(amount);
        public DamageData DamageData() => new(DamageType.Normal, Stats.AttackDamage, 1, AP, DA);
        public void ApplyManaCost(int amount)
        {
            Stats.ReduceStat(ReduceType.Mana, amount);
        }
        public void TakeDamage(DamageData data)
        {
            GameplayTraceHooks.Observe(TraceCategory.Stats,data.Trace,"DamageRequested",r=> {
                r.phase="statsReceived";r.links.targetId=GameplayTraceHooks.Identity(_context.Owner ? _context.Owner.transform : null);
                r.values=new[]{TraceValue.Text("statsId",GameplayTraceHooks.Identity(Stats)),TraceValue.Text("type",data.Type.ToString()),
                    TraceValue.Integer("attack",data.Attack),TraceValue.Integer("value",data.Value),TraceValue.Number("ap",data.APRatio),TraceValue.Number("amplitude",data.Amplitude)};
            });
            AttackLog.Write(data.Trace, "StatsReceived", $"health={Stats.Health} shield={Stats.Shield} specialShield={Stats.SpecialShield}");
            if (!Active) return;
            Stats.QueueDamage(data);
            _context.SpriteManager?.Flash();
        }
        public void ResetStats()
        {
            Stats.ResetToBase();
        }

        public float GetSpeed()
        {
            return Stats.Speed / 1000f;
        }

        public void TryApply(BuffData data)
        {
            //Debug.Log($"I am applying {data.Name}({data.Type}, {data.Value}%)");
            Stats.TryApply(data);
        }

        // Stack 전용 경로는 성공/복구 가능한 기여 기록을 그대로 전달합니다.
        internal StatsContainer.BuffChange PrepareBuffChange(StatsContainer.BuffContribution previous,
            EffectType type, int value, int amount) => Stats.PrepareBuffChange(previous, type, value, amount);

        public void TryRemove(BuffData data)
        {
            //Debug.Log($"I am removing {data.Name}({data.Type}, {data.Value}%)");
            Stats.TryRemove(data);
        }
    }

    public readonly struct BaseStatsContainer
    {
        public readonly int BaseHp;
        public readonly int BaseHpGen;
        public readonly int BaseMana;
        public readonly int BaseManaGen;
        public readonly int BaseAttack;
        public readonly int BaseDefense;
        public readonly int BaseSpeed;

        public BaseStatsContainer(int bhp, int hpg, int bmp, int mpg, int bad, int bar, int bsp)
        {
            BaseHp = bhp;
            BaseHpGen = hpg;
            BaseMana = bmp;
            BaseManaGen = mpg;
            BaseAttack = bad;
            BaseDefense = bar;
            BaseSpeed = bsp;
        }
    }
}
