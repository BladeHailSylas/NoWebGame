using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using NoWebGame.Characters;
using NoWebGame.Combat.Actions;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Definitions;
using NoWebGame.Combat.Effects.Runtime;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Targeting;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Entities.Core;
using NoWebGame.Entities.Enemy;
using NoWebGame.Entities.Player;
using NoWebGame.Entities.Relations;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Systems.Time;
using GameTime = NoWebGame.Systems.Time.Time;
using Object = UnityEngine.Object;

namespace ExitLab
{
    /// <summary>T12 전용 통제 Tick/실제 물리 검사. 한 실행의 시계·생존 소유자를 Reset하지 않습니다.</summary>
    [InitializeOnLoad]
    public static class V02CombatCycleChecks
    {
        const string Key = "V03.Cycles";
        static IEnumerator steps;
        static double deadline;
        static V1CheckEvidence evidence;
        static Battle battle;
        static SimulationMode2D oldPhysics;
        static readonly List<string> errors = new();
        internal static string Output => File.ReadAllText("g1-output-path.txt").Trim();
        internal static long Tick => GameTime.Ticker.TickCount;
        internal static object Get(object o,string f)=>o.GetType().GetField(f,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(o);
        internal static void Set(object o,string f,object v)=>o.GetType().GetField(f,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(o,v);
        internal static StatsContainer Stats(Entity e)=>((StatsBridge)Get(e,"_statsBridge")).Stats;
        internal static StackManager Stacks(Entity e)=>(StackManager)Get(e,"_stackManager");
        internal static Attacker Attack(Entity e)=>(Attacker)Get(e,"_attacker");
        internal static ActBridge Act(Entity e)=>(ActBridge)Get(e,"_actBridge");
        internal static Dictionary<StackKey,StackStatus> States(StackManager m)=>(Dictionary<StackKey,StackStatus>)Get(m,"_stackStorage");
        internal static int Count(object o,string f){var value=Get(o,f);return (int)value.GetType().GetProperty("Count").GetValue(value);}
        static void Check(bool ok,string label,object expected=null,object actual=null)=>evidence.Check(ok,label,expected,actual);
        static V02CombatCycleChecks()
        {
            EditorApplication.playModeStateChanged+=state=> {
                if(state==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool(Key,false))
                {deadline=EditorApplication.timeSinceStartup+240;steps=Scenario();Application.logMessageReceived+=Log;EditorApplication.update+=Advance;}
            };
        }
        public static void Pilot(){Start(true);}
        public static void ThirtyCycles(){Start(false);}
        static void Start(bool pilot)
        {
            if(!Application.isBatchMode||!File.Exists("TargetMaskMigrationTestCopy.marker"))throw new Exception("Validation copy only");
            if(SessionState.GetBool(Key,false))throw new Exception("Already running");
            if(!pilot&&!File.Exists(Path.Combine(Output,"capacity-approved.json")))throw new Exception("Pilot capacity gate required");
            SessionState.SetBool(Key+"Pilot",pilot);SessionState.SetBool(Key,true);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);EditorApplication.EnterPlaymode();
        }
        static void Log(string s,string stack,LogType kind){if(kind is LogType.Error or LogType.Exception or LogType.Assert)errors.Add(s);}
        static void Advance()
        {
            try{if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("T12 deadline");if(!steps.MoveNext())Finish(null);}
            catch(Exception e){Finish(e);}
        }
        static void Finish(Exception error)
        {
            EditorApplication.update-=Advance;Application.logMessageReceived-=Log;
            try
            {
                if(error!=null)
                {
                    if(error is TimeoutException)evidence?.evidenceErrors.Add(error.ToString());else evidence?.Fail(error);
                    if(battle!=null){battle.World.CleanupActors(evidence);battle.World.CleanupDefinitions(evidence);}
                }
                evidence?.Cleanup(()=>Physics2D.simulationMode=oldPhysics);
                evidence?.Finish();
                if(battle!=null){File.WriteAllText(Path.Combine(Output,"cycle-ledger.json"),JsonUtility.ToJson(new Ledger{points=battle.Points.ToArray()},true));File.WriteAllText(Path.Combine(Output,"runtime-capacity.json"),JsonUtility.ToJson(battle.Capacity,true));}
            }
            finally{SessionState.SetBool(Key,false);EditorApplication.Exit(evidence?.outcomeVerdict=="Fail"?1:error!=null||evidence==null||evidence.evidenceErrors.Count+evidence.cleanupErrors.Count!=0?2:0);}
        }
        static IEnumerator Scenario()
        {
            bool pilot=SessionState.GetBool(Key+"Pilot",false);
            evidence=new V1CheckEvidence(pilot?"T12.CapacityPilot":"T12.Compound30");
            oldPhysics=Physics2D.simulationMode;Physics2D.simulationMode=SimulationMode2D.Script;
            battle=new Battle(evidence);
            // Awake/Start는 자연 프레임을 사용하고 이후 Tick/물리 진행만 E1으로 명시 제어합니다.
            yield return null;yield return null;
            battle.Step(2);battle.Initialize();battle.Step(1);
            battle.Checkpoint(0,"initial",0);battle.Snapshot(0,"initial");
            int cycles=pilot?3:30;
            for(int cycle=1;cycle<=cycles;cycle++)
            {
                bool destroy=pilot?cycle==3:cycle==10||cycle==20;
                foreach(var step in battle.Cycle(cycle,destroy))yield return step;
            }
            battle.Checkpoint(cycles,"after30",pilot?0:10);battle.Snapshot(cycles,"beforeDrain");
            battle.Step(302);battle.Checkpoint(cycles,"drained",pilot?0:10);battle.Snapshot(cycles,"drained");
            Check(battle.Probe.Calls==cycles&&battle.Cancelled.Calls==0,"total Switch executions and cancelled executions",cycles,battle.Probe.Calls);
            battle.World.CleanupActors(evidence);while(battle.World.Objects.Any(x=>x))yield return null;
            battle.World.CleanupDefinitions(evidence);while(battle.World.Definitions.Any(x=>x))yield return null;
            Check(errors.Count==0,"no unexpected Unity errors",0,errors.Count);evidence.completed=true;
        }
        [Serializable] internal sealed class Ledger{public Point[] points;}
        [Serializable] internal sealed class CapacitySample{public int peakQueuedBytes,peakQueuedRecords;}
        [Serializable] internal sealed class Point
        {public int cycle,generation,hp,mana,expectedHp,expectedMana,variable,states,reservations;public long tick;public string checkpoint,owner;}
        internal sealed class ProbeMechanism:DummyMechanism
        {
            public ProbeMechanism() => ConfigureRelativeTargets(TargetRelationMask.Self);
            public int Calls;protected override void ExecuteCore(CastContext ctx){Calls++;base.ExecuteCore(ctx);}}
        internal sealed class SelfDamage:DamageMechanism
        {
            protected override void ExecuteCore(CastContext ctx)
            {
                var owner=ctx.Caster.GetComponent<EnemyEntity>();
                base.ExecuteCore(new CastContext(ctx.Mech,ctx.Caster,SkillTarget.ForEntity(owner),ctx.Damage,ctx.Var,ctx.Mode,ctx.Exit,ctx.OriginCastPosition,ctx.Trace,ctx.Source,ctx.SwitchSelection));
            }
        }
        internal sealed class Battle
        {
            public readonly V02IntegrationChecks.World World=new();
            readonly V1CheckEvidence result;
            public readonly List<Point> Points=new();
            public readonly CapacitySample Capacity=new();
            public readonly ProbeMechanism Probe=new(),Cancelled=new();
            public EnemyEntity D,A,E1,E2;public PlayerEntity P;
            public VariableDefinition Charge,Permanent,Recharge,Allowed;
            public BuffDefinition Buff,DR,OtherBuff;public CCDefinition Rooted,Suppressed;public TriggerableDefinition Trigger;
            int generation=1,localCycles;
            readonly List<ProjectileEntity> shots=new();
            long start;
            public Battle(V1CheckEvidence e)
            {
                result=e;World.Runner.enabled=false;
                Charge=Variable("D.SwitchCharge",true,3);Permanent=Variable("P.Permanent",false,2);Recharge=Variable("A.Recharge",true,3);Allowed=Variable("AllowEnemyDamage",false,1);
                Buff=World.Def<BuffDefinition>();Buff.Type=EffectType.DamageBoost;Buff.Value=10;Buff.duration=180;Buff.maxStacks=3;
                DR=World.Def<BuffDefinition>();DR.Type=EffectType.DRBoost;DR.Value=20;DR.duration=180;DR.maxStacks=3;
                OtherBuff=World.Def<BuffDefinition>();OtherBuff.Type=EffectType.DamageBoost;OtherBuff.Value=10;OtherBuff.duration=300;
                Rooted=CC(EffectType.Rooted);Suppressed=CC(EffectType.Suppressed);
                Trigger=World.Def<TriggerableDefinition>();Trigger.name="D.Trigger";Trigger.threshold=3;Trigger.duration=300;Trigger.maxStacks=10;
                var self=new SelfDamage{type=DamageType.Fixed,damageValue=100};self.ConfigureRelativeTargets(TargetRelationMask.Self);
                Trigger.effect=new MechanismData{mechanism=self,mode=TargetMode.TowardsSelf};
                E1=World.Actor("CasterEnemy1",Vector2.zero,Spec());E2=World.Actor("CasterEnemy2",new Vector2(0,-1),Spec());
                A=World.Actor("DummyAlly",new Vector2(30,0),Spec());
                var go=World.Go("Player");go.SetActive(false);go.transform.position=new Vector2(20,0);go.layer=LayerMask.NameToLayer("You");
                go.AddComponent<Rigidbody2D>().bodyType=RigidbodyType2D.Kinematic;go.AddComponent<BoxCollider2D>();P=go.AddComponent<PlayerEntity>();
                Set(P,"spec",Spec());Set(P,"targetResolver",World.Resolver);Set(P,"commandCollector",World.Collector);go.SetActive(true);
                D=NewOwner();
            }
            CharacterSpec Spec(){var s=World.Spec();s.baseHp=10000;s.baseMana=1000;return s;}
            VariableDefinition Variable(string name,bool periodic,int max)
            {var v=World.Def<VariableDefinition>();v.name=name;v.isPeriodic=periodic;v.periodTick=120;v.duration=65535;v.maxStacks=max;v.exclusiveGroup=Array.Empty<ExclusiveGroup>();return v;}
            CCDefinition CC(EffectType type){var c=World.Def<CCDefinition>();c.Type=type;c.duration=60;c.maxStacks=20;return c;}
            EnemyEntity NewOwner(){var s=Spec();s.CharacterVariables.Add(Allowed);return World.Actor("DummyEnemy",new Vector2(2,0),s);}
            void ConfigureOwner()
            {
                JsonUtility.FromJsonOverwrite("{\"delayTicks\":120,\"cooldownTicks\":180}",Cancelled);
                var inner=new SwitchMechanism{cases=new[]{new SwitchCase{variable=Charge,followUp=new MechanismData{mechanism=Probe,mode=TargetMode.TowardsSelf}}}};
                inner.ConfigureRelativeTargets(TargetRelationMask.Self);
                JsonUtility.FromJsonOverwrite("{\"delayTicks\":10}",inner);
                var outer=new SwitchMechanism{cases=new[]{new SwitchCase{variable=Charge,followUp=new MechanismData{mechanism=inner,mode=TargetMode.TowardsSelf}}}};
                outer.ConfigureRelativeTargets(TargetRelationMask.Self);
                var bindings=(Dictionary<SkillSlot,SkillBinding>)Get(Attack(D),"_skills");
                bindings[SkillSlot.Attack]=new SkillBinding{skillData=World.Skill(Cancelled)};
                bindings[SkillSlot.Skill1]=new SkillBinding{skillData=World.Skill(outer)};
                D.ApplyStack(new StackKey(Charge),Tick,3);
            }
            public void Initialize(){ConfigureOwner();P.ApplyStack(new StackKey(Permanent),Tick,2);A.ApplyStack(new StackKey(Recharge),Tick,1);Apply(A,A,OtherBuff,1);start=Tick+1;}
            void Apply(EnemyEntity target,EnemyEntity caster,StackDefinition def,int amount)
            {
                var m=new StackMechanism{stack=def,amount=amount};m.ConfigureRelativeTargets(TargetRelationMask.Self|TargetRelationMask.Ally|TargetRelationMask.Enemy);
                m.Execute(new CastContext(m,caster.transform,SkillTarget.ForEntity(target),default));
            }
            public void Step(int n)
            {
                for(int i=0;i<n;i++)
                {GameTime.Ticker.Step();Physics2D.SyncTransforms();Physics2D.Simulate(1f/60);foreach(var p in shots)if(p&&!p.Result.HasValue)p.AfterPhysics();var health=TraceRecorder.Current.Health();Capacity.peakQueuedBytes=Math.Max(Capacity.peakQueuedBytes,health.queuedBytes);Capacity.peakQueuedRecords=Math.Max(Capacity.peakQueuedRecords,health.queuedRecords);}
            }
            void At(long tick){Check(Tick<=tick,"timeline did not overrun",tick,Tick);Step((int)(tick-Tick));}
            long Hit(EnemyEntity from,CCDefinition definition,int amount)
            {
                var key=new StackKey(definition,from.name,from.transform);
                var m=new StackMechanism{stack=definition};m.ConfigureRelativeTargets(TargetRelationMask.Ally);
                var p=World.Shot(from,D,m,null,120,20);shots.Add(p);
                int limit=0;while((!States(Stacks(D)).TryGetValue(key,out var state)||state.Amount!=amount)&&limit++<6)Step(1);
                Check(p.UniqueHitCount==1&&States(Stacks(D))[key].Amount==amount,"actual projectile hit and queued CC application");
                return Tick;
            }
            public IEnumerable<object> Cycle(int cycle,bool destroy)
            {
                long s=Tick;Checkpoint(cycle,"start",localCycles);Mark(cycle,"cycleStart");
                Apply(D,D,Buff,1);Apply(D,D,Buff,1);Apply(D,D,DR,1);Step(1);
                Check(Stats(D).AttackDamage==120&&Math.Abs(Stats(D).TotalDamageReduction()-.8)<1e-12,"total Buff and DR before damage");
                At(s+8);Hit(E1,Rooted,1);At(s+12);long a=Hit(E1,Rooted,2);At(s+18);long b=Hit(E2,Rooted,1);
                Check(!Act(D).CanMove&&Act(D).CanAttack&&Count(Stacks(D),"_ccContributions")==2,"two independent rooted owners");
                At(s+25);Attack(D).EnqueueCast(SkillSlot.Attack);Step(2);
                Check(Attack(D).IsPending(SkillSlot.Attack)&&Stats(D).Mana==1000-20*localCycles-10,"accepted delayed paid cast");
                At(s+30);long suppressed=Hit(E1,Suppressed,1);
                Check(!Attack(D).IsPending(SkillSlot.Attack)&&!Act(D).CanAttack,"Suppressed cancels without refund");
                At(a+59);Check(States(Stacks(D)).ContainsKey(new StackKey(Rooted,E1.name,E1.transform)),"A rooted live before due");
                Step(1);Check(!States(Stacks(D)).ContainsKey(new StackKey(Rooted,E1.name,E1.transform))&&!Act(D).CanMove,"A expires, B still blocks");
                At(b+60);Check(Act(D).CanMove&&!Act(D).CanAttack,"B expires, suppression still blocks attack");
                At(suppressed+60);Check(Act(D).CanMove&&Act(D).CanAttack,"all CC released");
                At(s+120);Attack(D).EnqueueCast(SkillSlot.Skill1);Step(1);
                Check(!Stacks(D).Storage.Has(Charge)&&Stats(D).Mana==1000-20*(localCycles+1),"Switch captures and consumes three once");
                Step(1);D.ApplyStack(new StackKey(Charge),Tick,1);Step(1);
                long rechargeDue=Tick+120;
                Check(Stacks(D).Storage.GetVariable(Charge).Amount==1,"new charge independent of captured receipt");
                At(s+140);Check(Probe.Calls==cycle&&Stacks(D).Storage.GetVariable(Charge).Amount==1,"nested Switch reuses receipt without consuming new charge");
                At(s+145);D.ApplyStack(new StackKey(Trigger,D.name,D.transform),Tick,1,new StackMetadata(1));Step(1);
                Check(States(Stacks(D))[new StackKey(Trigger,D.name,D.transform)].Amount==1,"Trigger first request retained");
                At(s+150);D.ApplyStack(new StackKey(Trigger,D.name,D.transform),Tick,1,new StackMetadata(1));Step(1);
                Check(States(Stacks(D))[new StackKey(Trigger,D.name,D.transform)].Amount==2,"Trigger second request retained");
                At(s+155);D.ApplyStack(new StackKey(Trigger,D.name,D.transform),Tick,1,new StackMetadata(1));Step(1);
                Check(!States(Stacks(D)).ContainsKey(new StackKey(Trigger,D.name,D.transform))&&Count(Stacks(D),"_metadata")==0,"Trigger consumes full state and payload");
                Check(Stats(D).Health==10000-83*localCycles,"trigger damage still queued");
                Step(1);
                Check(Stats(D).Health==10000-83*localCycles-3,"Fixed self damage exactly three");
                At(s+170);Check(Math.Abs(Stats(D).TotalDamageReduction()-.8)<1e-12,"DR still active at normal damage");
                D.TakeDamage(new DamageData(DamageType.Normal,100,100,0,1,P.transform));
                Check(Stats(D).Health==10000-83*localCycles-3,"normal damage still queued");
                Step(1);
                Check(Stats(D).Health==10000-83*(localCycles+1),"Normal100 with DR20 causes exactly80");
                At(s+181);Check(Stats(D).AttackDamage==100&&Stats(D).TotalDamageReduction()==1&&Cancelled.Calls==0,"Buff due and cancelled execution boundary");
                At(rechargeDue-1);Check(Stacks(D).Storage.GetVariable(Charge).Amount==1,"Variable before exact recharge due");
                Step(1);Check(Stacks(D).Storage.GetVariable(Charge).Amount==2,"Variable at exact recharge due");
                Step(119);Check(Stacks(D).Storage.GetVariable(Charge).Amount==2,"Variable before second due");
                Step(1);Check(Stacks(D).Storage.GetVariable(Charge).Amount==3,"Variable reaches cap at second due");
                At(s+500);localCycles++;Checkpoint(cycle,"500",localCycles);
                if(destroy)
                {
                    At(s+510);Apply(D,D,Buff,1);Apply(D,E1,Rooted,1);D.ApplyStack(new StackKey(Trigger,D.name,D.transform),Tick,2,new StackMetadata(2));
                    Attack(D).EnqueueCast(SkillSlot.Attack);Step(2);
                    Check(Attack(D).IsPending(SkillSlot.Attack)&&Stats(D).Mana==1000-20*localCycles-10,"death setup accepted without CC attack block");
                    var old=D;var manager=Stacks(old);var attacker=Attack(old);
                    int hp=10000-83*localCycles;old.TakeDamage(new DamageData(DamageType.Fixed,hp,100,0,1,P.transform));
                    Check(!Stats(old).IsDead && attacker.IsPending(SkillSlot.Attack),"lethal request still pending");
                    Step(1);
                    Check(Stats(old).IsDead&&!attacker.IsPending(SkillSlot.Attack),"lethal damage cancels Pending before explicit Destroy");
                    Mark(cycle,"driverDestroy");Object.Destroy(old.gameObject);
                    // 사용자 승인: 자동 사망→파괴를 주장하지 않고 Driver가 명시적으로 수명을 종료합니다.
                    while(old)yield return null;
                    Check(States(manager).Count==0&&Count(manager,"_metadata")==0&&Count(manager,"_collecting")==0&&Count(manager,"_resolving")==0&&Count(manager,"_consumptionChanges")==0,"destroyed owner has no states payload queues or receipts");
                    Check(Count(manager.Storage,"_raw")==0&&Count(manager.Storage,"_public")==0,"destroyed owner raw/public empty");
                    generation++;localCycles=0;D=NewOwner();while(Get(D,"_stackManager")==null)yield return null;
                    ConfigureOwner();Step(1);Check(Stats(D).Health==10000&&Stats(D).Mana==1000,"new generation independent initial oracle");
                }
                At(s+599);Checkpoint(cycle,"end",localCycles);Snapshot(cycle,"cycleEnd");Step(1);
                yield return null;
            }
            void Mark(int cycle,string checkpoint)=>TraceRecorder.Mark("ScenarioSnapshot",result.caseId,result.runId,new[]{TraceValue.Integer("cycle",cycle),TraceValue.Text("checkpoint",checkpoint),TraceValue.Integer("generation",generation)},GameplayTraceHooks.Clock());
            public void Snapshot(int cycle,string checkpoint){Mark(cycle,checkpoint);GameplayTraceSnapshot.Capture("ScenarioSnapshot",result.caseId,result.runId,new Entity[]{P,A,E1,E2,D});}
            public void Checkpoint(int cycle,string name,int k)
            {
                var m=Stacks(D);var stats=Stats(D);int variable=m.Storage.GetVariable(Charge).Amount;
                Points.Add(new Point{cycle=cycle,generation=generation,checkpoint=name,tick=Tick,owner=GameplayTraceHooks.Identity(D.transform),hp=stats.Health,mana=stats.Mana,expectedHp=10000-83*k,expectedMana=1000-20*k,variable=variable,states=States(m).Count,reservations=GameTime.DelayScheduler.GetAllEntries().Count});
                Check(stats.Health==10000-83*k&&stats.Mana==1000-20*k,"checkpoint HP/Mana ledger "+cycle+" "+name);
                Check(variable==3&&States(m).Count==2&&m.Storage.Has(Allowed),"only allowed receiver policy and charged Variable remain");
                Check(stats.AttackDamage==100&&stats.TotalDamageReduction()==1&&Count(m,"_buffContributions")==0&&Count(m,"_ccContributions")==0&&Act(D).CanMove&&Act(D).CanAttack,"checkpoint effects fully released");
                // 만료 슬롯은 default DelayId 값으로 남는 것이 기존 계약입니다. 사전 항목 수 대신 활성 예약을 검사합니다.
                bool noCooldown=((Dictionary<SkillSlot,DelayId>)Get(Attack(D),"_onCooldown")).Values.All(x=>x.Equals(default(DelayId)));
                Check(Count(m,"_metadata")==0&&Count(m,"_collecting")==0&&Count(m,"_resolving")==0&&Count(m,"_consumptionChanges")==0&&Count(Attack(D),"_pending")==0&&noCooldown,"no payload queue receipt Pending or active CD residue");
                Check(Stacks(P).Storage.GetVariable(Permanent).Amount==2&&Stats(P).Health==10000&&Stats(P).Mana==1000,"independent Player permanent quantity and resources");
                Check(new[]{E1,E2}.All(x=>Stats(x).Health==10000&&Stats(x).Mana==1000&&States(Stacks(x)).Count==0),"other casters retain independent resources and no ghost state");
                int expectedRecharge=Tick<start+120?1:Tick<start+240?2:3;
                Check(Stacks(A).Storage.GetVariable(Recharge).Amount==expectedRecharge,"independent recharge timing");
                bool otherBuff=Tick<start+300;
                Check(Stats(A).AttackDamage==(otherBuff?110:100)&&Stats(A).Health==10000&&Stats(A).Mana==1000,"other owner finite Buff lifetime");
                int allowedReservations=(expectedRecharge<3?1:0)+(otherBuff?1:0);
                Check(GameTime.DelayScheduler.GetAllEntries().Count==allowedReservations,"no unowned or expired reservations",allowedReservations,GameTime.DelayScheduler.GetAllEntries().Count);
            }
        }
    }
}
