using System;
using System.Collections.Generic;
using NoWebGame.Moves;
using NoWebGame.Diagnostics.Runtime;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Systems.Data;
using static NoWebGame.Combat.Stats.StatsContainer;

namespace NoWebGame.Combat.Stats
{
    // 시계 하나에 속합니다. 계산과 전체 대상 확정, 후속 통지를 분리합니다.
    internal sealed class DamageBatchProcessor
    {
        private enum Group { Current, Direct, Maximum, Lost }

        internal readonly struct Request
        {
            public readonly long Sequence;
            public readonly DamageData Data;
            public readonly DamageDefense Defense;

            public Request(long sequence, DamageData data, DamageDefense defense)
            {
                Sequence = sequence;
                Data = data;
                Defense = defense;
            }
        }

        internal readonly struct Contribution
        {
            public readonly Request Source;
            public readonly int CalculationOrder;
            public readonly DamageState Before, After;
            public readonly HitCalculation Hit;
            public readonly bool Valid;
            public int SpecialAbsorbed => Before.SpecialShield - After.SpecialShield;
            public int ShieldAbsorbed => Before.Shield - After.Shield;
            public int HealthLost => Before.Health - After.Health;
            public int Excess => Hit.Amount - SpecialAbsorbed - ShieldAbsorbed - HealthLost;

            public Contribution(Request source, int order, DamageState before, DamageState after,
                HitCalculation hit, bool valid)
            {
                Source = source;
                CalculationOrder = order;
                Before = before;
                After = after;
                Hit = hit;
                Valid = valid;
            }
        }

        internal sealed class Result
        {
            public readonly StatsContainer Target;
            public readonly long ReceivedTick, CalculationTick, FirstSequence;
            public readonly DamageState Before, After;
            public readonly IReadOnlyList<Contribution> Hits;
            public readonly long Total;
            public int SpecialAbsorbed => Before.SpecialShield - After.SpecialShield;
            public int ShieldAbsorbed => Before.Shield - After.Shield;
            public int HealthLost => Before.Health - After.Health;
            public long Excess => Total - SpecialAbsorbed - ShieldAbsorbed - HealthLost;
            public bool Lethal => Before.Health > 0 && After.Health == 0;

            public Result(StatsContainer target, long tick, DamageState before, DamageState after,
                List<Contribution> hits, long total, long first)
            {
                Target = target;
                FirstSequence = first;
                ReceivedTick = tick - 1;
                CalculationTick = tick;
                Before = before;
                After = after;
                Hits = hits.AsReadOnly();
                Total = total;
            }
        }

        private sealed class TargetBatch
        {
            public readonly StatsContainer Target;
            private readonly List<Request>[] _groups = new List<Request>[4];
            private int _count;
            internal bool Discarded;
            internal readonly long FirstSequence;

            public TargetBatch(StatsContainer target, long first) { Target = target; FirstSequence = first; }

            public void Add(Group group, Request request)
            {
                // 각 목록에 도착 순서대로 추가합니다. DamageType의 직렬화 값과 무관합니다.
                (_groups[(int)group] ??= new List<Request>()).Add(request);
                _count++;
            }

            public Result Calculate(long tick)
            {
                var initial = new DamageState(Target.Health, Target.Shield, Target.SpecialShield);
                var state = initial;
                int maxHealth = Target.MaxHealth;
                var hits = new List<Contribution>(_count);
                long total = 0;
                foreach (var group in _groups)
                {
                    if (group == null) continue;
                    foreach (var request in group)
                    {
                        // HP가 이미 0이어도 계속 산정합니다. 유효한 0 피해와 잘못된 입력은 구별합니다.
                        var before = state;
                        bool valid = TryCalculateHit(request.Data, before.Health, maxHealth, request.Defense, out var hit);
                        if (valid)
                        {
                            state = before.Absorb(hit.Amount, out _);
                            total = checked(total + hit.Amount);
                        }
                        hits.Add(new Contribution(request, hits.Count + 1, before, state, hit, valid));
                    }
                }
                return new Result(Target, tick, initial, state, hits, total, FirstSequence);
            }
        }

