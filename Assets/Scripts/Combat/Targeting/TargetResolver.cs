using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Combat.Actions;
using NoWebGame.Entities.Core;
using NoWebGame.Input;
using NoWebGame.Combat.Spatial;
using NoWebGame.Moves;
using NoWebGame.Combat.Targeting;
using NoWebGame.Diagnostics.Runtime;
using NoWebGame.Systems.Data;





using UnityEngine;


namespace NoWebGame.Combat.Targeting
{
    /// <summary>
    /// TargetResolver의 입력 데이터 (시전자, 사거리, 모드 등)
    /// </summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "PlayerScripts.Skills", "Assembly-CSharp", "TargetRequest")]
    public readonly struct TargetRequest
    {
        public readonly AttackTrace Trace;
        public readonly Transform Caster;
        public readonly float MinRange;
        public readonly float MaxRange;
        public readonly TargetMode Mode;
        public readonly LayerMask TargetMask;
        public readonly TargetPolicy Targeting;
        public readonly FixedVector2 CasterPos;
        public readonly Vector2? WorldPoint;
        public readonly Vector2 WorldOrigin;

        public TargetRequest(Transform caster, float minRange, float maxRange, TargetMode mode, LayerMask targetMask, AttackTrace trace = default, TargetPolicy targeting = default, Vector2? worldPoint = null)
        {
            Trace = trace;
            Targeting = targeting;
            Caster = caster;
            MinRange = minRange;
            MaxRange = maxRange;
            Mode = mode;
            TargetMask = targetMask;
            WorldPoint = worldPoint;
            WorldOrigin = caster.position;
            CasterPos = new FixedVector2(WorldOrigin);
        }
    }
    /// <summary>
    /// TargetResolver의 반환 결과 (타깃 / 앵커 / 감지 여부)
    /// </summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "PlayerScripts.Skills", "Assembly-CSharp", "TargetResolveResult")]
    public readonly struct TargetResolveResult
    {
        public readonly SkillTarget Target;
        public readonly FixedVector2 Anchor;
        public readonly bool Found;
        // 미발견은 Detect의 정상 분기입니다. 잘못된 요청만 준비 단계에서 거절합니다.
        public readonly string RequestError;
        public readonly Vector2? MovementOffset;

        public TargetResolveResult(SkillTarget target, FixedVector2 anchor, bool found, string requestError = null, Vector2? movementOffset = null)
        {
            Target = target;
            Anchor = anchor;
            Found = found;
            RequestError = requestError;
            MovementOffset = movementOffset;
        }
    }

    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "PlayerScripts.Skills", "Assembly-CSharp", "TargetResolver")]
