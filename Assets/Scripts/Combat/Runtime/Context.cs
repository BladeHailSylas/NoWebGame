using NoWebGame.Characters;
using NoWebGame.Combat.Targeting;
using NoWebGame.Entities.Core;
using NoWebGame.UIs;
using NoWebGame.Combat.Actions;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Stats;
using NoWebGame.Systems.Time;









using UnityEngine;

namespace NoWebGame.Combat.Runtime
{
    /// <summary>
    /// Shared dependency container for all player modules. It bundles Unity
    /// specific references and exposes a centralised logger.
    /// </summary>
    public sealed class Context
    {
        public Entity Owner { get; }
        public GameObject GameObject { get; }
        public Transform Transform { get; }
        public TargetResolver TargetResolver { get; }
        public CommandCollector CommandCollector { get; }
        public CharacterSpec Spec { get; }
        public ILogger Logger { get; }

        public StatsBridge Stats { get; private set; }
        public ActBridge Act { get; private set; }
        public Attacker Attacker { get; private set; }
        public void RegisterAttacker(Attacker attacker) => Attacker = attacker;
    
        public StackManager StackManager { get; private set; }
        public VariableStorage VariableStorage { get; private set; }
        
        public DelayScheduler DelayScheduler { get; private set; }
        internal GainBatchProcessor Gains { get; private set; }
        internal DamageBatchProcessor DamageBatches { get; private set; }
        public SpriteManager SpriteManager { get; private set; } //Temporary
        public void RegisterSpriteManager(SpriteManager manager) //Also temporary
        {
            SpriteManager = manager;
        }

        public Context(Entity owner, GameObject gameObject, Transform transform, TargetResolver resolver, CommandCollector collector, CharacterSpec spec, ILogger logger)
        {
            Owner = owner;
            GameObject = gameObject;
            Transform = transform;
            TargetResolver = resolver;
            CommandCollector = collector;
            Spec = spec;
            Logger = logger;
        }

        public void RegisterStats(StatsBridge stats)
        {
            Stats = stats;
        }

        public void RegisterAct(ActBridge bridge)
        {
            Act = bridge;
        }

        public void RegisterStackManager(StackManager stackManager)
        {
            StackManager = stackManager;
        }

        public void RegisterScheduler(DelayScheduler scheduler, Ticker clock = null)
        {
            DelayScheduler = scheduler;
            // 독립 Scheduler를 쓰는 검사에는 다른 전투 세션의 처리기를 연결하지 않습니다.
            if (clock == null && scheduler != null && ReferenceEquals(scheduler, Systems.Time.Time.DelayScheduler))
                clock = Systems.Time.Time.Ticker;
            DamageBatches = clock?.DamageBatches;
            Gains = clock?.Gains;
        }

        public void RegisterVariableStorage(VariableStorage storage)
        {
            VariableStorage = storage;
        }
    }

    /// <summary>
    /// Logger abstraction that can later be replaced with in-game consoles or
    /// analytics hooks.
    /// </summary>
    public interface ILogger
    {
        void Info(string message);
        void Warn(string message);
        void Error(string message);
    }

    public sealed class Logger : ILogger
    {
        private readonly string _prefix;

        public Logger(string prefix)
        {
            _prefix = prefix;
        }

        public void Info(string message)
        {
            Debug.Log(Format("INFO", message));
        }

        public void Warn(string message)
        {
            Debug.LogWarning(Format("WARN", message));
        }

        public void Error(string message)
        {
            Debug.LogError(Format("ERROR", message));
        }

        private string Format(string level, string message) => $"[Player:{_prefix}][{level}] {message}";
    }
}
