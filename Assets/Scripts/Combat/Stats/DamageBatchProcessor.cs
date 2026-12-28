using System;
using System.Collections.Generic;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using static NoWebGame.Combat.Stats.StatsContainer;

namespace NoWebGame.Combat.Stats
{
    // 시계 하나에 속합니다. 현재는 계산 결과만 반환하며 실제 수신·자원 변경과 연결하지 않습니다.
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
            public readonly long ReceivedTick, CalculationTick;
            public readonly DamageState Before, After;
            public readonly IReadOnlyList<Contribution> Hits;
            public readonly long Total;
            public int SpecialAbsorbed => Before.SpecialShield - After.SpecialShield;
            public int ShieldAbsorbed => Before.Shield - After.Shield;
            public int HealthLost => Before.Health - After.Health;
            public long Excess => Total - SpecialAbsorbed - ShieldAbsorbed - HealthLost;
            public bool Lethal => Before.Health > 0 && After.Health == 0;

            public Result(StatsContainer target, long tick, DamageState before, DamageState after,
                List<Contribution> hits, long total)
            {
                Target = target;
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

            public TargetBatch(StatsContainer target) => Target = target;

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
                return new Result(Target, tick, initial, state, hits, total);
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
                batch = new TargetBatch(target);
                _targets.Add(target, batch);
                _collecting.Add(batch);
            }
            batch.Add(group, request);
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
                var results = new Result[_resolving.Count];
                for (int i = 0; i < results.Length; i++)
                    results[i] = _resolving[i].Calculate(tick);
                return results;
            }
            finally { _resolving.Clear(); }
        }

        internal void Release()
        {
            IsReleased = true;
            _targets.Clear();
            _collecting.Clear();
            _resolving.Clear();
        }
    }
}
