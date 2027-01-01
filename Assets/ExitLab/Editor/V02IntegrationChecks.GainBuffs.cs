using System.Collections.Generic;
using UnityEngine;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Targeting;
using NoWebGame.Entities.Enemy;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using GameTime = NoWebGame.Systems.Time.Time;

namespace ExitLab
{
    public static partial class V02IntegrationChecks
    {
        public static void RunGainBoosts() => RunExtra("GainBoosts");
        public static void RunGainBuffLifetime() => RunExtra("GainBuffLifetime");

        static BuffDefinition GainBuff(EffectType type,int percent,ushort ticks=100)
        {
            var def=world.Def<BuffDefinition>();
            def.name=type+" "+percent;
            def.Type=type;
            def.Value=checked((byte)System.Math.Abs(percent));
            def.ReduceGain=percent<0;
            def.duration=ticks;
            def.maxStacks=2;
            return def;
        }

        static BuffDefinition ReloadGainBuff(BuffDefinition original)
        {
            // 실제 테스트 에셋을 결과 폴더에 보관한다. 프로젝트 에셋이나 원본 Buff는 수정하지 않는다.
            var path=System.IO.Path.Combine(Output,"health-gain-reduction.asset");
            UnityEditorInternal.InternalEditorUtility.SaveToSerializedFileAndForget(new Object[]{original},path,true);
            var loaded=(BuffDefinition)UnityEditorInternal.InternalEditorUtility.LoadSerializedFileAndForget(path)[0];
            world.Definitions.Add(loaded);
            Check(loaded!=original && loaded.Type==EffectType.HealthGainBoost && loaded.ReduceGain &&
                  loaded.Value==25 && loaded.duration==original.duration,"signed buff asset reload");
            return loaded;
        }

        static EnemyEntity BoostActor(string name,int x)
        {
            var spec=world.Spec();
            spec.CharacterVariables.AddRange(Resources.LoadAll<VariableDefinition>("GainPermissions"));
            return world.Actor(name,Vector2.right*x,spec);
        }

        // StackManager의 실제 기여와 만료 예약을 함께 사용한다.
        static void BoostStack(EnemyEntity owner,BuffDefinition def,int delta) =>
            Stacks(owner).ApplyStack(new StackKey(def,owner.name,owner.transform),delta,Tick);

        static IEnumerable<object> GainBoosts()
        {
            Begin("Gain.Boosts");
            world=new World();
            world.Runner.enabled=false;
            var clock=GameTime.Ticker;
            var source=BoostActor("Provider",0);
            var target=BoostActor("Receiver",3);
            foreach(var step in Until(()=>Get(source,"_subscribedTicker")!=null &&
                Get(target,"_subscribedTicker")!=null,useGameClock:false))yield return step;
            var stats=Stats(target).Stats;
            var heal=GainBuff(EffectType.HealBoost,20);
            var give=GainBuff(EffectType.ShieldBoost,20);
            var health=ReloadGainBuff(GainBuff(EffectType.HealthGainBoost,-25));
            var shield=GainBuff(EffectType.ShieldGainBoost,-25);
            void Pair(EnemyEntity caster,int expected)
            {
                int hp=stats.Health, barrier=stats.Shield;
                Check(target.GainHealth(caster,100).Queued && target.GainShield(caster,100).Queued,"pair queued "+expected);
                clock.Step();
                Check(stats.Health==hp+expected && stats.Shield==barrier+expected,"pair applied "+caster.name+" "+expected);
            }

            target.TakeDamage(new DamageData(DamageType.Fixed,600,100,attacker:target.transform));
            clock.Step();
            Check(stats.Health==400 && stats.TrySpendMana(100),"prepare deficits");
            // 실제 StackMechanism을 통한 예약 지급 경로도 확인한다.
            Apply(source,source,heal); Apply(source,source,give);
            Apply(target,target,health); Apply(target,target,shield);
            clock.Step();
            Pair(source,90);
            Check(target.GainSpecialShield(source,100).Queued && target.GainMana(source,100).Queued,"excluded pair queued");
            clock.Step();
            Check(stats.SpecialShield==100 && stats.Mana==100,"excluded resources unchanged");
            BoostStack(target,health,-1); BoostStack(target,shield,-1);
            Pair(source,120);
            BoostStack(target,health,1); BoostStack(target,shield,1);
            Pair(target,75);
            BoostStack(target,heal,1); BoostStack(target,give,1);
            Pair(target,90);

            // 현행 재생 필드는 0일 수 있다. 격리 사본에서만 비영 값으로 기존 TickRegen을 직접 호출한다.
            var hpBefore=stats.Health;
            Check(stats.TrySpendMana(10),"regen deficit");
            Set(stats,"<HealthRegen>k__BackingField",8);
            Set(stats,"<ManaRegen>k__BackingField",3);
            stats.TickRegen(Tick);
            Set(stats,"<HealthRegen>k__BackingField",0);
            Set(stats,"<ManaRegen>k__BackingField",0);
            Check(stats.Health==hpBefore+8 && stats.Mana==93,"natural regen unaffected");

            // 수신 -25와 -75의 합산 결과가 -100이어도 정상 접수와 후속 명령은 유지된다.
            BoostStack(target,GainBuff(EffectType.HealthGainBoost,-75),1);
            var node=GainNode(GainResource.Health,100,GainNode(GainResource.Mana,7));
            node.Execute(new CastContext(node,source.transform,SkillTarget.ForEntity(target),default));
            for(int i=0;i<4;i++)clock.Step();
            Check(stats.Health==hpBefore+8 && stats.Mana==100 && world.Commands.Count==1,"zero from boosts chains once");
            foreach(var step in End())yield return step;
        }

