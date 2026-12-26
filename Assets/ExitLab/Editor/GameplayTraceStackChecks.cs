using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using NoWebGame.Combat.Actions;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Combat.Runtime;
using NoWebGame.Combat.Spatial;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Stats;
using NoWebGame.Diagnostics.Runtime;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Systems.Time;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object=UnityEngine.Object;
namespace ExitLab
{
    [InitializeOnLoad]
    public static class GameplayTraceStackChecks
    {
        private static readonly List<string> Results=new();
        private static string Output;
        private const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        static GameplayTraceStackChecks()
        {
            EditorApplication.playModeStateChanged+=state=> {
                if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("TraceG34.Run",false))return;
                SessionState.SetBool("TraceG34.Run",false);
                try{Run();EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
            };
        }
        public static void RunPlayMode()
        {
            Guard();SessionState.SetBool("TraceG34.Run",true);EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);EditorApplication.EnterPlaymode();
        }
        private static void Guard(){if(!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))throw new Exception("Validation copy only");}
        private static void Check(bool value,string name){if(!value)throw new Exception(name);Results.Add("PASS "+name);}
        private static object Call(object value,string name,params object[] args)=>value.GetType().GetMethod(name,Hidden).Invoke(value,args);
        private static TraceValue V(TraceRecord r,string name)=>r.values.Single(v=>v.name==name);
        private sealed class Probe:TeleportMechanism
        {
            public Probe() => ConfigureRelativeTargets(NoWebGame.Entities.Relations.TargetRelationMask.None);
            public int Count;public Action Action;
            protected override void ExecuteCore(CastContext ctx){Count++;Action?.Invoke();}
        }
        private sealed class Fixture:IDisposable
        {
            public readonly List<Object> Owned=new();
            public readonly TemporaryAITarget Entity;
            public readonly DelayScheduler Scheduler=new();
            public readonly StatsBridge Stats;
            public readonly ActBridge Act=new(null,null);
            public readonly StackManager Manager;
            public Fixture()
            {
                var go=new GameObject("Trace stack owner");Owned.Add(go);Entity=go.AddComponent<TemporaryAITarget>();
                var ctx=new Context(Entity,go,go.transform,null,null,null,null);ctx.RegisterScheduler(Scheduler);ctx.RegisterAct(Act);
                Stats=new StatsBridge(ctx,new BaseStatsContainer(100,0,100,0,5,5,5));ctx.RegisterStats(Stats);
                Manager=new StackManager(ctx,new VariableStorage());ctx.RegisterStackManager(Manager);
            }
            public T Def<T>()where T:StackDefinition{var d=ScriptableObject.CreateInstance<T>();d.name=typeof(T).Name;Owned.Add(d);d.maxStacks=3;d.duration=5;return d;}
            public Dictionary<StackKey,StackStatus> States=>(Dictionary<StackKey,StackStatus>)typeof(StackManager).GetField("_stackStorage",Hidden).GetValue(Manager);
            public void Dispose(){Manager.Dispose();foreach(var o in Owned)if(o)Object.DestroyImmediate(o);}
        }
        private static TraceSession Begin(string mode)
        {
            TraceRecorder.Stop();if(mode=="off")return null;
            var options=new TraceOptions{DirectoryPath=Path.Combine(Output,mode),FlushMilliseconds=10,CloseMilliseconds=250};
            if(mode=="filter")options.Categories=TraceCategory.Buff|TraceCategory.Trigger;
            if(mode=="overflow")options.QueueBytes=1;
            if(mode=="fault")
            {
                var ctor=typeof(TraceSession).GetConstructor(Hidden,null,new[]{typeof(TraceOptions),typeof(Func<Stream>),typeof(Func<TraceRecord,string>)},null);
                var s=(TraceSession)ctor.Invoke(new object[]{options,(Func<Stream>)(()=>throw new IOException("G34 expected output failure")),null});
                typeof(TraceRecorder).GetProperty("Current").SetValue(null,s);return s;
            }
            TraceRecorder.Start(options);return TraceRecorder.Current;
        }
        private static void Close(TraceSession session)
        {
            TraceRecorder.Stop();var end=DateTime.UtcNow.AddSeconds(5);
            while(session!=null && !session.WorkerFinished && DateTime.UtcNow<end)Thread.Sleep(1);
            Check(session==null || session.WorkerFinished,"worker finishes");
        }
        public static void Run()
        {
            Guard();Output=File.ReadAllText("g1-output-path.txt").Trim();Results.Clear();Directory.CreateDirectory(Output);
            try
            {
                foreach(var mode in new[]{"off","on","filter","fault","overflow"})Domain(mode);
                Evidence();CoverageRestart();SwitchProfiles();
                var session=Begin("stack-regression");
                try{StackLifecycleChecks.Run();StackTriggerChecks.Run();StackBuffChecks.Run();StackTransitionChecks.Run();StackBaselineChecks.Run();}
                finally{Close(session);}
                Check(!session.Health().incomplete,"existing Stack regression trace has no recording loss");
                File.WriteAllText(Path.Combine(Output,"g34-regression-trace-path.txt"),session.FilePath);
                Debug.Log("GameplayTraceStackChecks PASS "+Results.Count);
            }
            catch(Exception error){Results.Add("FAIL "+error);throw;}
            finally{TraceRecorder.Stop();File.WriteAllLines(Path.Combine(Output,"g34-results.txt"),Results);}
        }
        private static void Domain(string mode)
        {
            var session=Begin(mode);
            using(var f=new Fixture())
            {
                var m=f.Manager;var buff=f.Def<BuffDefinition>();buff.Type=EffectType.DamageBoost;buff.Value=10;
                var key=new StackKey(buff,"same",f.Entity.transform);
                var cause=AttackTrace.Root(f.Entity.transform).Command().Effect();
                m.EnqueueStack(new StackDelta(key,1,trace:new TraceRequestContext(cause,"FixtureMechanism")));m.Tick(1);
                m.ApplyStack(key,1,2);Check(f.Stats.Stats.AttackDamage==6 && f.States[key].Amount==2,mode+" Buff total rounding");
                m.ApplyStack(key,50,3);m.ApplyStack(key,1,4);
                Check(f.Stats.Stats.AttackDamage==7 && f.States[key].Amount==3,mode+" cap does not add effect");
                m.Tick(9);Check(f.Stats.Stats.AttackDamage==5 && !f.States.ContainsKey(key),mode+" Buff expiration exact release");
                m.ApplyStack(key,1,10);m.ApplyStack(key,-1,11);Check(f.Stats.Stats.AttackDamage==5,mode+" new Buff lifecycle partial removal");
                var dr=f.Def<BuffDefinition>();dr.Type=EffectType.DRBoost;dr.Value=25;var drKey=new StackKey(dr,"dr");
                m.ApplyStack(drKey,2,12);Check(f.Stats.DR==.5,mode+" owned percentage total");m.ApplyStack(drKey,-2,13);Check(f.Stats.DR==1,mode+" percentage restored");
                var cc=f.Def<CCDefinition>();cc.Type=EffectType.Stunned;var a=new StackKey(cc,"a");var b=new StackKey(cc,"b");
                m.ApplyStack(a,1,20);m.ApplyStack(a,1,21);m.ApplyStack(b,1,22);m.ApplyStack(a,-2,23);
                Check(!f.Act.CanAttack && !f.Act.CanMove,mode+" different CC Key remains after first release");m.Tick(27);
                Check(f.Act.CanAttack && f.Act.CanMove,mode+" all CC restrictions released");
                var trigger=f.Def<TriggerableDefinition>();trigger.threshold=3;trigger.duration=10;var probe=new Probe();
                probe.ConfigureDestination(new DestinationSettings{mode=DestinationMode.BasePosition,position=new BasePositionData{anchor=BasePositionAnchor.ExitPosition}});
                trigger.effect=new MechanismData{mechanism=probe,mode=TargetMode.TowardsSelf};var t=new StackKey(trigger,"trigger",f.Entity.transform);
                m.ApplyStack(t,2,30,metadata:new StackMetadata(2));m.ApplyStack(t,1,31,metadata:new StackMetadata(3));
                Check(probe.Count==0 && f.States[t].Amount==3,mode+" preparation failure retains threshold state");
                probe.ConfigureDestination(default);probe.Action=()=>{m.ApplyStack(t,1,32,metadata:new StackMetadata(7));throw new Exception("G34ExpectedExecution");};
                m.ApplyStack(t,0,32,metadata:new StackMetadata(1));Check(probe.Count==1 && !f.States.ContainsKey(t),mode+" zero-increase retry consumes before throwing execution");
                m.Tick(33);Check(f.States[t].Amount==1 && probe.Count==1,mode+" reentry is a new accumulation cycle without automatic retry");
                m.Tick(43);Check(!f.States.ContainsKey(t),mode+" untriggered state expires");
                var variable=f.Def<VariableDefinition>();variable.isPeriodic=true;variable.periodTick=5;variable.duration=ushort.MaxValue;var vk=new StackKey(variable,"variable");
                m.ApplyStack(vk,3,50);var receipt=m.CaptureVariable(variable);m.TryConsume(receipt);
                Check(f.States[vk].Amount==0 && !m.Storage.Has(variable) && receipt.Consumption.Consumed,mode+" periodic zero state survives consumption");
                m.Tick(55);Check(f.States[vk].Amount==1,mode+" periodic recharge advances");m.TryConsume(receipt);Check(f.States[vk].Amount==1,mode+" old receipt cannot consume new quantity");
                var fresh=m.CaptureVariable(variable);var transaction=Call(fresh.Consumption,"Begin",56L);Call(transaction,"Rollback");Call(transaction,"Observe",default(AttackTrace));
                Check(f.States[vk].Amount==1 && !fresh.Consumption.Consumed,mode+" rollback restores quantity without consuming receipt");
                transaction=Call(fresh.Consumption,"Begin",57L);m.Dispose();Call(transaction,"Rollback");
                Check(f.States.Count==0 && f.Scheduler.GetAllEntries().Count==0,mode+" disposal prevents late rollback resurrection");
            }
            Close(session);
            if(mode=="on"){Check(!session.Health().incomplete,"normal trace complete");File.WriteAllText(Path.Combine(Output,"g34-domain-trace-path.txt"),session.FilePath);}
            if(mode is "fault" or "overflow")Check(session.Health().incomplete,mode+" loss explicitly visible");
        }
        private static void Evidence()
        {
            var rows=File.ReadAllLines(File.ReadAllText(Path.Combine(Output,"g34-domain-trace-path.txt"))).Select(JsonUtility.FromJson<TraceRecord>).ToArray();
            var request=rows.First(r=>r.eventName=="StackRequested" && V(r,"source").text=="FixtureMechanism");
            Check(rows.Any(r=>r.eventName=="StackChanged" && r.links.requestId==request.links.requestId && r.links.effectId==request.links.effectId),"queue carries exact request and originating effect");
            var buffs=rows.Where(r=>r.eventName=="BuffContributionChanged").ToArray();
            Check(buffs.Take(4).Select(r=>r.links.stateId).Distinct().Count()==1,"Buff refresh retains state identity");
            Check(buffs[4].links.stateId!=buffs[0].links.stateId,"ended Key gets a new state identity");
            var cc=rows.Where(r=>r.eventName=="CCContributionChanged").ToArray();
            Check(cc.Count(r=>V(r,"action").text=="acquire")==2 && cc.Count(r=>V(r,"action").text=="refresh")==1 && cc.Count(r=>V(r,"action").text=="release")==2,"CC acquire/refresh/release reflects owned contributions");
            var attempts=rows.Where(r=>r.eventName=="TriggerAttempt").ToArray();var consumed=rows.Single(r=>r.eventName=="TriggerConsumed");
            Check(attempts.Length==2 && attempts.Select(r=>V(r,"attemptId").text).Distinct().Count()==2,"failed attempt and zero retry have different attempt IDs");
            Check(V(consumed,"payload").integer==6 && V(consumed,"amount").integer==3,"consumed payload snapshot includes retry request exactly once");
            var linked=rows.Single(r=>r.eventName=="TriggerExecutionLinked");var finished=rows.Single(r=>r.eventName=="TriggerExecutionFinished");
            Check(linked.links.stateId==consumed.links.stateId && finished.links.rootId==V(linked,"newRootId").text && finished.phase=="exception","consumed state links to new throwing direct execution");
            Check(rows.Any(r=>r.eventName=="StackDeferred" && r.reason=="Reentrant"),"reentrant request has explicit deferred evidence");
            Check(rows.Any(r=>r.eventName=="StackChanged" && r.reason=="Accumulate" && r.links.stateId!=consumed.links.stateId),"reentry creates independent state lifetime");
            Check(rows.Any(r=>r.eventName=="ConsumptionChanged" && r.phase=="rolledBack") && rows.Any(r=>r.eventName=="ConsumptionChanged" && r.phase=="discarded") && rows.Any(r=>r.eventName=="ConsumptionChanged" && r.phase=="noop"),"receipt rollback/discard/noop remain distinct");
        }
        // Existing domain assertions remain the oracle; these checks independently inspect emitted evidence.
        private static void SwitchProfiles()
        {
            foreach(var mode in new[]{"off","on","filter","fault","overflow"})
            {
                var session=Begin(mode);
                try
                {
                    typeof(CastCommitChecks).GetMethod("SwitchCosts",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
                    Check(true,mode+" existing Switch cost, frozen branch, stale receipt and descendant assertions");
                }
                finally{Close(session);}
                if(mode!="on")continue;
                Check(!session.Health().incomplete,"Switch trace complete");
                var rows=File.ReadAllLines(session.FilePath).Select(JsonUtility.FromJson<TraceRecord>).ToArray();
                var selections=rows.Where(r=>r.eventName=="SwitchSelected" && r.phase=="admitted").ToArray();
                var commits=rows.Where(r=>r.eventName=="ConsumptionChanged" && r.phase=="committed").ToArray();
                Check(selections.Any(r=>V(r,"consume").boolean) && selections.Any(r=>!V(r,"consume").boolean),"Switch records both consume policies");
                Check(commits.Any(r=>!string.IsNullOrEmpty(r.links.receiptId) && selections.Any(s=>s.links.receiptId==r.links.receiptId && s.links.commandId==r.links.commandId)),"Switch admission and committed consumption share receipt and command");
                Check(selections.Any(s=>rows.Any(r=>r.eventName=="SwitchSelected" && r.phase=="executing" && r.links.commandId==s.links.commandId && V(r,"branchType").text==V(s,"branchType").text && V(r,"capturedAmount").integer==V(s,"capturedAmount").integer)),"delayed execution preserves recorded branch and amount");
                Check(commits.GroupBy(r=>r.links.receiptId).All(g=>!string.IsNullOrEmpty(g.Key) && g.Count()==1),"every paid receipt commits only once");
                Check(commits.All(r=>selections.Any(a=>a.links.receiptId==r.links.receiptId && a.links.commandId==r.links.commandId)),"all receipt commits join an admitted selection");
                var executing=rows.Where(r=>r.eventName=="SwitchSelected" && r.phase=="executing").ToArray();
                Check(executing.Length>0 && executing.All(r=>selections.Any(a=>a.links.commandId==r.links.commandId && V(a,"branchType").text==V(r,"branchType").text && V(a,"capturedAmount").integer==V(r,"capturedAmount").integer)),"all executions preserve admitted branch and amount");
                File.WriteAllText(Path.Combine(Output,"g34-switch-trace-path.txt"),session.FilePath);
            }
        }
        private static void CoverageRestart()
        {
            var session=Begin("coverage");using(var f=new Fixture())
            {
                var d=f.Def<BuffDefinition>();d.Type=EffectType.DamageBoost;d.Value=10;var k=new StackKey(d,"coverage");
                f.Manager.ApplyStack(k,1,0);TraceRecorder.Configure(false,TraceCategory.All,false,"");f.Manager.ApplyStack(k,-1,1);f.Manager.ApplyStack(k,1,2);
                TraceRecorder.Configure(true,TraceCategory.All,false,"");f.Manager.ApplyStack(k,1,3);
            }
            Close(session);var rows=File.ReadAllLines(session.FilePath).Select(JsonUtility.FromJson<TraceRecord>).Where(r=>r.eventName=="StateObserved").ToArray();
            Check(rows.Select(r=>r.links.stateId).Distinct().Count()>=2 && rows.Any(r=>!V(r,"originKnown").boolean),"recording restart does not invent continuous state provenance");
        }
    }
}