[DisallowMultipleComponent]
    public partial class TargetResolver : MonoBehaviour
    {
        [Header("Dependencies")] [Tooltip("커서 위치를 감지할 CursorResolver 모듈")]
        public CursorResolver cursorResolver;

        [Tooltip("디버그 로그 출력")] public bool debugLog = true;

        public TargetResolveResult ResolveTarget(TargetRequest request)
        {
            GameplayTraceHooks.TargetQuery(request,"query");
            if (UsesEntitySelection(request.Mode)) return ResolveEntitySelection(request);
            if (request.Mode == TargetMode.TowardsMovement) return ResolveMovement(request);
            if (request.Mode == TargetMode.TowardsCoordinate)
            {
                AttackLog.Write(request.Trace, "TargetQuery", $"mode={request.Mode} point={request.WorldPoint}");
                return ResolvePoint(request, request.WorldPoint);
            }
            if (request.Targeting.UsesRelative("TargetResolver.ResolveTarget")) return ResolveRelative(request);
            AttackLog.Write(request.Trace, "TargetQuery", $"mode={request.Mode} queryLayers={request.TargetMask.value} min={request.MinRange} max={request.MaxRange}");
            switch (request.Mode)
            {
                case TargetMode.TowardsEntity:
                {
                    return ResolveTowardsEntity(request);
                }

                case TargetMode.TowardsCursor:
                {
                    return ResolveTowardsCursor(request);
                }
                case TargetMode.TowardsSelf:
                {
                    // Legacy Self는 Entity가 없는 Transform도 Position으로 허용합니다.
                    SkillTarget self = request.Caster;
                    GameplayTraceHooks.TargetQuery(request, "selected", "Allowed", self.Entity, point: request.WorldOrigin);
                    return new TargetResolveResult(self, request.CasterPos, true);
                }
                default:
                {
                    AttackLog.Write(request.Trace, "TargetRejected", $"reason=UnsupportedMode mode={request.Mode}");
                    return new TargetResolveResult(default, request.CasterPos, false);
                }
            }
        }
        private static bool UsesEntitySelection(TargetMode mode) =>
            mode is TargetMode.TowardsCaster or TargetMode.TowardsOwner or TargetMode.AutoDetection;

        // 일반 명령과 Detect는 같은 상대 정책과 시전자 검사를 거칩니다.
        private static TargetResolveResult ResolveEntitySelection(TargetRequest request)
        {
            TargetResolveResult Reject(string reason, bool invalid = false, Entity candidate = null)
            {
                GameplayTraceHooks.TargetQuery(request, "rejected", reason, candidate);
                AttackLog.Write(request.Trace, "TargetRejected", $"mode={request.Mode} reason={reason}");
                return new TargetResolveResult(default, request.CasterPos, false, invalid ? reason : null);
            }

            AttackLog.Write(request.Trace, "TargetQuery", $"mode={request.Mode} relations={request.Targeting.Relations}");
            var automatic = request.Mode == TargetMode.AutoDetection;
            if (!request.Targeting.IsValid)
                return Reject(automatic ? "InvalidAutoDetectionPolicy" : "InvalidReferencePolicy", true);
            var caster = TargetPolicy.EntityOf(request.Caster);
            if (!caster || !caster.isActiveAndEnabled) return Reject("InvalidCaster", true);

            var target = caster;
            if (automatic)
            {
                // FindNearest는 설정 오류와 후보 부재 모두 null을 반환하므로 범위를 먼저 검증합니다.
                if (!EntityAttackSelection.ValidRange(request.MinRange, request.MaxRange))
                    return Reject("InvalidRange", true);
                target = EntityAttackSelection.FindNearest(caster, request.Targeting.Relations,
                    request.MinRange, request.MaxRange);
                if (!target) return Reject("NoCandidate");
            }
            else if (request.Mode == TargetMode.TowardsOwner)
            {
                // 소유권은 한 단계만 따라갑니다. 소유자가 없어도 자기 자신으로 대체하지 않습니다.
                if (!caster.Owner) return Reject("OwnerMissing");
                target = TargetPolicy.EntityOf(caster.Owner);
                if (!target || target == caster) return Reject("InvalidOwner", true);
            }
            if (!EntityIdentity.IsValid(target)) return Reject("InvalidEntity", candidate: target);
            if (!request.Targeting.Allows(request.Caster, target)) return Reject("RelationDenied", candidate: target);
            GameplayTraceHooks.TargetQuery(request, "selected", "Allowed", target);
            AttackLog.Write(request.Trace, "TargetResolved", $"entity={AttackLog.Identity(target)}");
            return new TargetResolveResult(SkillTarget.ForEntity(target), new FixedVector2(target.transform.position), true);
        }

        private TargetResolveResult ResolveTowardsEntity(TargetRequest req)
        {
            // 커서 위치에서 Collider 검색
            var screenPos = UnityEngine.Input.mousePosition;
            var worldPos = Camera.main.ScreenToWorldPoint(screenPos);
            worldPos.z = 0f;
            var hit = Physics2D.OverlapPoint(worldPos, req.TargetMask);
            if (!hit)
            {
                GameplayTraceHooks.TargetQuery(req,"rejected","NoCollider",point:worldPos);
                AttackLog.Write(req.Trace, "TargetRejected", $"reason=NoCollider queryLayers={req.TargetMask.value} point={worldPos}");
                return new TargetResolveResult(default, req.CasterPos, false);
            }

            var entity = EntityIdentity.FromCollider(hit);
            if (!EntityIdentity.IsValid(entity)) { GameplayTraceHooks.TargetQuery(req,"rejected","InvalidEntity",entity,point:worldPos); AttackLog.Write(req.Trace, "TargetRejected", $"reason=InvalidEntity entity={AttackLog.Identity(entity)} collider={AttackLog.Identity(hit)}"); return new TargetResolveResult(default, req.CasterPos, false); }

            // 사거리 계산
            var distance = Vector2.Distance(req.CasterPos.AsVector2, entity.transform.position);
            if (distance > req.MaxRange || distance < req.MinRange)
            {
                GameplayTraceHooks.TargetQuery(req,"rejected","Range",entity,point:worldPos,distance:distance);
                AttackLog.Write(req.Trace, "TargetRejected", $"reason=Range distance={distance} min={req.MinRange} max={req.MaxRange}");
                return new TargetResolveResult(default, req.CasterPos, false);
            }

            if (!entity.targetable)
            {
                if(debugLog) Debug.Log("[TargetResolver] 타깃 불가능한 엔터티");
                return new TargetResolveResult(default, req.CasterPos, false);
            }
            GameplayTraceHooks.TargetQuery(req,"selected","Allowed",entity,point:worldPos,distance:distance);
            AttackLog.Write(req.Trace, "TargetResolved", $"entity={AttackLog.Identity(entity)} distance={distance}");

            return new TargetResolveResult(
                SkillTarget.ForEntity(entity),
                FixedVector2.FromVector2(entity.transform.position),
                true);
        }
        private TargetResolveResult ResolveTowardsCursor(TargetRequest req)
        {
            if (!cursorResolver || !cursorResolver.TryGetCursorWorld(out var cursorWorld, out _))
            {
                GameplayTraceHooks.TargetQuery(req, "rejected", "CursorUnavailable");
                AttackLog.Write(req.Trace, "TargetRejected", "reason=CursorUnavailable");
                return new TargetResolveResult(default, req.CasterPos, false);
            }
            return ResolvePoint(req, cursorWorld);
        }

        private static TargetResolveResult ResolveMovement(TargetRequest req)
        {
            AttackLog.Write(req.Trace, "TargetQuery", $"mode={req.Mode} max={req.MaxRange}");
            TargetResolveResult Reject(string reason, bool miss = false)
            {
                GameplayTraceHooks.TargetQuery(req, "rejected", reason);
                AttackLog.Write(req.Trace, "TargetRejected", $"reason={reason}");
                return new TargetResolveResult(default, req.CasterPos, false, miss ? null : reason);
            }

            if (!EntityAttackSelection.ValidRange(req.MinRange, req.MaxRange)) return Reject("InvalidRange");
            var input = req.Caster.GetComponent<IMovementInputSource>()?.MovementInput;
            if (!input.HasValue) return Reject("MovementInputUnavailable");
            var direction = input.Value;
            if (!BasePositionResolver.Finite(direction) || !BasePositionResolver.Finite(direction.sqrMagnitude))
                return Reject("NonFiniteMovementInput");
            // Mover와 동일한 정지 기준입니다. 속도와 아날로그 강도는 거리에 관여하지 않습니다.
            if (direction.sqrMagnitude <= 1e-6f) return Reject("MovementStopped", miss: true);

            // 0 사거리도 유효합니다. 실제 방향이 필요한지는 Destination 처리 후에 결정됩니다.
            var offset = direction.normalized * req.MaxRange;
            var point = req.WorldOrigin + offset;
            if (!BasePositionResolver.Finite(point)) return Reject("NonFiniteMovementTarget");
            GameplayTraceHooks.TargetQuery(req, "selected", "Allowed", point: point);
            AttackLog.Write(req.Trace, "TargetResolved", $"mode={req.Mode} offset={offset} point={point}");
            return new TargetResolveResult(SkillTarget.At(point), new FixedVector2(point), true, movementOffset: offset);
        }

        private static TargetResolveResult ResolvePoint(TargetRequest req, Vector2? point)
        {
            var result = SelectWorldPoint(req.Mode, req.WorldOrigin, point, req.MinRange, req.MaxRange, out var reason);
            GameplayTraceHooks.TargetQuery(req, result.Found ? "selected" : "rejected", reason,
                point: point.HasValue && BasePositionResolver.Finite(point.Value) ? point : null);
            AttackLog.Write(req.Trace, result.Found ? "TargetResolved" : "TargetRejected", $"mode={req.Mode} reason={reason}");
            return result;
        }

        // 좌표는 요청한 점을 그대로 사용합니다. 커서만 허용 거리로 보정합니다.
        // 동일점 판정 전에 FixedVector2로 반올림하면 없는 방향이 생길 수 있습니다.
        internal static TargetResolveResult SelectWorldPoint(TargetMode mode, Vector2 origin, Vector2? point,
            float min, float max, out string reason)
        {
            reason = null;
            var selected = point.GetValueOrDefault();
            if (!EntityAttackSelection.ValidRange(min, max)) reason = "InvalidRange";
            else if (!point.HasValue) reason = "MissingCoordinate";
            else if (!BasePositionResolver.Finite(origin) || !BasePositionResolver.Finite(selected))
                reason = "NonFiniteCoordinate";
            else
            {
                var delta = selected - origin;
                var distance = delta.magnitude;
                if (!BasePositionResolver.Finite(distance)) reason = "NonFiniteDistance";
                else if (distance < min || distance > max)
                {
                    if (mode == TargetMode.TowardsCoordinate) reason = "CoordinateOutOfRange";
                    else if (distance == 0f) reason = "CursorDirectionUndefined";
                    else selected = origin + delta / distance * Mathf.Clamp(distance, min, max);
                }
            }
            if (reason != null)
            {
                // 방향 없는 커서는 정상 미발견입니다. 잘못된 명시 좌표는 Detect도 거절합니다.
                var error = reason == "CursorDirectionUndefined" ? null : reason;
                return new TargetResolveResult(default, default, false, error);
            }
            reason = "Allowed";
            return new TargetResolveResult(SkillTarget.At(selected), new FixedVector2(selected), true);
        }

        public TargetResolveResult Detect(Transform caster, DetectMechanism detect, AttackTrace trace = default,
            Vector2? worldPoint = null)
        {
            var request = new TargetRequest(caster, detect.MinRange, detect.MaxRange, detect.requiredMode,
                detect.Mask, trace, detect.Targeting, worldPoint);
            // 공통 진입점이 query를 기록하므로 중복 기록하지 않습니다.
            if (UsesEntitySelection(request.Mode) || request.Mode is TargetMode.TowardsCoordinate or TargetMode.TowardsMovement)
                return ResolveTarget(request);
            GameplayTraceHooks.TargetQuery(request,"query");
            if (request.Targeting.UsesRelative("TargetResolver.Detect")) return ResolveRelative(request);
            TargetResolveResult result;
            switch (request.Mode)
            {
                case TargetMode.TowardsEntity:
                {
                    result = ResolveTowardsEntity(request);
                    break;
                }

                case TargetMode.TowardsCursor:
                {
                    result = ResolveTowardsCursor(request);
                    break;
                }

                default:
                {
                    if (request.Mode == TargetMode.TowardsSelf)
                        GameplayTraceHooks.TargetQuery(request, "rejected", "UnsupportedMode");
                    AttackLog.Write(request.Trace, "TargetRejected", $"reason=UnsupportedMode mode={request.Mode}");
                    return new TargetResolveResult(default, new FixedVector2(0, 0), false);
                }
            }
            // 컴포넌트 조건은 DetectMechanism에서 검사합니다.
            // 조건 불일치 때문에 탐색한 Target을 버리면 실패 Chain이 이를 상속할 수 없습니다.
            return result;
        }
    }
}
