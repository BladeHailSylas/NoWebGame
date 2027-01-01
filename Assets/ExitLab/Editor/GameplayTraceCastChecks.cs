using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Combat.Spatial;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Interaction;
using NoWebGame.Combat.Targeting;
using NoWebGame.Diagnostics.Runtime;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Systems.Time;
using UnityEngine;

namespace ExitLab
{
    /// <summary>사본에서만 실행합니다. 실제 자원/실행 횟수를 oracle로 두고 파일 증거는 별도로 검사합니다.</summary>
    public static class GameplayTraceCastChecks
    {
        private static readonly List<string> Results=new();
        private static string Output;
        private const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        private sealed class Probe : DummyMechanism
        {
            public Probe() => ConfigureRelativeTargets(NoWebGame.Entities.Relations.TargetRelationMask.Self);
            public int Count;
            public Action<CastContext> Action;
            protected override void ExecuteCore(CastContext context) { Count++;Action?.Invoke(context); }
        }
        private static void Check(bool condition,string label)
        { if(!condition)throw new Exception(label);Results.Add("PASS "+label); }
        private static T Field<T>(object value,string name) => (T)value.GetType().GetField(name,BindingFlags.Public|BindingFlags.Instance).GetValue(value);
        private static object Call(object value,string name,params object[] args) => value.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).Invoke(value,args);
        private static object Fixture() => Activator.CreateInstance(typeof(CastCommitChecks).GetNestedType("Fixture",BindingFlags.NonPublic),true);
        private static TraceValue Value(TraceRecord row,string name) => row.values.Single(v=>v.name==name);
        private static void Finish(TraceSession session)
        {
            TraceRecorder.Stop(); var end=DateTime.UtcNow.AddSeconds(5);
            while(session!=null && !session.WorkerFinished && DateTime.UtcNow<end)Thread.Sleep(1);
            Check(session==null || session.WorkerFinished,"writer finished");
        }
        private static TraceSession Begin(string mode)
        {
            TraceRecorder.Stop();
            if(mode=="off")return null;
            var options=new TraceOptions {DirectoryPath=Path.Combine(Output,mode),FlushMilliseconds=10,CloseMilliseconds=250};
            if(mode=="overflow")options.QueueBytes=1;
            if(mode=="outputFault")
            {
                var constructor=typeof(TraceSession).GetConstructor(Hidden,null,new[]{typeof(TraceOptions),typeof(Func<Stream>),typeof(Func<TraceRecord,string>)},null);
                var session=(TraceSession)constructor.Invoke(new object[]{options,(Func<Stream>)(()=>throw new IOException("Injected G2 IO failure")),null});
                typeof(TraceRecorder).GetProperty("Current").SetValue(null,session);
                return session;
            }
            TraceRecorder.Start(options);return TraceRecorder.Current;
        }
        public static void Run()
        {
            if(!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))throw new Exception("Validation copy only");
            Output=File.ReadAllText("g1-output-path.txt").Trim();Directory.CreateDirectory(Output);Results.Clear();
            try
            {
                foreach(var mode in new[]{"off","on","outputFault","overflow"})DomainComparison(mode);
                StructuredEvidence();DeathCallback();CaptureFault();IdentityCoverage();ObserverBoundary();
                GameplayTraceChecks.Run();
                Debug.Log("GameplayTraceCastChecks PASS "+Results.Count);
            }
            catch(Exception error){Results.Add("FAIL "+error);throw;}
            finally{TraceRecorder.Stop();File.WriteAllLines(Path.Combine(Output,"g2-results.txt"),Results);}
        }
        private static void DomainComparison(string mode)
        {
            var session=Begin(mode);
            var f=Fixture();
            try
            {
                var stats=Field<StatsBridge>(f,"Stats");var attacker=Field<Attacker>(f,"Attacker");
                var collector=Field<CommandCollector>(f,"Collector");var caster=Field<TemporaryAITarget>(f,"Caster");
                var clock=Field<Ticker>(f,"Clock");var scheduler=Field<DelayScheduler>(f,"Scheduler");
                collector.CommandEnqueued += _ => throw new InvalidOperationException("G2ExpectedObserverFailure");
                var child=new Probe();var parent=new Probe();
                JsonUtility.FromJsonOverwrite("{\"delayTicks\":2,\"cooldownTicks\":4}",parent);
                parent.Action=ctx=> {
                    var trace=ctx.Trace.Damage();
                    new InteractionFilter(caster,stats,Field<StackManager>(f,"Stacks")).FilterDamage(new DamageData(DamageType.Normal,100,100,0,1,caster.transform,trace));
                    SkillUtils.ActivateChain(new[]{new MechanismData{mechanism=child,mode=TargetMode.TowardsSelf}},ctx,trigger:"G2Child");
                };
                stats.Stats.DamageReduction.Add(25);
                Call(f,"Bind",parent,20,SkillSlot.Attack);
                Call(f,"Cast",new object[]{new[]{SkillSlot.Attack,SkillSlot.Attack}});
                Check(stats.Stats.Mana==80 && attacker.IsPending(SkillSlot.Attack) && scheduler.GetAllEntries().Count==2,mode+" one admission, actual Mana/CD/Pending");
                Call(f,"Step",2);
                Check(parent.Count==1 && child.Count==0 && stats.Stats.Health==100 && !attacker.IsPending(SkillSlot.Attack),mode+" execution queues damage and releases Pending");
                Call(f,"Step",1);
                Check(stats.Stats.Health==25 && child.Count==1 && stats.Stats.Mana==80 && clock.TickCount==3,mode+" one child, no child root cost");
                Call(f,"Step",1);Call(f,"Cast",new object[]{new[]{SkillSlot.Attack}});attacker.CancelPending("G2Cancel");
                Call(f,"Step",4);
                Check(parent.Count==1 && stats.Stats.Mana==60 && !attacker.IsPending(SkillSlot.Attack),mode+" cancellation does not refund or rerun");
                var denied=new Probe();denied.ConfigureDestination(new DestinationSettings{mode=DestinationMode.BasePosition});
                Check(!denied.TryExecute(new CastContext(denied,caster.transform,SkillTarget.At(Vector2.zero),default)) && denied.Count==0,mode+" spatial failure does not execute");
                var throwing=new Probe{Action=_=>throw new InvalidOperationException("G2ExpectedExecution")};var propagated=false;
                try { throwing.Execute(new CastContext(throwing,caster.transform,SkillTarget.At(Vector2.zero),default)); }
                catch(InvalidOperationException){propagated=true;}
                Check(propagated && throwing.Count==1,mode+" original mechanism exception propagates once");
                attacker.Dispose();Check(scheduler.GetAllEntries().Count==0,mode+" disposal removes actual reservations");
            }
            finally {((IDisposable)f).Dispose();Finish(session);}
            if(mode=="on")
            {
                File.WriteAllText(Path.Combine(Output,"g2-domain-file.txt"),session.FilePath);
                Check(!session.Health().incomplete,"normal domain trace complete");
            }
            if(mode=="outputFault" || mode=="overflow")Check(session.Health().incomplete,mode+" missing evidence explicitly incomplete");
        }
        private static void StructuredEvidence()
        {
            var rows=File.ReadAllLines(File.ReadAllText(Path.Combine(Output,"g2-domain-file.txt"))).Select(JsonUtility.FromJson<TraceRecord>).ToArray();
            var commits = rows.Where(r=>r.eventName=="CastCommitted").ToArray();
            Check(commits.Length==2 && commits.Select(r=>r.links.commandId).Distinct().Count()==2,"both admitted roots have unique commit and exactly one cost");
            Check(commits.Sum(r=>Value(r,"manaBefore").integer-Value(r,"manaAfter").integer)==40,"full session root cost is 40, child cost absent");
            var cancelled = rows.Single(r=>r.eventName=="CommitTransition" && Value(r,"to").text=="Cancelled");
            Check(!rows.Any(r=>r.eventName=="ExecutionStarted" && r.links.commandId==cancelled.links.commandId),"cancelled root has no execution anywhere in complete session");
            var commit=rows.First(r=>r.eventName=="CastCommitted");
            Check(Value(commit,"manaBefore").integer==100 && Value(commit,"manaAfter").integer==80 && Value(commit,"pendingAfter").boolean,"Commit scalar snapshot matches actual publish boundary");
            Check(commit.tickKnown && commit.tick=="0" && commit.clockKnown,"valid zero Tick has known clock identity");
            var execution=rows.First(r=>r.eventName=="ExecutionStarted" && r.links.commandId==commit.links.commandId);
            Check(execution.links.rootId==commit.links.rootId && execution.links.effectId!=null,"Root Commit to effect identity");
            var chain=rows.First(r=>r.eventName=="ChainRequested");
            Check(chain.links.causedByEffectId==execution.links.effectId && chain.links.parentCommandId==commit.links.commandId,"child keeps parent command and causal effect separately");
            Check(rows.Any(r=>r.eventName=="ExecutionStarted" && r.links.commandId==chain.links.commandId),"actual child execution joins request");
            var math=rows.Single(r=>r.eventName=="DamageCalculated");var applied=rows.Single(r=>r.eventName=="DamageBatchApplied");
            Check(math.links.damageId==applied.links.damageId && math.links.effectId==execution.links.effectId,"damage calculation and application join actual effect");
            Check(Value(math,"drProduct").number==.75 && Value(math,"drClamped").number==.75 && Value(math,"afterInteger").number==75,"written damage math retains fractional DR");
            Check(Value(applied,"hpBefore").integer==100 && Value(applied,"hpAfter").integer==25,"actual HP delta is distinct from request/calculation");
            Check(rows.Any(r=>r.eventName=="CommitTransition" && Value(r,"to").text=="Cancelled" && !Value(r,"refund").boolean),"cancel transition explicit no refund");
            Check(rows.Where(r=>r.eventName=="ExecutionFinished").All(r=>Value(r,"effectCompletionNotImplied").boolean),"runner/mechanism return never claims effect completion");
            Check(rows.Any(r=>r.eventName=="SpatialPrepared" && !Value(r,"destinationEnabled").boolean),"disabled Destination still records Origin preparation");
            Check(rows.Any(r=>r.eventName=="SpatialPrepared" && r.phase=="rejected"),"failed spatial preparation records rejection");
        }
        private static void DeathCallback()
        {
            // 진단용 소유자가 없거나 Unity 객체가 파괴되어도 게임의 사망 콜백은 동일하게 실행되어야 합니다.
            foreach(var ownerKind in new[]{"null","alive","destroyed"})
            {
            var owner=ownerKind=="null"?null:new GameObject("Death callback owner");
            try
            {
            var session=Begin("death-"+ownerKind);var clock=new Ticker();var stats=new StatsContainer(new BaseStatsContainer(100,0,10,0,100,0,0),clock);
            if(owner)typeof(StatsContainer).GetField("TraceOwner",Hidden).SetValue(stats,owner.transform);
            if(ownerKind=="destroyed")UnityEngine.Object.DestroyImmediate(owner);
            var callbacks=0;
            Action reset=()=>{callbacks++;stats.ResetToBase();};
            typeof(StatsContainer).GetEvent("Died",Hidden).GetAddMethod(true).Invoke(stats,new object[]{reset});
            var trace=AttackTrace.Root(null).Command().Effect().Damage();
            stats.ReduceStat(ReduceType.Health,new DamageData(DamageType.Fixed,100,200,0,1,null,trace));
            Check(callbacks==0 && stats.Health==100,"death deferred until next tick");
            clock.Step();
            Check(callbacks==1 && stats.Health==100 && !stats.IsDead,"death callback resets exactly once at next tick: "+ownerKind);
            Finish(session);
            var rows=File.ReadAllLines(session.FilePath).Select(JsonUtility.FromJson<TraceRecord>).ToArray();
            var applied=rows.Single(r=>r.eventName=="DamageBatchApplied");
            Check(Value(applied,"hpAfter").integer==0 && Value(applied,"deadAfter").boolean,"damage snapshot captured before callback reset");
            Check(long.Parse(applied.seq)<long.Parse(rows.Last(r=>r.eventName=="StatsReset").seq),"damage before callback Reset evidence order");
            var math=rows.Single(r=>r.eventName=="DamageCalculated");Check(Value(math,"fixedBypass").boolean && !Value(math,"drClamped").known,"Fixed damage does not invent DR application");
            }
            finally { if(owner)UnityEngine.Object.DestroyImmediate(owner); }
            }
        }
        private static void ObserverBoundary()
        {
            var session=Begin("observer-boundary");var f=Fixture();
            try
            {
                var stats=Field<StatsBridge>(f,"Stats");var collector=Field<CommandCollector>(f,"Collector");
                collector.CommandEnqueued += _ => stats.TrySpendMana(1);
                Call(f,"Bind",new Probe(),10,SkillSlot.Attack);
                Call(f,"Cast",new object[]{new[]{SkillSlot.Attack}});
                Check(stats.Stats.Mana==89,"observer still runs after publication and may change live Mana");
                Finish(session);
                var committed=File.ReadAllLines(session.FilePath).Select(JsonUtility.FromJson<TraceRecord>).Single(r=>r.eventName=="CastCommitted");
                Check(Value(committed,"manaAfter").integer==90,"Commit snapshot is not contaminated by later observer mutation");
            }
            finally {((IDisposable)f).Dispose();}
        }
        private static void IdentityCoverage()
        {
            var session=Begin("identities");var a=new GameObject("SameName");var b=new GameObject("SameName");
            try
            {
                a.AddComponent<TemporaryAITarget>();b.AddComponent<TemporaryAITarget>();
                var first=AttackTrace.Root(a.transform);var second=AttackTrace.Root(b.transform);
                Check(first.ActorLifeId!=second.ActorLifeId,"same names retain independent Entity lifetime IDs");
                Finish(session);
                var rows=File.ReadAllLines(session.FilePath).Select(JsonUtility.FromJson<TraceRecord>).ToArray();
                Check(rows.Count(r=>r.eventName=="EntityObserved" && Value(r,"name").text=="SameName")==2,"first use supplies Entity identity even after Awake");
                var next=Begin("identities-next");
                Check(GameplayTraceHooks.Links(first).actorId==null,"old session identity is not aliased into new session");
                Finish(next);
            }
            finally {UnityEngine.Object.DestroyImmediate(a);UnityEngine.Object.DestroyImmediate(b);}
        }
        private static void CaptureFault()
        {
            var session=Begin("captureFault");var invoked=false;
            GameplayTraceHooks.Observe(TraceCategory.Stats,default,"TestFault",r=>{invoked=true;throw new Exception("capture");});
            Check(invoked && session.Health().incomplete,"DTO capture failure isolated and reported as incomplete");
            Finish(session);
        }
    }
}
