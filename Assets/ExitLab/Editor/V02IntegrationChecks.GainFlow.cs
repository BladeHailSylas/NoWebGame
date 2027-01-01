using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Definitions;
using NoWebGame.Combat.Effects.Runtime;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Targeting;
using NoWebGame.Entities.Enemy;
using NoWebGame.Entities.Relations;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using GameTime = NoWebGame.Systems.Time.Time;
using Object = UnityEngine.Object;

namespace ExitLab
{
    public static partial class V02IntegrationChecks
    {
        public static void RunGainFlow() => RunExtra("GainFlow");
        public static void RunGainDelivery() => RunExtra("GainDelivery");

        static GainMechanism GainNode(GainResource resource, int amount, INewMechanism child = null)
        {
            var node = new GainMechanism { resource=resource, amount=amount };
            if(child!=null)node.onSuccess.Add(new MechanismData { mechanism=child, mode=TargetMode.TowardsEntity });
            return node;
        }

        static GainMechanism ReloadGain()
        {
            // Unity의 실제 SerializeReference 파일 저장과 역직렬화를 거친 복사본을 실행한다.
            var parent=GainNode(GainResource.Health,25,GainNode(GainResource.Mana,7));
            var asset=world.Skill(parent,TargetMode.TowardsEntity);
            string path=Path.Combine(Output,"gain-skill.asset");
            UnityEditorInternal.InternalEditorUtility.SaveToSerializedFileAndForget(new Object[]{asset},path,true);
            var copy=(SkillData)UnityEditorInternal.InternalEditorUtility.LoadSerializedFileAndForget(path).Single();
            world.Definitions.Add(copy);
            var node=(GainMechanism)copy.mechanismData.mechanism;
            Check(node!=parent && node.amount==25 && node.resource==GainResource.Health &&
                node.Targeting.IsValid && node.Targeting.Relations==(TargetRelationMask.Self|TargetRelationMask.Ally) &&
                node.onSuccess.Count==1 && node.onSuccess[0].mode==TargetMode.TowardsEntity &&
                node.onSuccess[0].mechanism is GainMechanism child && child.resource==GainResource.Mana &&
                child.amount==7 && child.Targeting.IsValid,"serialized gain tree");
            return node;
        }

        static IEnumerable<object> GainFlow()
        {
            Begin("Gain.Flow");
            world=new World();
            world.Runner.enabled=false;
            var clock=GameTime.Ticker;
            var spec=world.Spec();
            spec.CharacterVariables.AddRange(Resources.LoadAll<VariableDefinition>("GainPermissions"));
            var target=world.Actor("Receiver",Vector2.zero,spec);
            var transient=world.Actor("Transient",Vector2.right*4,spec);
            var removed=world.Actor("Removed",Vector2.left*4,spec);
            var dead=world.Actor("Dying",Vector2.up*4,spec);
            foreach(var step in Until(()=>new[]{target,transient,removed,dead}.All(x=>Get(x,"_subscribedTicker")!=null),
                useGameClock:false))yield return step;
            var stats=Stats(target);
            var hp=ReloadGain();
            void Send(GainMechanism node,EnemyEntity from,EnemyEntity to) =>
                node.Execute(new CastContext(node,from.transform,SkillTarget.ForEntity(to),default));
            void Advance(int count) { for(int i=0;i<count;i++)clock.Step(); }
            Check(stats.TrySpendMana(30),"prepare mana deficit");
            Send(hp,target,target);
            Check(world.Commands.Count==0 && stats.Stats.Mana==70,"queued is not success");
            clock.Step();
            Check(world.Commands.Count==1 && stats.Stats.Mana==70,"full health requests child exactly once");
            Advance(4);
            Check(stats.Stats.Mana==77 && world.Commands.Count==1,"accepted zero child applied once");

            // 같은 경계에서 피해를 먼저 적용하고 남은 체력에 회복을 더한다.
            target.TakeDamage(new DamageData(DamageType.Fixed,40,100,attacker:target.transform));
            Send(hp,target,target);
            clock.Step();
            Check(stats.Stats.Health==985 && world.Commands.Count==2,"damage before heal and one applied chain");
            Advance(4);
            Check(stats.Stats.Mana==84 && world.Commands.Count==2,"applied child executed once");

            var shield=GainNode(GainResource.Shield,11,hp.onSuccess[0].mechanism);
            Send(GainNode(GainResource.Shield,0,hp),target,target);
            Send(shield,target,removed);
            Send(shield,transient,target);
            Object.Destroy(removed.gameObject);
            Object.Destroy(transient.gameObject);
            foreach(var step in Until(()=>!removed && !transient,useGameClock:false))yield return step;
            Advance(4);
            Check(stats.Stats.Shield==11 && stats.Stats.Mana==84 && world.Commands.Count==2,
                "destroyed source keeps gain only and rejected or discarded requests have no chain");

            dead.TakeDamage(new DamageData(DamageType.Fixed,1000,100,attacker:dead.transform));
            Send(shield,dead,target);
            clock.Step();
            Check(Stats(dead).IsDead && dead && stats.Stats.Shield==22,"dead source still applies");
            Advance(4);
            Check(world.Commands.Count==3 && stats.Stats.Mana==91,"dead source object retains success chain");
            // 자식이 거부되어도 부모의 적용을 취소하지 않는다.
            Send(GainNode(GainResource.SpecialShield,9,GainNode(GainResource.Mana,0)),target,target);
            Advance(4);
            Check(stats.Stats.SpecialShield==9 && stats.Stats.Mana==91 && world.Commands.Count==4,
                "rejected child leaves parent applied");
            foreach(var step in End())yield return step;
        }

