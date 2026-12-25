using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Diagnostics.Runtime;
using System;
using System.Collections.Generic;


using UnityEngine;

namespace NoWebGame.Combat.Stats
{
    public sealed partial class StatsContainer
    {
        // ===== Base and Current Stats =====
        public int BaseHealth { get; private set; }
        public int MaxHealth { get; private set; }
        public int Health { get; private set; }
        public int Shield { get; private set; }
        public int SpecialShield { get; private set; }
        public int BaseArmor { get; private set; }
        public int Armor { get; private set; }
        public int BaseHealthRegen { get; private set; }
        public int HealthRegen { get; private set; }
        public int BaseAttackDamage { get; private set; }
        public int AttackDamage { get; private set; }
        public int BaseMana { get; private set; }
        public int MaxMana { get; private set; }
        public int Mana { get; private set; }
        public int BaseManaRegen { get; private set; }
        public int ManaRegen { get; private set; }
        public int BaseSpeed { get; private set; }
        public int Speed { get; private set; }
        public bool IsDead { get; private set; }
        internal event Action Died;
        internal event Action Revived;
        internal Transform TraceOwner; // 진단 식별에만 사용하며 게임 상태 판단에는 관여하지 않습니다.

        public List<byte> DamageReduction { get; private set; } = new();
        public List<byte> ArmorPenetration { get; private set; } = new();
        public List<short> DamageAmplitudes { get; private set; } = new();
    
        public Dictionary<EffectType, Action<StatsContainer, BuffData>> applier;
        public Dictionary<EffectType, Action<StatsContainer, BuffData>> remover;

        // ===== Constructor =====
        public StatsContainer(BaseStatsContainer baseCon)
        {
            BaseHealth = baseCon.BaseHp;
            BaseHealthRegen = baseCon.BaseHpGen;
            BaseMana = baseCon.BaseMana;
            BaseManaRegen = baseCon.BaseManaGen;
            BaseAttackDamage = baseCon.BaseAttack;
            BaseArmor = baseCon.BaseDefense;
            BaseSpeed = baseCon.BaseSpeed;
            CreateBuffers();
            ResetToBase();
        }

        public void ResetToBase()
        {
            var previousHp=Health; var previousMana=Mana; var previousArmor=Armor; var previousAttack=AttackDamage;
            // 활성 Stack의 기여를 보존합니다. 범위 검증도 상태를 바꾸기 전에 끝냅니다.
            GetResetBuffStats(out var attack, out var armor, out var speed);
            MaxHealth = BaseHealth;
            Health = MaxHealth;
            MaxMana = BaseMana;
            Mana = MaxMana;
            Armor = armor;
            AttackDamage = attack;
            Speed = speed;
            Shield = 0;
            SpecialShield = 0;
            var wasDead = IsDead;
            IsDead = false;
            // 생성 및 생존 중 초기화는 부활이 아닙니다.
            if (wasDead && Health > 0) Revived?.Invoke();
            GameplayTraceHooks.Observe(TraceCategory.Stats,default,"StatsReset",r=> {
                r.links.ownerId=GameplayTraceHooks.Identity(TraceOwner);
                r.values=new[]{TraceValue.Text("statsId",GameplayTraceHooks.Identity(this)),TraceValue.Integer("hpBefore",previousHp),TraceValue.Integer("hpAfter",Health),
                    TraceValue.Integer("manaBefore",previousMana),TraceValue.Integer("manaAfter",Mana),TraceValue.Integer("armorBefore",previousArmor),TraceValue.Integer("armorAfter",Armor),
                    TraceValue.Integer("attackBefore",previousAttack),TraceValue.Integer("attackAfter",AttackDamage),TraceValue.Boolean("preservedContributions",true)};
            });
        }
        // ===== Damage / Stat Manipulation =====
        public bool CanSpendMana(int amount) => amount >= 0 && Mana >= amount;
        public bool TrySpendMana(int amount)
        {
            if (!CanSpendMana(amount)) return false;
            Mana -= amount;
            return true;
        }
        // Commit이 공개되기 전 내부 실패 보상에만 사용합니다. 발동 후 환급 API가 아닙니다.
        internal void RestoreManaBeforeCommit(int previous) => Mana = previous;

