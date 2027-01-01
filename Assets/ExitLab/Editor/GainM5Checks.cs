using System;
using System.IO;
using NoWebGame.Combat.Stats;
using NoWebGame.Entities.Player;
using NoWebGame.Entities.Enemy;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Systems.Time;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using GameTime = NoWebGame.Systems.Time.Time;
using U = UnityEngine.Object;

namespace ExitLab
{
    public static partial class V02IntegrationChecks
    {
        [MenuItem("ExitLab/Gain/M5/Run 22 minutes")]
        static void M5Full() => M5Run.Start(false);
        [MenuItem("ExitLab/Gain/M5/Quick check")]
        static void M5Quick() => M5Run.Start(true);
        [MenuItem("ExitLab/Gain/M5/Stop")]
        static void M5Stop() => M5Run.Stop();

        // 실제 Ticker를 관찰한다. Step, 강제 GC, 일시정지 또는 Play 종료는 수행하지 않는다.
        sealed class M5Run
        {
            static M5Run active;
            readonly PlayerEntity player;
            readonly StatsContainer stats;
            readonly Ticker clock;
            readonly bool quick;
            readonly string path;
            readonly double start;
            double lastTick, next, blockStart, idleSince, frameSum, peak;
            int frames, block, actions;
            long sent;
            bool pending, baseline;
            static double Now => UnityEngine.Time.realtimeSinceStartupAsDouble;

            static void Require(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException(message);
            }

            public static void Start(bool quick)
            {
                Require(active == null, "M5 already running");
                Require(Application.isPlaying && !Application.isBatchMode && !EditorApplication.isPaused &&
                    File.Exists("TargetMaskMigrationTestCopy.marker") &&
                    SceneManager.GetActiveScene().name.StartsWith("StatsPlayerCheck", StringComparison.Ordinal),
                    "Use an isolated StatsPlayerCheck scene in Play Mode");
                var actor = U.FindFirstObjectByType<PlayerEntity>();
                Require(actor && GameTime.Ticker != null, "Player and clock required");
                var run = new M5Run(actor, quick);
                active = run;
                run.clock.OnTick += run.Tick;
                EditorApplication.update += run.Watch;
                EditorApplication.playModeStateChanged += run.PlayChanged;
                AssemblyReloadEvents.beforeAssemblyReload += Stop;
                Application.logMessageReceived += run.Log;
                Debug.Log("[M5] Started " + run.path);
            }

            M5Run(PlayerEntity actor, bool smoke)
            {
                player = actor;
                clock = GameTime.Ticker;
                stats = ((StatsBridge)Get(actor, "_statsBridge")).Stats;
                quick = smoke;
                CheckScene();
                CheckState(0);
                var dir = Path.GetFullPath("M5Results");
                Directory.CreateDirectory(dir);
                path = Path.Combine(dir, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff") +
                    (quick ? "-quick.csv" : "-full.csv"));
                File.WriteAllText(path, "phase,seconds,block,actions,tick,frame,hp,shield,ss,pending,players,runners,monoUsedBytes,monoHeapBytes,meanFrameMs,maxFrameMs\n");
                start = lastTick = Now;
                next = start + (quick ? 2 : 120);
            }

            static int CountActive<T>() where T : Behaviour
            {
                int count = 0;
                foreach (var item in U.FindObjectsByType<T>(FindObjectsSortMode.None))
                    if (item.isActiveAndEnabled) count++;
                return count;
            }

            (int players, int runners) CheckScene()
            {
                int players = CountActive<PlayerEntity>();
                int runners = CountActive<TickerRunner>();
                Require(player && player.isActiveAndEnabled && GameTime.Ticker == clock &&
                    players == 1 && runners == 1 &&
                    CountActive<EnemyEntity>() == 0, "Expected one Player, one runner and no active enemies");
                return (players, runners);
            }

            // 0 원상태 → 1 피해 → 2 회복 → 3 보호막 → 0 보호막 소진
            void CheckState(int phase)
            {
                int hp = phase == 1 ? 80 : 100;
                int shield = phase == 3 ? 20 : 0;
                Require(stats.MaxHealth == 100 && stats.Health == hp && stats.Shield == shield &&
                    stats.SpecialShield == 0 && !stats.IsDead && GainRegression.Waiting(clock) == 0,
                    "Unexpected HP, shield, life or Gain queue");
            }

