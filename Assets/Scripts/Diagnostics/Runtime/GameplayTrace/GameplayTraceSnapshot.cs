using System;
using NoWebGame.Entities.Core;
using NoWebGame.Combat.Runtime;
using UnityEngine;
namespace NoWebGame.Diagnostics.Runtime.GameplayTrace
{
    /// <summary>명시적 marker에서만 읽습니다. 상태를 재실행/보정하거나 결과를 판정하지 않습니다.</summary>
    public static class GameplayTraceSnapshot
    {
        public static void Capture(string marker,string testId,string runId,Entity[] targets)
        {
            if(!TraceRecorder.IsEnabled(TraceCategory.Scenario))return;
            try
            {
                var id=GameplayTraceHooks.Identity(new object());
                var total=targets?.Length??0;var count=Math.Min(total,32);
                TraceRecorder.Mark(marker,testId,runId,new[]{TraceValue.Text("snapshotId",id),TraceValue.Integer("targetsRequested",total),
                    TraceValue.Integer("targetsCaptured",count),TraceValue.Boolean("targetsOmitted",total>count)},GameplayTraceHooks.Clock());
                for(var i=0;i<count;i++)CaptureContext(targets[i],targets[i]?targets[i].TraceContext:null,testId,runId,id);
                GameplayTraceHooks.Observe(TraceCategory.Scenario,default,"ScenarioSnapshot",r=> {
                    r.phase="complete";r.values=new[]{TraceValue.Text("snapshotId",id),TraceValue.Text("testId",testId),TraceValue.Text("runId",runId)};
                });
            }
            catch {TraceRecorder.Current?.ObservationFailed();}
        }
        internal static void CaptureContext(Entity entity,Context context,string testId,string runId,string id)
        {
            GameplayTraceHooks.Observe(TraceCategory.Scenario,default,"ScenarioSnapshot",r=> {
                r.phase="entity";r.links.ownerId=GameplayTraceHooks.Identity(entity?entity.transform:null);
                var s=context?.Stats?.Stats;var act=context?.Act;var counters=act?.TraceCounters??default;
                r.values=new[]{TraceValue.Text("testId",testId),TraceValue.Text("runId",runId),TraceValue.Text("snapshotId",id),
                    TraceValue.Boolean("entityPresent",entity),TraceValue.Boolean("contextKnown",context!=null),TraceValue.Boolean("statsKnown",s!=null),TraceValue.Boolean("actKnown",act!=null),
                    TraceValue.Boolean("active",entity && entity.gameObject.activeInHierarchy),TraceValue.Boolean("enabled",entity && entity.enabled),
                    TraceValue.Text("name",entity?entity.name:null),TraceValue.Text("specId",GameplayTraceHooks.Identity(context?.Spec)),TraceValue.Text("specName",context?.Spec?context.Spec.name:null),
                    TraceValue.Integer("hp",s?.Health??0),TraceValue.Integer("mana",s?.Mana??0),TraceValue.Integer("shield",s?.Shield??0),TraceValue.Integer("specialShield",s?.SpecialShield??0),
                    TraceValue.Integer("attack",s?.AttackDamage??0),TraceValue.Integer("armor",s?.Armor??0),TraceValue.Integer("speed",s?.Speed??0),
                    TraceValue.Number("dr",s?.TotalDamageReduction()??0),TraceValue.Number("ap",s?.TotalArmorPenetration()??0),
                    TraceValue.Integer("ordinaryDRCount",s?.DamageReduction.Count??0),TraceValue.Integer("ordinaryAPCount",s?.ArmorPenetration.Count??0),
                    TraceValue.Integer("movementRestrictions",counters.movement),TraceValue.Integer("attackRestrictions",counters.attack),
                    TraceValue.Boolean("canMove",act?.CanMove??false),TraceValue.Boolean("canAttack",act?.CanAttack??false),
                    TraceValue.Text("schedulerId",GameplayTraceHooks.Identity(context?.DelayScheduler)),TraceValue.Integer("sharedSchedulerReservations",context?.DelayScheduler?.TraceReservationCount??0)};
                if(s==null)for(var n=12;n<=22;n++)r.values[n].known=false;
                if(act==null)for(var n=23;n<=26;n++)r.values[n].known=false;
                r.values[28].known=context?.DelayScheduler!=null;
            });
            if(context==null)return;
            try {context.Attacker?.TraceSnapshot(testId,runId,id);context.StackManager?.TraceSnapshot(testId,runId,id);}
            catch {TraceRecorder.Current?.ObservationFailed();}
        }
    }
}