        public void ReduceStat(ReduceType stat, int amount, int apRatio = 0, DamageType type = DamageType.Normal)
        {
            if (stat == ReduceType.Mana)
            {
                if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
                Mana = Math.Max(0, Mana - amount);
            }
        }

        public void ReduceStat(ReduceType stat, DamageData data)
        {
            if (stat == ReduceType.Health)
            {
                ApplyDamage(data);
            }
        }

        private void ApplyDamage(DamageData data)
        {
            if (IsDead || data.Value <= 0) { GameplayTraceHooks.Observe(TraceCategory.Stats,data.Trace,"DamageApplied",r=> {
                r.phase="skipped";r.reason=IsDead?"AlreadyDead":"NonPositiveValue";
                r.links.targetId=GameplayTraceHooks.Identity(TraceOwner);
                r.values=new[]{TraceValue.Integer("hpBefore",Health),TraceValue.Integer("hpAfter",Health),TraceValue.Boolean("deadAfter",IsDead)};
            }); AttackLog.Write(data.Trace, "DamageSkipped", $"reason={(IsDead ? "AlreadyDead" : "NonPositiveValue")}"); return; }
            var hpBefore = Health; var shieldBefore = Shield; var specialBefore = SpecialShield; var deadBefore=IsDead;

            // -- Percent damage types --
            var damage = data.Type switch
            {
                DamageType.MaxPercent => Math.Round((double)MaxHealth * data.Value / 100),
                DamageType.CurrentPercent => Math.Round((double)Health * data.Value / 100),
                DamageType.LostPercent => Math.Round(((double)MaxHealth - Health) * data.Value / 100),
                _ => data.Attack * data.Value / 100.0
            };

            var rawDamage = damage;
            // -- Armor & reduction --
            var armorAtCalculation=Armor;
            double drProduct=0, drClamped=0, beforeInteger=damage, armorFactor=0;
            if (data.Type != DamageType.Fixed)
            {
                drClamped=CalculateDamageReduction(out drProduct);
                // 기존 연산 순서와 마지막 int 변환 위치를 유지합니다. 기록을 위해 재계산하지 않습니다.
                beforeInteger=damage * DamageReductionCalc(out armorFactor, armorAtCalculation, data.APRatio, drClamped * data.Amplitude);
                damage=(int)beforeInteger;
            }
            GameplayTraceHooks.Observe(TraceCategory.Stats,data.Trace,"DamageCalculated",r=> {
                r.values=new[]{TraceValue.Number("raw",rawDamage),TraceValue.Integer("armor",armorAtCalculation),TraceValue.Number("ap",data.APRatio),
                    new TraceValue{name="drProduct",kind="number",number=drProduct,known=data.Type!=DamageType.Fixed},
                    new TraceValue{name="drClamped",kind="number",number=drClamped,known=data.Type!=DamageType.Fixed},
                    TraceValue.Number("floor",0.15),TraceValue.Number("amplitude",data.Amplitude),TraceValue.Number("beforeInteger",beforeInteger),
                    new TraceValue{name="afterInteger",kind="number",number=damage,known=data.Type!=DamageType.Fixed},TraceValue.Number("damageAfterMitigation",damage),
                    new TraceValue{name="armorFactor",kind="number",number=armorFactor,known=data.Type!=DamageType.Fixed},TraceValue.Boolean("fixedBypass",data.Type==DamageType.Fixed)};
            });
            var appliedObserved=false;
            void ObserveApplied()
            {
                appliedObserved=true;
                GameplayTraceHooks.Observe(TraceCategory.Stats,data.Trace,"DamageApplied",r=> {
                    r.phase="beforeDeathCallback";r.links.targetId=GameplayTraceHooks.Identity(TraceOwner);
                    r.values=new[]{TraceValue.Text("statsId",GameplayTraceHooks.Identity(this)),TraceValue.Integer("hpBefore",hpBefore),TraceValue.Integer("hpAfter",Health),
                        TraceValue.Integer("shieldBefore",shieldBefore),TraceValue.Integer("shieldAfter",Shield),
                        TraceValue.Integer("specialBefore",specialBefore),TraceValue.Integer("specialAfter",SpecialShield),
                        TraceValue.Boolean("deadBefore",deadBefore),TraceValue.Boolean("deadAfter",IsDead)};
                });
            }

            // -- Apply shield layers --
            var remaining = damage;

            if (SpecialShield > 0)
            {
                var used = (int)Math.Min(SpecialShield, remaining);
                SpecialShield -= used;
                remaining -= used;
            }

            if (remaining > 0 && Shield > 0)
            {
                var used = (int)Math.Min(Shield, remaining);
                Shield -= used;
                remaining -= used;
            }

            if (remaining > 0)
            {
                Health = (int)Math.Max(0, Health - remaining);
                if (Health <= 0)
                {
                    string name = TraceOwner ? TraceOwner.name : "Unknown";
                    IsDead = true;
                    ObserveApplied();
                    Debug.Log($"{name}: I died");
                    // 비활성화나 다음 Tick을 기다리지 않고 대기 Cast를 무효화합니다.
                    Died?.Invoke();
                }
            }
            if (!appliedObserved) ObserveApplied();
            AttackLog.Write(data.Trace, "DamageApplied", $"raw={rawDamage} calculated={damage} health={hpBefore}->{Health} healthDelta={Health - hpBefore} shield={shieldBefore}->{Shield} specialShield={specialBefore}->{SpecialShield} dead={IsDead}");
            AttackLog.Write(data.Trace, "DamageMath", $"armor={Armor} ap={data.APRatio} amplitude={data.Amplitude} reduction={TotalDamageReduction()} remaining={remaining}", true);
        }

