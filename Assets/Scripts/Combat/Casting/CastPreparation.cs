using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Moves;
using NoWebGame.Combat.Targeting;
using NoWebGame.Diagnostics.Runtime;




namespace NoWebGame.Combat.Casting
{
    public enum CastPreparationState
    {
        // 외부 직접 명령과 Chain은 기존 실행 직전 탐색 계약을 사용합니다.
        Deferred = 0,
        RootTargetPrepared = 1
    }

    /// <summary>
    /// Target 선택만 담당합니다. 비용, Delay 등록, Origin 및 Destination 준비는 수행하지 않습니다.
    /// PrepareCast(Hold 준비)가 아니라 Attacker가 실제 공격 입력을 처리할 때 사용합니다.
    /// </summary>
    public sealed class CastPreparation
    {
        private readonly TargetResolver _resolver;
        public CastPreparation(TargetResolver resolver) { _resolver = resolver; }

        public bool TryPrepareRoot(in SkillCommand request, out SkillCommand prepared, out string reason)
        {
            prepared = request;
            if (request.Preparation == CastPreparationState.RootTargetPrepared)
            { reason = "AlreadyPrepared"; return true; }
            if (!TryResolveDeferred(request, out var target, out var mode, out var offset, out reason)) return false;
            prepared = request.WithPreparedTarget(target, mode, offset);
            GameplayTraceHooks.Target(prepared.Trace,target,mode.ToString(),prepared.Targeting,prepared.Mask.value,"root");
            AttackLog.Write(prepared.Trace, "TargetPrepared", $"target={target} mode={mode} origin=Deferred commit=NotPerformed");
            return true;
        }

        internal bool TryResolveDeferred(in SkillCommand cmd, out SkillTarget target, out TargetMode mode, out UnityEngine.Vector2? offset, out string reason)
        {
            offset = null; target = cmd.Target; mode = cmd.TargetMode; reason = "Allowed";
            if (!cmd.Caster || cmd.Mech == null) { reason = "MissingCasterOrMechanism"; return false; }
            // 상속된 Target은 기존 우선순위를 유지하되, 별도의 입력과 섞지 않습니다.
            var selectionMode = cmd.Mech is DetectMechanism gate ? gate.requiredMode : mode;
            // 미해결 Entity 요청은 Resolver에서 거절 사유와 query 쌍을 기록합니다.
            if (!cmd.Targeting.IsValid && (target.IsResolved || cmd.ExplicitTarget != null ||
                selectionMode is TargetMode.TowardsCoordinate or TargetMode.TowardsMovement))
            { reason = "InvalidPolicy"; return false; }
            if (cmd.WorldPoint.HasValue && (selectionMode != TargetMode.TowardsCoordinate ||
                target.IsResolved || cmd.ExplicitTarget != null))
            { reason = "ConflictingCoordinateInput"; return false; }
            if (cmd.ExplicitTarget != null && selectionMode == TargetMode.TowardsCoordinate)
            { reason = "UnsupportedExplicitTargetMode"; return false; }
            if (cmd.ExplicitTarget != null)
            {
                reason = cmd.ExplicitTarget.Validate(cmd.Caster, cmd.Mech);
                AttackLog.Write(cmd.Trace, "TargetValidation", $"result={reason} {cmd.ExplicitTarget.Describe(cmd.Mech)}");
                if (reason != "Allowed") return false;
                if (!target.Matches(cmd.ExplicitTarget.Target)) { reason = "CommandTargetMismatch"; return false; }
            }
            if (target.IsResolved) return true;
            if (!_resolver) { reason = "MissingTargetResolver"; return false; }
            if (cmd.Mech is DetectMechanism detect)
            {
                var detection = _resolver.Detect(cmd.Caster, detect, cmd.Trace, cmd.WorldPoint);
                if (detection.RequestError != null) { reason = detection.RequestError; return false; }
                target = detection.Target;
                offset = detection.MovementOffset;
                mode = detect.requiredMode;
                // 미발견을 발동 거부로 바꾸지 않습니다. 실행 시 onNotFound로 전달합니다.
                return true;
            }
            var request = new TargetRequest(cmd.Caster, cmd.Mech.MinRange, cmd.Mech.MaxRange,
                mode, cmd.Mask, cmd.Trace, cmd.Targeting, cmd.WorldPoint);
            var result = _resolver.ResolveTarget(request);
            if (!result.Found) { reason = result.RequestError ?? "TargetNotFound"; return false; }
            target = result.Target;
            offset = result.MovementOffset;
            return true;
        }

        internal static string ValidatePrepared(in SkillCommand cmd)
        {
            if (!cmd.Caster || cmd.Mech == null) return "MissingCasterOrMechanism";
            if (!cmd.Targeting.IsValid) return "InvalidPolicy";
            if (cmd.ExplicitTarget != null)
            {
                var reason = cmd.ExplicitTarget.ValidateExecution(cmd.Caster, cmd.Mech);
                if (reason != "Allowed") return reason;
                if (!cmd.Target.Matches(cmd.ExplicitTarget.Target)) return "CommandTargetMismatch";
            }
            // Detect는 무효 Entity와 미발견도 실패 분기로 처리하는 제어 노드입니다.
            if (cmd.Mech is DetectMechanism) return "Allowed";
            if (!cmd.Target.IsValid) return "PreparedTargetLost";
            if (cmd.Target.Kind == TargetKind.Entity && (!cmd.Targeting.AcceptsVersion("Prepared") ||
                !cmd.Targeting.Allows(cmd.Caster, cmd.Target.Entity))) return "PreparedTargetRelationMismatch";
            // 선택 사거리는 다시 검사하지 않습니다. 실제 공격/이동 제한은 Mechanism이 유지합니다.
            return "Allowed";
        }
    }
}
