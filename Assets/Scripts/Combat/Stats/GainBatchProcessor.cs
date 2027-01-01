using System;
using System.Collections.Generic;
using System.Diagnostics;
using NoWebGame.Systems.Time;

namespace NoWebGame.Combat.Stats
{
    // 수집 목록은 항상 현재 Tick 전용이다. 사망 통지 중에도 이전 목록에 추가할 수 없다.
    internal sealed class GainBatchProcessor
    {
        private readonly Ticker _clock;
        private long _sequence;
        private List<Entry> _pending = new();
        private List<Entry> _due = new();
        internal bool Released { get; private set; }

        private readonly struct Entry
        {
            internal readonly StatsContainer Target;
            internal readonly long Lifetime;
            internal readonly GainData Data;
            internal readonly GainReceipt Receipt;
            internal readonly int Adjusted;
            internal Entry(StatsContainer target, GainData data, GainReceipt receipt, int adjusted)
            {
                Target = target; Lifetime = target?.GainLifetime ?? 0;
                Data = data; Receipt = receipt; Adjusted = adjusted;
            }
        }

        internal GainBatchProcessor(Ticker clock) => _clock = clock;

#if UNITY_EDITOR
        // 단계 1~2 검증용. 일반 OnTick 구독과 구별해 관찰한다.
        internal event Action<long> Boundary;
        internal event Action<GainResult> Observed;
        internal int Waiting => _pending.Count + _due.Count;
#endif
        // 필터 거부도 접수 시도 번호를 부여하되 대기열에는 넣지 않는다.
        internal GainReceipt Enqueue(StatsContainer target, GainData data, GainReason denial = GainReason.None)
        {
            int adjusted = 0;
            var reason = Released || _clock.DamageBatches.IsReleased ? GainReason.Released :
                target == null || target.Gains != this ? GainReason.WrongClock :
                target.Receiver?.Active == false ? GainReason.Lifetime :
                target.IsDead ? GainReason.Dead : denial;
            if (reason == GainReason.None) reason = data.Adjust(out adjusted);
            if (reason == GainReason.None && target.Receiver != null) reason = target.Receiver.CheckGain(data);
            var receipt = new GainReceipt(checked(++_sequence), _clock.TickCount, reason);
            var entry = new Entry(target, data, receipt, adjusted);
            Record("GainRequested", entry);
            Record("GainDecision", entry);
            if (receipt.Queued)
            {
                _pending.Add(entry);
                Record("GainQueued", entry);
            }
            else Observe(entry, new GainResult(receipt, data, GainStatus.Rejected, reason));
#if UNITY_EDITOR
            UnityEngine.Debug.Log($"GainBatchProcessor.Enqueue: {receipt} for {data} to {target?.TraceOwner?.name ?? "null"}");
#endif
            return receipt;
        }

        internal void Freeze() => (_due, _pending) = (_pending, _due);

        internal void Resolve()
        {
#if UNITY_EDITOR
            Boundary?.Invoke(_clock.TickCount);
#endif
            // 먼저 처리한 요청의 잔량을 다음 항목이 그대로 읽는다.
            for (int i = 0; i < _due.Count; i++)
            {
                var e = _due[i];
                GainResult result;
                if (e.Target.Gains != this || e.Target.Receiver?.Active == false || e.Lifetime != e.Target.GainLifetime)
                    result = new GainResult(e.Receipt, e.Data, GainStatus.Discarded, GainReason.Lifetime);
                else
                {
                    var reason = e.Target.Receiver?.CheckGain(e.Data) ?? GainReason.None;
                    result = reason == GainReason.None
                        ? e.Target.ApplyGain(e.Receipt, e.Data, e.Adjusted)
                        : new GainResult(e.Receipt, e.Data, GainStatus.Rejected, reason);
                }
                _due[i] = default;
                Observe(e, result);
            }
            _due.Clear();
        }

        private void Record(string name, Entry e, GainResult? result = null, string chain = null) =>
            GainEvents.Record(name, _clock, this, e.Target?.TraceOwner, e.Lifetime, e.Data, e.Receipt, result, chain);

        private void Observe(Entry e, GainResult result)
        {
            Record(result.Success ? "GainApplied" : result.Status == GainStatus.Discarded ?
                "GainDiscarded" : "GainRejected", e, result);
            var follow = e.Data.Follow;
            if (result.Success && follow != null && follow.Children.Length > 0)
            {
                // 확정된 수치는 시전자 파괴로 되돌리지 않는다. 자식은 기존 수집기를 거친다.
                if (!follow.Context.Caster) Record("GainChainSkipped", e, result, "MissingCaster");
                else
                {
                    Record("GainChainRequested", e, result, "onSuccess");
                    NoWebGame.Combat.Casting.SkillUtils.ActivateChain(follow.Children, follow.Context, trigger: "onSuccess",
                        gainId: GainEvents.Id(this, e.Receipt));
                }
            }
#if UNITY_EDITOR
            Observed?.Invoke(result);
#endif
        }

        private void Discard(List<Entry> entries)
        {
            foreach (var e in entries)
                if (e.Target != null)
                    Observe(e, new GainResult(e.Receipt, e.Data, GainStatus.Discarded, GainReason.Released));
        }

        internal void Release()
        {
            if (Released) return;
            Released = true;
            try
            {
                Discard(_due);
                Discard(_pending);
            }
            finally
            {
                _due.Clear();
                _pending.Clear();
#if UNITY_EDITOR
                Boundary = null;
                Observed = null;
#endif
            }
        }
    }
}
