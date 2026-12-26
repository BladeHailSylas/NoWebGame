using NoWebGame.Characters;
using NoWebGame.Combat.Effects.Runtime;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Entities.Enemy;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Combat.Actions;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Runtime;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Targeting;
using NoWebGame.Entities.Relations;
using NoWebGame.Movement.Travel;
using NoWebGame.Systems.Time;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;













using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using GameTime = NoWebGame.Systems.Time.Time;

namespace ExitLab
{
    /// <summary>
    /// S0 수정 전 기준 검사. KNOWN_DEFECT는 성공 동작이 아니라 확정 계약의 위반입니다.
    /// 원본 에셋을 저장하지 않으며 marker가 있는 별도 batch 사본에서만 실행합니다.
    /// </summary>
    [InitializeOnLoad]
    public static class StackBaselineChecks
    {
        private static readonly List<string> Results = new();
        private static readonly List<string> Errors = new();
        private static int _defects;
        static StackBaselineChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("StackS0.Run", false)) return;
                SessionState.SetBool("StackS0.Run", false);
                try { Run(); EditorApplication.Exit(0); }
                catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
            };
        }
        public static void RunPlayMode()
        {
            Guard(); SessionState.SetBool("StackS0.Run", true);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }
        private static void Guard()
        {
            if (!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))
                throw new InvalidOperationException("Isolated validation copy only");
        }
        private static void Check(bool condition, string name)
        {
            if (!condition) throw new Exception(name);
            Results.Add("PASS " + name);
        }
        private static void Defect(string id, string actual, string expected, bool fingerprint)
        {
            Check(fingerprint, "baseline fingerprint " + id);
            _defects++;
            Results.Add($"KNOWN_DEFECT {id}: actual={actual}; required={expected}");
        }
        private static object Get(object obj, string field) => obj.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(obj);
        private static void Set(object obj, string field, object value) => obj.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(obj, value);
        private static void Call(object obj, string method) => obj.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(obj, null);
        private static void Observe(string message, string trace, LogType type)
        { if (type is LogType.Error or LogType.Exception or LogType.Assert) Errors.Add(message); }

        private sealed class Fixture : IDisposable
        {
            public readonly List<Object> Owned = new();
            public readonly Ticker Clock = new();
            public readonly DelayScheduler Scheduler = new();
            public readonly CommandCollector Collector;
            public readonly TargetResolver Resolver;
            public int StackCommands;
            public Fixture()
            {
                typeof(GameTime).GetProperty("Ticker").SetValue(null, Clock);
                typeof(GameTime).GetProperty("DelayScheduler").SetValue(null, Scheduler);
                var services = Go("S0 services"); services.SetActive(false);
                Resolver = services.AddComponent<TargetResolver>();
                Collector = services.AddComponent<CommandCollector>(); services.SetActive(true);
                Collector.CommandEnqueued += cmd => { if (cmd.Mech is StackMechanism) StackCommands++; };
            }
            public GameObject Go(string name) { var go = new GameObject(name); Owned.Add(go); return go; }
            public T Def<T>() where T : ScriptableObject { var def = ScriptableObject.CreateInstance<T>(); Owned.Add(def); return def; }
            public EnemyEntity Enemy(string name, Vector2 position)
            {
                var spec = Def<CharacterSpec>(); spec.baseHp = 100; spec.baseMana = 100; spec.baseAttack = 100;
                spec.CharacterVariables = new();
                var go = Go(name); go.SetActive(false); go.transform.position = position;
                go.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
                go.AddComponent<BoxCollider2D>(); var enemy = go.AddComponent<EnemyEntity>(); enemy.InstallSpec(spec);
                // Default Layer의 Unknown 관계로 명중이 거부되지 않도록 fixture 관계를 명시합니다.
                enemy.RelationProfile = EntityRelationProfile.ExplicitNeutral;
                Set(enemy, "targetResolver", Resolver); Set(enemy, "commandCollector", Collector);
                go.SetActive(true);
                // 동기 PlayMode 검사: 실제 Start 초기화만 명시 호출합니다.
                Call(enemy, "Start");
                return enemy;
            }
            public StackManager Manager(int attack, out StatsContainer stats)
            {
                var entity = Go("S0 stats owner").AddComponent<TemporaryAITarget>();
                var ctx = new Context(entity, entity.gameObject, entity.transform, Resolver, Collector, null, null);
                ctx.RegisterScheduler(Scheduler);
                var bridge = new StatsBridge(ctx, new BaseStatsContainer(100, 0, 100, 0, attack, 100, 100));
                ctx.RegisterStats(bridge); ctx.RegisterAct(new ActBridge(null, null)); stats = bridge.Stats;
                return new StackManager(ctx, new VariableStorage());
            }
            public void Step(int count) { for (var i = 0; i < count; i++) Clock.Step(); }
            public void Dispose()
            {
                Collector.CeaseCommand();
                for (var i = Owned.Count - 1; i >= 0; i--) if (Owned[i]) Object.DestroyImmediate(Owned[i]);
            }
        }
        public static void Run()
        {
            Guard(); if (!Application.isPlaying) throw new Exception("PlayMode required");
            Results.Clear(); Errors.Clear(); _defects = 0;
            var ticker = GameTime.Ticker; var scheduler = GameTime.DelayScheduler;
            var ti = Ticker.Instance; var si = DelayScheduler.Instance; var collector = CommandCollector.Instance;
            var physics = Physics2D.simulationMode;
            Application.logMessageReceived += Observe;
            try
            {
                Physics2D.simulationMode = SimulationMode2D.Script;
                Buffs(); ProjectileCC(); Characteristics();
                Check(Errors.Count == 0, "no unexpected Unity errors: " + string.Join(";", Errors));
                Results.Add($"SUMMARY observedKnownDefects={_defects}; baseline reproduction only, NOT stabilization passed");
            }
            catch (Exception error) { Results.Add("FAIL " + error); throw; }
            finally
            {
                Physics2D.simulationMode = physics;
                Application.logMessageReceived -= Observe;
                typeof(GameTime).GetProperty("Ticker").SetValue(null, ticker);
                typeof(GameTime).GetProperty("DelayScheduler").SetValue(null, scheduler);
                typeof(Ticker).GetProperty("Instance").SetValue(null, ti); DelayScheduler.Instance = si;
                typeof(CommandCollector).GetProperty("Instance").SetValue(null, collector);
                File.WriteAllLines(Path.GetFullPath(Path.Combine(Application.dataPath, "../../stack-s0-results.txt")), Results);
            }
        }
        private static void Buffs()
        {
            using var f = new Fixture();
            var buff = f.Def<BuffDefinition>(); buff.Type = EffectType.DamageBoost; buff.Value = 10; buff.duration = 3; buff.maxStacks = 1;
            var key = new StackKey(buff); var manager = f.Manager(100, out var stats);
            manager.ApplyStack(key, 1, 0); manager.ApplyStack(key, 1, 1); manager.Tick(4);
            Check(stats.AttackDamage == 100, "R03-cap fixed: capped Buff fully expires");
            buff.maxStacks = 10;
            var split = f.Manager(5, out var ss); var batch = f.Manager(5, out var bs);
            split.ApplyStack(key, 1, 0); split.ApplyStack(key, 1, 0); batch.ApplyStack(key, 2, 0);
            Check(ss.AttackDamage == 6 && bs.AttackDamage == 6, "R03-batching fixed: split and batch both equal 6");
            split.Tick(3); batch.Tick(3);
            Check(ss.AttackDamage == 5 && bs.AttackDamage == 5, "R03-rounding-release fixed: both return to 5");
            foreach (var type in new[] { EffectType.APBoost, EffectType.DRBoost })
            {
                buff.Type = type; var listManager = f.Manager(100, out var ls);
                listManager.ApplyStack(key, 1, 0); listManager.ApplyStack(key, 1, 0);
                var list = type == EffectType.APBoost ? ls.ArmorPenetration : ls.DamageReduction;
                double Factor() => (double)typeof(StatsContainer).GetMethod("OwnedPercentageFactor", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ls, new object[] { type });
                Check(list.Count == 0 && Math.Abs(Factor() - 0.8) < 1e-12, type + " owned aggregate 20 percent; no duplicate legacy entries");
                if (type == EffectType.DRBoost)
                    Check(Math.Abs(ls.TotalDamageReduction() - 0.8) < 1e-12, "DR truncation fixed: aggregate 20 percent leaves factor 0.8");
                listManager.Tick(3);
                Check(list.Count == 0 && Factor() == 1, "R03-" + type + "-release fixed: no remaining contribution");
            }
        }
        private static Dictionary<StackKey, StackStatus> States(StackManager manager) => (Dictionary<StackKey, StackStatus>)Get(manager, "_stackStorage");
        // V2 E1: 원래 Collider/Chain Fixture를 재사용하며 자연 프레임 검사는 별도로 수행합니다.
        internal static V1CheckEvidence ProjectileCCMatrix(EffectType type)
        {
            var e = new V1CheckEvidence("V2.Projectile." + type); Fixture f = null;
            var clock = GameTime.Ticker; var scheduler = GameTime.DelayScheduler;
            var collector = CommandCollector.Instance; var physics = Physics2D.simulationMode;
            try
            {
                Physics2D.simulationMode = SimulationMode2D.Script; f = new Fixture();
                var a = f.Enemy("CasterEnemy1", Vector2.zero); var b = f.Enemy("CasterEnemy2", new Vector2(0,-2));
                var target = f.Enemy("DummyEnemy", new Vector2(2,0));
                var manager = (StackManager)Get(target,"_stackManager"); var act = (ActBridge)Get(target,"_actBridge");
                var cc = f.Def<CCDefinition>(); cc.name="V2."+type; cc.Type=type; cc.duration=180; cc.maxStacks=100;
                var sm = new StackMechanism { stack=cc, amount=1 };
                sm.ConfigureRelativeTargets(TargetRelationMask.Neutral);
                var ka=new StackKey(cc,a.name,a.transform); var kb=new StackKey(cc,b.name,b.transform);
                int totalHits=0;
                long Fire(EnemyEntity source, StackKey key, int expected)
                {
                    var go=f.Go("V2 projectile");go.transform.position=source.transform.position;
                    go.AddComponent<Rigidbody2D>().bodyType=RigidbodyType2D.Kinematic;go.AddComponent<CircleCollider2D>().radius=.1f;
                    var p=go.AddComponent<ProjectileEntity>();
                    var m=new ProjectileMechanism {speed=120,lifeTick=30,callbackMode=ExitCallbackMode.Classified,
                        onHit=new List<MechanismData>{new(){mechanism=sm,mode=TargetMode.TowardsEntity}}};
                    m.ConfigureRelativeTargets(TargetRelationMask.Neutral);
                    // 다른 시전자와 겹치지 않는 배치에서 실제 대상 Collider까지 이동합니다.
                    p.Init(new CastContext(m,source.transform,SkillTarget.ForEntity(target),default));
                    for(int i=0;i<20 && p.UniqueHitCount==0;i++){Physics2D.SyncTransforms();f.Step(1);Physics2D.Simulate(1f/60);p.AfterPhysics();}
                    e.Check(p.UniqueHitCount==1,"unique collider hit",1,p.UniqueHitCount);totalHits++;
                    for(int i=0;i<5 && (!States(manager).ContainsKey(key)||States(manager)[key].Amount!=expected);i++)f.Step(1);
                    e.Check(States(manager).ContainsKey(key)&&States(manager)[key].Amount==expected,"hit reaches exact StackKey",expected,States(manager).ContainsKey(key)?States(manager)[key].Amount:-1);
                    e.Check(f.Scheduler.GetRemaining(States(manager)[key].DelayId,f.Clock.TickCount)==180,"refresh due is application tick plus180");
                    var applied=f.Clock.TickCount;if(go)Object.DestroyImmediate(go);return applied;
                }
                for(int cycle=0;cycle<20;cycle++)
                {
                    e.Check(States(manager).Count==0 && act.CanMove && act.CanAttack,"cycle starts without CC residue");
                    long lastA=0;for(int hit=1;hit<=10;hit++)lastA=Fire(a,ka,hit);
                    e.Check((int)Get(act,"_immovableCount")== (type==EffectType.Suppressed?0:1) && (int)Get(act,"_innoxiousCount")== (type==EffectType.Rooted?0:1),"ten same-Key hits contribute once");
                    f.Step(10);var lastB=Fire(b,kb,1);
                    f.Step((int)(lastA+179-f.Clock.TickCount));e.Check(States(manager).ContainsKey(ka)&&States(manager).ContainsKey(kb),"both live before A due");
                    f.Step(1);e.Check(!States(manager).ContainsKey(ka)&&States(manager).ContainsKey(kb),"A expires independently at due");
                    e.Check(act.CanMove==(type==EffectType.Suppressed)&&act.CanAttack==(type==EffectType.Rooted),"B preserves its restriction");
                    f.Step((int)(lastB+180-f.Clock.TickCount));
                    e.Check(States(manager).Count==0&&act.CanMove&&act.CanAttack&&f.Scheduler.GetAllEntries().Count==0,"both ended, counters and reservations restored");
                }
                e.Check(totalHits==220&&f.StackCommands==220,"twenty cycles x eleven actual hit chains",220,f.StackCommands);e.completed=true;
            }
            catch(Exception error){e.Fail(error);}
            finally
            {
                if(f!=null)e.Cleanup(f.Dispose);
                e.Cleanup(()=>Physics2D.simulationMode=physics);
                e.Cleanup(()=>typeof(GameTime).GetProperty("Ticker").SetValue(null,clock));
                e.Cleanup(()=>typeof(GameTime).GetProperty("DelayScheduler").SetValue(null,scheduler));
                e.Cleanup(()=>typeof(CommandCollector).GetProperty("Instance").SetValue(null,collector));e.Finish();
            }
            return e;
        }

        private static void ProjectileCC()
        {
            using var f = new Fixture();
            var caster = f.Enemy("S0 enemy caster", Vector2.zero);
            var target = f.Enemy("S0 target", new Vector2(2, 0));
            var stacks = (StackManager)Get(target, "_stackManager"); var act = (ActBridge)Get(target, "_actBridge");
            var cc = f.Def<CCDefinition>(); cc.Type = EffectType.Suppressed; cc.duration = 120; cc.maxStacks = 1000000;
            var stack = new StackMechanism { stack = cc, amount = 1 };
            var all = TargetRelationMask.Self | TargetRelationMask.Ally | TargetRelationMask.Enemy | TargetRelationMask.Neutral | TargetRelationMask.Unrelated;
            stack.ConfigureRelativeTargets(all);
            // S4: 같은 실제 명중에 Buff 누적과 Trigger 후속 Chain을 함께 연결합니다.
            var buff = f.Def<BuffDefinition>(); buff.Type = EffectType.DamageBoost; buff.Value = 10; buff.duration = 120;
            var buffStack = new StackMechanism { stack = buff }; buffStack.ConfigureRelativeTargets(all);
            var trigger = f.Def<TriggerableDefinition>(); trigger.threshold = 2; trigger.duration = 120;
            var triggeredBuff = new StackMechanism { stack = buff }; triggeredBuff.ConfigureRelativeTargets(all);
            trigger.effect = new MechanismData { mechanism = new DummyMechanism { onHit = new List<MechanismData> {
                new() { mechanism = triggeredBuff, mode = TargetMode.TowardsSelf } } } };
            ((DummyMechanism)trigger.effect.mechanism).ConfigureRelativeTargets(TargetRelationMask.Self);
            var triggerStack = new StackMechanism { stack = trigger }; triggerStack.ConfigureRelativeTargets(all);
            var key = new StackKey(cc, caster.name, caster.transform);
            for (var hit = 1; hit <= 2; hit++)
            {
                var go = f.Go("S0 projectile " + hit); go.transform.position = Vector2.zero;
                go.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
                go.AddComponent<CircleCollider2D>().radius = 0.1f;
                var projectile = go.AddComponent<ProjectileEntity>();
                var mech = new ProjectileMechanism { speed = 60, lifeTick = 30, callbackMode = ExitCallbackMode.Classified,
                    onHit = new List<MechanismData> { new() { mechanism = stack, mode = TargetMode.TowardsEntity },
                        new() { mechanism = buffStack, mode = TargetMode.TowardsEntity }, new() { mechanism = triggerStack, mode = TargetMode.TowardsEntity } } };
                mech.ConfigureRelativeTargets(all & ~TargetRelationMask.Self);
                projectile.Init(new CastContext(mech, caster.transform, SkillTarget.ForEntity(target), default));
                for (var step = 0; step < 12 && projectile.UniqueHitCount == 0; step++)
                {
                    Physics2D.SyncTransforms(); f.Step(1); Physics2D.Simulate(1f / 60); projectile.AfterPhysics();
                }
                Check(projectile.UniqueHitCount == 1, "actual Projectile collider hit " + hit);
                f.Step(3);
                Check(f.StackCommands == hit * 3 + (hit == 2 ? 1 : 0) && States(stacks)[key].Amount == hit, "Chain Collector -> StackMechanism -> Enemy.Enqueue -> StackManager " + hit);
                Results.Add($"OBSERVE hit={hit};tick={f.Clock.TickCount};amount={States(stacks)[key].Amount};counter={Get(act, "_innoxiousCount")}");
                // Destroy is deferred in PlayMode; remove the finished fixture before firing again.
                if (go) Object.DestroyImmediate(go);
            }
            Check(!act.CanAttack && act.CanMove, "Suppressed blocks attack only before expiry");
            Check(((StatsBridge)Get(target, "_statsBridge")).Stats.AttackDamage == 120, "S4 actual hit Buff stacks calculate total contribution");
            Check(((StatsBridge)Get(caster, "_statsBridge")).Stats.AttackDamage == 110 && !States(stacks).ContainsKey(new StackKey(trigger, caster.name, caster.transform)), "S4 Trigger consumes then directly emits follow-up Chain to caster");
            f.Step(121);
            Check(!States(stacks).ContainsKey(key), "CC stack actually expired");
            var remaining = (int)Get(act, "_innoxiousCount");
            // S1부터 정상 계약으로 전환합니다. 수정 전 결과는 S0 산출물에 보존했습니다.
            Check(remaining == 0 && act.CanAttack, "STACK-CC-01 fixed: actual Projectile Chain expires with counter=0 and CanAttack=True");
            Check(((StatsBridge)Get(target, "_statsBridge")).Stats.AttackDamage == 100 && ((StatsBridge)Get(caster, "_statsBridge")).Stats.AttackDamage == 100, "S4 both hit Buff and triggered follow-up expire without residue");
        }
        private static void Characteristics()
        {
            using var f = new Fixture(); var manager = f.Manager(100, out _);
            var variable = f.Def<VariableDefinition>(); variable.duration = ushort.MaxValue;
            var buff = f.Def<BuffDefinition>(); buff.Type = EffectType.DamageBoost; buff.Value = 10; buff.duration = ushort.MaxValue;
            var vk = new StackKey(variable); var bk = new StackKey(buff);
            manager.ApplyStack(vk, 1, 0); manager.ApplyStack(bk, 1, 0); manager.Tick(65535);
            Check(States(manager).ContainsKey(vk) && !States(manager).ContainsKey(bk), "preserve existing 65535 sentinel difference");
            var a = f.Go("same"); var b = f.Go("same");
            Check(new StackKey(buff, a.name, a.transform).Equals(new StackKey(buff, b.name, b.transform)), "preserve name-based key equality");
            var enemy = f.Enemy("disabled target", new Vector2(20, 0));
            var sm = (StackManager)Get(enemy, "_stackManager");
            enemy.gameObject.SetActive(false); enemy.ApplyStack(bk, f.Clock.TickCount); f.Step(5);
            Check(!States(sm).ContainsKey(bk), "disabled owner queues without ticking");
            enemy.gameObject.SetActive(true); f.Step(1);
            Check(States(sm).ContainsKey(bk), "reenabled owner applies queued request");
            var trigger = f.Def<TriggerableDefinition>(); trigger.threshold = 3; trigger.duration = 2;
            var tk = new StackKey(trigger); manager.ApplyStack(tk, 1, 0, metadata: new StackMetadata(7)); manager.Tick(2);
            var payloads = (Dictionary<StackKey, StackMetadata>)Get(manager, "_metadata");
            Check(!States(manager).ContainsKey(tk) && !payloads.ContainsKey(tk), "Trigger expiry removes amount and payload together");
        }
    }
}