        // 대상 조회는 사전으로, 결과 순서는 첫 접수 순서로 관리합니다.
        private readonly Dictionary<StatsContainer, TargetBatch> _targets = new();
        private List<TargetBatch> _collecting = new();
        private List<TargetBatch> _resolving = new();
        private long _sequence;
        internal long LastStartedTick { get; private set; }
        internal bool IsReleased { get; private set; }

        // 이미 수신 정책을 통과한 요청만 받는 계산용 진입점입니다.
        internal bool TryEnqueue(StatsContainer target, in DamageData data)
        {
            if (IsReleased || target == null || target.IsDead || data.Value <= 0) return false;
            Group group;
            switch (data.Type)
            {
                case DamageType.CurrentPercent: group = Group.Current; break;
                case DamageType.Normal:
                case DamageType.Fixed: group = Group.Direct; break;
                case DamageType.MaxPercent: group = Group.Maximum; break;
                case DamageType.LostPercent: group = Group.Lost; break;
                default: return false;
            }

            var request = new Request(checked(++_sequence), data, target.CaptureDefense(data.Type));
            if (!_targets.TryGetValue(target, out var batch))
            {
                batch = new TargetBatch(target, request.Sequence);
                _targets.Add(target, batch);
                _collecting.Add(batch);
            }
            batch.Add(group, request);
            if (Tracing)
            {
                var id = BatchId(batch.FirstSequence);
                GameplayTraceHooks.Observe(TraceCategory.Stats, request.Data.Trace, "DamageQueued", r => {
                    r.links.targetId = GameplayTraceHooks.Identity(target.TraceOwner);
                    r.values = new[] { TraceValue.Text("batchId", id), TraceValue.Text("sequence", request.Sequence.ToString()),
                        TraceValue.Text("statsId", GameplayTraceHooks.Identity(target)), TraceValue.Text("type", request.Data.Type.ToString()) };
                }, Clock());
            }
            return true;
        }

        internal IReadOnlyList<Result> BeginTick(long tick)
        {
            if (IsReleased) throw new ObjectDisposedException(nameof(DamageBatchProcessor));
            if (tick <= LastStartedTick || (_collecting.Count != 0 && tick != LastStartedTick + 1))
                throw new InvalidOperationException("Pending damage must be calculated at the next tick.");
            LastStartedTick = tick;
            if (_collecting.Count == 0) return Array.Empty<Result>();

            (_collecting, _resolving) = (_resolving, _collecting);
            _targets.Clear();
            try
            {
                var results = new List<Result>(_resolving.Count);
                foreach (var batch in _resolving)
                {
                    if (batch.Discarded) continue;
                    if (batch.Target.IsDead || batch.Target.Receiver?.Active == false)
                    {
                        Drop(batch, "InvalidTarget");
                        continue;
                    }
                    try { results.Add(batch.Calculate(tick)); }
                    catch (OverflowException) { Drop(batch, "Overflow"); }
                }
                return results;
            }
            finally { _resolving.Clear(); }
        }

        // Reset/비활성화 때 사전에서 분리하면 같은 Tick의 새 생명은 새 묶음을 받습니다.
        internal void Discard(StatsContainer target, string reason)
        {
            if (_targets.Remove(target, out var batch)) Drop(batch, reason);
        }

        private void Drop(TargetBatch batch, string reason)
        {
            batch.Discarded = true;
            if (!Tracing) return;
            GameplayTraceHooks.Observe(TraceCategory.Stats, default, "DamageDiscarded", r => {
                r.reason = reason;
                r.links.targetId = GameplayTraceHooks.Identity(batch.Target.TraceOwner);
                r.values = new[] { TraceValue.Text("batchId", BatchId(batch.FirstSequence)) };
            }, Clock());
        }

        internal void ProcessTick(long tick)
        {
            var results = BeginTick(tick);
            if (results.Count == 0) return;

            // 첫 사망 콜백에서도 다른 사망자의 상태와 대상 지정 결과가 확정되어야 합니다.
            foreach (var r in results) r.Target.CommitBatch(r);
            foreach (var r in results)
                if (r.Lethal) r.Target.Receiver?.ExcludeDeadTarget();
            foreach (var r in results) ObserveResult(r);

            List<Exception> errors = null;
            foreach (var r in results)
            {
                if (!r.Lethal) continue;
                try { r.Target.Receiver?.CancelDeadCaster(); }
                catch (Exception ex) { (errors ??= new List<Exception>()).Add(ex); }
            }
            foreach (var r in results)
            {
                if (!r.Lethal) continue;
                try { r.Target.NotifyDeath(); }
                catch (Exception ex) { (errors ??= new List<Exception>()).Add(ex); }
            }
            if (errors != null)
            {
                Release();
                throw new AggregateException("Death cleanup failed. Session stopped.", errors);
            }
        }

