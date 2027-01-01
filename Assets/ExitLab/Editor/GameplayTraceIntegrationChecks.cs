using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Stopwatch=System.Diagnostics.Stopwatch;
using System.Threading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.Profiling;
using NoWebGame.Characters;
using NoWebGame.Combat.Runtime;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Actions;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Combat.Targeting;
using NoWebGame.Entities.Relations;
using NoWebGame.Diagnostics.Runtime;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Systems.Time;
using NoWebGame.Systems.Data;
using NoWebGame.Moves;
using Object=UnityEngine.Object;
using GameTime=NoWebGame.Systems.Time.Time;
namespace ExitLab
{
    [InitializeOnLoad]
    public static class GameplayTraceIntegrationChecks
    {
        private static string Output=>File.ReadAllText("g1-output-path.txt").Trim();
        private static readonly List<string> Results=new();
        private static void Check(bool condition,string name){if(!condition)throw new Exception(name);Results.Add("PASS "+name);}
        private static void Guard(){if(!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))throw new Exception("Validation copy only");}
        private static object Call(object o,string name,params object[] args)=>o.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(o,args);
        private static TraceValue V(TraceRecord r,string name)=>r.values.Single(v=>v.name==name);
        static GameplayTraceIntegrationChecks()
        {
            EditorApplication.playModeStateChanged+=state=> {
                if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("TraceG5.Load",false))return;
                SessionState.SetBool("TraceG5.Load",false);
                try{if(SessionState.GetBool("TraceG5.Memory",false)){SessionState.SetBool("TraceG5.Memory",false);MemoryChecks();}else if(SessionState.GetBool("TraceG5.Short",false)){SessionState.SetBool("TraceG5.Short",false);RunShortCore();}else StartLoad();}catch(Exception e){Fail(e);}
            };
        }
        public static void RunLoad()
        {
            Guard();SessionState.SetBool("TraceG5.Load",true);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);EditorApplication.EnterPlaymode();
        }
        public static void RunShort(){SessionState.SetBool("TraceG5.Short",true);RunLoad();}
        private static void RunShortCore()
        {
            Results.Clear();SnapshotChecks();SnapshotBoundaries();
            GameplayTraceStackChecks.Run();
            File.WriteAllLines(Path.Combine(Output,"g5-short-results.txt"),Results);EditorApplication.Exit(0);
        }
        public static void RunMemory(){SessionState.SetBool("TraceG5.Memory",true);RunLoad();}
        [Serializable]private sealed class MemorySample
        {
            public string mode;public int tick,states,observedStates;public long managedAfterCollection;public TraceHealthSnapshot health;
        }
        private static void MemoryChecks()
        {
            Results.Clear();AttackLog.Enabled=false;UnityEngine.Debug.unityLogger.logEnabled=false;
            var samples=new List<MemorySample>();string expected=null;
            foreach(var mode in new[]{"off","on"})
            {
                TraceRecorder.Stop();TraceRecorder.Configure(false,TraceCategory.All,false,"");TraceSession session=null;
                if(mode=="on")
                {
                    var options=new TraceOptions{DirectoryPath=Output,SourceLabel="G5_memory_null_sink"};
                    var ctor=typeof(TraceSession).GetConstructor(BindingFlags.Instance|BindingFlags.NonPublic,null,new[]{typeof(TraceOptions),typeof(Func<Stream>),typeof(Func<TraceRecord,string>)},null);
                    session=(TraceSession)ctor.Invoke(new object[]{options,(Func<Stream>)(()=>Stream.Null),null});
                    typeof(TraceRecorder).GetProperty("Current").SetValue(null,session);
                }
                using(var battle=new Battle(100))
                {
                    for(var block=0;block<10;block++)
                    {
                        for(var i=0;i<3600;i++)battle.Step();
                        if(session!=null){var deadline=DateTime.UtcNow.AddSeconds(5);while(session.Health().queuedRecords!=0 && DateTime.UtcNow<deadline)Thread.Sleep(1);}
                        var states=0;var observed=0;
                        foreach(var entity in battle.Actors)
                        {
                            var manager=entity.Context.StackManager;var flags=BindingFlags.Instance|BindingFlags.NonPublic;
                            states+=((System.Collections.IDictionary)typeof(StackManager).GetField("_stackStorage",flags).GetValue(manager)).Count;
                            observed+=((System.Collections.IDictionary)typeof(StackManager).GetField("_traceStates",flags).GetValue(manager)).Count;
                        }
                        Check(observed<=states,"observed Stack state registry contains no ended lifetimes at block "+block+" "+mode);
                        samples.Add(new MemorySample{mode=mode,tick=(int)battle.Clock.TickCount,states=states,observedStates=observed,managedAfterCollection=GC.GetTotalMemory(true),health=session?.Health()});
                    }
                    if(expected==null)expected=battle.Signature();else Check(expected==battle.Signature(),"36000 Tick positive-damage OFF/ON signatures match");
                    Check(battle.Actors.All(x=>x.Context.Stats.Stats.Health<1000000),"positive damage reaches actual HP in "+mode);
                }
                Finish(session);if(session!=null)Check(!session.Health().incomplete,"full encoding/queue/null sink memory run has no loss");
            }
            File.WriteAllLines(Path.Combine(Output,"memory-samples.jsonl"),samples.Select(x=>JsonUtility.ToJson(x)));
            File.WriteAllLines(Path.Combine(Output,"memory-results.txt"),Results);UnityEngine.Debug.unityLogger.logEnabled=true;EditorApplication.Exit(0);
        }
        private static void Finish(TraceSession session)
        {
            TraceRecorder.Stop();var end=DateTime.UtcNow.AddSeconds(5);
            while(session!=null && !session.WorkerFinished && DateTime.UtcNow<end)Thread.Sleep(1);
            Check(session==null || session.WorkerFinished,"writer finished");
        }
        private static TraceSession Start(string name)
        {
            TraceRecorder.Stop();var options=new TraceOptions{DirectoryPath=Path.Combine(Output,name),SourceLabel="G5_"+name};
            TraceRecorder.Start(options);return TraceRecorder.Current;
        }
        // StackTriggerExecutor는 시전 명령의 대상 탐색을 거치지 않는다.
        // 이 검사에서만 스택 적용자를 자기 피해의 대상으로 명시한다.
        private sealed class SelfTriggerDamage : DamageMechanism
        {
            protected override void ExecuteCore(CastContext ctx)
            {
                var self = TargetPolicy.EntityOf(ctx.Caster);
                if (!self || ctx.Mode != TargetMode.TowardsSelf)
                    throw new InvalidOperationException("G5 self trigger requires a live caster and TowardsSelf");
                base.ExecuteCore(new CastContext(ctx.Mech,ctx.Caster,SkillTarget.ForEntity(self),ctx.Damage,
                    ctx.Var,ctx.Mode,ctx.Exit,ctx.OriginCastPosition,ctx.Trace,ctx.Source,ctx.SwitchSelection));
            }
        }

        private sealed class Battle:IDisposable
        {
            internal readonly Ticker Clock=new();internal readonly DelayScheduler Scheduler=new();
            internal readonly List<Object> Owned=new();internal readonly GameplayTraceLoadEntity[] Actors=new GameplayTraceLoadEntity[5];
            private readonly CommandCollector Collector;
            private readonly BuffDefinition Buff;private readonly CCDefinition CC;private readonly VariableDefinition Variable;private readonly TriggerableDefinition Trigger;
            internal Battle(ushort damageValue=1)
            {
                typeof(GameTime).GetProperty("Ticker").SetValue(null,Clock);typeof(GameTime).GetProperty("DelayScheduler").SetValue(null,Scheduler);
                var go=Go("G5 services");go.SetActive(false);var resolver=go.AddComponent<TargetResolver>();Collector=go.AddComponent<CommandCollector>();go.SetActive(true);
                Buff=Def<BuffDefinition>();Buff.Type=EffectType.DRBoost;Buff.Value=25;Buff.duration=90;
                CC=Def<CCDefinition>();CC.Type=EffectType.Stunned;CC.duration=10;
                Variable=Def<VariableDefinition>();Variable.duration=ushort.MaxValue;Variable.isPeriodic=true;Variable.periodTick=30;
                Trigger=Def<TriggerableDefinition>();Trigger.duration=180;Trigger.threshold=3;
                var triggerDamage=new SelfTriggerDamage{damageValue=damageValue};
                triggerDamage.ConfigureRelativeTargets(TargetRelationMask.Self);
                Trigger.effect=new MechanismData{mechanism=triggerDamage,mode=TargetMode.TowardsSelf};
                for(var i=0;i<Actors.Length;i++)
                {
                    var actor=Go(new[]{"Player","DummyAlly","CasterEnemy1","CasterEnemy2","DummyEnemy"}[i]).AddComponent<GameplayTraceLoadEntity>();Actors[i]=actor;
                    var ctx=new Context(actor,actor.gameObject,actor.transform,resolver,Collector,null,new NoWebGame.Combat.Runtime.Logger("G5"));actor.Context=ctx;ctx.RegisterScheduler(Scheduler);
                    var stats=new StatsBridge(ctx,new BaseStatsContainer(1000000,0,1000000,0,20,0,5));ctx.RegisterStats(stats);
                    var storage=new VariableStorage();ctx.RegisterVariableStorage(storage);var stacks=new StackManager(ctx,storage);ctx.RegisterStackManager(stacks);
                    var skill=Def<NoWebGame.Combat.Definitions.SkillData>();skill.ManaCost=1;
                    var damage=new DamageMechanism{damageValue=damageValue};JsonUtility.FromJsonOverwrite("{\"delayTicks\":2,\"cooldownTicks\":10}",damage);
                    damage.ConfigureRelativeTargets(TargetRelationMask.Self);
                    skill.mechanismData=new MechanismData{mechanism=damage,mode=TargetMode.TowardsSelf};
                    var attacker=new Attacker(ctx,actor.transform,new Dictionary<SkillSlot,SkillBinding>{{SkillSlot.Attack,new SkillBinding{skillData=skill}}},Collector);ctx.RegisterAttacker(attacker);
                    ctx.RegisterAct(new ActBridge(null,attacker));stacks.ApplyStack(new StackKey(Variable,"init"),3,0);
                }
            }
            private GameObject Go(string name){var go=new GameObject(name);Owned.Add(go);return go;}
            private T Def<T>()where T:ScriptableObject {var d=ScriptableObject.CreateInstance<T>();Owned.Add(d);if(d is StackDefinition s){s.maxStacks=3;s.duration=90;}return d;}
            internal void CheckSelfTrigger()
            {
                // 132 Tick 스냅샷만으로는 threshold 3에 도달하지 않으므로 별도로 확인한다.
                var actor=Actors[1];
                var stats=actor.Context.Stats.Stats;
                int hp=stats.Health, hits=actor.Hits;
                actor.Context.StackManager.ApplyStack(new StackKey(Trigger,"self-probe",actor.transform),
                    Trigger.threshold,Clock.TickCount,metadata:new StackMetadata(20));
                Check(actor.Hits==hits+1 && stats.Health==hp,"self trigger delivers exactly one deferred hit");
                Clock.Step();
                Check(stats.Health==hp-20 && Actors.Where(x=>x!=actor).All(x=>x.Hits==0),
                    "self trigger applies to the stack applier only");
            }
            internal void Step()
            {
                Clock.Step();var tick=Clock.TickCount;
                for(var i=0;i<Actors.Length;i++)
                {
                    var ctx=Actors[i].Context;ctx.StackManager.Tick(tick);
                    if((tick+i*24)%120==0)
                    {
                        ctx.StackManager.ApplyStack(new StackKey(Buff,"buff"),1,tick);
                        ctx.StackManager.ApplyStack(new StackKey(Trigger,"trigger",Actors[i].transform),1,tick,metadata:new StackMetadata(1));
                        var receipt=ctx.StackManager.CaptureVariable(Variable);ctx.StackManager.TryConsume(receipt);
                        ctx.Attacker.EnqueueCast(SkillSlot.Attack);
                    }
                    if((tick+i*24)%120==30)ctx.StackManager.ApplyStack(new StackKey(CC,"cc"),1,tick);
                    ctx.Attacker.Tick(tick,ctx.Act.CanAttack?(byte)0:(byte)1);
                }
            }
            internal string Signature()=>string.Join("|",Actors.Select(x=>x.Context.Stats.Stats.Health+","+x.Context.Stats.Stats.Mana+","+x.Hits+","+x.Context.Act.CanAttack+","+x.Context.Stats.DR+","+x.Context.VariableStorage.GetVariable(Variable).Amount))+"/"+Scheduler.GetAllEntries().Count+"/"+Clock.TickCount;
            public void Dispose(){foreach(var a in Actors){a.Context.Attacker.Dispose();a.Context.StackManager.Dispose();}Collector.CeaseCommand();foreach(var o in Owned)if(o)Object.DestroyImmediate(o);}
        }
        private static Battle Load;
        private static TraceSession Session;
        private static Stopwatch Wall;
        private static string Baseline;
        private static int LastFrame=-1,LastProgress=-1,StartGC;
        private static readonly List<double> ProducerNs=new(),FrameNs=new(),WorkNs=new(),WorkBytes=new(),FrameGC=new();
        private static ProfilerRecorder Producer,Allocation;
        private static long InitialMemory;
        private static void StartLoad()
        {
            Guard();Results.Clear();AttackLog.Enabled=false;UnityEngine.Debug.unityLogger.logEnabled=false;
            TraceRecorder.Stop();TraceRecorder.Configure(false,TraceCategory.All,false,"");
            using(var baseline=new Battle()){for(var n=0;n<36000;n++)baseline.Step();Baseline=baseline.Signature();}
            SnapshotChecks();
            Session=Start("load-on");Load=new Battle();
            Application.targetFrameRate=60;QualitySettings.vSyncCount=0;
            Producer=ProfilerRecorder.StartNew(ProfilerCategory.Scripts,"GameplayTrace.Producer",1);
            Allocation=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame",1);
            GC.Collect();InitialMemory=Profiler.GetMonoUsedSizeLong();StartGC=GC.CollectionCount(0);Wall=Stopwatch.StartNew();
            EditorApplication.update+=Update;
        }
        private static void SnapshotChecks()
        {
            var session=Start("snapshot");
            using(var battle=new Battle(100))
            {
                for(var i=0;i<132;i++)battle.Step();var before=battle.Signature();
                Check(battle.Actors.All(x=>x.Hits>0),"all five self attacks reach their receivers");
                Check(battle.Actors.Any(x=>x.Context.Stats.Stats.Health<1000000),"snapshot scenario includes actual nonzero damage");
                var targets=battle.Actors.Cast<NoWebGame.Entities.Core.Entity>().ToArray();
                GameplayTraceSnapshot.Capture("ScenarioStarted","T04","1",targets);
                GameplayTraceSnapshot.Capture("ScenarioSnapshot","T04","1",targets);
                GameplayTraceSnapshot.Capture("ScenarioEnded","T04","1",targets);
                Check(before==battle.Signature(),"snapshot preserves all actual domain state and reservations");
                TraceRecorder.Configure(true,TraceCategory.CastCommit,false,"nonmatching");
                GameplayTraceSnapshot.Capture("ScenarioSnapshot","T04","filtered",targets);
                Check(before==battle.Signature(),"explicit scenario remains observational under category and actor filters");
            }
            Finish(session);Check(!session.Health().incomplete,"snapshot writer complete");
            var rows=File.ReadAllLines(session.FilePath).Select(JsonUtility.FromJson<TraceRecord>).ToArray();
            Check(rows.Count(r=>r.phase=="entity")==20,"five selected Entities captured at four explicit markers");
            Check(rows.Any(r=>r.phase=="stackSummary") && rows.Any(r=>r.phase=="castSlot") && rows.Any(r=>r.phase=="stack"),"snapshot includes Stack, queues, Pending and cooldown providers");
            Check(rows.Where(r=>r.phase=="entity").All(r=>V(r,"statsKnown").boolean && V(r,"hp").known),"supported snapshots contain real Stats");
        }
        private static void SnapshotBoundaries()
        {
            var session=Start("snapshot-bounds");
            using(var battle=new Battle(100))
            {
                battle.CheckSelfTrigger();
                var unknown=new GameObject("unsupported").AddComponent<TemporaryAITarget>();
                GameplayTraceSnapshot.Capture("ScenarioSnapshot","T13","unsupported",new NoWebGame.Entities.Core.Entity[]{unknown});Object.DestroyImmediate(unknown.gameObject);
                var targets=Enumerable.Repeat<NoWebGame.Entities.Core.Entity>(battle.Actors[0],33).ToArray();
                GameplayTraceSnapshot.Capture("ScenarioSnapshot","T12","target-cap",targets);
                var def=ScriptableObject.CreateInstance<VariableDefinition>();def.maxStacks=1;def.duration=ushort.MaxValue;battle.Owned.Add(def);
                for(var i=0;i<65;i++)battle.Actors[0].Context.StackManager.ApplyStack(new StackKey(def,"cap"+i),1,0);
                GameplayTraceSnapshot.Capture("ScenarioSnapshot","T12","stack-cap",new NoWebGame.Entities.Core.Entity[]{battle.Actors[0]});
                TraceRecorder.Configure(false,TraceCategory.All,false,"");var before=session.Health().attempted;var state=battle.Signature();
                GameplayTraceSnapshot.Capture("ScenarioSnapshot","T12","off",targets);
                Check(session.Health().attempted==before && state==battle.Signature(),"OFF snapshot neither records nor changes domain state");
                TraceRecorder.Configure(true,TraceCategory.All,false,"");
            }
            Finish(session);Check(!session.Health().incomplete,"bounded snapshot is explicit, without recorder loss");
            var rows=File.ReadAllLines(session.FilePath).Select(JsonUtility.FromJson<TraceRecord>).ToArray();
            Check(rows.Any(r=>r.phase=="entity" && !V(r,"contextKnown").boolean && !V(r,"hp").known),"unsupported provider reports unknown, not numeric zero");
            Check(rows.Any(r=>r.values.Any(v=>v.name=="targetsOmitted" && v.boolean)),"target bound disclosed");
            Check(rows.Any(r=>r.phase=="stackSummary" && V(r,"statesOmitted").boolean),"Stack bound disclosed");
            Check(!rows.Any(r=>r.values.Any(v=>v.name=="runId" && v.text=="off")),"OFF scenario absent");
        }
        private static void Update()
        {
            try
            {
                if(LastFrame==UnityEngine.Time.frameCount){EditorApplication.QueuePlayerLoopUpdate();return;}LastFrame=UnityEngine.Time.frameCount;
                if(Producer.Count>0)ProducerNs.Add(Producer.LastValue);
                if(Allocation.Count>0)FrameGC.Add(Allocation.LastValue);
                FrameNs.Add(UnityEngine.Time.unscaledDeltaTime*1e9);
                var target=Math.Min(36000,(long)(Wall.Elapsed.TotalSeconds*60));
                var allocated=GC.GetAllocatedBytesForCurrentThread();var started=Stopwatch.GetTimestamp();
                while(Load.Clock.TickCount<target)Load.Step();
                WorkNs.Add((Stopwatch.GetTimestamp()-started)*1e9/Stopwatch.Frequency);WorkBytes.Add(GC.GetAllocatedBytesForCurrentThread()-allocated);
                TraceRecorder.Pulse();
                var minute=(int)(Wall.Elapsed.TotalSeconds/60);
                if(minute!=LastProgress){LastProgress=minute;File.WriteAllText(Path.Combine(Output,"load-progress.json"),JsonUtility.ToJson(Session.Health(),true)+"\nTick="+Load.Clock.TickCount+" elapsed="+Wall.Elapsed.TotalSeconds);}
                if(Load.Clock.TickCount>=36000)CompleteLoad();else EditorApplication.QueuePlayerLoopUpdate();
            }
            catch(Exception e){Fail(e);}
        }
        [Serializable]private sealed class Metrics
        {
            public string unity,cpu,os,signature;public int cores,frames,gcCollections;public long monoStart,monoEnd;public double wallSeconds,producerP95Ms,workP95Ms,frameP95Ms,workAllocationP95,frameAllocationP95;public bool producerRecorderValid,allocationRecorderValid,budgetPassed;public TraceHealthSnapshot health;
        }
        private static double P95(List<double> list){if(list.Count==0)return -1;list.Sort();return list[(int)((list.Count-1)*.95)];}
        private static void CompleteLoad()
        {
            EditorApplication.update-=Update;var signature=Load.Signature();Check(signature==Baseline,"36000 Tick OFF/ON actual state, hit count and reservations match");
            var m=new Metrics{unity=Application.unityVersion,cpu=SystemInfo.processorType,cores=SystemInfo.processorCount,os=SystemInfo.operatingSystem,signature=signature,
                frames=FrameNs.Count,wallSeconds=Wall.Elapsed.TotalSeconds,gcCollections=GC.CollectionCount(0)-StartGC,monoStart=InitialMemory,monoEnd=Profiler.GetMonoUsedSizeLong(),
                producerRecorderValid=Producer.Valid,allocationRecorderValid=Allocation.Valid,producerP95Ms=P95(ProducerNs)/1e6,workP95Ms=P95(WorkNs)/1e6,frameP95Ms=P95(FrameNs)/1e6,
                workAllocationP95=P95(WorkBytes),frameAllocationP95=P95(FrameGC)};
            Producer.Dispose();Allocation.Dispose();GameplayTraceSnapshot.Capture("ScenarioEnded","T12","G5_load",Load.Actors.Cast<NoWebGame.Entities.Core.Entity>().ToArray());Load.Dispose();Load=null;Finish(Session);m.health=Session.Health();m.budgetPassed=m.producerRecorderValid && m.producerP95Ms<=.833333 && !m.health.incomplete;
            File.WriteAllText(Path.Combine(Output,"load-metrics.json"),JsonUtility.ToJson(m,true));
            File.WriteAllLines(Path.Combine(Output,"g5-results.txt"),Results);UnityEngine.Debug.unityLogger.logEnabled=true;EditorApplication.Exit(0);
        }
        private static void Fail(Exception error)
        {
            EditorApplication.update-=Update;UnityEngine.Debug.unityLogger.logEnabled=true;UnityEngine.Debug.LogException(error);TraceRecorder.Stop();
            Results.Add("FAIL "+error);File.WriteAllLines(Path.Combine(Output,"g5-results.txt"),Results);EditorApplication.Exit(1);
        }
    }
}
