using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using KeyboardState = UnityEngine.InputSystem.LowLevel.KeyboardState;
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
using NoWebGame.Entities.Relations;
using NoWebGame.Movement.Travel;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Systems.Time;
using GameTime = NoWebGame.Systems.Time.Time;
using Object = UnityEngine.Object;

namespace ExitLab
{
    // V2 전용 Batch 경계입니다. 일반 개발 Editor 실행과 범용 시나리오 실행기는 제공하지 않습니다.
    [InitializeOnLoad]
    public static partial class V02IntegrationChecks
    {
        const string Key="V02.Integration";
        const string AssetsRoot="Assets/PlayGroundAssets/StackValidation/";
        const TargetRelationMask All=TargetRelationMask.Self|TargetRelationMask.Ally|TargetRelationMask.Enemy|TargetRelationMask.Neutral|TargetRelationMask.Unrelated;
        static IEnumerator sequence;
        static V1CheckEvidence evidence;
        static World world;
        static double deadline;
        static readonly List<string> errors=new();
        static string Output=>File.ReadAllText("g1-output-path.txt").Trim();
        static long Tick=>GameTime.Ticker.TickCount;
        static V02IntegrationChecks()
        {
            EditorApplication.playModeStateChanged+=state=> {
                if(!SessionState.GetBool(Key,false))return;
                if(state==PlayModeStateChange.EnteredPlayMode)
                {
                    deadline=EditorApplication.timeSinceStartup+300;
                    sequence=SessionState.GetBool(Key+".smoke",false)?Smoke().GetEnumerator():Main().GetEnumerator();
                    errors.Clear();
                    diagnostics.Clear();
                    Application.logMessageReceived+=Log; EditorApplication.update+=Update;
                }
                else if(state==PlayModeStateChange.EnteredEditMode && sequence!=null)
                    Finish(new OperationCanceledException("PlayMode exited before completion"));
            };
        }
        static void Guard()
        {
            if(!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))throw new InvalidOperationException("Validation copy only");
            if(SessionState.GetBool(Key,false))throw new InvalidOperationException("V2 already running or unfinished");
        }
        // 실제 게임 세션 전용. 한 사례가 실패하더라도 다른 검사와 독립적으로 실행한다.
        // 참조가 남는지 보기 위해 매 회차 대상만 교체하고 시계는 계속 살려 둔다.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static WeakReference Wave(Ticker clock)
        {
            WeakReference sample=null;
            for(int i=0;i<32;i++)
            {
                var stats=new StatsContainer(new BaseStatsContainer(1000,0,100,0,100,0,100),clock);
                for(int j=0;j<16;j++)stats.ReduceStat(ReduceType.Health,new DamageData(DamageType.Fixed,1,100));
                if(i==clock.TickCount%2)sample=new WeakReference(stats);
                if(i%2==0)stats.ResetToBase();
            }
            clock.Step();
            return sample;
        }
        public static void RunStressRetention()
        {
            Guard();
            var clock=new Ticker();
            var samples=new WeakReference[2048];
            var rows=new List<string>{"ticks,weak_alive,managed_bytes"};
            for(int i=0;i<samples.Length;i++)
            {
                samples[i]=Wave(clock);
                if((i+1)%256!=0)continue;
                GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
                int alive=samples.Count(x=>x!=null && x.IsAlive);
                rows.Add($"{i+1},{alive},{GC.GetTotalMemory(false)}");
            }
            GC.KeepAlive(clock);
            File.WriteAllLines(Path.Combine(Output,"retention.csv"),rows);
            if(samples.Take(1792).Any(x=>x.IsAlive))throw new Exception("old targets retained");
        }
        // 검증 사본의 Play Mode에서만 수동 시각 검사에 사용할 수 있다.
        [MenuItem("ExitLab/Damage/Player hit 20")]
        static void PreviewHit()=>PreviewPlayer(false);
        [MenuItem("ExitLab/Damage/Player lethal")]
        static void PreviewDeath()=>PreviewPlayer(true);
        static void PreviewPlayer(bool lethal)
        {
            if(!Application.isPlaying || !File.Exists("TargetMaskMigrationTestCopy.marker"))
                throw new InvalidOperationException("Play Mode in validation copy only");
            var player=Object.FindFirstObjectByType<NoWebGame.Entities.Player.PlayerEntity>();
            if(!player || GameTime.Ticker==null)throw new InvalidOperationException("Active PlayerEntity and Ticker required");
            var stats=((StatsBridge)Get(player,"_statsBridge")).Stats;
            var ticker=GameTime.Ticker;
            int hp=stats.Health;
            player.TakeDamage(new DamageData(DamageType.Fixed,lethal?1000000:20,100,attacker:player.transform));
            Debug.Log($"[Preview] receipt {ticker.TickCount} HP={hp}->{stats.Health} shield={stats.Shield} special={stats.SpecialShield}");
            ticker.Schedule(1,t=>Debug.Log($"[Preview] next {t} HP={stats.Health} dead={stats.IsDead}"));
        }