            void Tick(long tick)
            {
                if (active != this) return;
                try
                {
                    lastTick = Now;
                    Require(player && player.isActiveAndEnabled && GameTime.Ticker == clock, "Player or clock changed");
                    if (pending)
                    {
                        Require(tick == sent + 1, "Skipped tick");
                        CheckState((actions + 1) % 4);
                        pending = false;
                        if (++actions % 40 == 0)
                        {
                            idleSince = lastTick;
                            frames = 0;
                            frameSum = peak = 0;
                        }
                    }
                    else CheckState(actions % 4);

                    if (!baseline)
                    {
                        if (lastTick < next) return;
                        Sample("baseline");
                        baseline = true;
                        blockStart = next = lastTick;
                    }
                    if (actions == (block + 1) * 40)
                    {
                        if (lastTick - idleSince < (quick ? 2 : 30) ||
                            (!quick && lastTick - blockStart < 300)) return;
                        block++;
                        Sample("rest");
                        if (block == 4) { Finish("PASS", "Functional checks only"); return; }
                        blockStart = next = lastTick;
                    }
                    // 각 5분 구간의 마지막 40초에 10세트를 시작한다.
                    if (lastTick < next + (actions % 40 == 0 && !quick ? 260 : 0)) return;
                    int phase = actions % 4;
                    if (phase == 1) Require(player.GainHealth(player,20).Queued, "Health rejected");
                    else if (phase == 2) Require(player.GainShield(player,20).Queued, "Shield rejected");
                    else player.TakeDamage(new DamageData(DamageType.Fixed,20,100,attacker:player.transform));
                    Require(stats.Health == (phase == 1 ? 80 : 100) && stats.Shield == (phase == 3 ? 20 : 0)
                        && stats.SpecialShield == 0 && GainRegression.Waiting(clock) == (phase == 1 || phase == 2 ? 1 : 0),
                        "Immediate mutation or queue mismatch");
                    sent = tick;
                    pending = true;
                    next = lastTick + (quick ? 0 : .2);
                }
                catch (Exception ex) { Finish("FAIL", ex.Message); }
            }

            int previousFrame = -1;
            void Watch()
            {
                if (EditorApplication.isPaused || Now - lastTick > 10 || !Application.isPlaying)
                {
                    Finish("INCOMPLETE", "Paused, stopped or stalled");
                    return;
                }
                if (previousFrame == UnityEngine.Time.frameCount) return;
                previousFrame = UnityEngine.Time.frameCount;
                double ms = UnityEngine.Time.unscaledDeltaTime * 1000.0;
                frameSum += ms;
                peak = Math.Max(peak, ms);
                frames++;
            }

            void Sample(string phase)
            {
                // 객체 열거와 CSV 포맷용 할당이 이번 표본에 포함되지 않도록 먼저 읽는다.
                long used = Profiler.GetMonoUsedSizeLong();
                long heap = Profiler.GetMonoHeapSizeLong();
                var counts = CheckScene();
                var line = FormattableString.Invariant($"{phase},{Now-start:F2},{block},{actions},{clock.TickCount},{UnityEngine.Time.frameCount},{stats.Health},{stats.Shield},{stats.SpecialShield},{GainRegression.Waiting(clock)},{counts.players},{counts.runners},{used},{heap},{frameSum/Math.Max(1,frames):F3},{peak:F3}");
                File.AppendAllText(path, line + "\n");
                Debug.Log("[M5] " + line);
            }

            void Log(string message, string stack, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                    Finish("FAIL", message);
            }
            void PlayChanged(PlayModeStateChange state)
            {
                if (state == PlayModeStateChange.ExitingPlayMode) Stop();
            }
            public static void Stop() => active?.Finish("INCOMPLETE", "Stopped or reloaded");

            void Finish(string result, string detail)
            {
                if (active != this) return;
                active = null;
                clock.OnTick -= Tick;
                EditorApplication.update -= Watch;
                EditorApplication.playModeStateChanged -= PlayChanged;
                AssemblyReloadEvents.beforeAssemblyReload -= Stop;
                Application.logMessageReceived -= Log;
                var message = $"[M5] {result} actions={actions} sentTick={sent} tick={clock.TickCount} {detail} {path}";
                File.WriteAllText(Path.ChangeExtension(path, "txt"), message);
                Debug.Log(message);
            }
        }
    }
}
