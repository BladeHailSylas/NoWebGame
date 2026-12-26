using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Entities.Core;
using NoWebGame.Moves;

using NoWebGame.Combat.Casting;
using NoWebGame.Diagnostics.Runtime;
using NoWebGame.Entities.Relations;


using UnityEngine;

namespace NoWebGame.Combat.Targeting
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // Unity 메인 스레드에서만 사용합니다. 중첩된 구형 대조군은 바깥 검사에 합산하지 않습니다.
    public sealed class TargetPolicyAudit : System.IDisposable
    {
        private static TargetPolicyAudit active;
        private readonly TargetPolicyAudit previous;
        private readonly string label;
        private readonly System.Collections.Generic.Dictionary<(string source, int version), int> counts = new();
        public int Legacy { get; private set; }
        public int Invalid { get; private set; }
        public int Current { get; private set; }

        public TargetPolicyAudit(string label)
        {
            this.label = label;
            previous = active;
            active = this;
        }

        internal static void Record(string source, TargetPolicy policy)
        {
            var audit = active;
            if (audit == null)
            {
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
                // 개발 플레이어에서는 같은 지점과 버전을 한 번만 출력합니다.
                if (reported.Add((source, policy.Version)))
                    Debug.Log($"TargetPolicy source={source} version={policy.Version}");
#endif
                return;
            }
            var key = (source, policy.Version);
            audit.counts.TryGetValue(key, out var n);
            audit.counts[key] = n + 1;
            if (policy.Version == 0) audit.Legacy++;
            else if (!policy.IsValid) audit.Invalid++;
            else audit.Current++;
        }
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
        private static readonly System.Collections.Generic.HashSet<(string, int)> reported = new();
#endif
        public void RequireCurrent()
        {
            if (Current == 0 || Legacy != 0 || Invalid != 0)
                throw new System.InvalidOperationException($"Policy audit failed {label}: current={Current} legacy={Legacy} invalid={Invalid}");
        }

        public void Dispose()
        {
            active = previous;
            foreach (var entry in counts)
                Debug.Log($"PolicyAudit {label} source={entry.Key.source} version={entry.Key.version} count={entry.Value}");
            Debug.Log($"PolicyAudit {label} current={Current} legacy={Legacy} invalid={Invalid}");
        }
    }
#endif

    /// <summary>이행 기간에만 별도 인터페이스를 둡니다. 구형/외부 Mechanism은 명시적으로 Legacy입니다.</summary>
    public interface IRelativeTargeting
    {
        TargetPolicy Targeting { get; }
    }

    /// <summary>관계 비트를 물리 LayerMask로 넘기지 않는 요청별 설정입니다. 0은 미변환, 1은 상대 관계입니다.</summary>
    public readonly struct TargetPolicy
    {
        public const int CurrentVersion = 1;
        public readonly int Version;
        public readonly TargetRelationMask Relations;
        public bool IsRelative => Version != 0;
        // 분기 결과는 유지하고 Trace 활성화 여부와 독립적으로 실제 선택만 집계합니다.
        public bool UsesRelative(string source)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            TargetPolicyAudit.Record(source, this);
#endif
            return IsRelative;
        }

        public bool IsValid => Version == CurrentVersion && TargetRelationMasks.IsValid(Relations);
        // 자식 Collider의 Layer는 소속 Layer와 다를 수 있으므로 물리 후보는 넓게 수집합니다.
        public const int CandidateLayers = Physics2D.AllLayers;
        public static int WallLayers => LayerMask.GetMask("Walls&Obstacles");
        public TargetPolicy(int version, TargetRelationMask relations) { Version = version; Relations = relations; }
        public static TargetPolicy From(INewMechanism mechanism) =>
            mechanism is IRelativeTargeting relative ? relative.Targeting : default;
        public bool Allows(Transform caster, Entity target) => IsValid && EntityIdentity.IsValid(target) &&
            TargetRelationMasks.Allows(Relations, EntityRelationResolver.Resolve(EntityOf(caster), target));
        public static Entity EntityOf(Transform transform) => transform ? transform.GetComponentInParent<Entity>(true) : null;
        public static Entity EntityOf(Collider2D collider) => collider ? collider.GetComponentInParent<Entity>(true) : null;

        /// <summary>이미 선택된 Entity의 직접 효과에만 적용합니다. 좌표/제어 노드를 일괄 차단하지 않습니다.</summary>
        public static bool AllowEffect(CastContext ctx)
        {
            var policy = From(ctx.Mech);
            if (!policy.UsesRelative("AllowEffect")) return true;
            var allowed = ctx.Target.Kind == TargetKind.Entity && policy.Allows(ctx.Caster, ctx.Target.Entity);
            GameplayTraceHooks.Observe(TraceCategory.Mechanism,ctx.Trace,"EffectHit",r=> {
                r.phase="targetPolicy";r.reason=allowed?"Allowed":"TargetRelationOrValidity";
                r.links.targetId=GameplayTraceHooks.Identity(ctx.Target.Entity ? ctx.Target.Entity.transform : null);
                r.values=new[]{TraceValue.Boolean("allowed",allowed),TraceValue.Integer("policyVersion",policy.Version),TraceValue.Text("relations",policy.Relations.ToString())};
            });
            if (!allowed) AttackLog.Write(ctx.Trace, "EffectRejected", $"reason=TargetRelationOrValidity target={ctx.Target} relations={policy.Relations} version={policy.Version}");
            return allowed;
        }
        public static void CopyAffiliation(Transform caster, Entity summon)
        {
            var source = EntityOf(caster);
            if (!summon) return;
            // 정보 없는 소환자를 You로 추측하지 않습니다. Default+Legacy는 Unknown입니다.
            summon.RelationProfile = source ? source.RelationProfile : EntityRelationProfile.LegacyLayer;
            summon.gameObject.layer = source ? source.gameObject.layer : 0;
        }
    }
}