        public static void RunBodies()=>RunExtra("Bodies");
        public static void RunFlight()=>RunExtra("Flight");
        public static void RunOverlap()=>RunExtra("Overlap");
        static void RunExtra(string mode){Guard();SessionState.SetString(Key+".extra",mode);Run();}
        static IEnumerable<object> Extra(string mode)
        {
            Begin("Damage."+mode); world=new World();
            var source=world.Actor("Source",Vector2.zero);
            var target=world.Actor("Receiver",new Vector2(2,0),world.Spec(allowed:true),"You");
            foreach(var step in Until(()=>Get(source,"_stackManager")!=null&&Get(target,"_stackManager")!=null))yield return step;
            var clock=GameTime.Ticker;
            var hit=new DamageMechanism{type=DamageType.Fixed,damageValue=100};
            hit.ConfigureRelativeTargets(TargetRelationMask.Enemy);
            var damage=new DamageData(DamageType.Fixed,100,100,attacker:source.transform);
            if(mode=="Overlap")
            {
                // 초기 Variable 공개 전에는 피해가 거부될 수 있다. 두 피해 모두 허용되는 시점부터 검사한다.
                foreach(var step in WaitForVariable(target,"AllowEnemyDamage"))yield return step;
                // 1 Tick 수명으로 최초 영역 질의만 실행한다.
                Physics2D.SyncTransforms();
                var go=world.Go("Single area");go.transform.position=target.transform.position;
                var area=go.AddComponent<AreaEntity>();
                area.areaShape=new NoWebGame.Moves.ObjectEntity.CircleArea{Radius=700};
                var settings=new AreaMechanism{lifeTick=1,onEnter=new(){new(){mechanism=hit,mode=TargetMode.TowardsEntity}},onExpire=new()};
                settings.ConfigureRelativeTargets(TargetRelationMask.Enemy);
                area.Init(new CastContext(settings,source.transform,SkillTarget.At(target.transform.position),damage));
                // Area 생성 다음 Tick에 onEnter 자식이 실행된다. 그 수신 Tick에 직접 피해를 더한다.
                foreach(var step in ToTick(Tick+1))yield return step;
                target.TakeDamage(new DamageData(DamageType.Fixed,40,100,attacker:source.transform));
                long start=Tick;
                Check(Stats(target).Stats.Health==1000,"both hits deferred");
                foreach(var step in ToTick(start+1))yield return step;
                Check(Stats(target).Stats.Health==860,"area 100 plus direct 40",860,Stats(target).Stats.Health);
                foreach(var step in ToTick(start+5))yield return step;
                Check(Stats(target).Stats.Health==860,"no repeated loss");
            }
            else if(mode=="Flight")
            {
                var shot=world.Shot(source,target,hit,speed:3,life:100,damage:damage);
                long start=Tick;
                foreach(var step in ToTick(start+2))yield return step;
                Check(shot && Stats(target).Stats.Health==1000,"projectile in flight");
                source.TakeDamage(new DamageData(DamageType.Fixed,1000,100,attacker:source.transform));
                foreach(var step in ToTick(start+3))yield return step;
                Check(shot && Stats(source).IsDead && source.isActiveAndEnabled,"source dead before impact, not destroyed");
                foreach(var step in ToTick(start+105))yield return step;
                Check(Stats(target).Stats.Health==900,"impact survives source death",900,Stats(target).Stats.Health);
            }
            else
            {
                GameObject Body(string name,int x)
                {
                    var g=world.Go(name);g.SetActive(false);g.transform.position=new Vector2(x,0);
                    g.layer=LayerMask.NameToLayer("You");g.AddComponent<BoxCollider2D>();
                    g.AddComponent<Rigidbody2D>().bodyType=RigidbodyType2D.Kinematic;return g;
                }
                var pg=Body("Input player",10);
                // Player와 소환체보다 먼저 접수하고 같은 Tick의 실제 이동 처리를 관찰한다.
                Action<long> receive=null;
                void Before(long t)=>receive?.Invoke(t);
                clock.OnTick+=Before;
                var renderer=pg.AddComponent<SpriteRenderer>();
                pg.AddComponent<NoWebGame.UIs.SpriteManager>();
                var player=pg.AddComponent<NoWebGame.Entities.Player.PlayerEntity>();
                var spec=world.Spec(world.Skill(new Probe()));spec.baseSpeed=100;
                player.InstallSpec(spec);Set(player,"targetResolver",world.Resolver);Set(player,"commandCollector",world.Collector);pg.SetActive(true);
                var sg=Body("Summon",15);
                var summon=sg.AddComponent<NoWebGame.Entities.Summon.SummonEntity>();
                summon.baseHp=1000;summon.baseSpeed=100;sg.SetActive(true);
                var mech=new SummonMechanism();mech.ConfigureRelativeTargets(TargetRelationMask.Self);
                summon.Init(new CastContext(mech,player.transform,SkillTarget.ForEntity(player),default));
                var ps=(StatsBridge)Get(player,"_statsBridge");var ss=(StatsBridge)Get(summon,"_statsBridge");
                var act=(ActBridge)Get(player,"_actBridge");var sa=(ActBridge)Get(summon,"_actBridge");
                var controls=(InputSystem_Actions)Get(player,"_controls");
                var devices=controls.asset.devices;
                var inputSettings=InputSystem.settings;
                var update=inputSettings.updateMode;var focus=inputSettings.editorInputBehaviorInPlayMode;var background=inputSettings.backgroundBehavior;
                Keyboard keyboard=null;
                try
                {
                    world.Runner.enabled=false;
                    inputSettings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
                    inputSettings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                    inputSettings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
                    keyboard=InputSystem.AddDevice<Keyboard>();controls.asset.devices=new InputDevice[]{keyboard};
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(UnityEngine.InputSystem.Key.D));InputSystem.Update();
                    sa.SetMovementInput(Vector2.right);
                    receive=t=>
                    {
                        player.TakeDamage(new DamageData(DamageType.Fixed,1000,100,attacker:player.transform));
                        summon.TakeDamage(new DamageData(DamageType.Fixed,1000,100,attacker:summon.transform));
                    };
                    clock.Step();receive=null;
                    long start=Tick;
                    Check((long)Get(act,"_tick")==start && (long)Get(sa,"_tick")==start,"both action ticks permitted on receipt");
                    Check(renderer.color==Color.red && ps.Stats.Health==1000,"Flash begins at receipt before HP loss");
                    Check((Vector2)Get(Get(player,"_mover"),"_moveVector")==Vector2.right,"D reaches Mover on receipt tick");
                    for(int i=0;i<8;i++)yield return null;
                    Check(Tick==start && ps.Stats.Health==1000 && ss.Stats.Health==1000,"pause retains pending damage");
                    Check(act.MovementInput.x>0,"virtual keyboard reached Player.Move",1,act.MovementInput.x);
                    world.Runner.enabled=true;
                    foreach(var step in ToTick(start+1))yield return step;
                    Check(ps.IsDead && ss.IsDead && (!sg || !sg.activeSelf),"resume applies lethal damage before summon action");
                    Check((long)Get(act,"_tick")<=start && (long)Get(sa,"_tick")<=start,"no post-death action");
                    foreach(var step in ToTick(start+4))yield return step;
                    foreach(var step in Until(()=>renderer.color==Color.white,120))yield return step;
                    Check(renderer.color==Color.white,"Flash restores original renderer color");
                    Check(!sg && ps.Stats.Health==0,"summon destroyed and player stays dead");
                }
                finally
                {
                    clock.OnTick-=Before;
                    if(keyboard!=null)InputSystem.RemoveDevice(keyboard);
                    controls.asset.devices=devices;inputSettings.updateMode=update;
                    inputSettings.editorInputBehaviorInPlayMode=focus;inputSettings.backgroundBehavior=background;
                }
            }
            foreach(var step in End())yield return step;
        }
        public static void RunDeathWindow(){Guard();SessionState.SetBool(Key+".window",true);Run();}

        // 프레임 단위 대기는 여러 Tick을 건너뛸 수 있어 실제 구독 순서 양쪽에서 관찰한다.
        static IEnumerable<object> DeathWindow()
        {
            Begin("Damage.Window"); world=new World();
            var probe=new Probe();
            JsonUtility.FromJsonOverwrite("{\"delayTicks\":1}",probe);
            var spec=world.Spec(world.Skill(probe)); spec.baseSpeed=100; spec.baseHpGen=100;
            var clock=GameTime.Ticker;
            EnemyEntity actor=null,bot=null;
            int decisions=0;
            void Before(long t)
            {
                if(t==300)
                {
                    foreach(var e in new[]{actor,bot})
                        e.TakeDamage(new DamageData(DamageType.Fixed,1000,100,attacker:e.transform));
                    decisions=bot.AIDecisionCount;
                }
                if(t==300 || t==301)
                {
                    Act(actor).SetMovementInput(t==300?Vector2.right:Vector2.left);
                    Attack(actor).EnqueueCast(t==300?SkillSlot.Attack:SkillSlot.Skill1);
                }
            }
            bool live=false,blocked=false,settled=false;
            void AtGain(long t)
            {
                if(t==301)settled=Stats(actor).IsDead && Stats(bot).IsDead &&
                    !Attack(actor).IsPending(SkillSlot.Attack) && probe.Calls==0 && !blocked;
            }
            void After(long t)
            {
                var s=Stats(actor).Stats;
                if(t==300)
                    live=s.Health==1000 && s.Mana==90 && Attack(actor).IsPending(SkillSlot.Attack)
                        && (Vector2)Get(Get(actor,"_mover"),"_moveVector")==Vector2.right
                        && (long)Get(Act(actor),"_tick")==300 && bot.AIDecisionCount==decisions+1;
                if(t==301)
                    blocked=s.Health==0 && s.IsDead && Stats(bot).IsDead && s.Mana==90
                        && !Attack(actor).IsPending(SkillSlot.Attack) && !Attack(actor).IsPending(SkillSlot.Skill1)
                        && (Vector2)Get(Get(actor,"_mover"),"_moveVector")==Vector2.right
                        && (long)Get(Act(actor),"_tick")==300 && bot.AIDecisionCount==decisions+1;
            }
            clock.OnTick+=Before;
            actor=world.Actor("Window",Vector2.zero,spec);
            var m=new DamageMechanism{type=DamageType.Normal,damageValue=100};
            m.ConfigureRelativeTargets(TargetRelationMask.Enemy);
            JsonUtility.FromJsonOverwrite("{\"maxRange\":10000}",m);
            bot=world.Actor("WindowAI",new Vector2(5,0),world.Spec(world.Skill(m,TargetMode.TowardsEntity)));
            bot.ConfigureTemporaryAI(world.Collector,12345,1);
            // EnemyEntity는 Start에서 등록한다. 그 전에는 After가 실제 행동보다 먼저 호출된다.
            foreach(var step in Until(()=>Get(actor,"_subscribedTicker")!=null && Get(bot,"_subscribedTicker")!=null))yield return step;
            GainStageChecks.Observe(clock,AtGain,true);
            clock.OnTick+=After;
            try { foreach(var step in ToTick(365))yield return step; }
            finally { clock.OnTick-=Before; clock.OnTick-=After; GainStageChecks.Observe(clock,AtGain,false); }
            File.WriteAllText(Path.Combine(Output,"window.txt"),
                $"live={live}, blocked={blocked}, settled={settled}, AI={decisions}->{bot.AIDecisionCount}, commands={world.Commands.Count}, dispatch={probe.Calls}, lastAct={Get(Act(actor),"_tick")}, HP={Stats(actor).Stats.Health}, MP={Stats(actor).Stats.Mana}");
            Check(live,"300 lethal receipt permits cast cost, movement Tick and AI decision");
            Check(blocked && settled,"301 gain boundary after cancellation, dead before action, pending cancelled, no new cast or AI");
            Check(probe.Calls==0 && Stats(actor).Stats.Health==0 && (long)Get(Act(actor),"_tick")==300
                && Stats(actor).Stats.Mana==90 && world.Commands.Count==1,"no dispatch, regeneration, refund or later movement Tick");
            foreach(var step in End())yield return step;
        }
        public static void RunTimeoutProbe(){Guard();SessionState.SetBool(Key+".timeoutProbe",true);RunNatural();}
        public static void RunChains(){Guard();SessionState.SetBool(Key+".chainsOnly",true);SessionState.SetBool(Key+".naturalOnly",true);Run();}
        public static void RunNatural(){Guard();SessionState.SetBool(Key+".naturalOnly",true);Run();}
        public static void Run()
        {
            Guard();EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            SessionState.SetBool(Key+".smoke",false);SessionState.SetBool(Key,true);
            // 재시도에서만 시작 시 예약된 Editor 작업에 먼저 실행 기회를 준다.
            if(System.Environment.GetEnvironmentVariable("EXITLAB_VALIDATION_RETRY")=="1")
                EditorApplication.delayCall+=()=> { EditorApplication.delayCall+=()=>EditorApplication.EnterPlaymode(); };
            else EditorApplication.EnterPlaymode();
        }
        public static void RunSmoke()
        {
            Guard();
            // 사본 Guard 내부에서만 씬을 복제합니다. 원래 PGBattlefield와 애셋은 저장하지 않습니다.
            const string dir="Assets/PlayGroundAssets/ReleaseValidation";
            Directory.CreateDirectory(dir);AssetDatabase.Refresh();
            var path=dir+"/V2Battlefield-"+Guid.NewGuid().ToString("N")+".unity";
            if(!AssetDatabase.CopyAsset("Assets/PlayGroundAssets/Scenes/PGBattlefield.unity",path))throw new Exception("Scene copy failed");
            var scene=EditorSceneManager.OpenScene(path);
            var roots=scene.GetRootGameObjects();
            var actors=roots.SelectMany(r=>r.GetComponentsInChildren<Entity>(true)).ToArray();
            var names=new[]{"Player","DummyAlly","CasterEnemy1","CasterEnemy2","DummyEnemy"};
            if(names.Any(n=>!actors.Any(a=>a.name==n)))throw new Exception("Representative scene actors missing");
            foreach(var a in actors)a.gameObject.SetActive(false);
            foreach(var s in roots.SelectMany(r=>r.GetComponentsInChildren<GameplayTraceSettings>(true))){s.snapshotTargets=names.Select(n=>actors.Single(a=>a.name==n)).ToArray();s.sourceLabel="V2.AssetSmoke";s.testId="V2.AssetSmoke";s.traceEnabled=false;s.enabled=false;}
            Directory.CreateDirectory(Output);
            File.WriteAllLines(Path.Combine(Output,"scene-actor-bindings.txt"),actors.Select(a=> {
                var spec=a.GetType().GetField("spec",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(a) as CharacterSpec;
                var assetPath=AssetDatabase.GetAssetPath(spec);
                return a.name+"|"+a.GetType().FullName+"|"+assetPath+"|"+AssetDatabase.AssetPathToGUID(assetPath);
            }));
            File.WriteAllText(Path.Combine(Output,"reload-settings.txt"),EditorSettings.enterPlayModeOptionsEnabled+"|"+EditorSettings.enterPlayModeOptions);
            EditorSceneManager.SaveScene(scene,path);
            Directory.CreateDirectory(Output);File.WriteAllText(Path.Combine(Output,"smoke-scene.txt"),path);
            SessionState.SetBool(Key+".smoke",true);SessionState.SetBool(Key,true);EditorApplication.EnterPlaymode();
        }
        [Serializable] sealed class Diagnostic { public string category, type, message, stack; }
        static readonly List<Diagnostic> diagnostics=new();

        // 같은 예외도 게임 코드에서 발생할 수 있으므로 Editor 내부 호출 경로까지 확인한다.
        static bool IsSearchStartup(string text,string stack,LogType type)
        {
            if(type!=LogType.Exception || string.IsNullOrEmpty(stack) ||
               !(text.StartsWith("ArgumentOutOfRangeException:") ||
                 text.StartsWith("System.ArgumentOutOfRangeException:")))return false;
            bool database=false, startup=false, delayed=false;
            foreach(string raw in stack.Split('\n'))
            {
                string frame=raw.Trim();
                if(frame.Length==0)continue;
                if(frame.StartsWith("at "))frame=frame.Substring(3);
                if(frame.Contains("Assets/") || frame.Contains(@"Assets\") ||
                   !(frame.StartsWith("System.") || frame.StartsWith("UnityEditor.Search.") ||
                     frame.StartsWith("UnityEditor.EditorApplication.Internal_CallDelayFunctions") || frame.StartsWith("UnityEditor.EditorApplication:Internal_CallDelayFunctions")))return false;
                database |= frame.Contains("SearchDatabase.GetDefaultSearchDatabase") ||
                            frame.Contains("SearchDatabase:GetDefaultSearchDatabase");
                startup |= database && (frame.Contains("SearchInit.IndexationOnStartup") ||
                                        frame.Contains("SearchInit:IndexationOnStartup"));
                delayed |= startup && frame.Contains("Internal_CallDelayFunctions");
            }
            return delayed;
        }

        static void Log(string text,string stack,LogType type)
        {
            if(type is not (LogType.Error or LogType.Exception or LogType.Assert))return;
            bool environment=IsSearchStartup(text,stack,type);
            diagnostics.Add(new Diagnostic { category=environment?"EditorSearchStartup":"RuntimeOrUnknown",
                type=type.ToString(), message=text, stack=stack });
            if(!environment)errors.Add(text);
        }
        static void Update()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("V2 timeout at "+SessionState.GetString(Key+".stage","unknown"));
                if(!sequence.MoveNext())Finish(null);
            }
            catch(Exception e){Finish(e);}
        }
        static void Finish(Exception error)
        {
            EditorApplication.update-=Update;Application.logMessageReceived-=Log;
            // Timeout은 시험 근거 부족입니다. 이미 확보한 도메인 FAIL은 아래에서 계속 보존합니다.
            bool incomplete=error is TimeoutException or OperationCanceledException;
            int exit=incomplete?2:error==null&&errors.Count==0?0:1;
            var status=error is TimeoutException?"Timeout":incomplete?"Incomplete":exit==0?"Completed":"Failed";
            try
            {
                if(evidence!=null)
                {
                    if(incomplete)evidence.evidenceErrors.Add(error.ToString());
                    else if(error!=null||errors.Count!=0)evidence.Fail(error??new Exception(string.Join(";",errors)));
                    if(world!=null)
                    {
                        // 한 자원의 정리 실패가 나머지 정리 시도를 차단하지 않게 분리합니다.
                        world.CleanupActors(evidence);
                        world.CleanupDefinitions(evidence);
                        evidence.evidenceErrors.Add("Emergency destruction requested; subsequent Unity frame cleanup not observed");
                    }
                    evidence.Finish();
                    if(evidence.outcomeVerdict=="Fail")exit=1;
                    else if(evidence.cleanupErrors.Count!=0){exit=2;status="CleanupFailed";}
                }
                File.WriteAllText(Path.Combine(Output,"v2-driver-result.json"),JsonUtility.ToJson(new DriverResult {completed=exit==0,status=status,stage=SessionState.GetString(Key+".stage",""),error=error?.ToString(),errors=errors.ToArray(),diagnostics=diagnostics.ToArray()},true));
            }
            catch(Exception output){Debug.LogError(output);exit=1;}
            finally{SessionState.SetBool(Key,false);SessionState.SetBool(Key+".timeoutProbe",false);sequence=null;world=null;evidence=null;TraceRecorder.Stop();}
            EditorApplication.Exit(exit);
        }
        [Serializable] sealed class DriverResult {public bool completed;public string status,stage,error;public string[] errors; public Diagnostic[] diagnostics;}
        static object Get(object obj,string field)=>obj.GetType().GetField(field,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(obj);
        static void Set(object obj,string field,object value)=>obj.GetType().GetField(field,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(obj,value);
        static StackManager Stacks(EnemyEntity e)=>(StackManager)Get(e,"_stackManager");
        static StatsBridge Stats(EnemyEntity e)=>(StatsBridge)Get(e,"_statsBridge");
        static Attacker Attack(EnemyEntity e)=>(Attacker)Get(e,"_attacker");
        static ActBridge Act(EnemyEntity e)=>(ActBridge)Get(e,"_actBridge");
        static Dictionary<StackKey,StackStatus> States(StackManager m)=>(Dictionary<StackKey,StackStatus>)Get(m,"_stackStorage");
        static int Count(object o,string field)=>((ICollection)Get(o,field)).Count;
        static void Begin(string id){SessionState.SetString(Key+".stage",id);evidence=new V1CheckEvidence(id);}
        static void Check(bool ok,string label,object expected=null,object actual=null)=>evidence.Check(ok,label,expected,actual);
        // StackManager 생성과 초기 Variable 공개는 서로 다른 시점일 수 있다.
        // InteractionFilter와 같은 조회를 사용하며 검사에서 Variable을 직접 지급하지 않는다.
        static IEnumerable<object> WaitForVariable(EnemyEntity actor,string variableName,int ticks=90)
        {
            if(!actor)throw new ArgumentNullException(nameof(actor));
            if(string.IsNullOrWhiteSpace(variableName))throw new ArgumentException("Variable name required",nameof(variableName));
            return Until(()=>actor && Stacks(actor)?.Storage?.HasNameOf(variableName)==true,
                ticks,condition:$"{actor.name}.{variableName} active");
        }

        static IEnumerable<object> Until(Func<bool> ready,int ticks=90,bool useGameClock=true,string condition=null)
        {
            long end=useGameClock?Tick+ticks:0;double realEnd=EditorApplication.timeSinceStartup+20;
            while(!ready())
            {
                if((useGameClock&&Tick>end)||EditorApplication.timeSinceStartup>realEnd)
                    throw new TimeoutException((condition??"condition")+" timeout at "+SessionState.GetString(Key+".stage",""));
                yield return null;
            }
        }
        static IEnumerable<object> ToTick(long target){while(Tick<target)yield return null;}
        static IEnumerable<object> DisposeWorld()
        {
            if(world!=null)
            {
                world.CleanupActors(evidence);
                // TickerRunner도 소유 자원입니다. 파괴 완료 대기는 게임 시계 없이 실시간 deadline만 사용합니다.
                foreach(var step in Until(()=>world.Objects.All(x=>!x),useGameClock:false))yield return step;
                world.CleanupDefinitions(evidence);
                foreach(var step in Until(()=>world.Definitions.All(x=>!x),useGameClock:false))yield return step;
                Check(world.Objects.All(x=>!x)&&world.Definitions.All(x=>!x),"owned Unity objects naturally destroyed before evidence completion");
                world=null;yield return null;
            }
        }
        static IEnumerable<object> End()
        {
            foreach(var step in DisposeWorld())yield return step;
            Check(errors.Count==0,"no unexpected runtime error",0,errors.Count);
            evidence.completed=true;evidence.Finish();evidence.RequireDomainSuccess();evidence=null;
        }
        sealed class Probe:DummyMechanism
        {
            public Probe() => ConfigureRelativeTargets(TargetRelationMask.Self);
            public int Calls;public CastContext Last;protected override void ExecuteCore(CastContext ctx){Calls++;Last=ctx;base.ExecuteCore(ctx);}}
        internal sealed class World
        {
            public readonly List<GameObject> Objects=new();public readonly List<ScriptableObject> Definitions=new();
            public readonly List<SkillCommand> Commands=new();public readonly List<Action> Restore=new();public readonly CommandCollector Collector;public readonly TargetResolver Resolver;
            public readonly TickerRunner Runner;
            public World(bool existing=false)
            {
                if(existing){Runner=Object.FindFirstObjectByType<TickerRunner>();Collector=Object.FindFirstObjectByType<CommandCollector>();Resolver=Object.FindFirstObjectByType<TargetResolver>();}
                else
                {
                    Runner=Go("V2 natural clock").AddComponent<TickerRunner>();
                    var go=Go("V2 services");go.SetActive(false);Resolver=go.AddComponent<TargetResolver>();Collector=go.AddComponent<CommandCollector>();go.SetActive(true);
                }
                if(!Runner||!Collector||!Resolver)throw new Exception("Missing natural services");
                Collector.CommandEnqueued+=Commands.Add;
            }
            public GameObject Go(string name){var g=new GameObject(name);Objects.Add(g);return g;}
            public T Def<T>()where T:ScriptableObject{var d=ScriptableObject.CreateInstance<T>();Definitions.Add(d);return d;}
            public SkillData Skill(INewMechanism m,TargetMode mode=TargetMode.TowardsSelf,int cost=10)
            {var s=Def<SkillData>();s.ManaCost=cost;s.mechanismData=new MechanismData{mechanism=m,mode=mode};return s;}
            public CharacterSpec Spec(SkillData skill=null,bool allowed=false)
            {
                var s=Def<CharacterSpec>();s.baseHp=1000;s.baseMana=100;s.baseAttack=100;s.baseDefense=0;s.baseSpeed=0;s.baseHpGen=s.baseManaGen=0;
                s.attack=s.skill1=s.skill2=s.ultimate=new SkillBinding{skillData=skill};s.CharacterVariables=new();
                if(allowed){var v=Def<VariableDefinition>();v.name="AllowEnemyDamage";v.duration=65535;v.maxStacks=1;s.CharacterVariables.Add(v);}
                return s;
            }
            public EnemyEntity Actor(string name,Vector2 pos,CharacterSpec spec=null,string layer="Foe",bool ai=false)
            {
                var g=Go(name);g.SetActive(false);g.transform.position=pos;g.layer=LayerMask.NameToLayer(layer);
                var rb=g.AddComponent<Rigidbody2D>();rb.bodyType=RigidbodyType2D.Kinematic;rb.gravityScale=0;g.AddComponent<BoxCollider2D>();
                var e=g.AddComponent<EnemyEntity>();e.InstallSpec(spec??Spec());Set(e,"targetResolver",Resolver);Set(e,"commandCollector",Collector);
                Set(e,"temporaryAIEnabled",ai);Set(e,"decisionInterval",30);g.SetActive(true);return e;
            }
            public ProjectileEntity Shot(EnemyEntity source,EnemyEntity target,INewMechanism onHit,INewMechanism onEnd=null,int speed=120,int life=30,DamageData damage=default)
            {
                var g=Go("V2 natural projectile");g.transform.position=source.transform.position;
                g.AddComponent<Rigidbody2D>().bodyType=RigidbodyType2D.Kinematic;g.AddComponent<CircleCollider2D>().radius=.1f;
                var p=g.AddComponent<ProjectileEntity>();var m=new ProjectileMechanism {speed=speed,lifeTick=(ushort)life,callbackMode=ExitCallbackMode.Classified,
                    onHit=onHit==null?new():new(){new(){mechanism=onHit,mode=TargetMode.TowardsEntity}},
                    onCompleted=onEnd==null?new():new(){new(){mechanism=onEnd,mode=TargetMode.TowardsSelf}},
                    onInterrupted=onEnd==null?new():new(){new(){mechanism=onEnd,mode=TargetMode.TowardsSelf}}};
                m.ConfigureRelativeTargets(All&~TargetRelationMask.Self);
                p.Init(new CastContext(m,source.transform,SkillTarget.ForEntity(target),damage));return p;
            }
            public void CleanupActors(V1CheckEvidence result)
            {
                foreach(var restore in Restore)result.Cleanup(restore);Restore.Clear();
                result.Cleanup(()=>Collector.CommandEnqueued-=Commands.Add);
                foreach(var g in Objects)if(g)result.Cleanup(()=>Object.Destroy(g));
            }
            public void CleanupDefinitions(V1CheckEvidence result){foreach(var d in Definitions)if(d)result.Cleanup(()=>Object.Destroy(d));}
        }
        static IEnumerable<object> Main()
        {
            var batch=SessionState.GetString(Key+".batch","");
            if(batch!="")
            {
                // 계획 안에서 기존 Main()을 다시 호출할 때 중첩 실행을 방지한다.
                SessionState.EraseString(Key+".batch");
                foreach(var step in RunPlan(batch))yield return step;
                yield break;
            }
            var extra=SessionState.GetString(Key+".extra","");
            if(extra!="")
            {
                SessionState.EraseString(Key+".extra");
                var scenario = extra == "GainReceivers" ? GainReceivers() :
                    extra == "GainRestart" ? GainRestart() : extra == "GainOrder" ? GainOrder() : extra == "GainPaths" ? GainPaths() :
                    extra == "GainBoosts" ? GainBoosts() : extra == "GainBuffLifetime" ? GainBuffLifetime() :
                    extra == "GainFlow" ? GainFlow() : extra == "GainDelivery" ? GainDelivery() : Extra(extra);
                foreach(var step in scenario)yield return step;
                yield break;
            }
            if(SessionState.GetBool(Key+".window",false))
            {
                SessionState.SetBool(Key+".window",false);
                foreach(var step in DeathWindow())yield return step;
                yield break;
            }
            if(SessionState.GetBool(Key+".timeoutProbe",false))
            {
                Begin("B04.V2.TimeoutProbe");world=new World();world.Actor("Timeout probe",Vector2.zero);
                yield return null;
                // 일반 시험과 동일한 Update 경계에서 실제 deadline 감시를 검증합니다.
                deadline=EditorApplication.timeSinceStartup-1;yield return null;
            }
            if(!SessionState.GetBool(Key+".naturalOnly",false))
            foreach(var type in new[]{EffectType.Rooted,EffectType.Suppressed,EffectType.Stunned,EffectType.Tumbled})
            {
                SessionState.SetString(Key+".stage","ProjectileMatrix."+type);
                StackBaselineChecks.ProjectileCCMatrix(type).RequireDomainSuccess();yield return null;
            }
            SessionState.SetBool(Key+".naturalOnly",false);
            if(!SessionState.GetBool(Key+".chainsOnly",false))
            {
            foreach(var step in NaturalProjectileCC())yield return step;
            foreach(var step in EnemyTemporaryTrigger())yield return step;
            foreach(var mode in new[]{"Allow","Deny","Disable","Destroy"})foreach(var step in AIExplicitTargetMatrix(mode))yield return step;
            foreach(var step in NaturalDestroyAndDisable())yield return step;
            }
            SessionState.SetBool(Key+".chainsOnly",false);
            foreach(var mode in new[]{"Hit","Miss","TargetDestroy","CasterCC"})foreach(var step in ConcurrentMechanisms(mode))yield return step;
        }
        static IEnumerable<object> NaturalProjectileCC()
        {
            Begin("V2.NaturalCC");world=new World();
            var a=world.Actor("CasterEnemy1",Vector2.zero);var b=world.Actor("CasterEnemy2",new Vector2(0,-2));var t=world.Actor("DummyEnemy",new Vector2(2,0));
            foreach(var step in Until(()=>Get(t,"_stackManager")!=null&&Get(b,"_stackManager")!=null))yield return step;
            var cc=world.Def<CCDefinition>();cc.name="V2 natural Rooted";cc.Type=EffectType.Rooted;cc.duration=30;cc.maxStacks=10;
            var sm=new StackMechanism{stack=cc};sm.ConfigureRelativeTargets(All);
            var manager=Stacks(t);var ka=new StackKey(cc,a.name,a.transform);var kb=new StackKey(cc,b.name,b.transform);
            long dueA=0,dueB=0;
            foreach(var source in new[]{a,a,b})
            {
                var key=new StackKey(cc,source.name,source.transform);int quantity=States(manager).TryGetValue(key,out var old)?old.Amount+1:1;
                var p=world.Shot(source,t,sm);
                foreach(var step in Until(()=>States(manager).TryGetValue(key,out var s)&&s.Amount==quantity))yield return step;
                Check(p.UniqueHitCount==1,"natural physics unique hit",1,p.UniqueHitCount);
                var due=Tick+GameTime.DelayScheduler.GetRemaining(States(manager)[key].DelayId,Tick);
                Check(GameTime.DelayScheduler.GetRemaining(States(manager)[key].DelayId,Tick)==30,"natural application observed at exact Tick");
                if(source==a)dueA=due;else dueB=due;
                foreach(var step in ToTick(Tick+3))yield return step;
            }
            Check((int)Get(Act(t),"_immovableCount")==2,"two owners restrict once each");
            foreach(var step in ToTick(dueA-1))yield return step;Check(States(manager).Count==2,"before first expiry both states remain");
            foreach(var step in ToTick(dueA))yield return step;Check(!States(manager).ContainsKey(ka)&&States(manager).ContainsKey(kb)&&!Act(t).CanMove,"natural independent expiry");
            foreach(var step in ToTick(dueB))yield return step;Check(States(manager).Count==0&&Act(t).CanMove&&Act(t).CanAttack,"natural all restrictions released");
            foreach(var step in End())yield return step;
        }
        static IEnumerable<object> EnemyTemporaryTrigger()
        {
            Begin("V2.EnemySelfDamage10");world=new World();var e=world.Actor("CasterEnemy1",Vector2.zero);Set(e,"enableTriggerableStack",true);
            foreach(var step in Until(()=>Get(e,"_stackManager")!=null))yield return step;
            foreach(var step in ToTick(1800))yield return step;Set(e,"enableTriggerableStack",false);
            foreach(var step in Until(()=>Stats(e).Stats.Health==970,10))yield return step;
            Check(Tick==1802,"consume at 1801, apply self damage at 1802",1802,Tick);
            Check(Stats(e).Stats.Mana==100&&world.Commands.Count==0&&!Attack(e).IsPending(SkillSlot.Attack),"ten direct triggers do not charge root resources");
            Check(States(Stacks(e)).Count==0&&Count(Stacks(e),"_metadata")==0,"all consumed state and payload absent");
            foreach(var step in ToTick(Tick+5))yield return step;Check(Stats(e).Stats.Health==970,"no extra automatic request after stop");
            foreach(var step in End())yield return step;
        }
        static IEnumerable<object> AIExplicitTargetMatrix(string mode)
        {
            Begin("V2.AI."+mode);world=new World();
            var m=new DamageMechanism{type=DamageType.Normal,damageValue=100};m.ConfigureRelativeTargets(TargetRelationMask.Enemy);
            JsonUtility.FromJsonOverwrite("{\"delayTicks\":12,\"maxRange\":10000}",m);
            var caster=world.Actor("CasterEnemy1",Vector2.zero,world.Spec(world.Skill(m,TargetMode.TowardsEntity)),ai:true);
            var one=world.Actor("Candidate1",new Vector2(2,0),world.Spec(allowed:mode!="Deny"),"You");
            var two=world.Actor("Candidate2",new Vector2(-2,0),world.Spec(allowed:mode!="Deny"),"You");
            foreach(var step in Until(()=>world.Commands.Count==1,60))yield return step;
            var selected=caster.AITarget;Check(selected==one||selected==two,"AI selected one of two real candidates");
            var firstStats=Stats(one);var secondStats=Stats(two);var command=world.Commands[0];
            Check(command.Target.Matches(selected)&&Stats(caster).Stats.Mana==90&&Attack(caster).IsPending(SkillSlot.Attack),"AI committed explicit identity and root cost");
            if(mode=="Disable")selected.gameObject.SetActive(false);
            if(mode=="Destroy")Object.Destroy(selected.gameObject);
            foreach(var step in ToTick(command.Commit.DueTick+2))yield return step;
            caster.TemporaryAIEnabled=false;
            var expectedOne=mode=="Allow"&&selected==one?900:1000;var expectedTwo=mode=="Allow"&&selected==two?900:1000;
            Check(firstStats.Stats.Health==expectedOne&&secondStats.Stats.Health==expectedTwo,"only allowed selected identity takes damage",expectedOne+","+expectedTwo,firstStats.Stats.Health+","+secondStats.Stats.Health);
            Check(world.Commands.Count==1&&Stats(caster).Stats.Mana==90&&!Attack(caster).IsPending(SkillSlot.Attack),"no retarget, refund, repeat or Pending residue");
            Check(command.Commit.State==(mode=="Disable"||mode=="Destroy"?CastCommitState.DispatchAborted:CastCommitState.ExecutionReturned),"prepared target invalidation keeps dispatch contract");
            foreach(var step in End())yield return step;
        }
        static void Apply(EnemyEntity caster,EnemyEntity target,StackDefinition definition,int amount=1)
        {
            var m=new StackMechanism{stack=definition,amount=amount};m.ConfigureRelativeTargets(All);
            m.Execute(new CastContext(m,caster.transform,SkillTarget.ForEntity(target),default));
        }
        static IEnumerable<object> NaturalDestroyAndDisable()
        {
            Begin("V2.NaturalLifetime");world=new World();var probe=new Probe();JsonUtility.FromJsonOverwrite("{\"delayTicks\":20}",probe);
            var owner=world.Actor("LifetimeOwner",Vector2.zero,world.Spec(world.Skill(probe)));var other=world.Actor("IndependentOwner",new Vector2(10,0));
            foreach(var step in Until(()=>Get(owner,"_stackManager")!=null&&Get(other,"_stackManager")!=null))yield return step;
            var buff=world.Def<BuffDefinition>();buff.Type=EffectType.DamageBoost;buff.Value=10;buff.duration=20;
            var cc=world.Def<CCDefinition>();cc.Type=EffectType.Rooted;cc.duration=20;
            var trigger=world.Def<TriggerableDefinition>();trigger.threshold=3;trigger.duration=20;trigger.effect=new MechanismData{mechanism=new Probe()};
            var permanent=world.Def<BuffDefinition>();permanent.Type=EffectType.DamageBoost;permanent.Value=10;permanent.duration=1000;
            Apply(other,other,permanent);Apply(other,owner,buff);Apply(other,owner,cc);
            owner.ApplyStack(new StackKey(trigger,owner.name,owner.transform),Tick,1,new StackMetadata(7));
            var manager=Stacks(owner);var stats=Stats(owner);var act=Act(owner);var attack=Attack(owner);
            foreach(var step in Until(()=>States(manager).Count==3))yield return step;
            attack.EnqueueCast(SkillSlot.Attack);foreach(var step in Until(()=>attack.IsPending(SkillSlot.Attack)))yield return step;
            owner.gameObject.SetActive(false);Check(!attack.IsPending(SkillSlot.Attack)&&stats.Stats.Mana==90,"natural disable cancels Pending without refund");
            foreach(var step in ToTick(Tick+25))yield return step;Check(States(manager).Count==3&&probe.Calls==0,"disabled owner retains existing stacks but never executes cancelled root");
            owner.gameObject.SetActive(true);foreach(var step in Until(()=>States(manager).Count==0))yield return step;
            Check(stats.Stats.AttackDamage==100&&act.CanMove&&Count(manager,"_metadata")==0,"reactivation expires quantity and payload by original deadlines");
            Apply(other,owner,buff);Apply(other,owner,cc);owner.ApplyStack(new StackKey(trigger,owner.name,owner.transform),Tick,1,new StackMetadata(9));
            var variable=world.Def<VariableDefinition>();variable.isPeriodic=true;variable.periodTick=120;variable.maxStacks=3;variable.exclusiveGroup=Array.Empty<ExclusiveGroup>();
            owner.ApplyStack(new StackKey(variable),Tick,3);
            foreach(var step in Until(()=>States(manager).Count==4))yield return step;
            var receipt=manager.CaptureVariable(variable);
            var change=typeof(VariableConsumption).GetMethod("Begin",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(receipt.Consumption,new object[]{Tick});
            attack.EnqueueCast(SkillSlot.Attack);foreach(var step in Until(()=>attack.IsPending(SkillSlot.Attack)))yield return step;
            owner.ApplyStack(new StackKey(trigger,owner.name,owner.transform),Tick,3,new StackMetadata(30));
            Object.Destroy(owner.gameObject);foreach(var step in Until(()=>!owner))yield return step;
            change.GetType().GetMethod("Rollback",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).Invoke(change,null);
            manager.TryConsume(receipt);manager.EnqueueStack(new StackKey(trigger),3);manager.Tick(Tick+1000);
            Check(States(manager).Count==0&&Count(manager,"_metadata")==0&&Count(manager,"_collecting")==0&&Count(manager,"_resolving")==0,"natural destruction clears state, payload and both queues; stale requests cannot revive");
            Check(stats.Stats.AttackDamage==100&&act.CanMove&&act.CanAttack&&!attack.IsPending(SkillSlot.Attack)&&probe.Calls==0,"natural destruction releases owned contribution and Pending");
            Check(Stats(other).Stats.AttackDamage==110&&States(Stacks(other)).Count==1&&GameTime.DelayScheduler.GetAllEntries().Count==1,"other owner contribution and reservation survive");
            foreach(var step in End())yield return step;
        }
        static IEnumerable<object> ConcurrentMechanisms(string mode)
        {
            Begin("V2.Chains."+mode);world=new World();
            var caster=world.Actor("CasterEnemy1",Vector2.zero);var target=world.Actor("DummyEnemy",new Vector2(2,0));
            foreach(var step in Until(()=>Get(caster,"_stackManager")!=null&&Get(target,"_stackManager")!=null))yield return step;
            var buff=world.Def<BuffDefinition>();buff.Type=EffectType.DamageBoost;buff.Value=10;buff.duration=60;buff.maxStacks=3;
            var onHit=new StackMechanism{stack=buff};onHit.ConfigureRelativeTargets(All);var expire=new Probe();
            var variable=world.Def<VariableDefinition>();variable.duration=65535;variable.maxStacks=3;variable.exclusiveGroup=Array.Empty<ExclusiveGroup>();
            caster.ApplyStack(new StackKey(variable),Tick,3);foreach(var step in Until(()=>Stacks(caster).Storage.Has(variable)))yield return step;
            var branch=new Probe();var sw=new SwitchMechanism{cases=new[]{new SwitchCase{variable=variable,followUp=new MechanismData{mechanism=branch,mode=TargetMode.TowardsSelf}}}};
            var bindings=(Dictionary<SkillSlot,SkillBinding>)Get(Attack(caster),"_skills");
            sw.ConfigureRelativeTargets(TargetRelationMask.Self);
            bindings[SkillSlot.Skill1]=new SkillBinding{skillData=world.Skill(sw)};
            // 자연 프레임에서 Switch 후 CC가 반드시 비행 중 적용되도록 충분한 비행 시간을 둡니다.
            var p=world.Shot(caster,target,onHit,expire,mode=="Miss"?1:mode=="CasterCC"?2:30,mode=="Miss"?5:mode=="CasterCC"?90:30);
            Attack(caster).EnqueueCast(SkillSlot.Skill1);
            if(mode=="TargetDestroy")Object.Destroy(target.gameObject);
            foreach(var step in Until(()=>world.Commands.Any(c=>c.Mech==sw)))yield return step;
            // CC occurs after Switch dispatch, and must not cancel the already independent projectile.
            foreach(var step in Until(()=>branch.Calls==1))yield return step;
            if(mode=="CasterCC")
            {Check(!p.Result.HasValue,"caster CC precondition: effect is still in flight");var c=world.Def<CCDefinition>();c.Type=EffectType.Stunned;c.duration=120;Apply(caster,caster,c);}
            foreach(var step in Until(()=>p.Result.HasValue,90))yield return step;
            foreach(var step in ToTick(Tick+3))yield return step;
            bool hit=mode=="Hit"||mode=="CasterCC";
            Check(p.Result.Value.Cause==(hit?ExitCause.TargetHit:mode=="Miss"?ExitCause.TimeExpired:ExitCause.TargetLost),"independent classified exit cause");
            Check(p.UniqueHitCount==(hit?1:0),"scenario actual collision count",hit?1:0,p.UniqueHitCount);
            if(target)Check(Stats(target).Stats.AttackDamage==(hit?110:100),"only hit target receives Buff",hit?110:100,Stats(target).Stats.AttackDamage);
            Check(branch.Calls==1&&!Stacks(caster).Storage.Has(variable)&&Stats(caster).Stats.Mana==90,"concurrent Switch consumes once with one root cost");
            if(hit)Check(States(Stacks(target)).ContainsKey(new StackKey(buff,caster.name,caster.transform)),"hit Buff belongs to original caster Key");
            Check(Stats(caster).Stats.AttackDamage==100&&branch.Last.Caster==caster.transform&&expire.Last.Caster==caster.transform,"concurrent contexts keep original caster without applying target Buff to caster");
            Check(expire.Last.OriginCastPosition==Vector2.zero&&expire.Last.Exit?.Cause==p.Result.Value.Cause,"completion continuation preserves origin and classified exit");
            Check(expire.Calls==1,"one classified completion/interruption continuation",1,expire.Calls);
            var calls=expire.Calls;foreach(var step in ToTick(Tick+5))yield return step;Check(expire.Calls==calls,"completed effect cannot publish twice");
            foreach(var step in End())yield return step;
        }
        static IEnumerable<object> Smoke()
        {
            Begin("V2.AssetSmoke");world=new World(existing:true);
            var sceneSettings=Resources.FindObjectsOfTypeAll<GameplayTraceSettings>().Single(x=>x.gameObject.scene.IsValid());
            Check(sceneSettings.snapshotTargets.Length==5&&sceneSettings.snapshotTargets.All(x=>x)&&sceneSettings.snapshotTargets.Select(x=>x.name).Distinct().Count()==5,"copied scene serializes five distinct Snapshot Targets");
            Check(sceneSettings.snapshotTargets.Single(x=>x.name=="Player").GetType().FullName=="NoWebGame.Entities.Player.PlayerEntity","legacy scene Player GUID resolves current PlayerEntity type");
            Check(Object.FindObjectsByType<TickerRunner>(FindObjectsSortMode.None).Count(x=>x.isActiveAndEnabled)==1,"representative scene has one active combat clock");
            var paths=new List<string>();
            foreach(var kind in new[]{"DamageBoost","APBoost","DRBoost","Trigger_Success","Variable"})
            {
                var path=AssetsRoot+"Characters/Test_"+kind+".asset";paths.Add(path);
                var asset=AssetDatabase.LoadAssetAtPath<CharacterSpec>(path);Check(asset&&asset.attack.skillData&&asset.skill1.skillData,"serialized Spec and slots resolve: "+kind);
                var spec=Object.Instantiate(asset);world.Definitions.Add(spec);spec.baseHp=1000;spec.baseHpGen=0;spec.baseManaGen=0;spec.baseDefense=0;spec.baseSpeed=0;
                EnemyEntity actor;
                if(kind=="DamageBoost")
                {
                    actor=Resources.FindObjectsOfTypeAll<EnemyEntity>().Single(x=>x.gameObject.scene.IsValid()&&x.name=="DummyEnemy");
                    Check(Get(actor,"spec") is CharacterSpec,"original scene DummyEnemy serialized Spec resolves");
                    actor.InstallSpec(spec);actor.transform.position=new Vector2(0,20);world.Objects.Add(actor.gameObject);actor.gameObject.SetActive(true);
                }
                else actor=world.Actor("Smoke."+kind,new Vector2(0,20),spec);
                foreach(var step in Until(()=>Get(actor,"_stackManager")!=null))yield return step;
                var attack=Attack(actor);var before=Stats(actor).Stats.AttackDamage;
                // Skill1 is the serialized +2/+3 request; Variable uses its real Attack +1 then Skill1 +3.
                attack.EnqueueCast(SkillSlot.Skill1);foreach(var step in ToTick(Tick+5))yield return step;
                if(kind=="DamageBoost")Check(Stats(actor).Stats.AttackDamage==120,"serialized DamageBoost +2 reaches actual stats",120,Stats(actor).Stats.AttackDamage);
                if(kind=="APBoost")Check(Math.Abs(Stats(actor).Stats.TotalArmorPenetration()-.2)<1e-10,"serialized AP total2");
                if(kind=="DRBoost")Check(Math.Abs(Stats(actor).Stats.TotalDamageReduction()-.8)<1e-10,"serialized DR total2");
                if(kind=="DRBoost")
                {
                    var normal=new DamageMechanism{type=DamageType.Normal,damageValue=100};normal.ConfigureRelativeTargets(TargetRelationMask.Self);
                    ((Dictionary<SkillSlot,SkillBinding>)Get(attack,"_skills"))[SkillSlot.Skill2]=new SkillBinding{skillData=world.Skill(normal,cost:0)};
                    attack.EnqueueCast(SkillSlot.Skill2);foreach(var step in ToTick(Tick+3))yield return step;
                    Check(Stats(actor).Stats.Health==920,"serialized DR Buff affects actual Normal DamageMechanism HP",920,Stats(actor).Stats.Health);
                }
                if(kind=="Trigger_Success")Check(Stats(actor).Stats.AttackDamage==110,"serialized Trigger to Dummy to Buff executes once");
                if(kind=="Variable")
                {
                    attack.EnqueueCast(SkillSlot.Skill2);foreach(var step in ToTick(Tick+5))yield return step;
                    Check(Stats(actor).Stats.AttackDamage==110,"serialized Variable Switch branch reaches Buff");
                }
                actor.gameObject.SetActive(false);
            }
            foreach(var nested in new[]{false,true})
            {
                var source=AssetDatabase.LoadAssetAtPath<CharacterSpec>(AssetsRoot+"Characters/Test_Variable.asset");
                var spec=Object.Instantiate(source);world.Definitions.Add(spec);spec.baseHpGen=spec.baseManaGen=0;spec.baseSpeed=0;
                var clone=Object.Instantiate(spec.skill2.skillData);world.Definitions.Add(clone);
                var sw=(SwitchMechanism)clone.mechanismData.mechanism;sw.Consume=false;
                if(nested)
                {
                    var childSkill=Object.Instantiate(source.skill2.skillData);world.Definitions.Add(childSkill);
                    sw.cases[0].followUp=new MechanismData{mechanism=childSkill.mechanismData.mechanism,mode=TargetMode.TowardsSelf};
                }
                spec.skill2=new SkillBinding{skillData=clone};
                var actor=world.Actor(nested?"Smoke.NestedSwitch":"Smoke.PreserveSwitch",new Vector2(10,20),spec);
                foreach(var step in Until(()=>Get(actor,"_stackManager")!=null))yield return step;
                Attack(actor).EnqueueCast(SkillSlot.Skill1);foreach(var step in ToTick(Tick+5))yield return step;
                Attack(actor).EnqueueCast(SkillSlot.Skill2);foreach(var step in ToTick(Tick+5))yield return step;
                var v=sw.cases[0].variable;
                Check(Stats(actor).Stats.AttackDamage==110,"cloned serialized Switch chain applies Buff once");
                Check(Stacks(actor).Storage.Has(v)==!nested,"preserve/nested consumption follows original receipt contract");
                actor.gameObject.SetActive(false);
            }
            // Load and execute the actual serialized Projectile->CC graph without changing its shared Definition.
            var projectilePath=AssetsRoot+"Skills/Projectile_RepeatSuppressed.asset";paths.Add(projectilePath);
            var skill=AssetDatabase.LoadAssetAtPath<SkillData>(projectilePath);var projectile=skill.mechanismData.mechanism as ProjectileMechanism;
            Check(projectile!=null&&projectile.projectilePrefab&&projectile.onHit.Count>0&&projectile.onHit[0].mechanism is StackMechanism,"serialized Projectile prefab and Stack chain resolve");
            var shooter=world.Actor("Smoke.Shooter",new Vector2(0,30),world.Spec(skill),"You");var victim=world.Actor("Smoke.Victim",new Vector2(2,30));
            foreach(var step in Until(()=>Get(shooter,"_stackManager")!=null&&Get(victim,"_stackManager")!=null))yield return step;
            Check(skill.mechanismData.mode==TargetMode.TowardsCursor,"serialized projectile retains its Cursor root contract");
            var cursor=world.Resolver.cursorResolver;Check(cursor!=null,"representative scene CursorResolver exists");
            var oldCamera=cursor.mainCamera;var camera=world.Go("Smoke input camera").AddComponent<Camera>();camera.orthographic=true;camera.orthographicSize=5;camera.transform.position=new Vector3(0,0,-10);
            cursor.mainCamera=camera;world.Restore.Add(()=>cursor.mainCamera=oldCamera);
            var point=(Vector2)camera.ScreenToWorldPoint(Input.mousePosition);camera.transform.position+=(Vector3)((Vector2)victim.transform.position-point);
            Attack(shooter).EnqueueCast(SkillSlot.Attack);
            foreach(var step in Until(()=>!Act(victim).CanAttack,90))yield return step;
            Check(Act(victim).CanMove,"serialized Suppressed projectile blocks attack only");
            File.WriteAllLines(Path.Combine(Output,"smoke-assets.txt"),paths.Select(p=>AssetDatabase.AssetPathToGUID(p)+" "+p));
            foreach(var step in End())yield return step;
            foreach(var step in TriggerRetryAsset())yield return step;
        }

        // T08.05: 메모리 fixture의 직접 ApplyStack 대신 실제 직렬화된 슬롯을 통해 요청합니다.
        // Destination 수정은 런타임 복제 Definition에만 적용하여 원본 공유 애셋을 보존합니다.
        static IEnumerable<object> TriggerRetryAsset()
        {
            Begin("V4.TriggerRetryAsset");world=new World(existing:true);
            var source=AssetDatabase.LoadAssetAtPath<CharacterSpec>(AssetsRoot+"Characters/Test_Trigger_PrepareFailure.asset");
            var plus=source.skill1.skillData;var zero=source.skill2.skillData;
            var plusMechanism=(StackMechanism)plus.mechanismData.mechanism;
            var zeroMechanism=(StackMechanism)zero.mechanismData.mechanism;
            var original=(TriggerableDefinition)plusMechanism.stack;
            Check(plusMechanism.amount==3&&zeroMechanism.amount==0&&zeroMechanism.stack==original,"serialized +3 and zero slots share failure Definition");
            Check(original.threshold==3&&original.duration==300,"serialized threshold and expiry are 3 / 300");
            var originals=new Object[]{source,plus,zero,original};
            var originalJson=originals.Select(JsonUtility.ToJson).ToArray();
            File.WriteAllLines(Path.Combine(Output,"retry-assets.txt"),originals.Select(x=>AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(x))+" "+AssetDatabase.GetAssetPath(x)));
            foreach(bool expire in new[]{false,true})
            {
                var spec=Object.Instantiate(source);world.Definitions.Add(spec);spec.baseSpeed=0;spec.baseHpGen=spec.baseManaGen=0;
                var definition=Object.Instantiate(original);world.Definitions.Add(definition);
                var plusClone=Object.Instantiate(plus);var zeroClone=Object.Instantiate(zero);world.Definitions.Add(plusClone);world.Definitions.Add(zeroClone);
                Check(!ReferenceEquals(definition.effect.mechanism,original.effect.mechanism)&&!ReferenceEquals(plusClone.mechanismData.mechanism,plusMechanism),"managed references are independent runtime copies");
                ((StackMechanism)plusClone.mechanismData.mechanism).stack=definition;
                ((StackMechanism)zeroClone.mechanismData.mechanism).stack=definition;
                spec.skill1=new SkillBinding{skillData=plusClone};spec.skill2=new SkillBinding{skillData=zeroClone};
                var actor=world.Actor(expire?"Retry.Expired":"Retry.Success",new Vector2(0,40),spec);
                foreach(var step in Until(()=>Get(actor,"_stackManager")!=null))yield return step;
                var manager=Stacks(actor);var key=new StackKey(definition,actor.name,actor.transform);
                Attack(actor).EnqueueCast(SkillSlot.Skill1);
                foreach(var step in ToTick(Tick+5))yield return step;
                Check(States(manager).ContainsKey(key)&&States(manager)[key].Amount==3&&Count(manager,"_metadata")==1,"actual +3 slot retains failed preparation state and payload");
                Check(Stats(actor).Stats.AttackDamage==100&&Stats(actor).Stats.Mana==100,"failed preparation has no Buff or extra cost");
                if(expire)
                {
                    foreach(var step in ToTick(Tick+302))yield return step;
                    Check(!States(manager).ContainsKey(key)&&Count(manager,"_metadata")==0,"natural expiry removes state and payload before zero slot");
                }
                ((DummyMechanism)definition.effect.mechanism).ConfigureDestination(default);
                foreach(var step in ToTick(Tick+20))yield return step;
                Check(Stats(actor).Stats.AttackDamage==100,"fixing cloned Destination alone does not execute");
                if(!expire)Check(States(manager)[key].Amount==3&&Count(manager,"_metadata")==1,"waiting without a request preserves failed cycle");
                Attack(actor).EnqueueCast(SkillSlot.Skill2);
                foreach(var step in ToTick(Tick+5))yield return step;
                Check(!States(manager).ContainsKey(key)&&Count(manager,"_metadata")==0,"zero slot leaves no Trigger state or payload");
                Check(Stats(actor).Stats.AttackDamage==(expire?100:110),"serialized zero slot retries once or cannot resurrect expired payload",expire?100:110,Stats(actor).Stats.AttackDamage);
                Check(Stats(actor).Stats.Mana==100&&Count(Attack(actor),"_pending")==0,"zero-cost slot and direct Trigger leave expected resources and Pending");
                actor.gameObject.SetActive(false);
            }
            Check(originals.Select(JsonUtility.ToJson).SequenceEqual(originalJson),"original Spec Skill and Definition remain unchanged");
            foreach(var step in End())yield return step;
        }
    }
}
