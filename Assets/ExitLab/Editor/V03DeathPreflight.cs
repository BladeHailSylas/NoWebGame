using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using NoWebGame.Characters;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Combat.Actions;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Definitions;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Targeting;
using NoWebGame.Entities.Enemy;
using NoWebGame.Entities.Relations;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using GameTime = NoWebGame.Systems.Time.Time;

namespace ExitLab
{
    /// <summary>
    /// T12의 '치명 피해 뒤 자연 Destroy' 사전 조건을 실제 Enemy에서 확인합니다.
    /// 사망 동작을 대체하는 콜백이나 테스트용 자동 Destroy는 관측 중 설치하지 않습니다.
    /// V2의 검증 사본 전용 fixture를 재사용하며 게임 코드에는 접근자를 추가하지 않습니다.
    /// </summary>
    [InitializeOnLoad]
    public static class V03DeathPreflight
    {
        const string Key = "V03.DeathPreflight";
        static IEnumerator steps;
        static object world;
        static V1CheckEvidence evidence;
        static double deadline;
        static readonly List<string> runtimeErrors = new();
        static string Output => File.ReadAllText("g1-output-path.txt").Trim();
        static object Get(object obj, string name) => obj.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(obj);
        static object Call(string name, params object[] args) => world.GetType().GetMethod(name).Invoke(world, args);

        static V03DeathPreflight()
        {
            EditorApplication.playModeStateChanged += state => {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                deadline = EditorApplication.timeSinceStartup + 60;
                steps = Observe();
                Application.logMessageReceived += Log;
                EditorApplication.update += Advance;
            };
        }
        // 자연 파괴 시나리오와 사망·부활의 대상 지정 계약을 별도 실행합니다.
        public static void RunTargetability() => StartCheck(true);
        public static void Run() => StartCheck(false);

