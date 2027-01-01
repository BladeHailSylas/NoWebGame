using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using NoWebGame.Characters;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Combat.Targeting;
using NoWebGame.Entities.Core;
using NoWebGame.Movement.Travel;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.UIs;
using Logger = NoWebGame.Combat.Runtime.Logger;
using NoWebGame.Combat.Actions;
using NoWebGame.Combat.Casting;
using NoWebGame.Combat.Interaction;
using NoWebGame.Combat.Runtime;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Combat.Stats;
using NoWebGame.Entities.Relations;
using NoWebGame.Movement;
using NoWebGame.Systems.Time;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Time = NoWebGame.Systems.Time.Time;

namespace NoWebGame.Entities.Player
{
    /// <summary>
    /// MonoBehaviour entry point that orchestrates all player-related modules. It
    /// centralizes lifecycle management and bridges Unity callbacks into pure C#
    /// systems for maintainability.
    /// </summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "PlayerScripts.Core", "Assembly-CSharp", "PlayerEntity")]
[DisallowMultipleComponent]
    public sealed class PlayerEntity : Entity, ITracedStackReceiver, IEntity, IDashable, ITeleportative, IMovementInputSource, IResourceHolder
    {
        public Vector2? MovementInput => _actBridge?.MovementInput;
        [Header("Configuration")]
        [SerializeField] private CharacterSpec spec;
        [SerializeField] private TargetResolver targetResolver;
        [SerializeField] private CommandCollector commandCollector;
        private List<VariableDefinition> _characterVariables;
        private InputSystem_Actions _controls;
        private Logger _logger;
        private Context _context;
        internal override Context TraceContext => _context;
        private StatsBridge _statsBridge;
        private Mover _mover;
        private Attacker _attacker;
        private ActBridge _actBridge;
        private StackManager _stackManager;
        private InteractionFilter _filter;
        private VariableStorage _storage;
        private Ticker _subscribedTicker;

        private void Awake()
        {
            _logger = new Logger(gameObject.name);
            targetResolver ??= GetComponent<TargetResolver>();
            commandCollector ??= GetComponent<CommandCollector>();
            if (!ValidateDependencies())
            {
                enabled = false;
                return;
            }

            _context = new Context(this, gameObject, transform, targetResolver, commandCollector, spec, _logger);

            var baseStats = new BaseStatsContainer(
                spec.baseHp,
                spec.baseHpGen,
                spec.baseMana,
                spec.baseManaGen,
                spec.baseAttack,
                spec.baseDefense,
                spec.baseSpeed
            );
            _context.RegisterScheduler(Time.DelayScheduler);
            _storage = new VariableStorage();
            _stackManager = new StackManager(_context, _storage);
            _context.RegisterVariableStorage(_storage);
            _context.RegisterStackManager(_stackManager);
            _statsBridge = new StatsBridge(_context, baseStats);
            _mover = new Mover(_context, _statsBridge, GetComponent<Rigidbody2D>(), GetComponent<Collider2D>());
            _attacker = new Attacker(_context, transform, BuildSkillDictionary(), commandCollector);
            _actBridge = new ActBridge(_mover, _attacker);
            _context.RegisterStats(_statsBridge);
            _context.RegisterAct(_actBridge);
            _filter = new InteractionFilter(this, _statsBridge, _stackManager);
            // Awake에서 한 번만 지급한다. 재활성화로 금지를 해제하지 않는다.
            GainPermissions.Publish(_stackManager, spec.CharacterVariables);
            _controls = new InputSystem_Actions();
            gameObject.TryGetComponent<SpriteManager>(out var spriteManager);
            if (spriteManager is not null)
            {
                _context.RegisterSpriteManager(spriteManager);
            }
        }

        private bool ValidateDependencies()
        {
            if (spec is null)
            {
                _logger.Error("CharacterSpec reference missing.");
                return false;
            }

            if (targetResolver is null)
            {
                _logger.Error("TargetResolver component missing.");
                return false;
            }

            if (commandCollector is not null) return true;
            _logger.Error("CommandCollector component missing.");
            return false;

        }

        private void OnEnable()
        {
            GameplayTraceHooks.Entity(this,"observed");
            GameplayTraceHooks.Entity(this,"enabled");
            _attacker?.Resume();
            if (_controls == null)
            {
                return;
            }
            _controls.Enable();
            if(_controls.Player.Move == null)
            {
                _logger.Error("Player.Move input action missing.");
                return;
            }
            _controls.Player.Move.performed += OnMovePerformed;
            _controls.Player.Move.canceled += OnMoveCanceled;
            _controls.Player.Attack.performed += OnAttackPrepared;
            _controls.Player.Attack.canceled += OnAttackReleased;
            _controls.Player.Skill1.canceled += OnSkill1Released;
            _controls.Player.Skill2.canceled += OnSkill2Released;
            _controls.Player.Ultimate.canceled += OnUltimateReleased;
            if (Time.Ticker != null)
            {
                _subscribedTicker = Time.Ticker;
                _subscribedTicker.OnTick += TickHandler;
            }
            else
            {
                _logger.Warn("Ticker instance missing. Movement tick updates disabled.");
            }
            _characterVariables = spec.CharacterVariables ?? new List<VariableDefinition>();
            InitStacks();
        }

