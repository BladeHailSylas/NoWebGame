#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using NoWebGame.Combat.Interaction;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Stats;
using NoWebGame.Entities.Core;
using NoWebGame.Entities.Relations;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Systems.Time;
using UnityEngine;

namespace ExitLab
{
    // Play Mode에서 런타임 내부 결과까지 확인한다. 정식 Gain Trace는 4단계 범위다.
    public static class GainReceiverChecks
    {
        public static void Verify(Ticker clock, Entity target, Entity ally, Entity player, Entity summon,
            Entity unsupported, StackManager stacks, StatsBridge bridge, Action<bool,string> check)
        {
            var q = clock.Gains;
            var results = new List<GainResult>();
            q.Observed += results.Add;
            try
            {
                var hp = (IVulnerable)target;
                var mp = (IResourceHolder)target;
                var stats = bridge.Stats;
                var defs = GainPermissions.Defaults();
                string[] names = { GainPermissions.Health, GainPermissions.Mana, GainPermissions.Ally };
                check(defs.Length == 3 && names.All(n => defs.Count(d => d.name == n) == 1), "three permission assets");
                var keys = names.Select(n => new StackKey(defs.Single(k => k.name == n))).ToArray();
                void Set(int mask)
                {
                    for(int i=0;i<keys.Length;i++)
                    {
                        bool wanted = (mask & (1 << i)) != 0;
                        if (stacks.Storage.Has(keys[i]) == wanted) continue;
                        if (wanted) stacks.ApplyStack(keys[i],1,clock.TickCount);
                        else stacks.ConsumeVariable(keys[i],1,clock.TickCount);
                    }
                }
                // TickerRunner는 정지 상태다. 수동 첫 Step 전의 공개 여부를 독립 확인한다.
                check(clock.TickCount == 0 && keys.All(k => stacks.Storage.Has(k)), "enemy keys visible before Tick 1");
                check(!stacks.Storage.HasNameOf("AllowEnemyDamage"), "ordinary initialization still deferred");
                foreach (var actor in new[]{player,summon})
                {
                    check(((IVulnerable)actor).GainHealth(actor,1).Queued, actor.name+" initial health");
                    check(((IResourceHolder)actor).GainMana(actor,1).Queued, actor.name+" initial mana");
                    check(((IVulnerable)actor).GainShield(actor==player?summon:player,1,TargetRelationMask.Ally).Queued,
                        actor.name+" allied shield");
                }
                check(((IVulnerable)unsupported).GainHealth(target,1).Reason==GainReason.Unsupported &&
                    !(unsupported is IResourceHolder), "unsupported receiver");
                clock.Step();
                check(stacks.Storage.HasNameOf("AllowEnemyDamage") && results.Count==6 && results.All(x=>x.Success),
                    "initial gains resolved and ordinary key published");
                check(hp.GainHealth(player,1).Reason==GainReason.RelationDenied,"enemy excluded by default");
                check(hp.GainHealth(player,1,TargetRelationMask.Enemy).Queued,"explicit enemy");
                check(hp.GainShield(null,1).Reason==GainReason.MissingSource,"missing source");
                check(hp.GainShield(target,1,(TargetRelationMask)(-1)).Reason==GainReason.RelationDenied,"invalid mask");
                clock.Step();
                int matrixStart = results.Count;
                for(int mask=0;mask<8;mask++)
                {
                    Set(mask);
                    foreach(var source in new[]{target,ally})
                    {
                        var receipts = new[]{ hp.GainHealth(source,1), mp.GainMana(source,1),
                            hp.GainShield(source,1), hp.GainSpecialShield(source,1) };
                        clock.Step();
                        for(int i=0;i<4;i++)
                        {
                            bool expected = (source==target || (mask&4)!=0) &&
                                (i!=0 || (mask&1)!=0) && (i!=1 || (mask&2)!=0);
                            var receipt = receipts[i];
                            var result = results.Single(x=>x.Receipt.Id==receipt.Id);
                            check(receipt.Queued==expected && result.Success==expected &&
                                (expected || result.Reason==GainReason.PermissionDenied),
                                $"matrix mask={mask} source={source.name} resource={i}");
                        }
                    }
                }
                check(results.Count==matrixStart+64, "one final result per matrix request");
                bridge.ResetStats();
                check(stats.TrySpendMana(20),"mana setup");
                mp.GainMana(ally,10); Set(5); clock.Step();
                check(stats.Mana==80 && results.Last().Reason==GainReason.PermissionDenied,"loss of permission before apply");
                var denied=mp.GainMana(target,10); Set(7); clock.Step();
                check(!denied.Queued && stats.Mana==80,"no revival of rejected receipt");
                var pending=mp.GainMana(ally,10);
                ally.RelationProfile=EntityRelationProfile.ExplicitNeutral;
                Set(3);clock.Step();
                check(pending.Queued && results.Last().Reason==GainReason.PermissionDenied,"snapshot ally still needs ally key");
                Set(7);
                check(!mp.GainMana(ally,1).Queued && mp.GainMana(ally,1,TargetRelationMask.Neutral).Queued,"explicit neutral");
                ally.RelationProfile=EntityRelationProfile.ExplicitUnrelated;
                check(!mp.GainMana(ally,1).Queued && mp.GainMana(ally,1,TargetRelationMask.Unrelated).Queued,"explicit unrelated");
                ally.RelationProfile=EntityRelationProfile.LegacyLayer;
                clock.Step();
                check(stats.Mana==82,"changed relation does not rewrite accepted requests");
                hp.GainShield(target,10);target.targetable=false;clock.Step();target.targetable=true;
                check(results.Last().Reason==GainReason.InvalidTarget && stats.Shield==0,"target invalidated");
                hp.GainShield(target,10);bridge.ResetStats();hp.GainShield(target,2);clock.Step();
                check(stats.Shield==2 && results[results.Count-2].Status==GainStatus.Discarded,"reset separates lifetimes");
                Set(6);
                hp.GainShield(target,10);target.gameObject.SetActive(false);target.gameObject.SetActive(true);clock.Step();
                check(stats.Shield==2 && !hp.GainHealth(target,1).Queued,"disable and reuse do not restore permission");
                Set(7);
                hp.GainShield(ally,3);
                ((IVulnerable)ally).TakeDamage(new DamageData(DamageType.Fixed,1000,100,attacker:ally.transform));
                clock.Step();
                check(ally.GainFilter.TargetDead && stats.Shield==5,"source death after receipt");
                bool callback=false;
                stats.Died+=()=>callback=hp.GainHealth(target,1).Reason==GainReason.Dead &&
                    target.GainFilter.FilterGain(target,GainResource.Health,1,TargetRelationMask.Self).Reason==GainReason.Dead;
                hp.GainHealth(target,50);
                hp.TakeDamage(new DamageData(DamageType.Fixed,2000,100,attacker:target.transform));
                clock.Step();
                check(callback && stats.IsDead && stats.Health==0 && results.Last().Reason==GainReason.Dead,
                    "dead target rejected at entity and filter even during Died");
                bridge.ResetStats();
                check(hp.GainHealth(target,1).Queued,"revived receiver");
                clock.Step();
                check(results.Last().Status==GainStatus.AcceptedZero && q.Waiting==0,"full success with drained queues");
            }
            finally { q.Observed -= results.Add; }
        }
    }
}
#endif
