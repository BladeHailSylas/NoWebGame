using System;
using NoWebGame.Entities.Relations;

namespace NoWebGame.Combat.Stats
{
    public enum GainResource { Health = 1, Shield, SpecialShield, Mana }
    internal enum GainStatus { Applied = 1, AcceptedZero, Rejected, Discarded }
    public enum GainReason { None, InvalidResource, InvalidAmount, OutOfRange, Dead, WrongClock, Lifetime, Released, Unsupported, MissingSource, InvalidTarget, RelationDenied, PermissionDenied }

    // 접수 시점의 보정률을 복사한다. 수치 계산에는 살아 있는 시전자 참조가 필요 없다.
    internal readonly struct GainData
    {
        internal readonly GainResource Resource;
        internal readonly int Amount, ProviderPercent, ReceiverPercent;

        // 수치 판정에는 접수 당시 관계와 식별값만 사용한다. 후속 문맥은 수치 판정과 분리한다.
        internal readonly EntityRelation Relation;
        internal readonly int SourceId;
        internal readonly GainFollowUp Follow;

        internal GainData(GainResource resource, int amount, int providerPercent = 0, int receiverPercent = 0,
            EntityRelation relation = EntityRelation.Unknown, int sourceId = 0, GainFollowUp follow = null)
        {
            Resource = resource;
            Amount = amount;
            ProviderPercent = providerPercent;
            ReceiverPercent = receiverPercent;
            Relation = relation;
            SourceId = sourceId; Follow = follow;
        }

        internal GainReason Adjust(out int adjusted)
        {
            adjusted = 0;
            if (Amount <= 0) return GainReason.InvalidAmount;
            switch (Resource)
            {
                case GainResource.Mana:
                case GainResource.SpecialShield:
                    adjusted = Amount;
                    return GainReason.None;
                case GainResource.Health:
                case GainResource.Shield:
                    // int 최대 입력 세 개의 곱도 decimal 범위 안이다. 마지막에 한 번만 내린다.
                    decimal value = decimal.Floor(Amount * Math.Max(0m, 100m + ProviderPercent)
                        * Math.Max(0m, 100m + ReceiverPercent) / 10000m);
                    if (value > int.MaxValue) return GainReason.OutOfRange;
                    adjusted = (int)value;
                    return GainReason.None;
                default:
                    return GainReason.InvalidResource;
            }
        }
    }

    // 같은 시계 안에서만 유일한 번호다. 접수 성공은 최종 적용 성공과 별개다.
    public readonly struct GainReceipt
    {
        public readonly long Id, ReceivedTick;
        public readonly GainReason Reason;
        public bool Queued => Id > 0 && Reason == GainReason.None;

        internal GainReceipt(long id, long tick, GainReason reason)
        { Id = id; ReceivedTick = tick; Reason = reason; }
    }

    internal readonly struct GainResult
    {
        internal readonly GainReceipt Receipt;
        internal readonly GainResource Resource;
        internal readonly GainStatus Status;
        public readonly GainReason Reason;
        internal readonly int Requested, Applied, Overflow;
        internal readonly int? Adjusted, Before, After;
        internal bool Success => Status == GainStatus.Applied || Status == GainStatus.AcceptedZero;

        internal GainResult(GainReceipt receipt, GainData data, GainStatus status, GainReason reason,
            int? adjusted = null, int? before = null, int applied = 0)
        {
            Receipt = receipt; Resource = data.Resource; Requested = data.Amount;
            Status = status; Reason = reason; Adjusted = adjusted;
            Before = before; After = before + applied; Applied = applied;
            Overflow = adjusted.HasValue ? adjusted.Value - applied : 0;
        }
    }

    public sealed partial class StatsContainer
    {
        // Reset 또는 비활성화 시 이미 분리된 요청도 무효화한다.
        internal long GainLifetime { get; private set; }
        internal void InvalidateGains() => GainLifetime = checked(GainLifetime + 1);
        internal GainBatchProcessor Gains => Receiver != null ? Receiver.Gains : _standaloneGains;
        private readonly GainBatchProcessor _standaloneGains;

        internal GainResult ApplyGain(GainReceipt receipt, GainData data, int adjusted)
        {
            if (adjusted < 0) throw new ArgumentOutOfRangeException(nameof(adjusted));
            if (IsDead) return new GainResult(receipt, data, GainStatus.Rejected, GainReason.Dead);
            int before, limit;
            switch (data.Resource)
            {
                case GainResource.Health: before = Health; limit = MaxHealth; break;
                case GainResource.Mana: before = Mana; limit = MaxMana; break;
                case GainResource.Shield: before = Shield; limit = int.MaxValue; break;
                case GainResource.SpecialShield: before = SpecialShield; limit = int.MaxValue; break;
                default: return new GainResult(receipt, data, GainStatus.Rejected, GainReason.InvalidResource);
            }
            int applied = (int)Math.Min(adjusted, Math.Max(0L, (long)limit - before));
            int after = before + applied;
            switch (data.Resource)
            {
                case GainResource.Health: Health = after; break;
                case GainResource.Mana: Mana = after; break;
                case GainResource.Shield: Shield = after; break;
                case GainResource.SpecialShield: SpecialShield = after; break;
            }
            return new GainResult(receipt, data, applied == 0 ? GainStatus.AcceptedZero : GainStatus.Applied,
                GainReason.None, adjusted, before, applied);
        }
    }
}