        static IEnumerable<object> GainBuffLifetime()
        {
            Begin("Gain.BuffLifetime");
            world=new World();
            world.Runner.enabled=false;
            var clock=GameTime.Ticker;
            // Entity의 Tick 구독보다 먼저 요청하고 같은 Tick 후반에 자연 만료시킨다.
            EnemyEntity actor=null;
            bool queued=false;
            clock.Schedule(1,_=>queued=actor.GainShield(actor,100).Queued);
            actor=BoostActor("Lifetime",0);
            foreach(var step in Until(()=>Get(actor,"_subscribedTicker")!=null,useGameClock:false))yield return step;
            var bridge=Stats(actor);
            var stats=bridge.Stats;
            var shortBuff=GainBuff(EffectType.ShieldBoost,50,1);
            BoostStack(actor,shortBuff,1);
            clock.Step();
            Check(queued && stats.ShieldBoost==0 && stats.Shield==0,"expiry between receipt and resolution");
            clock.Step();
            Check(stats.Shield==150,"expired snapshot preserved");
            Check(actor.GainShield(actor,100).Queued,"plain receipt");
            BoostStack(actor,shortBuff,1);
            clock.Step();
            Check(stats.Shield==250 && stats.ShieldBoost==0,"late buff not retroactive");

            var ap=GainBuff(EffectType.APBoost,20);
            var dr=GainBuff(EffectType.DRBoost,30);
            BoostStack(actor,ap,1); BoostStack(actor,dr,1);
            double oldAP=bridge.AP, oldDR=bridge.DR;
            Check(System.Math.Abs(oldAP-0.2)<1e-8 && System.Math.Abs(oldDR-0.7)<1e-8,"AP DR baseline");
            int timers=GameTime.DelayScheduler.GetAllEntries().Count;
            var types=new[]{EffectType.HealBoost,EffectType.HealthGainBoost,EffectType.ShieldBoost,EffectType.ShieldGainBoost};
            long Read(EffectType type) => type switch {
                EffectType.HealBoost=>stats.HealBoost,EffectType.HealthGainBoost=>stats.HealthGainBoost,
                EffectType.ShieldBoost=>stats.ShieldBoost,_=>stats.ShieldGainBoost };
            foreach(var type in types)
            {
                var def=GainBuff(type,12,3);
                BoostStack(actor,def,1);
                Check(Read(type)==12,"add "+type);
                clock.Step();
                BoostStack(actor,def,1);
                Check(Read(type)==24 && GameTime.DelayScheduler.GetAllEntries().Count==timers+1,"refresh "+type);
                bridge.ResetStats();
                Check(Read(type)==24 && stats.Shield==0,"reset preserves active "+type);
                clock.Step();clock.Step();
                Check(Read(type)==24,"old expiry cancelled "+type);
                clock.Step();
                Check(Read(type)==0 && GameTime.DelayScheduler.GetAllEntries().Count==timers,"expire "+type);
                BoostStack(actor,def,2);
                def.Value=15;
                BoostStack(actor,def,-1);
                Check(Read(type)==15,"replace contribution "+type);
                def.Value=99;
                BoostStack(actor,def,-1);
                Check(Read(type)==0 && GameTime.DelayScheduler.GetAllEntries().Count==timers,"remove recorded value "+type);
                var direct=new BuffData(type,-10);
                Check(stats.TryApply(direct) && Read(type)==-10 && stats.TryRemove(direct) && Read(type)==0,"editor pair "+type);
                Check(bridge.AP==oldAP && bridge.DR==oldDR,"AP DR unchanged "+type);
            }
            foreach(var step in End())yield return step;
        }
    }
}