        static IEnumerable<object> GainDelivery()
        {
            Begin("Gain.Delivery");
            world=new World();
            var source=world.Actor("Source",Vector2.zero);
            var target=world.Actor("Receiver",new Vector2(2,0),world.Spec(),"You");
            foreach(var step in Until(()=>Stacks(source)!=null && Stacks(target)!=null))yield return step;
            var areaGain=GainNode(GainResource.Shield,13);
            areaGain.ConfigureRelativeTargets(TargetRelationMask.Enemy);
            var shotGain=GainNode(GainResource.SpecialShield,17);
            shotGain.ConfigureRelativeTargets(TargetRelationMask.Enemy);
            Physics2D.SyncTransforms();
            var go=world.Go("Gain area");
            go.transform.position=target.transform.position;
            var area=go.AddComponent<AreaEntity>();
            area.areaShape=new NoWebGame.Moves.ObjectEntity.CircleArea{Radius=700};
            var settings=new AreaMechanism { lifeTick=1, onEnter=new(){new(){mechanism=areaGain,mode=TargetMode.TowardsEntity}}, onExpire=new() };
            settings.ConfigureRelativeTargets(TargetRelationMask.Enemy);
            long start=Tick;
            area.Init(new CastContext(settings,source.transform,SkillTarget.At(target.transform.position),default));
            var shot=world.Shot(source,target,shotGain,speed:3,life:100);
            var stats=Stats(target).Stats;
            Check(stats.Shield==0 && stats.SpecialShield==0,"creation is not reception");
            foreach(var step in ToTick(start+2))yield return step;
            Check(stats.Shield==13 && shot && stats.SpecialShield==0,"area applied while shot in flight");
            foreach(var step in ToTick(start+105))yield return step;
            Check(stats.Shield==13 && stats.SpecialShield==17,"two independent indirect receipts");

            // Detect는 실패 분기에서도 원래 대상을 유지한다. 서로 다른 양으로 분기를 식별한다.
            var found=GainNode(GainResource.Shield,3);
            var missed=GainNode(GainResource.Shield,5);
            found.ConfigureRelativeTargets(TargetRelationMask.Enemy);
            missed.ConfigureRelativeTargets(TargetRelationMask.Enemy);
            var detect=new DetectMechanism {requiredMode=TargetMode.TowardsEntity,
                onDetected=new[]{new MechanismData {mechanism=found,mode=TargetMode.TowardsEntity}},
                onNotFound=new[]{new MechanismData {mechanism=missed,mode=TargetMode.TowardsEntity}}};
            detect.ConfigureRelativeTargets(TargetRelationMask.Enemy);
            foreach(var mode in new[]{TargetMode.TowardsEntity,TargetMode.TowardsSelf})
            {
                detect.Execute(new CastContext(detect,source.transform,SkillTarget.ForEntity(target),default,mode));
                foreach(var step in ToTick(Tick+4))yield return step;
                Check(stats.Shield==(mode==TargetMode.TowardsEntity?16:21),"detect branch "+mode);
            }
            foreach(var step in End())yield return step;
        }
    }
}
