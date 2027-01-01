#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NoWebGame.Combat.Stats;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using UnityEngine;

namespace ExitLab
{
    // 런타임과 같은 어셈블리에서 internal 계산 단위를 검사합니다. 플레이어 빌드에서는 제외됩니다.
    public static class DamageBatchChecks
    {
        private static DamageData C(int percent) => new(DamageType.CurrentPercent, 100, percent);
        private static DamageData L(int percent) => new(DamageType.LostPercent, 100, percent);
        private static DamageData F(int amount) => new(DamageType.Fixed, amount, 100);
        private static DamageData N(int amount) => new(DamageType.Normal, amount, 100);

        private static StatsContainer Target(int health = 100, int shield = 0, int special = 0, int armor = 0)
        {
            var target = new StatsContainer(new BaseStatsContainer(health, 0, 100, 0, 100, armor, 100));
            // 현재 부여 API가 없는 보호막은 검사 초기값만 지정합니다.
            typeof(StatsContainer).GetProperty("Shield").SetValue(target, shield);
            typeof(StatsContainer).GetProperty("SpecialShield").SetValue(target, special);
            return target;
        }

        // 같은 입력을 기록기 시작 전과 후에 실행해 결정성과 대기열 정리를 함께 확인한다.
        public static int Stress(string mode, List<string> samples)
        {
            var clock=new NoWebGame.Systems.Time.Ticker();
            var targets=Enumerable.Range(0,32).Select(_=>new StatsContainer(
                new BaseStatsContainer(10000,0,10,0,100,0,100),clock)).ToArray();
            var watch=new System.Diagnostics.Stopwatch();
            for(int n=1;n<=3;n++)
            {
                // 일부 Unity Mono 환경에서 스레드 할당 카운터는 0만 반환한다. 힙 순변화는 별도 열이다.
                long heap=UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                long start=GC.GetAllocatedBytesForCurrentThread();
                for(int hit=0;hit<64;hit++)
                    foreach(var target in targets) target.ReduceStat(ReduceType.Health,F(1));
                if(targets.Any(t=>t.Health!=10000-64*(n-1)))throw new Exception("Early damage");
                watch.Restart(); clock.Step(); watch.Stop();
                long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
                if(targets.Any(t=>t.Health!=10000-64*n))throw new Exception("Wrong damage");
                var processor=clock.DamageBatches;
                foreach(var field in new[]{"_collecting","_resolving","_targets"})
                {
                    var collection=(System.Collections.ICollection)processor.GetType().GetField(field,
                        System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(processor);
                    if(collection.Count!=0)throw new Exception("Not drained: "+field);
                }
                samples.Add($"{mode},{n},{watch.Elapsed.TotalMilliseconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)},{bytes},{UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong()-heap},{targets.Sum(t=>t.Health)}");
            }
            clock.Step();
            return targets.Sum(t=>t.Health);
        }

        public static void VerifyApplication(Action<bool, string> check)
        {
            var clock = new NoWebGame.Systems.Time.Ticker();
            var objects = new List<GameObject>();
            StatsBridge Actor(string name)
            {
                var go = new GameObject(name);
                objects.Add(go);
                var owner = go.AddComponent<TemporaryAITarget>();
                var context = new NoWebGame.Combat.Runtime.Context(owner, go, go.transform, null, null, null, null);
                context.RegisterScheduler(null, clock);
                var receiver = new StatsBridge(context, new BaseStatsContainer(100, 0, 10, 0, 100, 0, 100));
                context.RegisterStats(receiver);
                return receiver;
            }
            try
            {
                var a = Actor("First");
                var b = Actor("Second");
                var c = Actor("Callback target");
                var first = objects[0].GetComponent<TemporaryAITarget>();
                var second = objects[1].GetComponent<TemporaryAITarget>();
                int deaths = 0;
                bool peersDead = false, beforeSchedule = false;
                a.Stats.Died += () =>
                {
                    deaths++;
                    peersDead = b.IsDead && !first.targetable && !second.targetable;
                    c.TakeDamage(F(9));
                    clock.Step();
                };
                b.Stats.Died += () => deaths++;
                clock.Schedule(1, tick => beforeSchedule = deaths == 2 && c.Stats.Health == 100);
                a.TakeDamage(L(50));
                a.TakeDamage(new DamageData(DamageType.Fixed, 150, 100, attacker:second.transform));
                a.TakeDamage(N(100));
                b.Stats.ReduceStat(ReduceType.Health, new DamageData(DamageType.Fixed, 100, 100, attacker:first.transform));
                check(a.Stats.Health == 100 && b.Stats.Health == 100 && deaths == 0, "receipt does not apply damage");
                clock.Step();
                check(clock.TickCount == 1 && beforeSchedule && peersDead && a.IsDead && b.IsDead,
                    "both deaths and exclusions precede callbacks and Schedule");
                clock.Step();
                check(c.Stats.Health == 91 && deaths == 2, "callback hits next tick exactly once");
                c.TakeDamage(F(50));
                c.ResetStats();
                c.TakeDamage(L(20));
                c.TakeDamage(F(40));
                clock.Step();
                check(c.Stats.Health == 52, "Reset drops old damage but keeps new life in same tick");
                c.TakeDamage(new DamageData(DamageType.Fixed, int.MaxValue, 200));
                c.TakeDamage(F(1));
                clock.Step();
                check(c.Stats.Health == 51, "invalid individual hit isolated");
                c.TakeDamage(F(int.MaxValue));
                c.TakeDamage(F(int.MaxValue));
                clock.Step();
                check(c.IsDead && c.Stats.Health == 0, "64-bit batch commits without wrapping");
                a.ResetStats();
                a.TakeDamage(F(1));
                clock.DamageBatches.Release();
                check(a.Stats.Health == 100 && first.targetable, "release drops pending work and revival restores selection");
            }
            finally { foreach (var go in objects) UnityEngine.Object.DestroyImmediate(go); }
        }

        public static void Run()
        {
            if (!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))
                throw new InvalidOperationException("Validation copy only");
            string dir = File.ReadAllText("g1-output-path.txt").Trim();
            var lines = new List<string>();
            var rows = new List<string> { "case,received,order,type,hpBefore,damage,special,shield,hpLost,excess,hpAfter,valid" };
            void Check(bool ok, string label)
            {
                if (!ok) throw new Exception(label);
                lines.Add("PASS " + label);
            }

            DamageBatchProcessor.Result Sample(string name, StatsContainer target, params DamageData[] inputs)
            {
                var p = new DamageBatchProcessor();
                int hp = target.Health, shield = target.Shield, special = target.SpecialShield, callbacks = 0;
                void Count() => callbacks++;
                target.Died += Count;
                target.Revived += Count;
                foreach (var input in inputs)
                    if (!p.TryEnqueue(target, input)) throw new Exception(name + " rejected");
                var r = p.BeginTick(1).Single();
                target.Died -= Count;
                target.Revived -= Count;
                Check(target.Health == hp && target.Shield == shield && target.SpecialShield == special &&
                    !target.IsDead && callbacks == 0, name + " real state and callbacks unchanged");
                Check(r.Hits.Count == inputs.Length && r.Hits.Sum(x => (long)x.Hit.Amount) == r.Total &&
                    r.Total == r.SpecialAbsorbed + r.ShieldAbsorbed + r.HealthLost + r.Hits.Sum(x => (long)x.Excess) &&
                    r.Hits.All(x => x.Excess >= 0 && x.After.Health >= 0), name + " conservation");
                foreach (var h in r.Hits)
                    rows.Add($"{name},{h.Source.Sequence},{h.CalculationOrder},{h.Source.Data.Type},{h.Before.Health},{h.Hit.Amount},{h.SpecialAbsorbed},{h.ShieldAbsorbed},{h.HealthLost},{h.Excess},{h.After.Health},{h.Valid}");
                return r;
            }

            try
            {
                var r = Sample("C50x2", Target(), C(50), C(50));
                Check(r.Total == 75 && r.After.Health == 25 && r.Hits[1].Before.Health == 50, "current HP 100 -> 50 -> 25");
                r = Sample("LF", Target(), L(20), F(40));
                Check(r.After.Health == 52 && r.Hits[0].Source.Sequence == 2 && r.Hits[1].Hit.Amount == 8, "Fixed before Lost");
                Check(Sample("FL", Target(), F(40), L(20)).After.Health == 52, "reverse input same result");
                r = Sample("shieldLF", Target(shield:100), L(20), F(40));
                Check(r.After.Health == 100 && r.After.Shield == 60 && r.Hits[1].Hit.Amount == 0, "absorbed damage is not lost HP");
                var half = new DamageData(DamageType.Fixed, 1, 50);
                Check(Sample("half", Target(), half, half).After.Health == 98, "round Fixed individually");
                r = Sample("shieldHalf", Target(shield:1), half, half);
                Check(r.After.Shield == 0 && r.After.Health == 99, "round before absorption");
                r = Sample("lethal", Target(), F(150), N(100), L(50));
                Check(r.Lethal && r.Total == 300 && r.HealthLost == 100 && r.Excess == 200 &&
                    r.Hits.Select(h => h.Hit.Amount).SequenceEqual(new[] {150,100,50}), "lethal 300 / 100 / 200");
                r = Sample("lethalC", Target(), C(100), C(50), L(20));
                Check(r.Hits.All(h => h.Valid) && r.Hits.Select(h => h.Hit.Amount).SequenceEqual(new[] {100,0,20}) &&
                    r.Total == 120 && r.Excess == 20, "zero Current still recorded after lethal hit");
                Check(Sample("C5030", Target(5), C(50), C(30)).After.Health == 2, "current arrival order A");
                Check(Sample("C3050", Target(5), C(30), C(50)).After.Health == 1, "current arrival order B");
                var max = new DamageData(DamageType.MaxPercent, 100, 10);
                r = Sample("mixed", Target(), L(20), max, F(10), N(10), C(50));
                Check(r.After.Health == 4 && r.Hits.Select(h => h.Source.Sequence).SequenceEqual(new long[] {5,3,4,2,1}),
                    "all groups preserve direct order");
                r = Sample("layers", Target(50,15,10), N(40), F(60));
                Check(r.Hits[0].SpecialAbsorbed == 10 && r.Hits[0].ShieldAbsorbed == 15 &&
                    r.Hits[0].HealthLost == 15 && r.Excess == 25, "both shields before HP");
                r = Sample("lostChain", Target(), L(50), F(40), L(50));
                Check(r.Hits.Select(h => h.Hit.Amount).SequenceEqual(new[] {40,20,30}) &&
                    r.After.Health == 10, "each Lost reads updated HP");
                var reduced = Target(armor:8000);
                reduced.DamageReduction.Add(100);
                r = Sample("defense", reduced, N(100), new DamageData(DamageType.Normal, 100, 100, 1, 2), F(10));
                Check(r.Hits.Select(h => h.Hit.Amount).SequenceEqual(new[] {7,30,10}),
                    "armor, penetration, DR floor, amplification and Fixed bypass");
                r = Sample("wide", Target(), F(int.MaxValue), F(int.MaxValue));
                Check(r.Total == 4294967294L && r.Excess == 4294967194L, "64-bit sum");
                r = Sample("invalid", Target(), new DamageData(DamageType.Fixed, int.MaxValue, 200),
                    new DamageData(DamageType.Normal, 1, 100, 0, double.NaN), F(7));
                Check(!r.Hits[0].Valid && !r.Hits[1].Valid && r.Hits[2].Valid && r.Total == 7, "invalid hits isolated");

                // 5!개 입력 모두에서 같은 그룹의 두 타격만 입력 순서를 따릅니다.
                var permutation = new[] { max, L(20), F(10), N(10), C(50) };
                int count = 0;
                void Permute(int index)
                {
                    if (index == permutation.Length)
                    {
                        var processor = new DamageBatchProcessor();
                        var target = Target();
                        foreach (var input in permutation) processor.TryEnqueue(target, input);
                        var result = processor.BeginTick(1).Single();
                        if (result.After.Health != 4 || result.Hits[0].Source.Data.Type != DamageType.CurrentPercent ||
                            result.Hits[1].Source.Sequence >= result.Hits[2].Source.Sequence ||
                            result.Hits[3].Source.Data.Type != DamageType.MaxPercent ||
                            result.Hits[4].Source.Data.Type != DamageType.LostPercent)
                            throw new Exception("order mismatch " + count);
                        count++;
                        return;
                    }
                    for (int i = index; i < permutation.Length; i++)
                    {
                        (permutation[index], permutation[i]) = (permutation[i], permutation[index]);
                        Permute(index + 1);
                        (permutation[index], permutation[i]) = (permutation[i], permutation[index]);
                    }
                }
                Permute(0);
                Check(count == 120, "120 permutations");

                var batches = new DamageBatchProcessor();
                var a = Target(armor:8000);
                var b = Target();
                batches.BeginTick(300);
                batches.TryEnqueue(a, N(100));
                batches.TryEnqueue(b, F(17));
                a.DamageReduction.Add(50);
                batches.TryEnqueue(a, N(100));
                a.DamageReduction.Clear();
                var results = batches.BeginTick(301);
                Check(results.Count == 2 && results[0].Target == a && results[1].Target == b &&
                    results[0].Hits[1].Source.Sequence == 3 && results[1].Total == 17, "interleaved targets");
                Check(results[0].Total == 75 && results[0].ReceivedTick == 300 && results[0].CalculationTick == 301,
                    "defense captured per request");
                Check(batches.BeginTick(302).Count == 0, "no replay");
                batches.TryEnqueue(b, C(50));
                // 다른 효과로 계산 직전 HP가 바뀐 상황만 모사합니다.
                typeof(StatsContainer).GetProperty("Health").SetValue(b, 80);
                var late = batches.BeginTick(303).Single();
                Check(late.Before.Health == 80 && late.After.Health == 40 && b.Health == 80,
                    "initial HP read at calculation, real HP unchanged by batch");
                // F(0)은 Attack=0, Value=100으로 유효한 0 피해입니다. 비양수 Value와 구분합니다.
                Check(!batches.TryEnqueue(a, new DamageData(DamageType.Fixed, 100, 0)) &&
                    !batches.TryEnqueue(a, new DamageData((DamageType)99, 100, 100)),
                    "nonpositive Value and unknown type rejected");
                Check(batches.TryEnqueue(a, F(0)) && batches.BeginTick(304).Single().Hits.Single().Valid,
                    "zero attack with positive Value is valid");
                Check(batches.TryEnqueue(a, F(1)), "next tick accepts input");
                batches.Release();
                Check(!batches.TryEnqueue(a, F(1)), "released session rejects requests");
                Debug.Log("DamageBatchChecks PASS " + lines.Count);
            }
            catch (Exception e) { lines.Add("FAIL " + e); throw; }
            finally
            {
                File.WriteAllLines(Path.Combine(dir, "batch.txt"), lines);
                File.WriteAllLines(Path.Combine(dir, "contributions.csv"), rows);
            }
        }
    }
}
#endif