        private void OnDisable()
        {
            _statsBridge?.InvalidatePendingStats();
            GameplayTraceHooks.Entity(this,"disabled");
            _attacker?.Suspend("OwnerDisabled");
            if (_controls != null)
            {
                _controls.Player.Move.performed -= OnMovePerformed;
                _controls.Player.Move.canceled -= OnMoveCanceled;
                _controls.Player.Attack.performed -= OnAttackPrepared;
                _controls.Player.Attack.canceled -= OnAttackReleased;
                _controls.Player.Skill1.canceled -= OnSkill1Released;
                _controls.Player.Skill2.canceled -= OnSkill2Released;
                _controls.Player.Ultimate.canceled -= OnUltimateReleased;
                _controls.Disable();
            }

            _actBridge?.CancelDash(!TravelPhysicsObserver.IsShuttingDown && gameObject.scene.isLoaded);
            _actBridge?.ClearMovementInput();

            // 전역 시계가 교체되어도 실제 구독했던 시계에서 해제합니다.
            if (_subscribedTicker != null) _subscribedTicker.OnTick -= TickHandler;
            _subscribedTicker = null;
        }

        private void OnDestroy()
        {
            GameplayTraceHooks.Entity(this,"destroyed");
            try { _attacker?.Dispose(); }
            finally { _stackManager?.Dispose(); }
        }

        private void TickHandler(long tick)
        {
            _stackManager.Tick(tick);
            if (_statsBridge.IsDead) return;
            _actBridge.Tick(tick);
            _statsBridge.Tick(tick);
            if (tick % 60 is 0)
            {
                Dev(tick);
            }
        }

        private void Dev(long tick)
        {
            _storage.Tell();
            //if (!StackStorage.Storage.TryGetValue("열상", out var def)) return;
            //(new StackKey(def), tick, 1, new StackMetadata(244));
        }

        private void OnMovePerformed(InputAction.CallbackContext ctx)
        {
            //_logger.Info("Move input: " + ctx.ReadValue<Vector2>());
            _actBridge.SetMovementInput(ctx.ReadValue<Vector2>());
        }

        public void AddDashContract(DashContract contract)
        {
            _actBridge.AddDashContract(contract);
        }

        public void AddTeleportContract(TeleportContract tpc)
        {
            _actBridge.AddTeleportContract(tpc);
        }

        private void OnMoveCanceled(InputAction.CallbackContext ctx)
        {
            _actBridge.ClearMovementInput();
        }

        private void OnAttackPrepared(InputAction.CallbackContext ctx)
        {
            GameplayTraceHooks.Input(transform,"Attack",ctx.phase.ToString());
            _actBridge.PrepareAttack(SkillSlot.Attack);
        }

        private void OnAttackReleased(InputAction.CallbackContext ctx)
        {
            GameplayTraceHooks.Input(transform,"Attack",ctx.phase.ToString());
            _actBridge.ExecuteAttack(SkillSlot.Attack);
        }

        private void OnSkill1Released(InputAction.CallbackContext ctx)
        {
            GameplayTraceHooks.Input(transform,"Skill1",ctx.phase.ToString());
            _actBridge.ExecuteAttack(SkillSlot.Skill1);
        }

        private void OnSkill2Released(InputAction.CallbackContext ctx)
        {
            GameplayTraceHooks.Input(transform,"Skill2",ctx.phase.ToString());
            _actBridge.ExecuteAttack(SkillSlot.Skill2);
        }

        private void OnUltimateReleased(InputAction.CallbackContext ctx)
        {
            GameplayTraceHooks.Input(transform,"Ultimate",ctx.phase.ToString());
            _actBridge.ExecuteAttack(SkillSlot.Ultimate);
        }

        private Dictionary<SkillSlot, SkillBinding> BuildSkillDictionary()
        {
            return new Dictionary<SkillSlot, SkillBinding>
            {
                { SkillSlot.Attack, spec.attack },
                { SkillSlot.Skill1, spec.skill1 },
                { SkillSlot.Skill2, spec.skill2 },
                { SkillSlot.Ultimate, spec.ultimate }
            };
        }

        private void InitStacks()
        {
            foreach (var stack in _characterVariables)
            {
                if (!stack || GainPermissions.IsPermission(stack)) continue;
                ApplyTracedStack(new StackKey(stack),0,1,default,new TraceRequestContext(default,"Initialization"));
            }
        }

        /// <summary>
        /// Allows installers to inject a character specification before the player
        /// is initialised.
        /// </summary>
        public void InstallSpec(CharacterSpec newSpec)
        {
            spec = newSpec;
        }
        internal override InteractionFilter GainFilter => _filter;
        public GainReceipt GainMana(Entity source, int amount, TargetRelationMask relations = TargetRelationMask.Self | TargetRelationMask.Ally) =>
            ReceiveGain(source, GainResource.Mana, amount, relations);

        public new void TakeDamage(DamageData damage)
        {
            _filter.FilterDamage(damage);
        }
        public void Die()
        {
            Debug.Log("Oof");
            gameObject.SetActive(false);

        }

        public void ApplyTracedStack(StackKey key,long tick,int amount,StackMetadata metadata,TraceRequestContext trace)
            => _stackManager.EnqueueStack(new StackDelta(key,amount,metadata,trace:trace));
        public new void ApplyStack(StackKey stackKey, long tick, int amount = 1, StackMetadata metadata = default)
        {
            if (metadata.Metadata is 0)
            {
                _stackManager.EnqueueStack(stackKey, amount);
            }
            else
            {
                _stackManager.EnqueueStack(stackKey, amount, metadata);
            }
        }
        
        public new void TryRemoveStack(SwitchVariable sv)
        {
            if (sv.Variable is null || sv.Amount <= 0) return;
            Debug.Log($"I try to remove the stack {sv.Variable.displayName}");
            _stackManager.TryConsume(sv);
        }

        public new void RemoveStack(StackKey stackKey, long tick, int amount = 0)
        {
            //TODO: Get response from the CommandCollector and remove VariableStack
            if (stackKey.def is not VariableDefinition)
            {
                return;
            }
            _stackManager.ConsumeVariable(stackKey, amount, tick);
        }
    }
}
