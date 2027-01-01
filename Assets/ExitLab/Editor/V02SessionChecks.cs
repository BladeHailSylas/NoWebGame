using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using NoWebGame.Characters;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Definitions;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Entities.Core;
using NoWebGame.Entities.Enemy;
using NoWebGame.Entities.Player;
using NoWebGame.Entities.Relations;
using NoWebGame.Moves;
using NoWebGame.Systems.Time;
using NoWebGame.Systems.Data;
using GameTime=NoWebGame.Systems.Time.Time;
using Object=UnityEngine.Object;
using static ExitLab.V02CombatCycleChecks;

namespace ExitLab
{
    /// <summary>대표 씬의 실제 Play 진입/종료3회. 게임 static Reset이나 수동 Awake/Start를 호출하지 않습니다.</summary>
    [InitializeOnLoad]
    public static class V02SessionChecks
    {
        const string Key="V03.Sessions";
        static V1CheckEvidence evidence;
        static V02IntegrationChecks.World world;
        static IEnumerator steps;
        static double deadline;
        static Keyboard keyboard;
        static readonly List<string> errors=new();
        static int Index=>SessionState.GetInt(Key+"Index",0);
        static V02SessionChecks()
        {
            EditorApplication.playModeStateChanged+=state=> {
                if(!SessionState.GetBool(Key,false))return;
                if(state==PlayModeStateChange.EnteredPlayMode)
                {deadline=EditorApplication.timeSinceStartup+90;steps=Play();Application.logMessageReceived+=Log;EditorApplication.update+=Advance;}
                if(state==PlayModeStateChange.EnteredEditMode)EditorApplication.delayCall+=AfterPlay;
            };
        }
        public static void ThreeSessionGameplay()
        {
            if(!Application.isBatchMode||!File.Exists("TargetMaskMigrationTestCopy.marker"))throw new Exception("Validation copy only");
            if(SessionState.GetBool(Key,false))throw new Exception("Session test already running");
            // 현재 승인 환경만 사용합니다. 다른 Reload 조합은 G5의 별도 시험입니다.
            if(EditorSettings.enterPlayModeOptionsEnabled&&EditorSettings.enterPlayModeOptions!=EnterPlayModeOptions.None)throw new Exception("Reload policy must be explicitly confirmed");
            const string dir="Assets/PlayGroundAssets/ReleaseValidation";Directory.CreateDirectory(dir);AssetDatabase.Refresh();
            string path=dir+"/V3Sessions-"+Guid.NewGuid().ToString("N")+".unity";
            if(!AssetDatabase.CopyAsset("Assets/PlayGroundAssets/Scenes/PGBattlefield.unity",path))throw new Exception("Scene copy failed");
            var scene=EditorSceneManager.OpenScene(path);
            var entities=scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Entity>(true)).ToArray();
            foreach(var e in entities)e.gameObject.SetActive(false);
            foreach(var s in scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<GameplayTraceSettings>(true))){s.traceEnabled=false;s.enabled=false;}
            EditorSceneManager.SaveScene(scene,path);
            File.WriteAllText(Path.Combine(Output,"session-scene.txt"),path);
            File.WriteAllText(Path.Combine(Output,"reload-settings.txt"),EditorSettings.enterPlayModeOptionsEnabled+"|"+EditorSettings.enterPlayModeOptions);
            SessionState.SetString(Key+"Scene",path);SessionState.SetInt(Key+"Index",0);SessionState.SetBool(Key,true);EditorApplication.EnterPlaymode();
        }
        static void Log(string s,string stack,LogType kind){if(kind is LogType.Error or LogType.Exception or LogType.Assert)errors.Add(s);}
        static void Advance()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("T13 session timeout");
                if(steps.MoveNext())return;
                EditorApplication.update-=Advance;Application.logMessageReceived-=Log;
                Check(errors.Count==0,"no unexpected Unity error",0,errors.Count);
                evidence.completed=true;evidence.outcomeVerdict="Pass";
                TraceRecorder.Mark("ScenarioEnded",evidence.caseId,evidence.runId);
                SessionState.SetString(Key+"Evidence",JsonUtility.ToJson(evidence));
                // Native ScriptableObject 정리는 실제 Play 종료 뒤에만 수행합니다.
                SessionState.SetString(Key+"Definitions",string.Join(",",world.Definitions.Where(x=>x).Select(x=>x.GetInstanceID())));
                EditorApplication.ExitPlaymode();
            }
            catch(Exception error){Fail(error);}
        }
        static void AfterPlay()
        {
            try
            {
                var result=JsonUtility.FromJson<V1CheckEvidence>(SessionState.GetString(Key+"Evidence",""));
                foreach(var token in SessionState.GetString(Key+"Definitions","").Split(','))
                    if(int.TryParse(token,out int id))result.Cleanup(()=> {var obj=EditorUtility.InstanceIDToObject(id);if(obj is ScriptableObject&&!AssetDatabase.Contains(obj))Object.DestroyImmediate(obj);});
                var rows=File.ReadAllLines(result.traceFile).Select(JsonUtility.FromJson<TraceRecord>).ToArray();
                result.Check(rows.First().eventName=="SessionStarted"&&rows.Last().eventName=="SessionEnded"&&!rows.Last().health.incomplete,"actual Play exit completed Trace session");
                string idNow=rows[0].sessionId;
                result.Check(idNow!=SessionState.GetString(Key+"PreviousSession",""),"new session identity after actual reload");
                SessionState.SetString(Key+"PreviousSession",idNow);
                result.Finish();result.RequireDomainSuccess();
                File.AppendAllText(Path.Combine(Output,"session-evidence-files.txt"),Path.Combine(V1CheckEvidence.Output,result.caseId+"-"+result.runId+".json")+Environment.NewLine);
                int next=Index+1;SessionState.SetInt(Key+"Index",next);
                if(next==3){SessionState.SetBool(Key,false);File.WriteAllText(Path.Combine(Output,"sessions-completed.txt"),"3");EditorApplication.Exit(0);}
                else EditorApplication.delayCall+=()=>EditorApplication.EnterPlaymode();
            }
            catch(Exception error){Fail(error);}
        }
        static void Fail(Exception error)
        {
            EditorApplication.update-=Advance;Application.logMessageReceived-=Log;
            try
            {
                if(evidence!=null)
                {
                    if(error is TimeoutException)evidence.evidenceErrors.Add(error.ToString());else evidence.Fail(error);
                    if(keyboard!=null)evidence.Cleanup(()=>InputSystem.RemoveDevice(keyboard));
                    if(world!=null){world.CleanupActors(evidence);world.CleanupDefinitions(evidence);evidence.evidenceErrors.Add("Emergency cleanup requested; natural completion not observed");}
                    evidence.Finish();
                }
                File.WriteAllText(Path.Combine(Output,"session-failure.txt"),error.ToString());
            }
            finally{SessionState.SetBool(Key,false);EditorApplication.Exit(evidence?.outcomeVerdict=="Fail"?1:error is TimeoutException?2:1);}
        }
        static void Check(bool ok,string label,object expected=null,object actual=null)=>evidence.Check(ok,label,expected,actual);
        static IEnumerable<object> WaitTicks(int n){long end=Tick+n;while(Tick<end)yield return null;}
        static IEnumerator Play()
        {
            evidence=new V1CheckEvidence("T13.GameplaySession"+(Index+1));world=new V02IntegrationChecks.World(existing:true);
            var all=Resources.FindObjectsOfTypeAll<Entity>().Where(x=>x.gameObject.scene.IsValid()).ToArray();
            var player=(PlayerEntity)all.Single(x=>x.name=="Player");
            var d=(EnemyEntity)all.Single(x=>x.name=="DummyEnemy");
            var a=(EnemyEntity)all.Single(x=>x.name=="CasterEnemy1");var b=(EnemyEntity)all.Single(x=>x.name=="CasterEnemy2");
            var allowed=world.Def<VariableDefinition>();allowed.name="AllowEnemyDamage";allowed.duration=65535;allowed.maxStacks=1;allowed.exclusiveGroup=Array.Empty<ExclusiveGroup>();
            foreach(var entity in all)
            {
                var original=(CharacterSpec)Get(entity,"spec");Check(original!=null,"serialized original Spec resolves: "+entity.name);
                var spec=Object.Instantiate(original);world.Definitions.Add(spec);spec.baseHp=1000;spec.baseMana=100;spec.baseAttack=100;spec.baseDefense=0;spec.baseSpeed=0;spec.baseHpGen=spec.baseManaGen=0;
                spec.CharacterVariables=new List<VariableDefinition>();if(entity==d)spec.CharacterVariables.Add(allowed);
                spec.attack=spec.skill1=spec.skill2=spec.ultimate=default;
                Set(entity,"spec",spec);Set(entity,"targetResolver",world.Resolver);Set(entity,"commandCollector",world.Collector);
                if(entity is EnemyEntity enemy){enemy.TemporaryAIEnabled=false;Set(enemy,"enableTriggerableStack",false);}
                entity.gameObject.SetActive(true);
            }
            while(all.Any(x=>Get(x,"_stackManager")==null))yield return null;
            foreach(var step in WaitTicks(2))yield return step;
            Check(Object.FindObjectsByType<TickerRunner>(FindObjectsSortMode.None).Count(x=>x.isActiveAndEnabled)==1,"one naturally initialized clock");
            foreach(var entity in all)
                Check(Stats(entity).Health==1000&&Stats(entity).Mana==100&&Count(Attack(entity),"_pending")==0&&Count(Stacks(entity),"_ccContributions")==0&&Count(Stacks(entity),"_metadata")==0&&States(Stacks(entity)).Count==(entity==d?1:0),"fresh Spec oracle and no old session residue: "+entity.name);
            GameplayTraceSnapshot.Capture("ScenarioSnapshot",evidence.caseId,evidence.runId,all);
            var probe=new ProbeMechanism();
            var bindings=(Dictionary<SkillSlot,SkillBinding>)Get(Attack(player),"_skills");bindings[SkillSlot.Skill1]=new SkillBinding{skillData=world.Skill(probe)};
            // V1과 같은 합성 장치로 실제 Player InputAction의 release 경로를 매 세션 다시 통과합니다.
            var controls=(InputSystem_Actions)Get(player,"_controls");var devices=controls.asset.devices;
            var updateMode=InputSystem.settings.updateMode;var focus=InputSystem.settings.editorInputBehaviorInPlayMode;var background=InputSystem.settings.backgroundBehavior;
            try
            {
                InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
                InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
                keyboard=InputSystem.AddDevice<Keyboard>();controls.asset.devices=new InputDevice[]{keyboard};
                foreach(var key in new[]{UnityEngine.InputSystem.Key.LeftShift,UnityEngine.InputSystem.Key.Space})
                {InputSystem.QueueStateEvent(keyboard,new KeyboardState(key));InputSystem.Update();InputSystem.QueueStateEvent(keyboard,new KeyboardState());InputSystem.Update();}
            }
            finally
            {
                if(keyboard!=null)InputSystem.RemoveDevice(keyboard);keyboard=null;controls.asset.devices=devices;
                InputSystem.settings.updateMode=updateMode;InputSystem.settings.editorInputBehaviorInPlayMode=focus;InputSystem.settings.backgroundBehavior=background;
            }
            foreach(var step in WaitTicks(4))yield return step;
            Check(probe.Calls==1&&Stats(player).Mana==90&&Count(Attack(player),"_pending")==0,"paid Player request once, empty slot free rejection");
            var dr=world.Def<BuffDefinition>();dr.Type=EffectType.DRBoost;dr.Value=20;dr.duration=20;
            d.ApplyStack(new StackKey(dr),Tick);foreach(var step in WaitTicks(2))yield return step;
            Check(Math.Abs(Stats(d).TotalDamageReduction()-.8)<1e-12,"DR active before real damage");
            d.TakeDamage(new DamageData(DamageType.Normal,100,100,0,1,player.transform));
            Check(Stats(d).Health==1000,"normal damage queued");
            foreach(var step in WaitTicks(1))yield return step;
            Check(Stats(d).Health==920,"actual Normal100 damage reduced to80");
            foreach(var step in WaitTicks(21))yield return step;Check(Stats(d).TotalDamageReduction()==1,"DR contribution expires");
            var cc=world.Def<CCDefinition>();cc.Type=EffectType.Rooted;cc.duration=20;cc.maxStacks=10;
            var ka=new StackKey(cc,a.name,a.transform);var kb=new StackKey(cc,b.name,b.transform);
            d.ApplyStack(ka,Tick);foreach(var step in WaitTicks(2))yield return step;
            d.ApplyStack(ka,Tick);foreach(var step in WaitTicks(2))yield return step;
            Check(Count(Stacks(d),"_ccContributions")==1,"same Key refresh owns one restriction");
            foreach(var step in WaitTicks(5))yield return step;d.ApplyStack(kb,Tick);foreach(var step in WaitTicks(2))yield return step;
            while(States(Stacks(d)).ContainsKey(ka))yield return null;
            Check(States(Stacks(d)).ContainsKey(kb)&&!Act(d).CanMove,"first CC independently expires");
            while(States(Stacks(d)).ContainsKey(kb))yield return null;Check(Act(d).CanMove&&Act(d).CanAttack,"all CC released");
            var trigger=world.Def<TriggerableDefinition>();trigger.threshold=3;trigger.maxStacks=10;trigger.duration=120;
            var effect=new ProbeMechanism();trigger.effect=new MechanismData{mechanism=effect,mode=TargetMode.TowardsSelf};
            d.ApplyStack(new StackKey(trigger,d.name,d.transform),Tick,3,new StackMetadata(3));foreach(var step in WaitTicks(2))yield return step;
            Check(effect.Calls==1&&!States(Stacks(d)).ContainsKey(new StackKey(trigger,d.name,d.transform)),"Trigger consumes entire threshold once");
            d.ApplyStack(new StackKey(trigger,d.name,d.transform),Tick,1,new StackMetadata(1));foreach(var step in WaitTicks(2))yield return step;
            Check(effect.Calls==1&&States(Stacks(d))[new StackKey(trigger,d.name,d.transform)].Amount==1,"next Trigger request starts new cycle");
            var delayed=new ProbeMechanism();JsonUtility.FromJsonOverwrite("{\"delayTicks\":120}",delayed);
            ((Dictionary<SkillSlot,SkillBinding>)Get(Attack(d),"_skills"))[SkillSlot.Attack]=new SkillBinding{skillData=world.Skill(delayed)};
            Attack(d).EnqueueCast(SkillSlot.Attack);d.ApplyStack(ka,Tick);d.ApplyStack(new StackKey(dr),Tick);
            foreach(var step in WaitTicks(2))yield return step;
            Check(Attack(d).IsPending(SkillSlot.Attack)&&!Act(d).CanMove&&Stats(d).TotalDamageReduction()<1&&States(Stacks(d)).ContainsKey(new StackKey(trigger,d.name,d.transform)),"exit with live Buff CC Trigger and paid Pending");
            GameplayTraceSnapshot.Capture("ScenarioSnapshot",evidence.caseId,evidence.runId,all);
            // 여기서 Dispose/Destroy/Clear를 호출하지 않고 실제 Play 종료에 정리를 맡깁니다.
        }
    }
}
