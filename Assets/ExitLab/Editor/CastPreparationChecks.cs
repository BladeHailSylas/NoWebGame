using NoWebGame.Characters;
using NoWebGame.Combat.Actions;
using NoWebGame.Entities.Player;
using NoWebGame.Combat.Definitions;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Input;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Runtime;
using NoWebGame.Combat.Spatial;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Targeting;
using NoWebGame.Diagnostics.Runtime;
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
    /// <summary>실제 Attacker/Resolver/Collector를 사용합니다. OS 마우스 대신 검증 카메라만 이동합니다.</summary>
    [InitializeOnLoad]
    public static class CastPreparationChecks
    {
        private sealed class Probe : ProjectileMechanism
        {
            public int Count;
            public CastContext Last;
            protected override void ExecuteCore(CastContext ctx) { Count++; Last = ctx; }
        }
        private static readonly List<string> Results = new();
        private static readonly List<Object> Owned = new();
        private static readonly List<SkillCommand> Queued = new();
        private static Camera _camera;
        private static CommandCollector _collector;
        private static SkillRunner _runner;
        private static TemporaryAITarget _caster, _one, _two;
        private static Attacker _attacker;
        private static SkillData _skill;
        private static Dictionary<SkillSlot, SkillBinding> _bindings;
        private static int _queries;
        private static readonly List<string> Errors = new();
        static CastPreparationChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("CastPreparation.Run", false)) return;
                SessionState.SetBool("CastPreparation.Run", false);
                try { Run(); EditorApplication.Exit(0); }
                catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
            };
        }
        public static void RunPlayMode()
        {
            Guard();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool("CastPreparation.Run", true);
            EditorApplication.EnterPlaymode();
        }
        public static void RunWithRegression() { Run(); TimeSystemChecks.RunWithRegression(); }
        private static void Guard()
        {
            if (!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))
                throw new InvalidOperationException("Validation copy only.");
        }
        public static void Run()
        {
            Guard(); Results.Clear(); Owned.Clear(); Queued.Clear();
            if (!Application.isPlaying) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var oldTicker = GameTime.Ticker; var oldScheduler = GameTime.DelayScheduler;
            var oldTickerInstance = Ticker.Instance; var oldSchedulerInstance = DelayScheduler.Instance;
            var oldCollector = CommandCollector.Instance;
            var oldLogging = AttackLog.Enabled; var oldFilter = AttackLog.CasterFilter;
            _queries = 0; Errors.Clear(); AttackLog.Enabled = true; AttackLog.CasterFilter = 0;
            Application.logMessageReceived += ObserveLog;
            try
            {
                SetTime(new Ticker(), new DelayScheduler());
                _camera = Go("test camera").AddComponent<Camera>();
                _camera.tag = "MainCamera"; _camera.orthographic = true; _camera.transform.position = new Vector3(0, 0, -10);
                var services = Go("test services"); services.SetActive(false);
                var cursor = services.AddComponent<CursorResolver>(); cursor.mainCamera = _camera;
                var resolver = services.AddComponent<TargetResolver>(); resolver.cursorResolver = cursor;
                _collector = services.AddComponent<CommandCollector>();
                services.SetActive(true);
                if (!Application.isPlaying) Invoke(_collector, "OnEnable");
                _collector.CommandEnqueued += Queued.Add;
                _runner = new SkillRunner(resolver);
                _caster = Entity("caster", "Foe", Vector2.zero);
                _one = Entity("one", "You", Vector2.right);
                _two = Entity("two", "You", Vector2.right * 2);
                _skill = ScriptableObject.CreateInstance<SkillData>(); Owned.Add(_skill);
                var spec = ScriptableObject.CreateInstance<CharacterSpec>(); Owned.Add(spec);
                var context = new Context(_caster, _caster.gameObject, _caster.transform, resolver, _collector, spec, new NoWebGame.Combat.Runtime.Logger("preparation test"));
                context.RegisterScheduler(GameTime.DelayScheduler);
                context.RegisterStats(new StatsBridge(context, new BaseStatsContainer(100, 0, 0, 0, 100, 0, 0)));
                context.RegisterVariableStorage(new VariableStorage());
                _bindings = new Dictionary<SkillSlot, SkillBinding>();
                _attacker = new Attacker(context, _caster.transform, _bindings, _collector);
                InputAndSpatial();
                InvalidTargets();
                ExplicitAI();
                DetectAndChain();
                RootModeSource();
                ReferenceTargets();
                WorldPointTargets();
                MovementTargets(resolver, context);
                AutoDetectionTargets(resolver, context);
                TargetConsumerMatrix();
                SpatialTenCycles().RequireDomainSuccess();
                Check(Errors.Count == 0, "no runtime errors during preparation checks: " + string.Join("; ", Errors));
                Check(true, "completed in " + (Application.isPlaying ? "PlayMode" : "EditMode"));
                Debug.Log($"CastPreparationChecks: PASS ({Results.Count} assertions)");
            }
            catch (Exception error) { Results.Add("FAIL: " + error); throw; }
            finally
            {
                if (_collector)
                {
                    _collector.CeaseCommand();
                    if (!Application.isPlaying) Invoke(_collector, "OnDisable");
                }
                for (var i = Owned.Count - 1; i >= 0; i--) if (Owned[i]) Object.DestroyImmediate(Owned[i]);
                SetTime(oldTicker, oldScheduler);
                typeof(Ticker).GetProperty("Instance").SetValue(null, oldTickerInstance);
                DelayScheduler.Instance = oldSchedulerInstance;
                typeof(CommandCollector).GetProperty("Instance").SetValue(null, oldCollector);
                Application.logMessageReceived -= ObserveLog;
                AttackLog.Enabled = oldLogging; AttackLog.CasterFilter = oldFilter;
                var output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../cast-preparation-" + (Application.isPlaying ? "play" : "edit") + ".txt"));
                File.WriteAllLines(output, Results);
            }
        }
        private static V1CheckEvidence SpatialTenCycles()
        {
            var result = new V1CheckEvidence("T02.Spatial10");
            var context = (Context)typeof(Attacker).GetField("_context", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_attacker);
            var oldStats = context.Stats; var oldCost = _skill.ManaCost;
            try
            {
                context.RegisterStats(new StatsBridge(context, new BaseStatsContainer(100, 0, 1000, 0, 100, 0, 0)));
                _skill.ManaCost = 10; int admitted = 0;
                for (var mode = 0; mode < 3; mode++)
                for (var cycle = 0; cycle < 10; cycle++)
                {
                    Reset(); var p = MakeProbe(); JsonUtility.FromJsonOverwrite("{\"delayTicks\":120}", p);
                    var entityMode = mode != 1; Bind(p, entityMode ? TargetMode.TowardsEntity : TargetMode.TowardsCursor);
                    _one.transform.position = new Vector2(1 + cycle * .01f, 0); Aim(entityMode ? (Vector2)_one.transform.position : new Vector2(1, 1));
                    if (mode == 2) { _attacker.EnqueueCast(SkillSlot.Attack, new ExplicitAttackTarget(_caster, _one, TargetRelationMask.Enemy)); _attacker.Tick(GameTime.Ticker.TickCount, 0); }
                    else Input();
                    admitted++;
                    result.Check(Queued.Count == 1 && context.Stats.Stats.Mana == 1000 - admitted * 10, mode + "/" + cycle + " paid once");
                    var prepared = Queued[0]; prepared.Target.TryGetPosition(out var captured); var queries = _queries;
                    _caster.transform.position = new Vector2(4 + cycle, 2); _one.transform.position = new Vector2(20 + cycle, 3); Aim(Vector2.left * 5);
                    Step(119); result.Check(p.Count == 0, "does not execute before delay120"); Step(1);
                    var expectedDestination = entityMode ? (Vector2)_one.transform.position : captured;
                    result.Check(p.Count == 1 && p.Last.Target.Equals(prepared.Target) && p.Last.Trace.CommandId == prepared.Trace.CommandId && _queries == queries, "one execution retains prepared identity without new query");
                    result.Check(p.Last.OriginCastPosition == (Vector2)_caster.transform.position && p.Last.Destination.HasValue && Vector2.Distance(p.Last.Destination.Value, expectedDestination) < .001f, "execution Origin and configured Destination", expectedDestination, p.Last.Destination);
                    result.Check(context.Stats.Stats.Mana == 1000 - admitted * 10 && !_attacker.IsPending(SkillSlot.Attack), "no extra cost or Pending residue");
                }
                result.completed = true;
            }
            catch (Exception e) { result.Fail(e); }
            finally { result.Cleanup(() => { _skill.ManaCost = oldCost; context.RegisterStats(oldStats); }); result.Cleanup(Reset); result.Finish(); }
            return result;
        }

        private static void InputAndSpatial()
        {
            var probe = MakeProbe(); Bind(probe, TargetMode.TowardsEntity);
            Aim(_one.transform.position);
            _attacker.PrepareCast(SkillSlot.Attack, 0);
            Check(Queued.Count == 0 && _queries == 0, "PrepareCast never queries or queues Target");
            _attacker.EnqueueCast(SkillSlot.Attack);
            Check(_queries == 0, "input enqueue does not query Target");
            Aim(_two.transform.position);
            _attacker.Tick(GameTime.Ticker.TickCount, 0);
            Check(Queued.Count == 1 && Queued[0].Target.Matches(_two), "Target selected at Tick, not PrepareCast or EnqueueCast");
            Check(_queries == 1, "actual input processing queries exactly once");
            var root = Queued[0];
            Check(root.Preparation == CastPreparationState.RootTargetPrepared && !root.OriginCastPosition.HasValue && probe.Count == 0,
                "Target preparation neither executes nor captures Origin");
            Check(_runner.TryPrepareRoot(root, out var repeated, out _) && repeated.Trace.CommandId == root.Trace.CommandId && repeated.Target.Equals(root.Target),
                "preparing twice retains command identity and Target");
            GameTime.Ticker.Step();
            Aim(_one.transform.position); _two.transform.position = new Vector2(20, 0); _caster.transform.position = new Vector2(4, 2);
            Check(probe.Count == 0, "root waits until CommitTick plus two");
            GameTime.Ticker.Step();
            Check(probe.Count == 1 && probe.Last.Target.Matches(_two), "prepared player Entity executes beyond range without cursor reselection");
            Check(_queries == 1, "prepared execution never queries again");
            Check(probe.Last.OriginCastPosition == new Vector2(4, 2) && probe.Last.Destination == new Vector2(20, 0),
                "Origin captured at execution; Entity Destination uses live position of same identity");
            Check(probe.Last.Trace.CommandId == root.Trace.CommandId && probe.Last.Source == root.Source, "preparation preserves tracing and source");
            Reset(); probe = MakeProbe(); Bind(probe, TargetMode.TowardsCursor); Aim(new Vector2(2, 1));
            Input(); var fixedTarget = Queued[0].Target;
            Check(fixedTarget.Kind == TargetKind.Position, "cursor root captures a Position value");
            Aim(new Vector2(-2, 1)); _caster.transform.position = new Vector2(1, 1); Step(3);
            Check(fixedTarget.TryGetPosition(out var position) && probe.Last.Target.Equals(fixedTarget) &&
                Vector2.Distance(probe.Last.Destination.Value, position) < .001f && probe.Last.OriginCastPosition == new Vector2(1, 1),
                "Position remains fixed while Origin uses execution-time caster");
            Reset(); Bind(probe, TargetMode.TowardsEntity); Aim(new Vector2(10, 10)); Input();
            Check(Queued.Count == 0, "missing ordinary Target rejected before Collector");
        }
        private static void InvalidTargets()
        {
            Reset(); var probe = MakeProbe(); Bind(probe, TargetMode.TowardsEntity); Aim(_one.transform.position); Input();
            _one.gameObject.SetActive(false); Aim(_two.transform.position); Step(3);
            Check(probe.Count == 0, "lost prepared player Target does not retarget");
            Reset(); Aim(_one.transform.position); Input(); _one.gameObject.layer = LayerMask.NameToLayer("Foe"); Step(3);
            Check(probe.Count == 0, "prepared relative player Target rechecks faction");
            Reset(); Aim(_one.transform.position); Input(); _one.targetable = false; Step(3);
            Check(probe.Count == 0, "prepared player Target rechecks targetability");
        }
        private static void ExplicitAI()
        {
            Reset(); var probe = MakeProbe(); var current = true;
            var explicitTarget = new ExplicitAttackTarget(_caster, _one, TargetRelationMask.Enemy, () => current);
            SkillCommand Request() => new(_caster.transform, TargetMode.TowardsEntity, default, probe, default,
                SkillTarget.ForEntity(_one), explicitTarget: explicitTarget);
            Check(_runner.TryPrepareRoot(Request(), out var prepared, out _), "AI prepares with valid range");
            _one.transform.position = new Vector2(20, 0); _runner.Activate(prepared);
            Check(probe.Count == 1, "prepared AI also executes beyond maximum range");
            _one.transform.position = new Vector2(.1f, 0); _runner.Activate(prepared);
            Check(probe.Count == 2, "prepared AI also executes below minimum selection range");
            _runner.Activate(Request());
            Check(probe.Count == 2 && !_runner.TryPrepareRoot(Request(), out _, out _), "deferred explicit command and initial preparation retain range validation");
            _one.transform.position = Vector2.right; current = false; _runner.Activate(prepared);
            Check(probe.Count == 2, "prepared AI lifetime still expires");
            current = true; _one.gameObject.layer = LayerMask.NameToLayer("Foe"); _runner.Activate(prepared);
            Check(probe.Count == 2, "prepared AI faction still checked");
            _one.gameObject.layer = LayerMask.NameToLayer("You"); _one.gameObject.SetActive(false); _runner.Activate(prepared);
            Check(probe.Count == 2, "prepared AI inactive target still rejected");
            _one.gameObject.SetActive(true); _caster.enabled = false; _runner.Activate(prepared);
            Check(probe.Count == 2, "prepared AI disabled caster still rejected"); _caster.enabled = true;
        }
        private static void DetectAndChain()
        {
            Reset(); var child = MakeProbe(); var success = MakeProbe();
            var detect = new DetectMechanism { requiredMode = TargetMode.TowardsEntity,
                onNotFound = new[] { new MechanismData { mechanism = child } },
                onDetected = new[] { new MechanismData { mechanism = success } } };
            JsonUtility.FromJsonOverwrite("{\"maxRange\":3000}", detect); detect.ConfigureRelativeTargets(TargetRelationMask.Enemy);
            Bind(detect, TargetMode.TowardsCursor); Aim(new Vector2(10, 10)); Input();
            var missing = Queued[0];
            Check(!missing.Target.IsResolved && missing.Preparation == CastPreparationState.RootTargetPrepared && missing.TargetMode == TargetMode.TowardsEntity,
                "Detect miss is prepared with requiredMode, not rejected");
            Queued.Clear(); Aim(_one.transform.position); Step(1);
            Check(Queued.Count == 1 && ReferenceEquals(Queued[0].Mech, child), "Detect miss cannot acquire newly available Target after preparation");
            Check(Queued[0].Preparation == CastPreparationState.Deferred, "Detect child has independent deferred preparation state");
            Reset(); Aim(_one.transform.position); Input(); var found = Queued[0]; Queued.Clear(); _one.targetable = false;
            Step(1);
            Check(Queued.Count == 1 && ReferenceEquals(Queued[0].Mech, child) && Queued[0].Target.Entity == _one,
                "Detect lost Target uses failure branch and preserves identity for child");
            Reset(); Aim(_one.transform.position); Input(); found = Queued[0]; Queued.Clear(); _one.transform.position = new Vector2(30, 0);
            Step(1);
            Check(Queued.Count == 1 && ReferenceEquals(Queued[0].Mech, success), "Detect found Target remains found beyond selection range");
            Reset(); var origin = new Vector2(7, 8); var exit = new TravelResult(ExitKind.Interrupted, ExitCause.WallBlocked, new Vector2(6, 5));
            var ctx = new CastContext(child, _caster.transform, SkillTarget.ForEntity(_one), default, originCastPosition: origin, exit: exit);
            SkillUtils.ActivateChain(new[] {
                new MechanismData { mechanism = child },
                new MechanismData { mechanism = child, targetSource = ChainTargetSource.ExitPosition },
                new MechanismData { mechanism = child, requireRetarget = true, mode = TargetMode.TowardsEntity, targetSource = ChainTargetSource.ExitPosition }
            }, ctx);
            Check(Queued.Count == 3 && Queued.TrueForAll(c => c.Preparation == CastPreparationState.Deferred && c.OriginCastPosition == origin),
                "Chain preserves origin but never inherits root preparation state");
            Check(Queued[0].Target.Matches(_one) && Queued[1].Target.TryGetPosition(out var p) && p == exit.Position && !Queued[2].Target.IsResolved,
                "Chain inherit / exit / retarget priority preserved");
            Aim(_two.transform.position); _runner.Activate(Queued[2]);
            Check(child.Last.Target.Matches(_two) && child.Last.OriginCastPosition == origin && child.Last.Destination == (Vector2)_two.transform.position,
                "Chain retarget uses execution-time selection and own Destination");
        }
        // 별도 월드나 마우스 없이 기존 준비·지연·Chain 경계를 그대로 통과시킵니다.
        private static void ReferenceTargets()
        {
            Reset();
            var probe = MakeProbe();
            var casterMode = TargetMode.TowardsCaster;
            var ownerMode = TargetMode.TowardsOwner;
            Check((int)casterMode == 5 && (int)TargetMode.AutoDetection == 6 && (int)ownerMode == 7,
                "serialized TargetMode values remain stable");
            try
            {
                probe.ConfigureRelativeTargets(TargetRelationMask.Self);
                Bind(probe, casterMode);
                var before = _queries;
                Input(); Step(2);
                Check(probe.Count == 1 && probe.Last.Target.Matches(_caster) && _queries == before + 1,
                    "Caster ignores minimum range and resolves once");

                Reset();
                // 테스트에서는 관계 필터가 실제로 적용되는지 보려고 적을 소유자로 지정합니다.
                _caster.Owner = _one.transform;
                _one.Owner = _two.transform;
                _one.transform.position = Vector2.right * 20;
                Bind(probe, ownerMode); Input();
                Check(Queued.Count == 0, "Owner does not bypass the relation filter");
                Reset();
                _one.transform.position = Vector2.right * 20;
                probe.ConfigureRelativeTargets(TargetRelationMask.Enemy);
                Bind(probe, ownerMode); Input();
                Check(Queued.Count == 1 && Queued[0].Target.Matches(_one), "direct owner only, beyond MaxRange");
                _one.targetable = false; Step(2);
                Check(probe.Count == 1, "lost owner aborts ordinary prepared root");

                Reset();
                var success = MakeProbe(); var miss = MakeProbe();
                var detect = new DetectMechanism { requiredMode = ownerMode,
                    onDetected = new[] { new MechanismData { mechanism = success } },
                    onNotFound = new[] { new MechanismData { mechanism = miss } } };
                Bind(detect, TargetMode.TowardsCursor);
                Input();
                Check(Queued.Count == 0 && !_attacker.IsPending(SkillSlot.Attack), "Legacy Detect rejected before commit");
                Reset();
                detect.ConfigureRelativeTargets(TargetRelationMask.Enemy);
                _caster.Owner = _caster.transform; Input();
                Check(Queued.Count == 0, "self ownership is an invalid request, not a Detect miss");
                Reset();
                _caster.Owner = null; before = _queries; Input();
                Check(Queued.Count == 1 && !Queued[0].Target.IsResolved, "missing owner admits Detect");
                _caster.Owner = _one.transform; Queued.Clear(); Step(1);
                Check(Queued.Count == 1 && ReferenceEquals(Queued[0].Mech, miss) && _queries == before + 1,
                    "owner appearing after preparation cannot change the miss");
                Reset(); Input(); Queued.Clear(); Step(1);
                Check(Queued.Count == 1 && ReferenceEquals(Queued[0].Mech, success) && Queued[0].Target.Matches(_one),
                    "Detect success retains owner identity");

                Reset();
                var context = new CastContext(probe, _caster.transform, SkillTarget.ForEntity(_one), default);
                var self = MakeProbe(); self.ConfigureRelativeTargets(TargetRelationMask.Self);
                SkillUtils.ActivateChain(new[] {
                    new MechanismData { mechanism = probe, mode = ownerMode },
                    new MechanismData { mechanism = probe, mode = ownerMode, requireRetarget = true },
                    new MechanismData { mechanism = self, mode = casterMode, requireRetarget = true }
                }, context, SkillTarget.ForEntity(_two));
                Check(Queued.Count == 3 && Queued[0].Target.Matches(_two), "hit wins over child mode without retarget");
                _runner.Activate(Queued[1]); _runner.Activate(Queued[2]);
                Check(probe.Last.Target.Matches(_one) && self.Last.Target.Matches(_caster),
                    "explicit retarget separates hit, direct owner and caster");
            }
            finally { _caster.Owner = null; _one.Owner = null; Reset(); }
        }

        private static void WorldPointTargets()
        {
            void At(Vector2 point)
            {
                _attacker.EnqueueCastAt(SkillSlot.Attack, point);
                _attacker.Tick(GameTime.Ticker.TickCount, 0);
            }
            Reset();
            var probe = MakeProbe(); // [0.25, 3], Delay 2
            Bind(probe, TargetMode.TowardsCoordinate);
            Input();
            Check(Queued.Count == 0, "no coordinate does not imply world zero");
            foreach (var bad in new[] { Vector2.right * .1f, Vector2.right * 4,
                         new Vector2(float.NaN, 0), new Vector2(0, float.PositiveInfinity) })
            {
                Reset(); At(bad);
                Check(Queued.Count == 0 && !_attacker.IsPending(SkillSlot.Attack),
                    "invalid coordinate cannot reserve a cast");
            }
            Reset();
            _caster.transform.position = Vector2.right;
            var before = _queries;
            At(Vector2.zero);
            Check(Queued.Count == 1 && !Queued[0].WorldPoint.HasValue &&
                Queued[0].Target.TryGetPosition(out var point) && point == Vector2.zero,
                "explicit world zero is a prepared position");
            _caster.transform.position = Vector2.right * 9;
            Step(2);
            Check(probe.Count == 1 && probe.Last.Destination == Vector2.zero && _queries == before + 1,
                "delay preserves coordinate without another selection or range check");

            // 상속 좌표는 이미 선택된 값입니다. 재선택은 새 입력 없이 수행할 수 없습니다.
            var child = MakeProbe();
            Queued.Clear();
            SkillUtils.ActivateChain(new[] {
                new MechanismData { mechanism = child, mode = TargetMode.TowardsCoordinate },
                new MechanismData { mechanism = child, mode = TargetMode.TowardsCoordinate, requireRetarget = true }
            }, probe.Last);
            Check(Queued.Count == 2 && Queued[0].Target.Equals(probe.Last.Target) && !Queued[1].Target.IsResolved,
                "coordinate inheritance and retarget are distinct");
            _runner.Activate(Queued[0]); _runner.Activate(Queued[1]);
            Check(child.Count == 1 && child.Last.Destination == Vector2.zero, "missing child input never falls back to cursor");

            Reset();
            var detect = new DetectMechanism { requiredMode = TargetMode.TowardsCoordinate,
                onDetected = new[] { new MechanismData { mechanism = child } },
                onNotFound = new[] { new MechanismData { mechanism = probe } } };
            JsonUtility.FromJsonOverwrite("{\"maxRange\":3000}", detect);
            detect.ConfigureRelativeTargets(TargetRelationMask.None);
            Bind(detect, TargetMode.TowardsSelf);
            Input();
            Check(Queued.Count == 0, "Detect missing coordinate is an input error");
            Reset(); At(Vector2.right); Queued.Clear(); Step(1);
            Check(Queued.Count == 1 && ReferenceEquals(Queued[0].Mech, child) &&
                Queued[0].Target.TryGetPosition(out var inherited) && inherited == Vector2.right,
                "Detect uses requiredMode and passes the selected position");

            Reset(); Bind(probe, TargetMode.TowardsCursor); At(Vector2.right);
            Check(Queued.Count == 0, "explicit coordinate cannot override cursor mode");
            foreach (var sample in new[] { (.1f, .25f), (1f, 1f), (4f, 3f) })
            {
                Reset(); Aim(Vector2.right * sample.Item1); Input();
                Check(Queued.Count == 1 && Queued[0].Target.TryGetPosition(out var anchor) &&
                    Vector2.Distance(anchor, Vector2.right * sample.Item2) < .001f, "cursor clamps actual point " + sample);
            }
            Reset();
        }

        private sealed class MovementDisplay : NoWebGame.Combat.Presentation.IEffectDisplayer
        {
            public SkillCommand Last;
            public void Display(SkillCommand cmd) => Last = cmd;
        }

        private static void MovementTargets(TargetResolver resolver, Context context)
        {
            const TargetMode mode = TargetMode.TowardsMovement;
            Reset();
            var probe = MakeProbe();
            JsonUtility.FromJsonOverwrite("{\"maxRange\":5000}", probe);
            Bind(probe, mode);
            var stats = context.Stats;
            var cost = _skill.ManaCost;
            try
            {
                context.RegisterStats(new StatsBridge(context, new BaseStatsContainer(100, 0, 100, 0, 100, 0, 0)));
                _skill.ManaCost = 10;
                foreach (var input in new Vector2?[] { null, Vector2.zero, Vector2.right * .0005f, new Vector2(float.NaN, 0) })
                {
                    Reset(); _caster.MovementInput = input; Input();
                    Check(Queued.Count == 0 && !_attacker.IsPending(SkillSlot.Attack) && context.Stats.Stats.Mana == 100,
                        "unavailable, stationary or invalid movement never commits: " + input);
                }
                Reset();
                _caster.MovementInput = Vector2.right * .2f;
                var before = _queries;
                Input();
                Check(Queued.Count == 1 && Queued[0].Commit != null && Queued[0].MovementOffset == new Vector2(5, 0)
                    && Queued[0].Target.Equals(SkillTarget.At(new Vector2(5, 0))) && context.Stats.Stats.Mana == 90,
                    "analog magnitude does not scale committed range");
                _caster.transform.position = Vector2.up * 2;
                _caster.MovementInput = Vector2.up;
                JsonUtility.FromJsonOverwrite("{\"maxRange\":9000}", probe);
                Step(2);
                Check(probe.Count == 1 && probe.Last.Destination == new Vector2(5, 2) && _queries == before + 1,
                    "delayed movement uses current origin, original direction and range, one query");

                var child = MakeProbe();
                Queued.Clear();
                SkillUtils.ActivateChain(new[] {
                    new MechanismData { mechanism = child, mode = mode },
                    new MechanismData { mechanism = child, mode = mode, requireRetarget = true }
                }, probe.Last);
                Check(Queued.Count == 2 && !Queued[0].MovementOffset.HasValue && !Queued[1].MovementOffset.HasValue,
                    "children never inherit a parent offset");
                _caster.transform.position = Vector2.up * 4;
                _runner.Activate(Queued[0]);
                Check(child.Last.Destination == new Vector2(5, 2), "inherited movement target stays fixed");
                _runner.Activate(Queued[1]);
                Check(child.Last.Destination == new Vector2(0, 7), "retarget uses child range and current input");

                Reset();
                var switcher = new SwitchMechanism { cases = Array.Empty<SwitchCase>(),
                    defaultFollowUp = new MechanismData { mechanism = child, mode = mode } };
                JsonUtility.FromJsonOverwrite("{\"maxRange\":3000,\"delayTicks\":2}", switcher);
                switcher.ConfigureRelativeTargets(TargetRelationMask.None);
                Bind(switcher, mode); Input();
                Check(Queued.Count == 1 && Queued[0].SwitchSelection != null && Queued[0].MovementOffset == Vector2.up * 3,
                    "Switch selection and commit preserve offset");
                _caster.MovementInput = Vector2.zero;
                _caster.transform.position = Vector2.right;
                Step(2);
                Check(Queued.Count == 2 && Queued[1].Target.Equals(SkillTarget.At(new Vector2(1, 3))),
                    "Switch branch inherits execution point");
                Reset();
                var gate = new DetectMechanism { requiredMode = mode,
                    onNotFound = new[] { new MechanismData { mechanism = child } } };
                JsonUtility.FromJsonOverwrite("{\"maxRange\":3000}", gate);
                gate.ConfigureRelativeTargets(TargetRelationMask.None);
                Bind(gate, TargetMode.TowardsSelf);
                _caster.MovementInput = new Vector2(float.PositiveInfinity, 0); Input();
                Check(Queued.Count == 0, "Detect rejects nonfinite input");
                Reset(); _caster.MovementInput = Vector2.zero; Input();
                Check(Queued.Count == 1 && !Queued[0].Target.IsResolved, "stationary Detect admits a miss");
                Queued.Clear(); _caster.MovementInput = Vector2.right; Step(1);
                Check(Queued.Count == 1 && ReferenceEquals(Queued[0].Mech, child), "stationary miss never reselects");

                Reset();
                var display = new MovementDisplay();
                var runner = new SkillRunner(resolver, display);
                var request = new SkillCommand(_caster.transform, mode, default, child, default);
                Check(runner.TryPrepareRoot(request, out var ready, out _), "prepare display probe");
                _one.MovementInput = Vector2.left;
                Check(resolver.ResolveTarget(new TargetRequest(_one.transform, 0, 3, mode, default)).MovementOffset == Vector2.left * 3,
                    "independent caster input");
                _caster.transform.position = Vector2.up;
                _caster.MovementInput = Vector2.down;
                runner.Activate(ready);
                Check(display.Last.Target.Equals(SkillTarget.At(new Vector2(3, 1))) && display.Last.Target.Equals(child.Last.Target),
                    "display and mechanism share final point");
                runner.Activate(request);
                Check(display.Last.Target.Equals(SkillTarget.At(new Vector2(0, -2))), "deferred display uses fresh selection");
                Check(resolver.ResolveTarget(new TargetRequest(_caster.transform, 2, 1, mode, default)).RequestError == "InvalidRange",
                    "reject inverted range");
                Check(resolver.ResolveTarget(new TargetRequest(_camera.transform, 0, 1, mode, default)).RequestError == "MovementInputUnavailable",
                    "no global input fallback");
                var zero = resolver.ResolveTarget(new TargetRequest(_caster.transform, 0, 0, mode, default));
                Check(zero.Found && zero.MovementOffset == Vector2.zero && zero.Target.Equals(SkillTarget.At(Vector2.up)),
                    "zero range is distinct from missing input");
                MovementSpatial(child.Last.Target, zero.Target);
                MovementRestrictions(resolver);

                // 같은 예상점이라도 서로 다른 실행 변위를 가진 명령은 구분해야 합니다.
                _caster.transform.position = Vector2.right * 6;
                _caster.MovementInput = Vector2.left;
                Check(runner.TryPrepareRoot(request, out var opposite, out _) && opposite.Target.Equals(ready.Target)
                    && !ready.Equals(opposite) && new HashSet<SkillCommand> { ready, opposite }.Count == 2,
                    "equal predicted points with opposite offsets remain distinct");
                Reset();
                _caster.MovementInput = Vector2.right;
                var coordinate = new SkillCommand(_caster.transform, TargetMode.TowardsCoordinate, default, probe,
                    default, worldPoint: new Vector2(5, 0));
                Check(runner.TryPrepareRoot(coordinate, out var fixedPoint, out _) && !fixedPoint.MovementOffset.HasValue,
                    "coordinate never acquires movement offset");
                _caster.transform.position = Vector2.up * 2;
                _caster.MovementInput = Vector2.up;
                runner.Activate(fixedPoint);
                Check(probe.Last.Destination == new Vector2(5, 0), "coordinate remains fixed after identical movement");

                Reset();
                gate.onDetected = new[] { new MechanismData { mechanism = child, mode = mode } };
                Bind(gate, TargetMode.TowardsSelf);
                _caster.MovementInput = null; Input();
                Check(Queued.Count == 0, "Detect rejects an unavailable provider");
                Reset(); _caster.MovementInput = Vector2.right; Input();
                Check(Queued.Count == 1 && Queued[0].MovementOffset == Vector2.right * 3, "Detect captures movement");
                Queued.Clear(); _caster.MovementInput = Vector2.zero;
                _caster.transform.position = Vector2.up;
                Step(1);
                Check(Queued.Count == 1 && Queued[0].Target.Equals(SkillTarget.At(new Vector2(3, 1))),
                    "Detect success uses the final point without resampling");
            }
            finally
            {
                Reset(); _caster.MovementInput = _one.MovementInput = null;
                context.RegisterStats(stats); _skill.ManaCost = cost;
            }
        }

        private static void MovementRestrictions(TargetResolver resolver)
        {
            // 비활성 상태에서 의존성만 주입해 실제 Player 입력 경로와 CC를 물리 이동 없이 검사합니다.
            var go = Go("rooted movement source");
            go.SetActive(false);
            var player = go.AddComponent<PlayerEntity>();
            var bridge = new ActBridge(null, null);
            typeof(PlayerEntity).GetField("_actBridge", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(player, bridge);
            bridge.SetMovementInput(Vector2.up);
            bridge.ApplyCC(new CCData(EffectType.Rooted, 1));
            var query = new TargetRequest(player.transform, 0, 5, TargetMode.TowardsMovement, default);
            Check(!bridge.CanMove && bridge.CanAttack && resolver.ResolveTarget(query).MovementOffset == Vector2.up * 5,
                "rooted player uses bridge input despite no physical motion");
            bridge.ApplyCC(new CCData(EffectType.Stunned, 1));
            Check(!bridge.CanAttack, "movement targeting does not unlock stunned attacks");
            bridge.ClearMovementInput();
            var stopped = resolver.ResolveTarget(query);
            Check(!stopped.Found && stopped.RequestError == null, "cleared input never reuses the last direction");
        }

        private static void MovementSpatial(SkillTarget final, SkillTarget zero)
        {
            // 실제 프리팹 생성 전 공통 공간 계약을 검사합니다.
            var settings = new DestinationSettings { mode = DestinationMode.BasePosition,
                position = new BasePositionData { anchor = BasePositionAnchor.InputTargetPosition } };
            foreach (var mech in new NewMechanism[] { new DashMechanism(), new TeleportMechanism(),
                new ProjectileMechanism(), new AreaMechanism() })
            {
                mech.ConfigureDestination(settings);
                var ctx = new CastContext(mech, _caster.transform, final, default, TargetMode.TowardsMovement);
                Check(SpatialExecution.TryPrepare(ctx, out var prepared, out _) && prepared.Destination == new Vector2(0, -2),
                    "movement destination " + mech.GetType().Name);
            }
            var ray = new RayMechanism();
            ray.ConfigureDestination(settings);
            var atCaster = new CastContext(ray, _caster.transform, zero, default, TargetMode.TowardsMovement);
            Check(!SpatialExecution.TryPrepare(atCaster, out _, out var failure) && failure == SpatialFailure.SpatialDirectionUndefined,
                "zero directional destination retains spatial rejection");
            settings.position.distance = 2;
            ray.ConfigureDestination(settings);
            Check(SpatialExecution.TryPrepare(atCaster, out var shifted, out _) && shifted.Destination == new Vector2(2, 1),
                "zero range allows an independent nonzero destination");
        }

        private static void AutoDetectionTargets(TargetResolver resolver, Context context)
        {
            const TargetMode mode = TargetMode.AutoDetection;
            const TargetRelationMask enemy = TargetRelationMask.Enemy;
            TargetResolveResult Select(TargetRelationMask mask, float min = 0, float max = 3)
            {
                // 테스트에서만 Transform 변경을 물리 월드에 즉시 반영합니다.
                Physics2D.SyncTransforms();
                return resolver.ResolveTarget(new TargetRequest(_caster.transform, min, max, mode, default,
                    targeting: new TargetPolicy(TargetPolicy.CurrentVersion, mask)));
            }
            void Cast()
            {
                Physics2D.SyncTransforms();
                Input();
            }

            Reset();
            var stats = context.Stats;
            var cost = _skill.ManaCost;
            var probe = MakeProbe();
            var extra = Go("second collider on a different layer");
            extra.transform.SetParent(_one.transform, false);
            extra.AddComponent<BoxCollider2D>().isTrigger = true;
            try
            {
                Check(Select(enemy).Target.Matches(_one), "Auto nearest enemy with multiple colliders");
                Check(Select(TargetRelationMask.Self).Target.Matches(_caster), "Auto self allowed");
                Check(Select(TargetRelationMask.Self, .1f).Found == false, "Auto self below minimum");
                _one.gameObject.layer = _caster.gameObject.layer;
                Check(Select(TargetRelationMask.Ally).Target.Matches(_one), "Auto ally from parent identity");
                Check(Select(enemy).Target.Matches(_two), "Auto excludes nearer ally");
                _one.gameObject.layer = LayerMask.NameToLayer("You");
                Check(Select(enemy, 1, 1).Target.Matches(_one), "Auto inclusive equal limits");
                Check(Select(enemy, 1.01f, 2).Target.Matches(_two), "Auto excludes inner candidate and includes maximum");
                Check(!Select(enemy, 1.01f, 1.99f).Found, "Auto uses entity center even when collider overlaps");
                _two.transform.position = Vector2.left;
                var expected = _one.GetInstanceID() < _two.GetInstanceID() ? _one : _two;
                Check(Select(enemy).Target.Matches(expected), "Auto tie uses smaller instance ID");
                _one.gameObject.SetActive(false);
                Check(Select(enemy).Target.Matches(_two), "Auto excludes inactive object");
                _one.gameObject.SetActive(true); _one.enabled = false;
                Check(Select(enemy).Target.Matches(_two), "Auto excludes disabled entity");
                _one.enabled = true; _one.targetable = false;
                Check(Select(enemy).Target.Matches(_two), "Auto excludes untargetable entity");
                var none = Select(TargetRelationMask.None);
                Check(!none.Found && none.RequestError == null, "Auto empty relation set is a normal miss");
                Check(Select((TargetRelationMask)(-1)).RequestError != null, "Auto rejects unknown relation bits");
                Check(Select(enemy, 3, 2).RequestError == "InvalidRange" &&
                    Select(enemy, 0, float.NaN).RequestError == "InvalidRange", "Auto rejects invalid ranges");

                Reset();
                context.RegisterStats(new StatsBridge(context, new BaseStatsContainer(100, 0, 100, 0, 100, 0, 0)));
                _skill.ManaCost = 10;
                Bind(probe, mode);
                _one.transform.position = _two.transform.position = Vector2.right * 9;
                Cast();
                Check(Queued.Count == 0 && !_attacker.IsPending(SkillSlot.Attack) && context.Stats.Stats.Mana == 100,
                    "Auto ordinary miss has no reservation or cost");
                Reset(); Bind(new ProjectileMechanism(), mode); Cast();
                Check(Queued.Count == 0 && context.Stats.Stats.Mana == 100, "Auto rejects legacy root without cost");

                Reset(); Bind(probe, mode);
                var before = _queries;
                Cast();
                Check(Queued.Count == 1 && Queued[0].Target.Matches(_one) && context.Stats.Stats.Mana == 90,
                    "Auto root commits nearest entity once");
                _two.transform.position = Vector2.right * .5f;
                _one.transform.position = Vector2.right * 8;
                Physics2D.SyncTransforms(); Step(2);
                Check(probe.Count == 1 && probe.Last.Target.Matches(_one) && _queries == before + 1,
                    "Auto delayed root retains identity across range exit and nearer arrival");
                Queued.Clear();
                var child = MakeProbe();
                SkillUtils.ActivateChain(new[] {
                    new MechanismData { mechanism = child, mode = mode },
                    new MechanismData { mechanism = child, mode = mode, requireRetarget = true }
                }, probe.Last);
                Check(Queued.Count == 2 && !Queued[1].Target.IsResolved, "Auto retarget deferred until execution");
                before = _queries;
                _runner.Activate(Queued[0]);
                Check(child.Last.Target.Matches(_one) && _queries == before, "Auto inherited child skips query");
                _runner.Activate(Queued[1]);
                Check(child.Last.Target.Matches(_two) && _queries == before + 1, "Auto retarget selects current nearest once");

                Reset();
                var transient = Entity("destroyed after selection", "You", Vector2.right * .5f);
                Cast();
                Check(Queued.Count == 1 && Queued[0].Target.Matches(transient), "Auto selects transient entity");
                Object.DestroyImmediate(transient.gameObject);
                Step(2);
                Check(probe.Count == 1, "Auto destroyed target aborts without replacement");

                Reset();
                var miss = MakeProbe();
                var gate = new DetectMechanism { requiredMode = mode,
                    onDetected = new[] { new MechanismData { mechanism = child } },
                    onNotFound = new[] { new MechanismData { mechanism = miss } } };
                Bind(gate, TargetMode.TowardsSelf);
                var remaining = context.Stats.Stats.Mana;
                Cast();
                Check(Queued.Count == 0 && context.Stats.Stats.Mana == remaining, "Auto Detect rejects legacy policy");
                Reset(); gate.ConfigureRelativeTargets(enemy);
                JsonUtility.FromJsonOverwrite("{\"minRange\":4000,\"maxRange\":3000}", gate);
                Cast();
                Check(Queued.Count == 0 && context.Stats.Stats.Mana == remaining, "Auto Detect rejects inverted range");
                Reset(); JsonUtility.FromJsonOverwrite("{\"minRange\":0}", gate);
                _one.targetable = _two.targetable = false;
                Cast();
                Check(Queued.Count == 1 && !Queued[0].Target.IsResolved, "Auto Detect admits normal miss");
                _one.targetable = _two.targetable = true; Queued.Clear(); Step(1);
                Check(Queued.Count == 1 && ReferenceEquals(Queued[0].Mech, miss), "Auto Detect keeps initial miss");
                Reset(); Cast(); Queued.Clear(); _one.targetable = false; Step(1);
                Check(Queued.Count == 1 && ReferenceEquals(Queued[0].Mech, miss) && Queued[0].Target.Matches(_one),
                    "Auto Detect lost target follows failure branch without replacement");
                Reset(); Cast(); Queued.Clear(); _two.transform.position = Vector2.right * .5f;
                Physics2D.SyncTransforms(); Step(1);
                Check(Queued.Count == 1 && ReferenceEquals(Queued[0].Mech, child) && Queued[0].Target.Matches(_one),
                    "Auto Detect retains selected target on success");
            }
            finally
            {
                Object.DestroyImmediate(extra);
                _one.enabled = true; _two.targetable = true;
                Reset(); context.RegisterStats(stats); _skill.ManaCost = cost;
            }
        }

        private static void TargetConsumerMatrix()
        {
            // 기존 준비 검사와 다른 위치에서 모든 모드를 실제 Resolver로 선택합니다.
            RelativeTargetTestEntity Actor(string layer, float x)
            {
                var go = Go("matrix " + layer);
                go.layer = LayerMask.NameToLayer(layer);
                go.transform.position = new Vector2(x, 0);
                go.AddComponent<CircleCollider2D>().radius = .2f;
                return go.AddComponent<RelativeTargetTestEntity>();
            }
            var caster = Actor("Foe", 20);
            var victim = Actor("You", 22);
            var owner = Actor("Foe", 19);
            caster.Owner = owner.transform;
            caster.MovementInput = Vector2.right;
            Aim(victim.transform.position);
            foreach (TargetMode mode in Enum.GetValues(typeof(TargetMode)))
            {
                var recipient = mode switch
                {
                    TargetMode.TowardsCaster or TargetMode.TowardsSelf => caster,
                    TargetMode.TowardsOwner => owner,
                    TargetMode.TowardsEntity or TargetMode.AutoDetection => victim,
                    _ => null
                };
                var policy = recipient == caster ? TargetRelationMask.Self :
                    recipient == owner ? TargetRelationMask.Ally : TargetRelationMask.Enemy;
                foreach (var mech in new NewMechanism[] { new DamageMechanism(), new StackMechanism(),
                    new ProjectileMechanism(), new AreaMechanism(), new DashMechanism(),
                    new TeleportMechanism(), new SummonMechanism() })
                {
                    JsonUtility.FromJsonOverwrite("{\"maxRange\":2000}", mech);
                    mech.ConfigureRelativeTargets(policy);
                    var label = mode + " / " + mech.GetType().Name;
                    var request = new SkillCommand(caster.transform, mode, default, mech, default,
                        worldPoint: mode == TargetMode.TowardsCoordinate ? (Vector2?)victim.transform.position : null);
                    var expected = (Vector2)(recipient ? recipient : victim).transform.position;
                    Check(_runner.TryPrepareRoot(request, out var cmd, out _) &&
                        (recipient ? cmd.Target.Matches(recipient) : cmd.Target.Kind == TargetKind.Position) &&
                        cmd.Target.TryGetPosition(out var point) && Vector2.Distance(point, expected) < .001f, label + " selection");
                    if (mech is DamageMechanism or StackMechanism)
                    {
                        var receiver = recipient ? recipient : victim;
                        var before = receiver.HitCount + receiver.StackCount;
                        _runner.Activate(cmd);
                        Check(receiver.HitCount + receiver.StackCount == before + (recipient ? 1 : 0),
                            label + " entity delivery");
                        continue;
                    }
                    // 프리팹을 만들지 않고 각 소비자가 받는 최종 공간 입력을 검사합니다.
                    mech.ConfigureDestination(new DestinationSettings { mode = DestinationMode.BasePosition,
                        position = new BasePositionData { anchor = BasePositionAnchor.InputTargetPosition } });
                    var ctx = new CastContext(mech, caster.transform, cmd.Target, default, mode);
                    var ok = SpatialExecution.TryPrepare(ctx, out var spatial, out var failure);
                    Check(mech is SummonMechanism && recipient == caster
                        ? !ok && failure == SpatialFailure.SpatialDirectionUndefined
                        : ok && spatial.Destination.HasValue && Vector2.Distance(spatial.Destination.Value, expected) < .001f,
                        label + " spatial contract");
                }
            }
        }

        private static Probe MakeProbe()
        {
            var probe = new Probe(); JsonUtility.FromJsonOverwrite("{\"minRange\":250,\"maxRange\":3000,\"delayTicks\":2}", probe);
            probe.ConfigureRelativeTargets(TargetRelationMask.Enemy);
            probe.ConfigureDestination(new DestinationSettings { mode = DestinationMode.BasePosition,
                position = new BasePositionData { anchor = BasePositionAnchor.InputTargetPosition } }); return probe;
        }
        private static void Bind(INewMechanism mechanism, TargetMode mode)
        {
            _skill.mechanismData = new MechanismData { mechanism = mechanism, mode = mode };
            // 두 Mode를 의도적으로 다르게 설정하여 모든 경로가 옛 슬롯 값을 무시하는지 확인합니다.
            _bindings[SkillSlot.Attack] = new SkillBinding { skillData = _skill,
                mode = mode == TargetMode.TowardsEntity ? TargetMode.TowardsCursor : TargetMode.TowardsEntity, slot = SkillSlot.Attack };
        }
        private static void RootModeSource()
        {
            Reset(); var probe = MakeProbe(); Bind(probe, TargetMode.TowardsEntity);
            var target = new ExplicitAttackTarget(_caster, _one, TargetRelationMask.Enemy);
            _attacker.EnqueueCast(SkillSlot.Attack, target); _attacker.Tick(GameTime.Ticker.TickCount, 0);
            Check(Queued.Count == 1 && Queued[0].Target.Matches(_one), "explicit AI accepts SkillData Entity despite legacy Cursor slot");
            Reset(); Bind(probe, TargetMode.TowardsCursor);
            _attacker.EnqueueCast(SkillSlot.Attack, target); _attacker.Tick(GameTime.Ticker.TickCount, 0);
            Check(Queued.Count == 0, "explicit AI rejects SkillData Cursor despite legacy Entity slot");
            Reset();
            var switcher = new SwitchMechanism { cases = Array.Empty<SwitchCase>() };
            JsonUtility.FromJsonOverwrite("{\"maxRange\":3000}", switcher);
            switcher.ConfigureRelativeTargets(TargetRelationMask.None);
            Bind(switcher, TargetMode.TowardsCursor); Aim(new Vector2(1, 1)); Input();
            Check(Queued.Count == 1 && Queued[0].TargetMode == TargetMode.TowardsCursor && Queued[0].Target.Kind == TargetKind.Position,
                "Switch root also uses SkillData Mode on empty ground");
            Reset();
        }
        private static void Input() { _attacker.EnqueueCast(SkillSlot.Attack); _attacker.Tick(GameTime.Ticker.TickCount, 0); }
        private static void Reset()
        {
            _collector.CeaseCommand(); Step(1); Queued.Clear(); _caster.transform.position = Vector2.zero;
            _one.gameObject.SetActive(true); _one.targetable = true; _one.gameObject.layer = LayerMask.NameToLayer("You");
            _one.transform.position = Vector2.right; _two.transform.position = Vector2.right * 2;
        }
        private static void Aim(Vector2 position)
        {
            var current = (Vector2)_camera.ScreenToWorldPoint(UnityEngine.Input.mousePosition);
            _camera.transform.position += (Vector3)(position - current); Physics2D.SyncTransforms();
        }
        private static TemporaryAITarget Entity(string name, string layer, Vector2 position)
        {
            var go = Go(name); go.layer = LayerMask.NameToLayer(layer); go.transform.position = position;
            go.AddComponent<CircleCollider2D>().radius = .2f; return go.AddComponent<TemporaryAITarget>();
        }
        private static GameObject Go(string name) { var go = new GameObject(name); Owned.Add(go); return go; }
        private static void Step(int count) { for (var i = 0; i < count; i++) GameTime.Ticker.Step(); }
        private static void Invoke(object target, string method) => target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
        private static void SetTime(Ticker ticker, DelayScheduler scheduler)
        {
            typeof(GameTime).GetProperty("Ticker").SetValue(null, ticker);
            typeof(GameTime).GetProperty("DelayScheduler").SetValue(null, scheduler);
        }
        private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); Results.Add("PASS " + message); }
        private static void ObserveLog(string message, string stack, LogType type)
        {
            if (message.Contains("stage=TargetQuery")) _queries++;
            if (type is LogType.Error or LogType.Exception or LogType.Assert) Errors.Add(message);
        }
    }
}
