using System;
using System.Collections.Generic;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Combat.Stats;
using NoWebGame.Combat.Actions;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Systems.Time;
using NoWebGame.Systems.Data;
using GameTime=NoWebGame.Systems.Time.Time;

namespace NoWebGame.Combat.Stacks.Runtime
{
    public partial class StackManager
    {
        // Snapshot은 명시적 사용자 요청에서만 실행합니다. 결과 부재/상한을 별도로 표시합니다.
        internal void TraceSnapshot(string testId,string runId,string id)
        {
            if(!TraceRecorder.IsEnabled(TraceCategory.Scenario))return;
            var count=0;
            foreach(var pair in _stackStorage)
            {
                if(count++>=64)break;
                var key=pair.Key;var status=pair.Value;
                StackEvent(TraceCategory.Scenario,"ScenarioSnapshot",key,default,_currentTick,r=> {
                    r.phase="stack";r.links.stateId=GameplayTraceHooks.Identity(GetTraceStateToken(key));
                    _metadata.TryGetValue(key,out var metadata);Storage.TryGetRaw(key,out var raw);var visible=Storage.TryGetPublic(key,out var exposed);
                    _buffContributions.TryGetValue(key,out var buff);_ccContributions.TryGetValue(key,out var cc);
                    r.values=new[]{TraceValue.Text("testId",testId),TraceValue.Text("runId",runId),TraceValue.Text("snapshotId",id),
                        TraceValue.Text("applierName",key.applierName),TraceValue.Text("definitionName",key.def?key.def.name:null),TraceValue.Integer("amount",status.Amount),
                        TraceValue.Integer("payload",metadata.Metadata),TraceValue.Integer("raw",raw.Amount),TraceValue.Integer("public",exposed.Amount),TraceValue.Boolean("publicPresent",visible),
                        TraceValue.Text("reservation",status.DelayId.ToString()),TraceValue.Text("remainingTicks",_scheduler.GetRemaining(status.DelayId,_currentTick).ToString(System.Globalization.CultureInfo.InvariantCulture)),
                        TraceValue.Integer("duration",key.def.duration),TraceValue.Boolean("periodic",key.def is VariableDefinition v && v.isPeriodic),
                        TraceValue.Text("buffContributionId",GameplayTraceHooks.Identity(buff)),TraceValue.Text("ccContributionId",GameplayTraceHooks.Identity(cc))};
                });
            }
            GameplayTraceHooks.Observe(TraceCategory.Scenario,default,"ScenarioSnapshot",r=> {
                r.phase="stackSummary";r.links.ownerId=GameplayTraceHooks.Identity(_context.Owner?_context.Owner.transform:null);
                r.values=new[]{TraceValue.Text("testId",testId),TraceValue.Text("runId",runId),TraceValue.Text("snapshotId",id),TraceValue.Integer("states",_stackStorage.Count),
                    TraceValue.Boolean("statesOmitted",_stackStorage.Count>64),TraceValue.Integer("buffContributions",_buffContributions.Count),TraceValue.Integer("ccContributions",_ccContributions.Count),
                    TraceValue.Integer("queuedRequests",_collecting.Count+_resolving.Count),TraceValue.Integer("provisionalConsumptions",_consumptionChanges.Count),TraceValue.Boolean("disposed",_disposed)};
            });
        }
        private sealed class ObservedState { internal readonly object Token=new(); internal bool OriginKnown; }
        private readonly Dictionary<StackKey,ObservedState> _traceStates=new();
        private string _traceSession;
        private int _traceEpoch;
        private bool TraceActive => TraceRecorder.Current?.CanObserve(TraceCategory.Stack|TraceCategory.Buff|TraceCategory.CC|TraceCategory.Trigger|TraceCategory.VariableSwitch)==true;
        private struct StackSnapshot
        {
            internal bool Known,Exists,Raw,Visible;
            internal int Amount,Payload,RawAmount,PublicAmount,Attack,Armor,Speed,Movement,AttackLocks,OwnedMovement,OwnedAttack;
            internal double AP,DR;
            internal DelayId Delay;
            internal StatsContainer.BuffContribution Buff;
            internal StatsContainer.BuffEffect BuffEffect;
            internal ActBridge.CCContribution CC;
            internal long Revision;
        }
        // 읽기 실패도 도메인 작업에 전파하지 않습니다. 비활성 상태에서는 Stats/컬렉션을 조회하지 않습니다.
        private StackSnapshot CaptureTrace(StackKey key)
        {
            if(!TraceActive)return default;
            try
            {
                if(!key.def || key.applierName==null)return default;
                var snap=new StackSnapshot{Known=true};snap.Exists=_stackStorage.TryGetValue(key,out var status);
                snap.Amount=status.Amount;snap.Delay=status.DelayId;
                _metadata.TryGetValue(key,out var payload);snap.Payload=payload.Metadata;
                _buffContributions.TryGetValue(key,out snap.Buff);_ccContributions.TryGetValue(key,out snap.CC);
                if(snap.Buff!=null){snap.BuffEffect=snap.Buff.Effect;snap.Revision=snap.Buff.Revision;}
                if(Storage!=null){snap.Raw=Storage.TryGetRaw(key,out var raw);snap.RawAmount=raw.Amount;snap.Visible=Storage.TryGetPublic(key,out var visible);snap.PublicAmount=visible.Amount;}
                var stats=_context.Stats?.Stats;
                if(stats!=null){snap.Attack=stats.AttackDamage;snap.Armor=stats.Armor;snap.Speed=stats.Speed;snap.AP=stats.TotalArmorPenetration();snap.DR=stats.TotalDamageReduction();}
                if(_context.Act!=null){var cc=_context.Act.TraceCounters;snap.Movement=cc.movement;snap.AttackLocks=cc.attack;snap.OwnedMovement=cc.ownedMovement;snap.OwnedAttack=cc.ownedAttack;}
                return snap;
            }
            catch {TraceRecorder.Current?.ObservationFailed();return default;}
        }
        private ObservedState TraceState(StackKey key,bool originKnown)
        {
            var session=TraceRecorder.Current;
            if(_traceSession!=session.SessionId || _traceEpoch!=session.CoverageEpoch)
            {_traceStates.Clear();_traceSession=session.SessionId;_traceEpoch=session.CoverageEpoch;}
            if(!_traceStates.TryGetValue(key,out var state))
            {_traceStates[key]=state=new ObservedState{OriginKnown=originKnown};}
            return state;
        }
        private void StackEvent(TraceCategory category,string name,StackKey key,TraceRequestContext trace,long tick,
            Action<TraceRecord> values,ObservedState state=null)
        {
            GameplayTraceHooks.Observe(category,trace.Cause,name,r=> {
                r.links.requestId=trace.SessionId==TraceRecorder.Current?.SessionId?GameplayTraceHooks.Id(trace.RequestId):null;
                r.links.ownerId=GameplayTraceHooks.Identity(_context.Owner ? _context.Owner.transform : null);
                r.links.definitionId=GameplayTraceHooks.Identity(key.def);
                r.links.stateId=state==null?null:GameplayTraceHooks.Identity(state.Token);
                values(r);
            },new TraceClock(tick,ReferenceEquals(_scheduler,GameTime.DelayScheduler)?GameplayTraceHooks.Identity(GameTime.Ticker):null));
        }
        private void ObserveRequest(StackKey key,TraceRequestContext trace,int amount,StackMetadata payload,ushort duration,string phase,string reason=null)
        {
            StackEvent(TraceCategory.Stack,phase=="rejected"?"StackRejected":phase=="deferred"?"StackDeferred":"StackRequested",key,trace,_currentTick,r=> {
                r.phase=phase;r.reason=reason;r.values=new[]{TraceValue.Text("applierName",key.applierName),TraceValue.Text("applierId",GameplayTraceHooks.Identity(key.applier)),
                    TraceValue.Text("source",trace.Source),TraceValue.Integer("amount",amount),TraceValue.Integer("payload",payload.Metadata),
                    TraceValue.Integer("durationOverride",duration),TraceValue.Boolean("processing",_processing),TraceValue.Text("enqueueClock","ManagerLastTick")};
            });
        }
        private void ApplyObserved(StackKey key,int amount,long tick,ushort duration,StackMetadata metadata,TraceRequestContext trace)
        {
            var before=CaptureTrace(key);
            try
            {
                ApplyStackCore(key,amount,tick,duration,metadata,trace);
                // CC는 Pending 취소 전에, Trigger는 전체 소비 전에 자체 경계에서 기록합니다.
                if(key.def is not (CCDefinition or TriggerableDefinition))ObserveChange(key,before,trace,tick,amount,"committed","Apply");
            }
            catch(Exception error)
            {
                StackEvent(TraceCategory.Stack,"StackRejected",key,trace,tick,r=> {
                    r.phase="rejected";r.reason=error.GetType().Name;r.values=new[]{TraceValue.Integer("requested",amount),TraceValue.Boolean("beforeKnown",before.Known),TraceValue.Integer("before",before.Amount)};
                });
                throw;
            }
        }
        private void ObserveChange(StackKey key,StackSnapshot before,TraceRequestContext trace,long tick,int requested,string phase,string reason)
        {
            if(!TraceActive)return;
            try
            {
                var after=CaptureTrace(key);
                if(!before.Known || !after.Known)return;
                if(!before.Exists && !after.Exists)return;
                var state=TraceState(key,!before.Exists);
                StackEvent(TraceCategory.Stack,"StateObserved",key,trace,tick,r=> {
                    r.values=new[]{TraceValue.Boolean("originKnown",state.OriginKnown),TraceValue.Text("managerId",GameplayTraceHooks.Identity(this)),
                        TraceValue.Text("applierName",key.applierName),TraceValue.Integer("amount",before.Amount),TraceValue.Text("reservation",before.Delay.ToString())};
                },state);
                StackEvent(TraceCategory.Stack,after.Exists?"StackChanged":"StackEnded",key,trace,tick,r=> {
                    r.phase=phase;r.reason=reason;r.values=new[]{TraceValue.Text("applierName",key.applierName),TraceValue.Integer("before",before.Amount),
                        TraceValue.Integer("requested",requested),TraceValue.Integer("after",after.Amount),TraceValue.Integer("appliedDelta",after.Amount-before.Amount),
                        TraceValue.Integer("payloadBefore",before.Payload),TraceValue.Integer("payloadAfter",after.Payload),
                        TraceValue.Text("reservationBefore",before.Delay.ToString()),TraceValue.Text("reservationAfter",after.Delay.ToString()),TraceValue.Boolean("existsAfter",after.Exists)};
                },state);
                if(!before.Delay.Equals(after.Delay))StackEvent(TraceCategory.Time,"ReservationChanged",key,trace,tick,r=> {
                    r.phase=phase;r.reason=reason;r.values=new[]{TraceValue.Text("schedulerId",GameplayTraceHooks.Identity(_scheduler)),
                        TraceValue.Text("reservationBefore",before.Delay.ToString()),TraceValue.Text("reservationAfter",after.Delay.ToString())};
                },state);
                if(before.Buff!=null || after.Buff!=null)ObserveBuff(key,before,after,trace,tick,state,phase,reason);
                if(before.CC!=null || after.CC!=null)StackEvent(TraceCategory.CC,"CCContributionChanged",key,trace,tick,r=> {
                    r.phase=phase;r.reason=reason;r.values=new[]{TraceValue.Text("contributionId",GameplayTraceHooks.Identity(after.CC??before.CC)),
                        TraceValue.Text("action",before.CC==null?"acquire":after.CC==null?"release":"refresh"),
                        TraceValue.Integer("movementBefore",before.Movement),TraceValue.Integer("movementAfter",after.Movement),
                        TraceValue.Integer("attackBefore",before.AttackLocks),TraceValue.Integer("attackAfter",after.AttackLocks),
                        TraceValue.Integer("ownedMovementBefore",before.OwnedMovement),TraceValue.Integer("ownedMovementAfter",after.OwnedMovement),
                        TraceValue.Integer("ownedAttackBefore",before.OwnedAttack),TraceValue.Integer("ownedAttackAfter",after.OwnedAttack),
                        TraceValue.Boolean("canMove",_context.Act.CanMove),TraceValue.Boolean("canAttack",_context.Act.CanAttack)};
                },state);
                if(key.def is VariableDefinition)
                {
                    StackEvent(TraceCategory.VariableSwitch,"VariableVisibilityChanged",key,trace,tick,r=> {
                        r.phase=phase;r.reason=reason;r.values=new[]{TraceValue.Integer("rawBefore",before.RawAmount),TraceValue.Integer("rawAfter",after.RawAmount),
                            TraceValue.Integer("publicBefore",before.PublicAmount),TraceValue.Integer("publicAfter",after.PublicAmount),
                            TraceValue.Boolean("rawPresentAfter",after.Raw),TraceValue.Boolean("publicPresentAfter",after.Visible)};
                    },state);
                    Storage.ObserveTrace((r,k)=>{r.links.ownerId=GameplayTraceHooks.Identity(_context.Owner ? _context.Owner.transform:null);r.links.stateId=GameplayTraceHooks.Identity(GetTraceStateToken(k));},phase,key);
                }
                if(!after.Exists)_traceStates.Remove(key);
            }
            catch {TraceRecorder.Current?.ObservationFailed();}
        }
        private void ObserveBuff(StackKey key,StackSnapshot before,StackSnapshot after,TraceRequestContext trace,long tick,ObservedState state,string phase,string reason)
        {
            StackEvent(TraceCategory.Buff,after.Buff==null?"BuffReleased":"BuffContributionChanged",key,trace,tick,r=> {
                r.phase=phase;r.reason=reason;var effect=after.Buff!=null?after.BuffEffect:before.BuffEffect;
                r.values=new[]{TraceValue.Text("contributionId",GameplayTraceHooks.Identity(after.Buff??before.Buff)),TraceValue.Text("revision",after.Revision.ToString()),
                    TraceValue.Text("effectType",effect.Type.ToString()),TraceValue.Integer("total",after.Amount),
                    TraceValue.Integer("contributionAttackBefore",before.BuffEffect.Attack),TraceValue.Integer("contributionAttackAfter",after.BuffEffect.Attack),
                    TraceValue.Integer("contributionArmorBefore",before.BuffEffect.Armor),TraceValue.Integer("contributionArmorAfter",after.BuffEffect.Armor),
                    TraceValue.Integer("contributionSpeedBefore",before.BuffEffect.Speed),TraceValue.Integer("contributionSpeedAfter",after.BuffEffect.Speed),
                    TraceValue.Integer("gainBefore",before.BuffEffect.GainPercent),TraceValue.Integer("gainAfter",after.BuffEffect.GainPercent),
                    TraceValue.Integer("percentageBefore",before.BuffEffect.Percentage),TraceValue.Integer("percentageAfter",after.BuffEffect.Percentage),
                    TraceValue.Integer("attackBefore",before.Attack),TraceValue.Integer("attackAfter",after.Attack),TraceValue.Integer("armorBefore",before.Armor),TraceValue.Integer("armorAfter",after.Armor),
                    TraceValue.Integer("speedBefore",before.Speed),TraceValue.Integer("speedAfter",after.Speed),TraceValue.Number("apBefore",before.AP),TraceValue.Number("apAfter",after.AP),TraceValue.Number("drBefore",before.DR),TraceValue.Number("drAfter",after.DR)};
            },state);
            var type=after.Buff!=null?after.BuffEffect.Type:before.BuffEffect.Type;
            if(type is EffectType.APBoost or EffectType.DRBoost)StackEvent(TraceCategory.Buff,"PercentageContributionChanged",key,trace,tick,r=> {
                r.phase=phase;r.values=new[]{TraceValue.Text("source","owned"),TraceValue.Text("contributionId",GameplayTraceHooks.Identity(after.Buff??before.Buff)),
                    TraceValue.Text("type",type.ToString()),TraceValue.Integer("before",before.BuffEffect.Percentage),TraceValue.Integer("after",after.BuffEffect.Percentage),
                    TraceValue.Number("effectiveBefore",type==EffectType.DRBoost?before.DR:before.AP),TraceValue.Number("effectiveAfter",type==EffectType.DRBoost?after.DR:after.AP)};
            },state);
        }
        private void ObserveSelection(StackKey key,VariableConsumption receipt,int amount, Diagnostics.Runtime.AttackTrace cause)
        {
            StackEvent(TraceCategory.VariableSwitch,"VariableSelected",key,new TraceRequestContext(cause,"VariableCapture"),_currentTick,r=> {
                r.links.receiptId=GameplayTraceHooks.Identity(receipt);r.links.stateId=GameplayTraceHooks.Identity(GetTraceStateToken(key));
                r.values=new[]{TraceValue.Text("applierName",key.applierName),TraceValue.Integer("capturedAmount",amount),TraceValue.Text("selectionReason","PublicThenOrdinalApplierName")};
            });
        }
        private void ObserveReceiptNoop(VariableConsumption receipt,string reason)
        {
            StackEvent(TraceCategory.VariableSwitch,"ConsumptionChanged",receipt.Key,default,_currentTick,r=> {
                r.phase="noop";r.reason=reason;r.links.receiptId=GameplayTraceHooks.Identity(receipt);
                r.values=new[]{TraceValue.Integer("requested",receipt.Amount),TraceValue.Boolean("consumed",receipt.Consumed)};
            });
        }
        private void ObserveConsumption(VariableConsumption receipt,StackStatus before,int after,DelayId replacement,long tick,string phase, Diagnostics.Runtime.AttackTrace cause)
        {
            var trace=new TraceRequestContext(cause,"Consumption");
            StackEvent(TraceCategory.VariableSwitch,"ConsumptionChanged",receipt.Key,trace,tick,r=> {
                r.phase=phase;r.links.receiptId=GameplayTraceHooks.Identity(receipt);r.links.stateId=GameplayTraceHooks.Identity(GetTraceStateToken(receipt.Key));
                r.values=new[]{TraceValue.Text("operationId",r.links.receiptId),TraceValue.Integer("requested",receipt.Amount),TraceValue.Integer("before",before.Amount),
                    TraceValue.Integer("provisionalAfter",after),TraceValue.Integer("after",phase=="rolledBack"?before.Amount:phase=="discarded"?0:after),
                    TraceValue.Text("reservationBefore",before.DelayId.ToString()),TraceValue.Text("replacement",replacement.ToString()),TraceValue.Boolean("consumed",receipt.Consumed),
                    TraceValue.Text("capturedTick",tick.ToString(System.Globalization.CultureInfo.InvariantCulture))};
            });
            if(TraceActive)try{Storage.ObserveTrace((r,k)=>{r.links.receiptId=GameplayTraceHooks.Identity(receipt);r.links.ownerId=GameplayTraceHooks.Identity(_context.Owner ? _context.Owner.transform:null);r.links.stateId=GameplayTraceHooks.Identity(GetTraceStateToken(k));},phase,receipt.Key);}catch{TraceRecorder.Current?.ObservationFailed();}
        }
        private Dictionary<StackKey,StackSnapshot> CaptureDisposal()
        {
            if(!TraceActive)return null;
            try
            {
                foreach(var request in _collecting)ObserveRequest(request.Key,request.Trace,request.Amount,request.Metadata,request.DurationOverride,"rejected","OwnerDisposed");
                var result=new Dictionary<StackKey,StackSnapshot>();
                foreach(var key in _stackStorage.Keys)result[key]=CaptureTrace(key);
                return result;
            }
            catch{TraceRecorder.Current?.ObservationFailed();return null;}
        }
        private void ObserveDisposal(Dictionary<StackKey,StackSnapshot> before)
        {
            if(before==null)return;
            try
            {
                foreach(var pair in before)ObserveChange(pair.Key,pair.Value,default,_currentTick,0,"batchReleased","OwnerDisposed");
                GameplayTraceHooks.Observe(TraceCategory.Lifetime,default,"OwnerDisposed",r=> {
                    r.links.ownerId=GameplayTraceHooks.Identity(_context.Owner ? _context.Owner.transform:null);r.phase="stackManager";
                    r.values=new[]{TraceValue.Integer("statesBefore",before.Count),TraceValue.Integer("statesAfter",_stackStorage.Count),TraceValue.Integer("queuedAfter",_collecting.Count+_resolving.Count)};
                });
            }
            catch{TraceRecorder.Current?.ObservationFailed();}
        }
        private object GetTraceStateToken(StackKey key)
        {
            if(!TraceActive)return null;
            try{return TraceState(key,false).Token;}catch{TraceRecorder.Current?.ObservationFailed();return null;}
        }
        private void ObserveTrigger(StackKey key,TraceRequestContext trace,long tick,long attempt,string name,string phase,string reason,int amount,int payload,
            Diagnostics.Runtime.AttackTrace execution,object consumedState=null)
        {
            StackEvent(TraceCategory.Trigger,name,key,trace,tick,r=> {
                r.phase=phase;r.reason=reason;r.links.stateId=GameplayTraceHooks.Identity(consumedState??GetTraceStateToken(key));
                r.values=new[]{TraceValue.Text("attemptId",GameplayTraceHooks.Id(attempt)),TraceValue.Integer("threshold",((TriggerableDefinition)key.def).threshold),
                    TraceValue.Integer("amount",amount),TraceValue.Integer("payload",payload),TraceValue.Boolean("retained",phase=="rejected"),
                    TraceValue.Text("newRootId",GameplayTraceHooks.Id(execution.AttackId)),TraceValue.Text("preparedEffectId",GameplayTraceHooks.Id(execution.EffectId)),
                    TraceValue.Text("source","StackDirect")};
            });
        }
        private void ObserveCCNotification(StackKey key,TraceRequestContext trace,ActBridge.CCContribution contribution,long tick)
        {
            StackEvent(TraceCategory.CC,"CCCommittedNotification",key,trace,tick,r=> {
                r.phase="committed";r.values=new[]{TraceValue.Text("contributionId",GameplayTraceHooks.Identity(contribution)),TraceValue.Boolean("attackRestriction",contribution.Attack),
                    TraceValue.Text("pendingCancellationCause",contribution.Attack?"AttackDisabledByCC":null)};
            });
        }
    }
}
