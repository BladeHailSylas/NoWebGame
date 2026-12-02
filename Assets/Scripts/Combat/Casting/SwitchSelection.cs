using NoWebGame.Diagnostics.Runtime;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using global::NoWebGame.Combat.Mechanisms;
using global::NoWebGame.Moves;
using global::NoWebGame.Combat.Stacks.Runtime;




namespace NoWebGame.Combat.Casting
{
    /// <summary>큐 수락 때 선택한 분기와 소비 정책을 고정합니다. Variable 자료는 CastContext.Var에 남습니다.</summary>
    public sealed class SwitchSelection
    {
        public MechanismData Branch { get; }
        public bool Consume { get; }
        private readonly bool _alreadyConsumed;
        private int _branchIndex=-1;
        internal SwitchSelection(SwitchMechanism mechanism, SwitchVariable variable)
        {
            Consume = mechanism.Consume;_alreadyConsumed=variable.Consumption?.Consumed==true;
            var branch = mechanism.defaultFollowUp;
            var index=-1;
            if (variable.Variable && mechanism.cases != null)
                foreach (var item in mechanism.cases)
                    {index++;if (item?.variable == variable.Variable) { branch = item.followUp;_branchIndex=index; break; }}
            if (branch != null) Branch = new MechanismData { mechanism = branch.mechanism, mode = branch.mode,
                requireRetarget = branch.requireRetarget, respectBusy = branch.respectBusy, targetSource = branch.targetSource };
        }
        internal void Observe(AttackTrace trace,SwitchVariable variable,string phase)
        {
            GameplayTraceHooks.Observe(TraceCategory.VariableSwitch,trace,"SwitchSelected",r=> {
                r.phase=phase;r.links.receiptId=GameplayTraceHooks.Identity(variable.Consumption);r.links.definitionId=GameplayTraceHooks.Identity(variable.Variable);
                r.values=new[]{TraceValue.Boolean("consume",Consume),TraceValue.Integer("branchIndex",_branchIndex),TraceValue.Boolean("defaultBranch",_branchIndex<0),
                    TraceValue.Text("branchType",Branch?.mechanism?.GetType().FullName),TraceValue.Integer("capturedAmount",variable.Amount)};
            });
            if(Consume && _alreadyConsumed && phase=="admitted")GameplayTraceHooks.Observe(TraceCategory.VariableSwitch,trace,"ConsumptionChanged",r=> {
                r.phase="noop";r.reason="ReceiptAlreadyConsumed";r.links.receiptId=GameplayTraceHooks.Identity(variable.Consumption);r.values=new[]{TraceValue.Integer("requested",variable.Amount)};
            });
        }
        internal bool CanAccept(SwitchVariable variable) => !Consume || !variable.Variable ||
            (variable.Consumption != null && variable.Consumption.Key.def == variable.Variable &&
             variable.Consumption.Amount == variable.Amount && variable.Consumption.CanConsume);
        internal global::NoWebGame.Combat.Stacks.Runtime.StackManager.ConsumptionChange Begin(SwitchVariable variable, long tick)
            => Consume && variable.Variable ? variable.Consumption.Begin(tick) : null;
    }
}