        // ===== Math Helpers =====
        private double DamageReductionCalc(out double factor, int armor, double apRatio = 0, double damageRatio = 1)
        {
            factor=8000 / (8000 + armor * (1 - apRatio));
            return factor * damageRatio;
        }

        public double TotalArmorPenetration()
        {
            double total = 1;
            foreach (var ap in ArmorPenetration)
                total *= (1 - ap / 100.0);
            total *= OwnedPercentageFactor(EffectType.APBoost);
            return 1 - total;
        }

        public double TotalDamageReduction() => CalculateDamageReduction(out _);
        private double CalculateDamageReduction(out double product)
        {
            var total = 1.0;
            foreach (var dr in DamageReduction)
                total *= (1 - dr / 100.0);
            total *= OwnedPercentageFactor(EffectType.DRBoost);

            // 잔여 피해 배율은 소수를 유지합니다. 정수 피해 변환은 ApplyDamage에서만 수행합니다.
            // 여러 DR의 곱셈 합성 후 최소 15%의 피해가 남도록 제한합니다.
            product=total;
            return Math.Max(0.15, total);
        }

        // ===== Regeneration =====
        public void TickRegen(long tick)
        {
            // regen every second-like rate
            Health = Math.Min(MaxHealth, Health + HealthRegen);
            Mana = Math.Min(MaxMana, Mana + ManaRegen);
            //TODO: Regen은 OnInterval 이벤트에 등록하여 Tick마다 호출하지 않고, 일정 간격마다 호출되도록 변경하는 것이 좋습니다.
            //OnInterval은 매 15틱마다 수행될 것이므로 계산 부하를 줄이고, 게임의 성능을 향상시킬 수 있습니다.
            //실행 일관성도 확보 가능하므로, v0.3에서 필히 추가해야 할 사항입니다.
        }

        public double TotalDamageAmplitude()
        {
            double total = 1;
            foreach (var da in DamageAmplitudes)
            {
                total *= (1 + da);
            }

            return total;
        }

        public bool TryApply(BuffData buff)
        {
            if (!applier.TryGetValue(buff.Type, out var modify)) return false;
            var before=CaptureOrdinaryBuff();
            modify(this, buff);
            ObserveOrdinaryBuff(buff,before);
            return true;

        }
        public bool TryRemove(BuffData buff)
        {
            if (!remover.TryGetValue(buff.Type, out var modify)) return false;
            var before=CaptureOrdinaryBuff();
            modify(this, buff);
            ObserveOrdinaryBuff(buff,before);
            return true;

        }