        static void StartCheck(bool targetability)
        {
            if (!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))
                throw new InvalidOperationException("Validation copy only");
            if (SessionState.GetBool(Key, false)) throw new InvalidOperationException("Preflight already running");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Key + ".Targetability", targetability);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }
        static void Log(string message, string stack, LogType type)
        { if (type is LogType.Error or LogType.Exception or LogType.Assert) runtimeErrors.Add(message); }
        static void Advance()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Death preflight timeout");
                if (!steps.MoveNext()) Finish(null);
            }
            catch (Exception error) { Finish(error); }
        }
        static IEnumerator Observe()
        {
            var targetability = SessionState.GetBool(Key + ".Targetability", false);
            evidence = new V1CheckEvidence(targetability ? "V3.Targetability" : "V3.DeathPreflight");
            var type = typeof(V02IntegrationChecks).GetNestedType("World", BindingFlags.NonPublic);
            world = Activator.CreateInstance(type, new object[] { false });
            var actor = (EnemyEntity)Call("Actor", "DummyEnemy", Vector2.zero, null, "Foe", false);
            while (Get(actor, "_stackManager") == null) yield return null;
            var stats = ((StatsBridge)Get(actor, "_statsBridge")).Stats;
            var attacker = (Attacker)Get(actor, "_attacker");
            var stacks = (StackManager)Get(actor, "_stackManager");
            var definitions = (List<ScriptableObject>)world.GetType().GetField("Definitions").GetValue(world);
            var buff = ScriptableObject.CreateInstance<BuffDefinition>(); definitions.Add(buff);
            buff.Type = EffectType.DamageBoost; buff.Value = 10; buff.duration = 600; buff.maxStacks = 3;
            actor.ApplyStack(new StackKey(buff), GameTime.Ticker.TickCount);
            var pending = new DummyMechanism(); pending.ConfigureRelativeTargets(TargetRelationMask.Self); JsonUtility.FromJsonOverwrite("{\"delayTicks\":120}", pending);
            var skill = (SkillData)Call("Skill", pending, TargetMode.TowardsSelf, 10);
            ((Dictionary<SkillSlot, SkillBinding>)Get(attacker, "_skills"))[SkillSlot.Skill1] = new SkillBinding { skillData = skill };
            attacker.EnqueueCast(SkillSlot.Skill1);
            long readyTick = GameTime.Ticker.TickCount + 3;
            while (GameTime.Ticker.TickCount < readyTick) yield return null;
            evidence.Check(stats.Health == 1000 && stats.Mana == 90 && stats.AttackDamage == 110 && attacker.IsPending(SkillSlot.Skill1),
                "precondition: actual finite Buff and accepted paid Pending");

            var captured = SkillTarget.ForEntity(actor);
            if (targetability) evidence.Check(captured.IsValid, "live Enemy is selectable");
            long lethalTick = GameTime.Ticker.TickCount;
            // DamageData.Value는 백분율입니다. 1000 * 100% = 1000 Fixed 피해를 실제 수신합니다.
            actor.TakeDamage(new DamageData(DamageType.Fixed, 1000, 100, 0, 1, actor.transform));
            evidence.Check(!stats.IsDead && stats.Health == 1000 && attacker.IsPending(SkillSlot.Skill1),
                "lethal request does not cancel or apply on receipt");
            while (GameTime.Ticker.TickCount == lethalTick) yield return null;
            lethalTick++;
            evidence.Check(stats.Health == 0 && stats.IsDead && !attacker.IsPending(SkillSlot.Skill1) && stats.Mana == 90,
                "lethal damage marks death and cancels Pending without refund");
            if (targetability) evidence.Check(!actor.targetable && !captured.IsValid, "applied death invalidates captured Enemy before normal actions");
            while (GameTime.Ticker.TickCount < lethalTick + 30) yield return null;
            var observation = new Observation {
                lethalTick = lethalTick, observedTick = GameTime.Ticker.TickCount,
                exists = actor, active = actor && actor.gameObject.activeInHierarchy,
                targetable = actor && actor.targetable, validTarget = NoWebGame.Combat.Targeting.EntityIdentity.IsValid(actor),
                hp = stats.Health, dead = stats.IsDead, pending = attacker.IsPending(SkillSlot.Skill1), mana = stats.Mana,
                attack = stats.AttackDamage,
                states = ((IDictionary)Get(stacks, "_stackStorage")).Count,
                reservations = GameTime.DelayScheduler.GetAllEntries().Count
            };
            File.WriteAllText(Path.Combine(Output, "death-observation.json"), JsonUtility.ToJson(observation, true));
            TraceRecorder.Mark("ScenarioSnapshot", evidence.caseId, evidence.runId,
                new[] { TraceValue.Text("checkpoint", "AfterLethalBeforeCleanup"),
                    TraceValue.Boolean("exists", observation.exists), TraceValue.Boolean("active", observation.active),
                    TraceValue.Integer("observedTick", checked((int)observation.observedTick)) });
            if (targetability)
            {
                evidence.Check(actor && observation.active && !observation.targetable && !observation.validTarget,
                    "active corpse remains unavailable after 30 ticks");
                // AutoDetection과 명시 AI가 공유하는 유효성 검사도 사망 상태를 따라야 합니다.
                evidence.Check(EntityAttackSelection.ValidateIdentity(actor, actor, TargetRelationMask.Self) == "TargetNotTargetable",
                    "selection excludes dead target");
                var bridge = (StatsBridge)Get(actor, "_statsBridge");
                bridge.ResetStats();
                evidence.Check(!stats.IsDead && stats.Health > 0 && captured.IsValid, "ResetStats restores previous targetability");
                evidence.Check(EntityAttackSelection.ValidateIdentity(actor, actor, TargetRelationMask.Self) == "Allowed",
                    "selection accepts revived target");
                actor.TakeDamage(new DamageData(DamageType.Fixed, 500, 100, attacker:actor.transform));
                actor.gameObject.SetActive(false);
                actor.gameObject.SetActive(true);
                long disabledTick = GameTime.Ticker.TickCount;
                while (GameTime.Ticker.TickCount == disabledTick) yield return null;
                evidence.Check(stats.Health == 1000, "disable and re-enable discard old damage");
                actor.targetable = false;
                stats.ResetToBase();
                evidence.Check(!actor.targetable, "live reset preserves independent exclusion");
                actor.TakeDamage(new DamageData(DamageType.Fixed, 1000, 100, 0, 1, actor.transform));
                long second = GameTime.Ticker.TickCount;
                while (GameTime.Ticker.TickCount == second) yield return null;
                evidence.Check(stats.IsDead, "second lethal event delivered");
                stats.ResetToBase();
                evidence.Check(!stats.IsDead && !actor.targetable, "revival preserves pre-death exclusion");
            }
            else
            {
                // 실패를 보존한 뒤에만 fixture 정리를 시작합니다. 정리 Destroy를 사망 성공으로 세지 않습니다.
                try { evidence.Check(!actor, "T12 planned precondition: lethal damage naturally destroys Enemy within 30 ticks"); }
                catch (Exception mismatch) { evidence.Fail(mismatch); }
            }
            Call("CleanupActors", evidence);
            var objects = (List<GameObject>)world.GetType().GetField("Objects").GetValue(world);
            while (objects.Exists(x => x)) yield return null;
            Call("CleanupDefinitions", evidence);
            while (definitions.Exists(x => x)) yield return null;
            evidence.Check(runtimeErrors.Count == 0, "no unexpected Unity errors", 0, runtimeErrors.Count);
            evidence.completed = true;
        }
        static void Finish(Exception error)
        {
            EditorApplication.update -= Advance; Application.logMessageReceived -= Log;
            try
            {
                if (error != null)
                {
                    evidence?.Fail(error);
                    if (world != null) { evidence.Cleanup(() => Call("CleanupActors", evidence)); evidence.Cleanup(() => Call("CleanupDefinitions", evidence)); }
                }
                evidence?.Finish();
            }
            finally
            {
                SessionState.SetBool(Key, false);
                EditorApplication.Exit(error == null && evidence?.outcomeVerdict == "Pass" ? 0 : 1);
            }
        }
        [Serializable] sealed class Observation
        {
            public long lethalTick, observedTick;
            public bool exists, active, dead, pending, targetable, validTarget;
            public int hp, mana, attack, states, reservations;
        }
    }
}
