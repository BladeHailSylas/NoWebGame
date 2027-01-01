using System;
using NoWebGame.Combat.Stats;

namespace NoWebGame.Systems.Time
{
    /// <summary>전투 세션의 단조 증가 시계. 지속시간과 달리 절대 Tick은 long으로 전달합니다.</summary>
    public sealed class Ticker
    {
        public const byte TicksPerSecond = 60;
        public const byte TickIntervalMs = 1000 / TicksPerSecond;
        public static Ticker Instance { get; internal set; }
        public event Action<long> OnTick;
        public long TickCount { get; private set; }

        internal DamageBatchProcessor DamageBatches { get; }
        internal GainBatchProcessor Gains { get; }
        private bool _stepping;

        // 수동 Step과 TickerRunner가 같은 경계를 거칩니다.
        public Ticker() : this(new DamageBatchProcessor()) { }

        internal Ticker(DamageBatchProcessor batches)
        {
            DamageBatches = batches ?? throw new ArgumentNullException(nameof(batches));
            Gains = new GainBatchProcessor(this);
            Instance ??= this;
        }

        public void Schedule(byte ticksFromNow, Action<long> action)
        {
            if (ticksFromNow == 0) throw new ArgumentOutOfRangeException(nameof(ticksFromNow));
            if (action == null) throw new ArgumentNullException(nameof(action));
            var targetTick = checked(TickCount + ticksFromNow);
            OnTick += Handler;
            void Handler(long currentTick)
            {
                if (currentTick < targetTick) return;
                // 콜백이 예외를 던져도 같은 예약이 다음 Tick에 다시 실행되지 않습니다.
                OnTick -= Handler;
                action(currentTick);
            }
        }

        public void Step()
        {
            // 시전 콜백의 중첩 호출은 현재 명령을 실패시키거나 다음 Tick을 미리 열지 않습니다.
            if (_stepping) return;
            if (Gains.Released || DamageBatches.IsReleased) throw new ObjectDisposedException(nameof(Ticker));
            _stepping = true;
            try
            {
                TickCount = checked(TickCount + 1);
                // OnTick에 구독하면 예약 콜백보다 늦게 실행될 수 있습니다.
                Gains.Freeze();
                try
                {
                    DamageBatches.ProcessTick(TickCount);
                    // Died에서 세션을 종료했다면 더 이상 이 시계의 처리를 진행하지 않는다.
                    if (DamageBatches.IsReleased || Gains.Released) { Gains.Release(); return; }
                    Gains.Resolve();
                    if (Gains.Released) return;
                }
                catch
                {
                    Gains.Release();
                    DamageBatches.Release();
                    throw;
                }
                OnTick?.Invoke(TickCount);
            }
            finally { _stepping = false; }
        }
    }
}
