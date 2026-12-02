using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using global::NoWebGame.Systems.Data;
using global::NoWebGame.Systems.Time;
using System;



namespace NoWebGame.Combat.Casting
{
    public enum CastCommitState { Prepared, Committed, Executing, ExecutionReturned, Cancelled, ExecutionException, DispatchAborted }

    /// <summary>루트만 소유합니다. Chain에는 상속하지 않으며 효과의 전체 수명도 나타내지 않습니다.</summary>
    public sealed class CastCommit
    {
        public long CommitTick { get; }
        public long DueTick { get; }
        public CastCommitState State { get; private set; }
        public string EndReason { get; private set; }
        public long CommitId { get; private set; }
        public SkillSlot Slot { get; private set; }
        public int ManaCost { get; private set; }
        internal DelayId DelayId;
        private Action _releasePending;
        private Func<string> _validatePending;
        internal CastCommit(long tick, byte delay, Action releasePending)
        { CommitTick = tick; DueTick = checked(tick + delay); _releasePending = releasePending; }
        internal global::NoWebGame.Diagnostics.Runtime.AttackTrace Trace;
        internal int ManaBefore, ManaAfter;
        internal object Receipt;
        internal NoWebGame.Combat.Stacks.Runtime.StackManager.ConsumptionChange ConsumptionObservation;
        internal DelayId CooldownId;
        internal bool CooldownBefore, CooldownAfter, PendingBefore, PendingAfter;
        internal bool ResourcesCaptured, RollbackCaptured;
        internal void Publish() => State = CastCommitState.Committed;
        internal void ObserveAdmission() => GameplayTraceHooks.Observe(TraceCategory.CastCommit, Trace, "CastAdmission", r => {
            r.phase="prepared"; r.links.receiptId=GameplayTraceHooks.Identity(Receipt); r.values=new[]{TraceValue.Text("operationId",GameplayTraceHooks.Id(CommitId)),TraceValue.Integer("requestedCost",ManaCost),
                TraceValue.Integer("manaBefore",ManaBefore),TraceValue.Boolean("cooldownBefore",CooldownBefore),TraceValue.Boolean("pendingBefore",PendingBefore)};
        });
        internal void ObserveResources(bool committed, string reason=null) => GameplayTraceHooks.Observe(TraceCategory.CastCommit, Trace,
            committed?"CastCommitted":"CastCompensated", r => {
                r.phase=committed?"published":"compensated";r.reason=reason;r.links.receiptId=GameplayTraceHooks.Identity(Receipt);
                r.values=new[]{TraceValue.Text("operationId",GameplayTraceHooks.Id(CommitId)),TraceValue.Text("slot",Slot.ToString()),
                    TraceValue.Integer("manaBefore",ManaBefore),TraceValue.Integer("manaAfter",ManaAfter),
                    TraceValue.Boolean("cooldownAfter",CooldownAfter),TraceValue.Boolean("pendingAfter",PendingAfter),
                    TraceValue.Text("commitTick",CommitTick.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    TraceValue.Text("dueTick",DueTick.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    TraceValue.Text("delayId",DelayId.ToString()),TraceValue.Text("cooldownId",CooldownId.ToString()),
                    TraceValue.Boolean("resourcesCaptured",ResourcesCaptured),TraceValue.Boolean("rolledBack",RollbackCaptured),TraceValue.Boolean("committed",committed)};
            });
        private void ObserveTransition(CastCommitState previous, bool pendingBefore) => GameplayTraceHooks.Observe(TraceCategory.CastCommit, Trace, "CommitTransition", r => {
            r.reason=EndReason; r.values=new[]{TraceValue.Text("from",previous.ToString()),TraceValue.Text("to",State.ToString()),
                TraceValue.Boolean("pendingBefore",pendingBefore),TraceValue.Boolean("pendingAfter",false),TraceValue.Boolean("refund",false)};
        });
        internal void Configure(long id, SkillSlot slot, int cost, Func<string> validatePending)
        { CommitId = id; Slot = slot; ManaCost = cost; _validatePending = validatePending; }
        internal string ValidatePending() => _validatePending?.Invoke();
        internal bool BeginExecution()
        {
            if (State != CastCommitState.Committed) return false;
            var previous=State; var pending=PendingAfter;
            State = CastCommitState.Executing; Release(); ObserveTransition(previous,pending); return true;
        }
        internal void Returned()
        { if (State == CastCommitState.Executing) { var previous=State; State = CastCommitState.ExecutionReturned; EndReason = "RunnerReturned"; ObserveTransition(previous,false); } }
        internal void Aborted(string reason)
        { if (State == CastCommitState.Executing) { var previous=State; State = CastCommitState.DispatchAborted; EndReason = reason; Release(); ObserveTransition(previous,false); } }
        internal void Failed(string reason = "ExecutionException")
        {
            if (State is not (CastCommitState.Prepared or CastCommitState.Committed or CastCommitState.Executing)) return;
            var previous=State; var pending=PendingAfter;
            State = CastCommitState.ExecutionException; EndReason = reason; Release(); ObserveTransition(previous,pending);
        }
        internal bool Cancel(string reason = "Cancelled")
        {
            // 실행 중이거나 끝난 루트에 취소가 재진입해도 효과의 수명이나 종료 결과를 덮어쓰지 않습니다.
            if (State is not (CastCommitState.Prepared or CastCommitState.Committed)) return false;
            var previous=State; var pending=PendingAfter;
            State = CastCommitState.Cancelled; EndReason = reason; Release(); ObserveTransition(previous,pending); return true;
        }
        internal string Describe() => $"commitId={CommitId} slot={Slot} manaCost={ManaCost} commitTick={CommitTick} dueTick={DueTick} state={State} reason={EndReason}";
        private void Release()
        {
            var release = _releasePending; _releasePending = null; _validatePending = null; release?.Invoke(); PendingAfter=false;
        }
    }
}
