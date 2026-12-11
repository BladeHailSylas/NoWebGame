using System.Threading;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Stacks.Definitions;
namespace NoWebGame.Diagnostics.Runtime.GameplayTrace
{
    /// <summary>게임 Key/payload와 독립적인 원인 값입니다. 재진입 큐는 같은 요청 값을 전달합니다.</summary>
    public readonly struct TraceRequestContext
    {
        private static long _next;
        public readonly AttackTrace Cause;
        public readonly long RequestId;
        public readonly string SessionId, Source;
        public TraceRequestContext(AttackTrace cause,string source)
        {
            Cause=cause;Source=source;
            var session=TraceRecorder.Current;
            SessionId=session?.SessionId;
            RequestId=session?.CanObserve(TraceCategory.Stack|TraceCategory.Buff|TraceCategory.CC|TraceCategory.Trigger|TraceCategory.VariableSwitch)==true
                ?Interlocked.Increment(ref _next):0;
        }
        internal TraceRequestContext Ensure(string source) => RequestId!=0 && SessionId==TraceRecorder.Current?.SessionId ? this : new TraceRequestContext(Cause,Source??source);
    }
    public interface ITracedStackReceiver
    {
        void ApplyTracedStack(StackKey key,long tick,int amount,StackMetadata metadata,TraceRequestContext trace);
    }
}