        private (int attack,int armor,int speed,int apCount,int drCount) CaptureOrdinaryBuff()
        {
            if(TraceRecorder.Current?.CanObserve(TraceCategory.Buff)!=true)return default;
            try{return (AttackDamage,Armor,Speed,ArmorPenetration.Count,DamageReduction.Count);}
            catch{TraceRecorder.Current?.ObservationFailed();return default;}
        }
        private void ObserveOrdinaryBuff(BuffData buff,(int attack,int armor,int speed,int apCount,int drCount) before)
        {
            GameplayTraceHooks.Observe(TraceCategory.Buff,default,
                buff.Type is EffectType.APBoost or EffectType.DRBoost?"PercentageContributionChanged":"BuffContributionChanged",r=> {
                r.links.ownerId=GameplayTraceHooks.Identity(TraceOwner);r.phase="ordinary";
                r.values=new[]{TraceValue.Text("source","ordinary"),TraceValue.Text("type",buff.Type.ToString()),TraceValue.Integer("requested",buff.Value),
                    TraceValue.Integer("attackBefore",before.attack),TraceValue.Integer("attackAfter",AttackDamage),TraceValue.Integer("armorBefore",before.armor),TraceValue.Integer("armorAfter",Armor),
                    TraceValue.Integer("speedBefore",before.speed),TraceValue.Integer("speedAfter",Speed),TraceValue.Integer("apCountBefore",before.apCount),TraceValue.Integer("apCountAfter",ArmorPenetration.Count),
                    TraceValue.Integer("drCountBefore",before.drCount),TraceValue.Integer("drCountAfter",DamageReduction.Count),TraceValue.Number("apAfter",TotalArmorPenetration()),TraceValue.Number("drAfter",TotalDamageReduction())};
            });
        }
        private void CreateBuffers()
        {
            applier = new Dictionary<EffectType, Action<StatsContainer, BuffData>>
            {
                // 공격력 상승
                [EffectType.DamageBoost] = (self, buff) => {
                    var delta = (self.BaseAttackDamage * buff.Value + 50) / 100;
                    self.AttackDamage += delta;
                },

                // 방어력 상승
                [EffectType.ArmorBoost] = (self, buff) => {
                    var delta = (self.BaseArmor * buff.Value + 50) / 100;
                    self.Armor += delta;
                },

                // 방어 관통 (리스트 추가)
                [EffectType.APBoost] = (self, buff) => {
                    var value = (byte)Math.Clamp(buff.Value, 0, 100);
                    self.ArmorPenetration.Add(value);
                },

                // 피해 감소 (리스트 추가)
                [EffectType.DRBoost] = (self, buff) => {
                    var value = (byte)Math.Clamp(buff.Value, 0, 100);
                    self.DamageReduction.Add(value);
                },

                // 가속 (Haste)
                [EffectType.Haste] = (self, buff) => {
                    var delta = (self.BaseSpeed * buff.Value + 50) / 100;
                    self.Speed += delta;
                },

                // 감속 (Slow)
                [EffectType.Slow] = (self, buff) => {
                    var delta = (self.BaseSpeed * buff.Value + 50) / 100;
                    self.Speed -= delta; // 감속은 감소 방향
                },
            };
            remover = new Dictionary<EffectType, Action<StatsContainer, BuffData>>
            {
                // 공격력 상승
                [EffectType.DamageBoost] = (self, buff) => {
                    var delta = (self.BaseAttackDamage * buff.Value + 50) / 100;
                    self.AttackDamage -= delta;
                },

                // 방어력 상승
                [EffectType.ArmorBoost] = (self, buff) => {
                    var delta = (self.BaseArmor * buff.Value + 50) / 100;
                    self.Armor -= delta;
                },

                // 방어 관통 (리스트 추가)
                [EffectType.APBoost] = (self, buff) => {
                    var value = (byte)Math.Clamp(buff.Value, 0, 100);
                    self.ArmorPenetration.Remove(value);
                },

                // 피해 감소 (리스트 추가)
                [EffectType.DRBoost] = (self, buff) => {
                    var value = (byte)Math.Clamp(buff.Value, 0, 100);
                    self.DamageReduction.Remove(value);
                },

                // 가속 (Haste)
                [EffectType.Haste] = (self, buff) => {
                    var delta = (self.BaseSpeed * buff.Value + 50) / 100;
                    self.Speed -= delta;
                },

                // 감속 (Slow)
                [EffectType.Slow] = (self, buff) => {
                    var delta = (self.BaseSpeed * buff.Value + 50) / 100;
                    self.Speed += delta; // 감속은 감소 방향
                },
            };
        }
    }

    public readonly struct BuffData
    {
        public readonly string Name;
        public readonly EffectType Type;
        public readonly int Value;

        public BuffData(EffectType type, int value, string name = "Buff")
        {
            Name = name;
            Type = type;
            Value = value;
        }
    }
}
