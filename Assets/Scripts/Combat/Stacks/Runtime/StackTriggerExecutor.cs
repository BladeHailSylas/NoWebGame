using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Targeting;
using NoWebGame.Combat.Spatial;
using NoWebGame.Diagnostics.Runtime;
using System;


using UnityEngine;

namespace NoWebGame.Combat.Stacks.Runtime
{
    /// <summary>
    /// 상태 없는 Stack 실행 경계입니다. 수량·수명·소비는 Manager만 소유합니다.
    /// 루트 Cast Commit을 생성하지 않고 준비된 Mechanism을 직접 한 번 실행합니다.
    /// </summary>
    internal static class StackTriggerExecutor
    {
        internal static bool TryPrepare(INewMechanism mechanism, TargetMode mode, Transform caster,
            int payload, string source, out CastContext prepared,out string reason)
        {
            prepared = default;reason=null;
            try
            {
                if (mechanism == null)
                { reason="MissingMechanism"; Debug.LogWarning("StackTrigger preparation rejected: MissingMechanism"); return false; }
                // 유효하지 않은 정책은 스택을 소비하기 전에 거절합니다.
                if (!TargetPolicy.From(mechanism).IsValid)
                { reason = "InvalidPolicy"; return false; }
                Vector2? origin = caster ? (Vector2)caster.position : null;
                var input = new CastContext(mechanism, caster, null, new DamageData(DamageType.Normal, payload),
                    default, mode, originCastPosition: origin,
                    trace: AttackTrace.Root(caster).Command().Effect(), source: source);
                if (SpatialExecution.TryPrepare(input, out prepared, out var failure)) return true;
                reason=failure.ToString();
                Debug.LogWarning($"StackTrigger preparation rejected: {failure}");
                return false;
            }
            catch (Exception error)
            {
                // 준비 예외는 미소비입니다. Manager에 예외를 던져 후속 큐 처리를 막지 않습니다.
                reason=error.GetType().Name;
                Debug.LogException(error);
                return false;
            }
        }

        internal static void ExecutePrepared(CastContext prepared,long attempt,object state)
        {
            // 호출 전에 소비가 확정되어야 합니다. 실패해도 복구하거나 자동 재실행하지 않습니다.
            try { prepared.Mech.Execute(prepared);Observe("returned",null); }
            catch (Exception error) { Observe("exception",error.GetType().Name);Debug.LogException(error); }
            void Observe(string phase,string reason) => GameplayTraceHooks.Observe(TraceCategory.Trigger,prepared.Trace,"TriggerExecutionFinished",r=> {
                r.phase=phase;r.reason=reason;r.links.stateId=GameplayTraceHooks.Identity(state);
                r.values=new[]{TraceValue.Text("attemptId",GameplayTraceHooks.Id(attempt)),TraceValue.Boolean("restored",false),TraceValue.Boolean("automaticRetry",false)};
            });
        }
    }
}
