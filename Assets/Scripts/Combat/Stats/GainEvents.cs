using System.Collections.Generic;
using NoWebGame.Combat.Casting;
using NoWebGame.Diagnostics.Runtime;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Moves;
using NoWebGame.Systems.Time;
using UnityEngine;

namespace NoWebGame.Combat.Stats
{
    // 직렬화 노드에 실행 상태를 쓰지 않는다. 시전자 참조는 후속 명령에만 사용한다.
    internal sealed class GainFollowUp
    {
        internal readonly CastContext Context;
        internal readonly MechanismData[] Children;
        internal GainFollowUp(CastContext context, List<MechanismData> children)
        {
            Context = context;
            Children = children?.ToArray() ?? System.Array.Empty<MechanismData>();
        }
    }

    internal static class GainEvents
    {
        // 시계가 없는 거부는 기존 0번 영수증을 유지하고 관측용 식별자만 따로 부여한다.
        internal static GainReceipt Reject(GainData data, GainReason reason, Transform target)
        {
            var clock = NoWebGame.Systems.Time.Time.Ticker;
            var receipt = new GainReceipt(0, clock?.TickCount ?? 0, reason);
            if (TraceRecorder.Current?.CanObserve(TraceCategory.Stats) == true)
            {
                var key = new object();
                var result = new GainResult(receipt, data, GainStatus.Rejected, reason);
                foreach (var name in new[]{"GainRequested","GainDecision","GainRejected"})
                    Record(name, clock, key, target, 0, data, receipt, result);
                TraceRecorder.Current?.ReleaseIdentity(key);
            }
            return receipt;
        }

        internal static string Id(object owner, GainReceipt receipt) =>
            TraceRecorder.Current?.CanObserve(TraceCategory.Stats) == true
                ? GameplayTraceHooks.Identity(owner) + "/" + receipt.Id : null;

        internal static void Record(string name, Ticker clock, object owner, Transform target, long lifetime,
            GainData data, GainReceipt receipt, GainResult? result = null, string chain = null)
        {
            if (TraceRecorder.Current?.CanObserve(TraceCategory.Stats) != true) return;
            var trace = data.Follow?.Context.Trace ?? default;
            GameplayTraceHooks.Observe(TraceCategory.Stats, trace, name, row => {
                var id = Id(owner, receipt);
                row.links.receiptId = id;
                row.links.targetId = GameplayTraceHooks.Identity(target);
                row.reason = chain ?? (name=="GainRequested" ? null : (result?.Reason ?? receipt.Reason).ToString());
                var values = new List<TraceValue> {
                    TraceValue.Text("gainId", id), TraceValue.Text("sequence", receipt.Id.ToString()),
                    TraceValue.Text("receivedTick", receipt.ReceivedTick.ToString()),
                    TraceValue.Text("lifetime", lifetime.ToString()), TraceValue.Integer("sourceId", data.SourceId),
                    TraceValue.Text("resource", data.Resource.ToString()), TraceValue.Text("relation", data.Relation.ToString()),
                    TraceValue.Integer("providerPercent", data.ProviderPercent),
                    TraceValue.Integer("receiverPercent", data.ReceiverPercent),
                    TraceValue.Integer("requested", data.Amount)
                };
                if (result.HasValue && name!="GainRequested" && name!="GainDecision")
                {
                    var r = result.Value;
                    values.Add(TraceValue.Text("status", r.Status.ToString()));
                    values.Add(TraceValue.Integer("actual", r.Applied));
                    values.Add(TraceValue.Integer("overflow", r.Overflow));
                    if (r.Before.HasValue)
                    {
                        values.Add(TraceValue.Integer("before", r.Before.Value));
                        values.Add(TraceValue.Integer("after", r.After.Value));
                        values.Add(TraceValue.Integer("adjusted", r.Adjusted.Value));
                    }
                }
                row.values = values.ToArray();
            }, clock == null ? default(TraceClock) : new TraceClock(clock.TickCount, GameplayTraceHooks.Identity(clock)));
        }
    }
}
