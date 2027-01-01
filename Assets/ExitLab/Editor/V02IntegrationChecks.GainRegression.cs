using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Effects.Runtime;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Targeting;
using NoWebGame.Entities.Enemy;
using NoWebGame.Entities.Relations;
using NoWebGame.Movement.Travel;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using GameTime = NoWebGame.Systems.Time.Time;

namespace ExitLab
{
    public static partial class V02IntegrationChecks
    {
        public static void RunGainOrder()=>RunExtra("GainOrder");
        public static void RunGainPaths()=>RunExtra("GainPaths");

        public static void RunGainRestart()=>RunExtra("GainRestart");
        static IEnumerable<object> GainRestart()
        {
            Begin("Gain.Restart");
            for(int round=0;round<3;round++)
            {
                world=new World();
                world.Runner.enabled=false;
                var clock=GameTime.Ticker;
                var spec=world.Spec();
                spec.baseHp=100;
                spec.CharacterVariables.AddRange(Resources.LoadAll<VariableDefinition>("GainPermissions"));
                var actor=world.Actor("Restart",Vector2.zero,spec);
                var denied=world.Actor("Denied",Vector2.right*4,world.Spec());
                foreach(var step in Until(()=>Get(actor,"_subscribedTicker")!=null &&
                    Get(denied,"_subscribedTicker")!=null,useGameClock:false))yield return step;
                var stats=Stats(actor).Stats;
                Check(stats.Health==100 && stats.Shield==0 && stats.Mana==100 &&
                    GainRegression.Waiting(clock)==0 && world.Commands.Count==0,"fresh session "+round);
                var parent=GainNode(GainResource.Health,25,GainNode(GainResource.Shield,1));
                actor.TakeDamage(new DamageData(DamageType.Fixed,10,100,attacker:actor.transform));
                denied.TakeDamage(new DamageData(DamageType.Fixed,10,100,attacker:denied.transform));
                clock.Step();
                parent.Execute(new CastContext(parent,denied.transform,SkillTarget.ForEntity(denied),default));
                parent.Execute(new CastContext(parent,actor.transform,SkillTarget.ForEntity(actor),default));
                long frozen=Tick;
                yield return null;yield return null;
                Check(Tick==frozen && stats.Health==90 && GainRegression.Waiting(clock)==1 &&
                    world.Commands.Count==0,"pause preserves pending "+round);
                clock.Step();
                Check(stats.Health==100 && world.Commands.Count==1 && Stats(denied).Stats.Health==990,
                    "partial cap and denied "+round);
                for(int i=0;i<3;i++)clock.Step();
                Check(stats.Shield==1 && world.Commands.Count==1 && GainRegression.Waiting(clock)==0,
                    "one chain after resume "+round);
                Check(actor.GainMana(actor,8).Queued,"pending at teardown "+round);
                foreach(var step in DisposeWorld())yield return step;
                Check(GameTime.Ticker==null && GainRegression.Waiting(clock)==0,"released queue "+round);
            }
            foreach(var step in End())yield return step;
        }

