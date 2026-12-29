using System;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;

namespace NoWebGame.Combat.Stats
{
    public sealed partial class StatsContainer
    {
        // 값 복사본만 갱신하므로 후속 타격의 기준 HP를 실제 Entity에 쓰지 않고 계산할 수 있습니다.
        internal readonly struct DamageState
        {
            public readonly int Health, Shield, SpecialShield;

            public DamageState(int health, int shield, int specialShield)
            {
                Health = health;
                Shield = shield;
                SpecialShield = specialShield;
            }

            public DamageState Absorb(int amount, out int remaining)
            {
                if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
                int specialUsed = Math.Min(SpecialShield, amount);
                int shieldUsed = Math.Min(Shield, amount - specialUsed);
                remaining = amount - specialUsed - shieldUsed;
                return new DamageState(Math.Max(0, Health - remaining), Shield - shieldUsed, SpecialShield - specialUsed);
            }
        }

        internal readonly struct DamageDefense
        {
            public readonly int Armor;
            public readonly double Product, Multiplier;

            public DamageDefense(int armor, double product, double multiplier)
            {
                Armor = armor;
                Product = product;
                Multiplier = multiplier;
            }
        }

        internal DamageDefense CaptureDefense(DamageType type)
        {
            if (type == DamageType.Fixed) return new DamageDefense(Armor, 0, 0);
            double multiplier = CalculateDamageReduction(out double product);
            return new DamageDefense(Armor, product, multiplier);
        }

        internal readonly struct HitCalculation
        {
            public readonly double Raw, ArmorFactor, BeforeInteger;
            public readonly int Amount;

            public HitCalculation(double raw, double armorFactor, double beforeInteger, int amount)
            {
                Raw = raw;
                ArmorFactor = armorFactor;
                BeforeInteger = beforeInteger;
                Amount = amount;
            }
        }

        // 방어 보정과 현재 HP를 분리합니다. 여기서는 상태 변경, Trace 기록, 콜백을 수행하지 않습니다.
        internal static bool TryCalculateHit(in DamageData data, int health, int maxHealth,
            in DamageDefense defense, out HitCalculation hit)
        {
            hit = default;
            double raw = data.Type switch
            {
                DamageType.MaxPercent => Math.Round((double)maxHealth * data.Value / 100),
                DamageType.CurrentPercent => Math.Round((double)health * data.Value / 100),
                DamageType.LostPercent => Math.Round(((double)maxHealth - health) * data.Value / 100),
                DamageType.Normal or DamageType.Fixed => (double)data.Attack * data.Value / 100.0,
                _ => double.NaN
            };

            // 음수·비정상 수치는 보호막 증가나 정수 오버플로를 일으키기 전에 거부합니다.
            if (data.Value <= 0 || !(raw >= 0)) return false;
            double factor = 0, adjusted = raw;
            if (data.Type != DamageType.Fixed)
            {
                double denominator = 8000 + defense.Armor * (1 - data.APRatio);
                if (!(denominator > 0) || double.IsInfinity(denominator)) return false;
                factor = 8000 / denominator;
                // 부동소수점 경계에서 기존 절삭 결과를 보존하기 위해 곱셈 순서를 유지합니다.
                adjusted = raw * (factor * (defense.Multiplier * data.Amplitude));
            }
            // Fixed도 보호막을 만나기 전에 타격마다 정수화합니다.
            double rounded = data.Type == DamageType.Fixed ? Math.Ceiling(adjusted) : Math.Truncate(adjusted);
            if (!(adjusted >= 0 && rounded <= int.MaxValue)) return false;
            hit = new HitCalculation(raw, factor, adjusted, (int)rounded);
            return true;
        }

        internal static void ObserveCalculation(DamageData data, DamageDefense defense, HitCalculation hit, string batchId, long sequence, long tick, string clockId)
        {
            GameplayTraceHooks.Observe(TraceCategory.Stats, data.Trace, "DamageCalculated", r => {
                bool mitigated = data.Type != DamageType.Fixed;
                r.values = new[] {
                    TraceValue.Text("batchId", batchId), TraceValue.Text("sequence", sequence.ToString()),
                    TraceValue.Number("raw", hit.Raw), TraceValue.Integer("armor", defense.Armor),
                    TraceValue.Number("ap", data.APRatio),
                    new TraceValue { name="drProduct", kind="number", number=defense.Product, known=mitigated },
                    new TraceValue { name="drClamped", kind="number", number=defense.Multiplier, known=mitigated },
                    TraceValue.Number("floor", 0.15), TraceValue.Number("amplitude", data.Amplitude),
                    TraceValue.Number("beforeInteger", hit.BeforeInteger), TraceValue.Number("afterInteger", hit.Amount),
                    TraceValue.Number("damageAfterMitigation", hit.Amount),
                    new TraceValue { name="armorFactor", kind="number", number=hit.ArmorFactor, known=mitigated },
                    TraceValue.Boolean("fixedBypass", !mitigated)
                };
            }, new TraceClock(tick, clockId));
        }
    }
}
