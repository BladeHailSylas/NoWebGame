using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NoWebGame.Combat.Runtime;
using NoWebGame.Combat.Stats;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Systems.Time;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using GameTime = NoWebGame.Systems.Time.Time;

namespace ExitLab
{
    // 내부 시계 상태는 검증 사본에서만 읽습니다. 게임 코드에 검사 전용 접근자를 추가하지 않습니다.
    [InitializeOnLoad]
    public static class DamageBoundaryChecks
    {
        private const string Key = "ExitLab.DamageBoundary";
        private static readonly List<string> Results = new();

        static DamageBoundaryChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                SessionState.EraseBool(Key);
                int exitCode = 0;
                try
                {
                    CheckDamage();
                    CheckClock();
                    Debug.Log($"DamageBoundaryChecks PASS {Results.Count}");
                }
                catch (Exception error)
                {
                    Results.Add("FAIL " + error);
                    Debug.LogException(error);
                    exitCode = 1;
                }
                // 배치 모드에서는 Exit가 즉시 프로세스를 종료할 수 있으므로 먼저 기록합니다.
                try
                {
                    File.WriteAllLines(Path.Combine(File.ReadAllText("g1-output-path.txt").Trim(), "boundary.txt"), Results);
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    exitCode = 1;
                }
                EditorApplication.Exit(exitCode);
            };
        }

        public static void RunApplication()
        {
            if (!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))
                throw new InvalidOperationException("Validation copy only");
            var e = new V1CheckEvidence("Damage.Batch");
            try
            {
                DamageBatchChecks.VerifyApplication((passed, label) => e.Check(passed, label));
                e.completed = true;
            }
            catch (Exception error) { e.Fail(error); }
            finally { e.Finish(); }
            e.RequireDomainSuccess();
        }

        public static void RunStress()
        {
            if (!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))
                throw new InvalidOperationException("Validation copy only");
            var rows=new System.Collections.Generic.List<string>{"trace,round,step_ms,thread_counter_delta,mono_used_delta,hp_sum"};
            if(NoWebGame.Diagnostics.Runtime.GameplayTrace.TraceRecorder.Current!=null)
                throw new InvalidOperationException("Recorder already active");
            var off=DamageBatchChecks.Stress("off",rows);
            var e=new V1CheckEvidence("Damage.Stress");
            try
            {
                e.Check(NoWebGame.Diagnostics.Runtime.GameplayTrace.TraceRecorder.Current!=null,"trace started");
                var on=DamageBatchChecks.Stress("on",rows);
                e.Check(off==on && on==32*9808,"32 targets x 64 hits x 3 ticks, drained and identical");
                e.completed=true;
            }
            catch(Exception error){e.Fail(error);}
            finally
            {
                File.WriteAllLines(Path.Combine(File.ReadAllText("g1-output-path.txt").Trim(),"stress.csv"),rows);
                e.Finish();
            }
            e.RequireDomainSuccess();
        }

        public static void RunGain()
        {
            if (!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))
                throw new InvalidOperationException("Validation copy only");
            GainStageChecks.Run();
        }

        public static void RunCalculation() => DamageBatchChecks.Run();

        public static void RunPlayMode()
        {
            if (!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))
                throw new InvalidOperationException("Validation copy only");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            Results.Add("PASS " + message);
        }

        private static object Read(object instance, string name) =>
            instance.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);

        private static void CheckDamage()
        {
            var clock = new Ticker();
            var s = new StatsContainer(new BaseStatsContainer(100, 0, 100, 0, 100, 8000, 100), clock);
            void Hit(DamageData data)
            {
                s.ReduceStat(ReduceType.Health, data);
                clock.Step();
            }
            typeof(StatsContainer).GetProperty("SpecialShield").SetValue(s, 1);
            typeof(StatsContainer).GetProperty("Shield").SetValue(s, 1);
            var half = new DamageData(DamageType.Fixed, 1, 50);
            Hit(half);
            Check(s.SpecialShield == 0 && s.Shield == 1 && s.Health == 100, "Fixed rounds before special shield");
            Hit(half);
            Check(s.Shield == 0 && s.Health == 100, "normal shield follows special shield");
            Hit(new DamageData(DamageType.Normal, 100, 100, 0.5, 1.5));
            Check(s.Health == 0 && s.IsDead, "armor, penetration and amplitude precede next-tick death");
            s.ResetToBase();
            Hit(new DamageData(DamageType.Normal, 1, 100));
            Check(s.Health == 100, "Normal still truncates 0.5");
            Hit(new DamageData(DamageType.Fixed, 1, 0));
            Check(s.Health == 100, "zero value skipped");
            Hit(new DamageData(DamageType.Normal, 100, 100, 0, double.NaN));
            Hit(new DamageData(DamageType.Fixed, int.MaxValue, 200));
            Check(s.Health == 100 && !s.IsDead, "invalid and out-of-range damage rejected");
        }

        private static void CheckClock()
        {
            var go = new GameObject("Damage boundary clock");
            try
            {
                var runner = go.AddComponent<TickerRunner>();
                var clock = GameTime.Ticker;
                var batch = Read(clock, "DamageBatches");
                var context = new Context(null, go, go.transform, null, null, null, null);
                context.RegisterScheduler(GameTime.DelayScheduler);
                Check(ReferenceEquals(batch, Read(context, "DamageBatches")), "Context shares session boundary");
                int calls = 0;
                bool scheduled = false;
                clock.Schedule(1, t => scheduled = (long)Read(batch, "LastStartedTick") == t);
                clock.OnTick += t =>
                {
                    if ((long)Read(batch, "LastStartedTick") != t) throw new Exception("late boundary");
                    calls++;
                };
                runner.enabled = false;
                runner.enabled = true;
                Check(clock == GameTime.Ticker && clock.TickCount == 0 && !(bool)Read(batch, "IsReleased"),
                    "pause and resume preserve session without stepping");
                runner.enabled = false;
                clock.Step();
                Check(scheduled && calls == 1, "boundary precedes Schedule and OnTick");
                clock.Schedule(1, t => clock.Step());
                clock.Step();
                Check(calls == 2 && clock.TickCount == 2, "nested Step returns without advancing or throwing");
                for (int i = 0; i < 65538; i++) clock.Step();
                Check(calls == 65540 && clock.TickCount == 65540, "clock recovers and crosses 65535");
                UnityEngine.Object.DestroyImmediate(go);
                Check(GameTime.Ticker == null && (bool)Read(batch, "IsReleased"), "runner destruction releases boundary");
                bool closed = false;
                try { clock.Step(); } catch (ObjectDisposedException) { closed = true; }
                Check(closed && clock.TickCount == 65540, "released clock cannot advance");
                var next = new Ticker();
                next.Step();
                Check(!ReferenceEquals(batch, Read(next, "DamageBatches")) && next.TickCount == 1, "manual clock has independent boundary");
            }
            finally { if (go) UnityEngine.Object.DestroyImmediate(go); }
        }
    }
}