        static IEnumerable<object> GainOrder()
        {
            Begin("Gain.Order");
            world=new World();
            world.Runner.enabled=false;
            var clock=GameTime.Ticker;
            var a=BoostActor("A",-4);
            var b=BoostActor("B",-2);
            var spec=world.Spec(allowed:true);
            spec.baseHp=100;
            spec.CharacterVariables.AddRange(Resources.LoadAll<VariableDefinition>("GainPermissions"));
            var targets=new List<EnemyEntity>();
            for(int i=0;i<5;i++)targets.Add(world.Actor("Order"+i,Vector2.right*(2+i*2),spec,"You"));
            foreach(var step in Until(()=>targets.TrueForAll(x=>Get(x,"_subscribedTicker")!=null) &&
                Get(a,"_subscribedTicker")!=null && Get(b,"_subscribedTicker")!=null,useGameClock:false))yield return step;
            clock.Step();
            foreach(var actor in targets)
                foreach(var step in WaitForVariable(actor,"AllowEnemyDamage"))yield return step;

            foreach(byte delay in new byte[]{0,2})
            foreach(bool different in new[]{false,true})
            foreach(bool reverse in new[]{false,true})
            {
                string label=$"delay={delay} different={different} reverse={reverse}";
                var other=different?b:a;
                StatsContainer State(int i)=>Stats(targets[i]).Stats;
                foreach(var actor in targets)Stats(actor).ResetStats();
                targets[0].TakeDamage(new DamageData(DamageType.Fixed,70,100,attacker:targets[0].transform));
                targets[3].TakeDamage(new DamageData(DamageType.Fixed,20,100,attacker:targets[3].transform));
                clock.Step();
                Check(State(0).Health==30 && State(3).Health==80 && State(4).TrySpendMana(95),"prepare "+label);

                void Send(EnemyEntity caster,int index,NewMechanism node)
                {
                    node.ConfigureRelativeTargets(TargetRelationMask.Enemy);
                    typeof(NewMechanism).GetField("delayTicks",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(node,delay);
                    var cmd=new SkillCommand(caster.transform,TargetMode.TowardsEntity,new FixedVector2(caster.transform.position),
                        node,new DamageData(DamageType.Fixed,40,100,attacker:caster.transform),SkillTarget.ForEntity(targets[index]));
                    Check(world.Collector.TryEnqueueCommand(cmd),"admit "+index+" "+label);
                }
                // 두 명령은 동일한 지연을 사용한다. 실제 접수 Tick은 Trace에서 다시 대조한다.
                for(int i=0;i<4;i++)
                {
                    var gain=GainNode(i==2?GainResource.Shield:GainResource.Health,i==2?30:i==3?15:20);
                    NewMechanism second=i==3?(NewMechanism)GainNode(GainResource.Health,20):
                        new DamageMechanism{type=DamageType.Fixed,damageValue=100};
                    if(reverse)Send(other,i,second);
                    Send(a,i,gain);
                    if(!reverse)Send(other,i,second);
                }
                Send(other,4,GainNode(GainResource.Mana,10));
                for(int i=0;i<=delay;i++)clock.Step();
                Check(GainRegression.Waiting(clock)==6 && State(0).Health==30 && State(1).Health==100 &&
                    State(2).Shield==0 && State(3).Health==80 && !State(4).TrySpendMana(10),"receipt only "+label);
                clock.Step();
                Check(State(0).IsDead && State(0).Health==0 && State(1).Health==80,"lethal and full "+label);
                Check(State(2).Health==60 && State(2).Shield==30 && State(3).Health==100,"shield and heal order "+label);
                Check(State(4).Mana==15 && State(4).TrySpendMana(10) && State(4).Mana==5 &&
                    GainRegression.Waiting(clock)==0,"cost and drain "+label);
            }
            foreach(var step in End())yield return step;
        }

        static IEnumerable<object> GainPaths()
        {
            Begin("Gain.Paths");
            world=new World();
            world.Runner.enabled=false;
            var clock=GameTime.Ticker;
            var source=BoostActor("Source",-4);
            var left=world.Actor("Left",new Vector2(-0.6f,0),world.Spec(),"You");
            var right=world.Actor("Right",new Vector2(0.6f,0),world.Spec(),"You");
            foreach(var step in Until(()=>Get(source,"_subscribedTicker")!=null && Get(left,"_subscribedTicker")!=null &&
                Get(right,"_subscribedTicker")!=null,useGameClock:false))yield return step;
            var gain=GainNode(GainResource.Shield,11);
            gain.ConfigureRelativeTargets(TargetRelationMask.Enemy);
            var settings=new AreaMechanism{lifeTick=16,onEnter=new(){new(){mechanism=gain,mode=TargetMode.TowardsEntity}},onExpire=new()};
            settings.ConfigureRelativeTargets(TargetRelationMask.Enemy);
            var go=world.Go("Repeated area");
            var area=go.AddComponent<AreaEntity>();
            area.areaShape=new NoWebGame.Moves.ObjectEntity.CircleArea{Radius=1700};
            Physics2D.SyncTransforms();
            var ctx=new CastContext(settings,source.transform,SkillTarget.At(Vector2.zero),default);
            area.Init(ctx);
            for(int i=0;i<18;i++)clock.Step();
            Check(Stats(left).Stats.Shield==22 && Stats(right).Stats.Shield==22,"two targets twice");
            var exit=ctx.WithExit(new TravelResult(ExitKind.Completed,ExitCause.PositionReached,Vector2.zero));
            SkillUtils.ActivateChain(new[]{
                new MechanismData{mechanism=GainNode(GainResource.Shield,7),mode=TargetMode.TowardsSelf,requireRetarget=true},
                new MechanismData{mechanism=GainNode(GainResource.Shield,19),mode=TargetMode.TowardsOwner,requireRetarget=true},
                new MechanismData{mechanism=gain,mode=TargetMode.TowardsEntity,targetSource=ChainTargetSource.ExitPosition}
            },exit,trigger:"gainPaths");
            for(int i=0;i<3;i++)clock.Step();
            Check(Stats(source).Stats.Shield==7 && Stats(left).Stats.Shield==22 && Stats(right).Stats.Shield==22,
                "retarget self only, no owner or point fallback");
            Check(GainRegression.Waiting(clock)==0,"paths drained");
            foreach(var step in End())yield return step;
        }
    }
}
