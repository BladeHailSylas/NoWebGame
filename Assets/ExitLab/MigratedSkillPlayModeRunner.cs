#if UNITY_EDITOR
using NoWebGame.Characters;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Combat.Definitions;
using NoWebGame.Combat.Effects.Runtime;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Combat.Actions;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Runtime;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Targeting;
using NoWebGame.Entities.Relations;
using NoWebGame.Movement;
using NoWebGame.Movement.Travel;
using NoWebGame.Systems.Time;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;










using UnityEditor;
using UnityEngine;
using GameTime = NoWebGame.Systems.Time.Time;

namespace ExitLab
{
    /// <summary>마이그레이션된 실제 저장 스킬을 복제하여 실행하고 원본 에셋은 보존합니다.</summary>
    public sealed class MigratedSkillPlayModeRunner : MonoBehaviour
    {
        private readonly List<string> _results = new();
        private readonly List<string> _errors = new();
        private void Check(bool ok, string name) { if (!ok) throw new Exception(name); _results.Add("PASS " + name); }
        private void Capture(string message, string stack, LogType type)
        { if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) _errors.Add(message); }
        private IEnumerator Start()
        {
            Application.logMessageReceived += Capture;
            Physics2D.simulationMode = SimulationMode2D.Script;
            Physics2D.queriesHitTriggers = true; Physics2D.queriesStartInColliders = true;
            var success = false;
            try
            {
                if (TraceRecorder.Current != null) throw new InvalidOperationException("Trace session already active");
                foreach (var mode in new[] { "off", "on" })
                {
                    if (mode == "on")
                        TraceRecorder.Start(new TraceOptions { DirectoryPath = Path.GetFullPath("Logs/TargetAudit"),
                            SourceLabel = "L3", QueueRecords = 32768, QueueBytes = 64 * 1024 * 1024, CloseMilliseconds = 1000 });
                    var session = TraceRecorder.Current;
                    try
                    {
                        foreach (var skill in new[] { "SkillData", "SkillData 1", "SkillData 2", "SkillData 3", "SkillData 4", "SkillData 5" })
                        foreach (var source in new[] { "You", "Foe" })
                        {
                            using var audit = new TargetPolicyAudit($"saved-{mode}-{skill}-{source}");
                            RunCase(skill, source);
                            audit.RequireCurrent();
                        }
                    }
                    finally { if (mode == "on") TraceRecorder.Stop(); }
                    if (mode == "on")
                        Check(session != null && System.Threading.SpinWait.SpinUntil(() => session.WorkerFinished, 5000) &&
                            !session.Health().incomplete && File.ReadLines(session.FilePath).Any(line => line.Contains("EffectHit")),
                            "saved skills trace complete with effect records");
                }
                Check(_errors.Count == 0, "no runtime errors: " + string.Join(" | ", _errors));
                success = true;
            }
            catch (Exception error) { _results.Add("FAIL " + error); }
            File.WriteAllLines(Path.GetFullPath(Application.dataPath + "/../../target-stage3-content-tests.txt"), _results);
            Debug.Log($"MigratedSkillPlayMode {(success ? "PASS" : "FAIL")} {_results.Count}");
            Application.logMessageReceived -= Capture;
            yield return null;
            EditorApplication.Exit(success ? 0 : 1);
        }
        private void RunCase(string skill, string sourceLayer)
        {
            var label = skill + " caster=" + sourceLayer;
            var objects = new List<GameObject>();
            GameObject Go(string name, Vector2 position)
            { var go = new GameObject(name); go.transform.position = position; objects.Add(go); return go; }
            GameTime.Ticker = new Ticker(); GameTime.DelayScheduler = new DelayScheduler();
            typeof(Ticker).GetProperty("Instance").SetValue(null, GameTime.Ticker);
            DelayScheduler.Instance = GameTime.DelayScheduler;
            var services = Go("services", new Vector2(20, 20)); services.AddComponent<TargetResolver>();
            var collector = services.AddComponent<CommandCollector>();
            var commands = new List<SkillCommand>(); collector.CommandEnqueued += commands.Add;
            var casterObject = Go("caster", Vector2.zero); casterObject.layer = LayerMask.NameToLayer(sourceLayer);
            var caster = casterObject.AddComponent<RelativeTargetTestEntity>();
            var rb = casterObject.AddComponent<Rigidbody2D>(); rb.bodyType = RigidbodyType2D.Kinematic;
            var col = casterObject.AddComponent<CircleCollider2D>(); col.radius = .1f; col.isTrigger = true;
            var targetObject = Go("opponent", Vector2.right); targetObject.layer = LayerMask.NameToLayer(sourceLayer == "Foe" ? "You" : "Foe");
            var target = targetObject.AddComponent<RelativeTargetTestEntity>();
            var child = Go("Default child collider", Vector2.right); child.transform.SetParent(target.transform);
            var childCol = child.AddComponent<CircleCollider2D>(); childCol.radius = .15f; childCol.isTrigger = true;
            var context = new Context(caster, casterObject, caster.transform, services.GetComponent<TargetResolver>(), collector, null, new NoWebGame.Combat.Runtime.Logger("MigrationTest"));
            context.RegisterScheduler(GameTime.DelayScheduler);
            var stats = new StatsBridge(context, new BaseStatsContainer(1000, 0, 0, 0, 100, 0, 1000)); context.RegisterStats(stats);
            var mover = new Mover(context, stats, rb, col);
            caster.Act = new ActBridge(mover, new Attacker(context, caster.transform, new Dictionary<SkillSlot, SkillBinding>(), collector));
            // Instantiate는 관리 참조 그래프를 복제합니다. 런타임 실행에 원본 저장 객체를 쓰지 않습니다.
            var data = Instantiate(AssetDatabase.LoadAssetAtPath<SkillData>("Assets/ObjectInstances/SkillData/" + skill + ".asset"));
            var root = (NewMechanism)data.mechanismData.mechanism;
            try
            {
                // SkillData 3은 세 관계를 모두 수집한 뒤 Detect에서 수신자별로 분기합니다.
                RelativeTargetTestEntity ally = null;
                var expected = TargetRelationMask.Enemy;
                if (skill == "SkillData 3")
                {
                    expected |= TargetRelationMask.Self | TargetRelationMask.Ally;
                    var allyObject = Go("ally", Vector2.up);
                    allyObject.layer = casterObject.layer;
                    ally = allyObject.AddComponent<RelativeTargetTestEntity>();
                    allyObject.AddComponent<CircleCollider2D>().radius = .1f;
                }
                Check(root.Targeting.IsValid && root.Targeting.Relations == expected, label + " saved root " + expected);
                collector.EnqueueCommand(new SkillCommand(caster.transform, data.mechanismData.mode, default, root,
                    new DamageData(DamageType.Normal, 100), SkillTarget.ForEntity(target)));
                Physics2D.SyncTransforms();
                // 지연이 긴 스킬도 실제 발동 후 동일한 100틱 동안 이동과 후속 효과를 관측합니다.
                var observationTicks = root.DelayTicks + 100;
                for (var i = 0; i < observationTicks; i++)
                {
                    GameTime.Ticker.Step(); caster.Act.Tick(GameTime.Ticker.TickCount);
                    Physics2D.Simulate(.02f); mover.AfterDashPhysics();
                    foreach (var projectile in FindObjectsByType<ProjectileEntity>(FindObjectsSortMode.None)) projectile.AfterPhysics();
                }
                if (ally)
                {
                    var areas = commands.Where(c => c.Mech is AreaMechanism).ToArray();
                    Check(areas.Length == 3 && areas.Count(c => c.Target.Matches(caster)) == 1 &&
                        areas.Count(c => c.Target.Matches(ally)) == 1 && areas.Count(c => c.Target.Matches(target)) == 1,
                        label + " Detect routes one Area per relation");
                    return;
                }
                if (root is SwitchMechanism choice)
                {
                    Check(commands.Count(c => ReferenceEquals(c.Mech, choice.defaultFollowUp.mechanism) &&
                        c.Target.Matches(target)) == 1, label + " default Switch projectile retains opponent");
                    return;
                }
                if (skill == "SkillData 5")
                    Check(target.StackCount == 1 && target.LastApplier == caster.transform && caster.StackCount == 0,
                        label + " one opponent stack from caster");
                Check(target.HitCount > 0 && target.LastDamage.Attacker == caster.transform && target.LastDamage.UseRelationPolicy,
                    label + " actual asset reaches opponent damage with original Caster");
                Check(caster.HitCount == 0, label + " excludes Self");
                if (skill == "SkillData 2" && root is ProjectileMechanism projectileRoot)
                {
                    var completed = projectileRoot.onCompleted[0].mechanism;
                    var interrupted = projectileRoot.onInterrupted[0].mechanism;
                    var completedCommands = commands.Where(c => ReferenceEquals(c.Mech, completed)).ToArray();
                    Check(completedCommands.Length == 1 && completedCommands[0].Exit?.Cause == ExitCause.TargetHit,
                        label + " actual onCompleted Area once with TargetHit");
                    Check(!commands.Any(c => ReferenceEquals(c.Mech, interrupted)), label + " no onInterrupted branch");
                    Check(completedCommands[0].Target.Kind == TargetKind.Position, label + " ExitPosition inheritance retained");
                }
                if (root is DashMechanism)
                    Check(mover.LastDashResult?.Cause == ExitCause.TargetHit, label + " Dash target hit");
            }
            finally
            {
                foreach (var projectile in FindObjectsByType<ProjectileEntity>(FindObjectsSortMode.None)) DestroyImmediate(projectile.gameObject);
                foreach (var area in FindObjectsByType<AreaEntity>(FindObjectsSortMode.None)) DestroyImmediate(area.gameObject);
                for (var i = objects.Count - 1; i >= 0; i--) if (objects[i]) DestroyImmediate(objects[i]);
                DestroyImmediate(data);
            }
        }
    }
}
#endif
