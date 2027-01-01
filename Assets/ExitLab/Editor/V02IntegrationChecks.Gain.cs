using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using NoWebGame.Characters;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Combat.Targeting;
using NoWebGame.Entities.Player;
using NoWebGame.Entities.Summon;
using NoWebGame.Entities.Relations;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using GameTime = NoWebGame.Systems.Time.Time;
using Object = UnityEngine.Object;

namespace ExitLab
{
    public static partial class V02IntegrationChecks
    {
        public static void RunGainReceivers() => RunExtra("GainReceivers");

        static IEnumerable<object> GainReceivers()
        {
            Begin("Gain.Receivers");
            world = new World();
            world.Runner.enabled = false;
            var clock = GameTime.Ticker;
            var keys = Resources.LoadAll<VariableDefinition>("GainPermissions");
            Check(keys.Length == 3 && keys.All(k=>k.maxStacks==1 && k.duration==65535 && !k.isPeriodic &&
                !k.isExclusive && (k.exclusiveGroup==null || k.exclusiveGroup.Length==0)), "permission definition settings");
            foreach (var name in new[]{"New Challenger","New Challenger 1"})
            {
                var asset = AssetDatabase.LoadAssetAtPath<CharacterSpec>("Assets/ObjectInstances/CharacterSpec/"+name+".asset");
                Check(asset && keys.All(k=>asset.CharacterVariables.Count(x=>x==k)==1), name+" serialized permissions");
            }
            var spec = world.Spec(allowed:true);
            spec.CharacterVariables.AddRange(keys);
            var target = world.Actor("Receiver",Vector2.zero,spec);
            var ally = world.Actor("Ally",Vector2.right*3,world.Spec());
            var origin = world.Actor("Transient",Vector2.left*3,world.Spec());
            var dummy = world.Go("Unsupported").AddComponent<TemporaryAITarget>();
            GameObject Body(string name,int x)
            {
                var go=world.Go(name);go.SetActive(false);go.transform.position=Vector2.right*x;
                go.layer=LayerMask.NameToLayer("You");
                go.AddComponent<Rigidbody2D>().bodyType=RigidbodyType2D.Kinematic;
                go.AddComponent<BoxCollider2D>();
                return go;
            }
            var pg=Body("Player",9);var player=pg.AddComponent<PlayerEntity>();
            player.InstallSpec(spec);Set(player,"targetResolver",world.Resolver);
            Set(player,"commandCollector",world.Collector);pg.SetActive(true);
            var sg=Body("Summon",12);var summon=sg.AddComponent<SummonEntity>();
            summon.baseHp=1000;summon.baseMana=100;sg.SetActive(true);
            var mech=new SummonMechanism();mech.ConfigureRelativeTargets(TargetRelationMask.Self);
            summon.Init(new CastContext(mech,player.transform,SkillTarget.ForEntity(player),default));
            foreach(var step in Until(()=>Get(target,"_subscribedTicker")!=null && Get(ally,"_subscribedTicker")!=null &&
                Get(origin,"_subscribedTicker")!=null,useGameClock:false))yield return step;

            GainReceiverChecks.Verify(clock,target,ally,player,summon,dummy,Stacks(target),Stats(target),
                (passed,label)=>Check(passed,label));

            // 시계가 멈춘 채 실제 Unity 파괴 프레임을 통과한 후에만 다음 Tick을 진행한다.
            var stats=Stats(target).Stats;
            Check(target.GainShield(origin,11).Queued,"receipt before source destruction");
            Object.Destroy(origin.gameObject);
            foreach(var step in Until(()=>!origin,useGameClock:false))yield return step;
            clock.Step();
            Check(stats.Shield==11,"accepted gain survives destroyed source");
            Check(target.GainShield(target,20).Queued,"receipt before receiver destruction");
            Object.Destroy(target.gameObject);
            foreach(var step in Until(()=>!target,useGameClock:false))yield return step;
            clock.Step();
            Check(stats.Shield==11,"destroyed receiver cannot gain");
            foreach(var step in End())yield return step;
        }
    }
}