        private static bool Tracing => TraceRecorder.Current?.CanObserve(TraceCategory.Stats) == true;
        private string BatchId(long first) => GameplayTraceHooks.Identity(this) + "/" + first;
        private TraceClock Clock()
        {
            // 실제 전투의 시계 ID는 명령·예약 기록과 공유합니다. 독립 검사에는 별도 ID를 둡니다.
            var ticker = NoWebGame.Systems.Time.Time.Ticker;
            object source = ticker?.DamageBatches == this ? ticker : this;
            return new TraceClock(LastStartedTick, GameplayTraceHooks.Identity(source));
        }

        private void ObserveResult(Result r)
        {
            var single = r.Hits.Count == 1 ? r.Hits[0].Source.Data.Trace : default;
            AttackLog.Write(single, "DamageBatchApplied", $"health={r.Before.Health}->{r.After.Health} healthDelta={-r.HealthLost} shield={r.Before.Shield}->{r.After.Shield} total={r.Total} excess={r.Excess}");
            if (!Tracing) return;
            var clock = Clock();
            var id = BatchId(r.FirstSequence);
            foreach (var h in r.Hits)
            {
                var src = h.Source;
                if (h.Valid) ObserveCalculation(src.Data, src.Defense, h.Hit, id, src.Sequence, LastStartedTick, clock.ClockId);
                GameplayTraceHooks.Observe(TraceCategory.Stats, src.Data.Trace, "DamageContribution", row => {
                    row.links.targetId = GameplayTraceHooks.Identity(r.Target.TraceOwner);
                    row.reason = h.Valid ? "Calculated" : "InvalidDamage";
                    row.values = new[] { TraceValue.Text("batchId", id), TraceValue.Text("sequence", src.Sequence.ToString()),
                        TraceValue.Integer("order", h.CalculationOrder), TraceValue.Integer("hpBefore", h.Before.Health),
                        TraceValue.Integer("amount", h.Hit.Amount), TraceValue.Integer("special", h.SpecialAbsorbed),
                        TraceValue.Integer("shield", h.ShieldAbsorbed), TraceValue.Integer("loss", h.HealthLost),
                        TraceValue.Integer("excess", h.Excess) };
                }, clock);
            }
            GameplayTraceHooks.Observe(TraceCategory.Stats, single, "DamageBatchApplied", row => {
                row.phase = "beforeDeathCallback";
                row.links.targetId = GameplayTraceHooks.Identity(r.Target.TraceOwner);
                row.values = new[] { TraceValue.Text("batchId", id), TraceValue.Text("statsId", GameplayTraceHooks.Identity(r.Target)),
                    TraceValue.Text("receivedTick", r.ReceivedTick.ToString()), TraceValue.Integer("count", r.Hits.Count),
                    TraceValue.Text("total", r.Total.ToString()), TraceValue.Text("excess", r.Excess.ToString()),
                    TraceValue.Integer("hpBefore", r.Before.Health), TraceValue.Integer("hpAfter", r.After.Health),
                    TraceValue.Integer("shieldBefore", r.Before.Shield), TraceValue.Integer("shieldAfter", r.After.Shield),
                    TraceValue.Integer("specialBefore", r.Before.SpecialShield), TraceValue.Integer("specialAfter", r.After.SpecialShield),
                    TraceValue.Boolean("deadBefore", false), TraceValue.Boolean("deadAfter", r.Lethal) };
            }, clock);
        }

        internal void Release()
        {
            IsReleased = true;
            foreach (var batch in _collecting)
                if (!batch.Discarded) Drop(batch, "SessionReleased");
            _targets.Clear();
            _collecting.Clear();
            _resolving.Clear();
        }
    }
}
