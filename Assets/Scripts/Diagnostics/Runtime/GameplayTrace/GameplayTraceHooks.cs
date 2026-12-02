using System;
using System.Globalization;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Spatial;
using NoWebGame.Combat.Targeting;
using NoWebGame.Entities.Core;
using UnityEngine;
using GameTime = NoWebGame.Systems.Time.Time;

namespace NoWebGame.Diagnostics.Runtime.GameplayTrace
{
    /// <summary>관측용 읽기/DTO 생성까지 예외를 격리합니다. 게임 분기에는 반환값을 사용하지 않습니다.</summary>
    public static class GameplayTraceHooks
    {
        public static string Id(long value) => value == 0 ? null : value.ToString(CultureInfo.InvariantCulture);
        public static string Identity(object value)
        {
            try
            {
                var session=TraceRecorder.Current;var id=session?.Identity(value);
                // 설정 OnEnable보다 Entity Awake가 앞선 경우에도 첫 사용 시 신원을 남깁니다.
                // ID를 먼저 등록하므로 Entity() 내부 Identity 호출은 다시 관측하지 않습니다.
                if(id!=null && value is Transform transform && transform && transform.TryGetComponent<Entity>(out var entity) && session.FirstEntityObservation(id))
                    Entity(entity,"observed");
                return id;
            }
            catch { TraceRecorder.Current?.ObservationFailed(); return null; }
        }
        public static TraceClock Clock()
        {
            var ticker = GameTime.Ticker;
            return ticker == null ? default : new TraceClock(ticker.TickCount, Identity(ticker));
        }
        public static TraceLinks Links(AttackTrace trace) => new() {
            rootId=Id(trace.AttackId), requestId=Id(trace.AttackId), commandId=Id(trace.CommandId),
            parentCommandId=Id(trace.ParentCommandId), effectId=Id(trace.EffectId), damageId=Id(trace.DamageId),
            causedByEffectId=Id(trace.CausedByEffectId), actorId=trace.TraceSessionId==TraceRecorder.Current?.SessionId?trace.ActorLifeId:null };
        public static void Observe(TraceCategory category, AttackTrace trace, string name, Action<TraceRecord> capture, TraceClock? clock=null)
        {
            try
            {
                // Category만 검사합니다. 대상 ID는 capture에서 정해지므로 actor filter는 Record가 적용합니다.
                if (TraceRecorder.Current?.CanObserve(category) != true) return;
                TraceProfiling.Begin();
                try
                {
                    var record = new TraceRecord { eventName=name, phase="observed", links=Links(trace) };
                    capture(record);
                    TraceRecorder.Record(category, record, clock??Clock());
                }
                finally {TraceProfiling.End();}
            }
            catch { TraceRecorder.Current?.ObservationFailed(); }
        }
        public static TraceValue Position(string name, Vector2? position, bool x)
        {
            var value=TraceValue.Number(name+(x?".x":".y"), position.HasValue?(x?position.Value.x:position.Value.y):0);
            value.known=position.HasValue; return value;
        }
        public static void Target(AttackTrace trace, SkillTarget target, string mode, TargetPolicy policy, int layers, string phase)
        {
            Observe(TraceCategory.CastCommit,trace,"TargetPrepared",r=> {
                r.phase=phase; r.links.targetId=Identity(target.Entity ? target.Entity.transform : null);
                Vector2? position=target.TryGetPosition(out var p)?p:null;
                r.values=new[]{TraceValue.Text("mode",mode),TraceValue.Text("targetKind",target.Kind.ToString()),
                    TraceValue.Integer("targetPolicyVersion",policy.Version),TraceValue.Text("targetRelations",policy.Relations.ToString()),TraceValue.Integer("legacyLayers",layers), TraceValue.Boolean("originDeferred",true),Position("selectedPosition",position,true),Position("selectedPosition",position,false)};
            });
        }
        public static void TargetQuery(TargetRequest request,string phase,string reason=null,Entity target=null,int candidates=-1,Vector2? point=null,float? distance=null)
        {
            Observe(TraceCategory.CastCommit,request.Trace,"TargetPrepared",r=> {
                r.phase=phase;r.reason=reason;r.links.targetId=Identity(target ? target.transform : null);
                r.values=new[]{TraceValue.Text("mode",request.Mode.ToString()),TraceValue.Integer("policyVersion",request.Targeting.Version),
                    TraceValue.Text("relations",request.Targeting.Relations.ToString()),TraceValue.Integer("queryLayers",request.Targeting.IsRelative?TargetPolicy.CandidateLayers:request.TargetMask.value),
                    TraceValue.Number("minRange",request.MinRange),TraceValue.Number("maxRange",request.MaxRange),TraceValue.Integer("candidateCount",candidates),
                    Position("queryPoint",point,true),Position("queryPoint",point,false),new TraceValue{name="distance",kind="number",number=distance??0,known=distance.HasValue}};
            });
        }
        public static void Spatial(CastContext ctx, DestinationSettings settings, BasePositionInputs inputs, Vector2? destination, SpatialFailure failure)
        {
            Observe(TraceCategory.Mechanism,ctx.Trace,"SpatialPrepared",r=> {
                r.phase=failure==SpatialFailure.None?"prepared":"rejected"; r.reason=failure.ToString();
                r.links.targetId=Identity(ctx.Target.Entity ? ctx.Target.Entity.transform : null);
                r.values=new[]{TraceValue.Text("mode",ctx.Mode.ToString()),TraceValue.Text("policy",settings.mode.ToString()),
                    TraceValue.Boolean("destinationEnabled",settings.mode!=DestinationMode.Disabled),
                    TraceValue.Text("anchor",settings.position.anchor.ToString()),TraceValue.Text("direction",settings.position.direction.ToString()),
                    TraceValue.Number("angle",settings.position.angleDegrees),TraceValue.Number("distance",settings.position.distance),
                    Position("origin",inputs.Origin,true),Position("origin",inputs.Origin,false),Position("destination",destination,true),Position("destination",destination,false),
                    Position("inputCaster",inputs.Caster,true),Position("inputCaster",inputs.Caster,false),Position("inputTarget",inputs.InputTarget,true),Position("inputTarget",inputs.InputTarget,false),
                    Position("inputExit",inputs.Exit,true),Position("inputExit",inputs.Exit,false)};
            });
        }
        public static void Execution(CastContext ctx, string phase, string reason=null)
        {
            Observe(TraceCategory.Mechanism,ctx.Trace,phase=="started"?"ExecutionStarted":"ExecutionFinished",r=> {
                r.phase=phase;r.reason=reason;r.links.targetId=Identity(ctx.Target.Entity ? ctx.Target.Entity.transform : null);
                r.values=new[]{TraceValue.Text("sourceKind",ctx.Source),TraceValue.Text("mechanismType",ctx.Mech?.GetType().FullName),
                    TraceValue.Boolean("effectCompletionNotImplied",true)};
            });
        }
        public static void Effect(CastContext ctx, UnityEngine.Object instance, string phase, string reason, Vector2 position, int life=0, bool publish=false, string endKind=null)
        {
            Observe(TraceCategory.Mechanism,ctx.Trace,phase=="started"?"EffectStarted":"EffectEnded",r=> {
                r.phase=phase;r.reason=reason;r.links.ownerId=Identity(ctx.Caster);
                r.values=new[]{TraceValue.Text("effectInstanceId",Identity(instance)),TraceValue.Text("source",ctx.Source),TraceValue.Integer("lifetime",life),
                    Position("position",position,true),Position("position",position,false),TraceValue.Boolean("publish",publish),TraceValue.Text("endKind",endKind)};
            });
        }
        public static void Reservation(AttackTrace trace,object scheduler,object owner,NoWebGame.Systems.Time.DelayId id,string phase,string reason)
        {
            Observe(TraceCategory.Time,trace,"ReservationChanged",r=> {
                r.phase=phase;r.reason=reason;r.links.ownerId=Identity(owner);
                r.values=new[]{TraceValue.Text("schedulerId",Identity(scheduler)),TraceValue.Text("reservationId",id.ToString())};
            });
        }
        public static void Input(UnityEngine.Object actor,string slot,string phase)
        {
            Observe(TraceCategory.InputAI,default,"InputObserved",r=> {
                r.links.actorId=Identity(actor);r.values=new[]{TraceValue.Text("slot",slot),TraceValue.Text("inputPhase",phase),TraceValue.Text("source","PlayerInputSystem")};
            });
        }
        public static void Entity(Entity entity, string phase)
        {
            Observe(TraceCategory.Lifetime,default,phase=="observed"?"EntityObserved":"EntityLifecycle",r=> {
                r.phase=phase;r.links.ownerId=Identity(entity.transform);
                r.values=new[]{TraceValue.Text("entityLifeId",r.links.ownerId),TraceValue.Text("name",entity.name),
                    TraceValue.Integer("instanceId",entity.GetInstanceID()),TraceValue.Integer("transformInstanceId",entity.transform.GetInstanceID()),
                    TraceValue.Integer("layer",entity.gameObject.layer),TraceValue.Text("relationProfile",entity.RelationProfile.ToString())};
            });
        }
    }
}
