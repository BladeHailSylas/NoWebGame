using System.Collections.Generic;
using NoWebGame.Combat.Stacks.Definitions;
using NoWebGame.Combat.Stacks.Runtime;
using NoWebGame.Moves;
using UnityEngine;

namespace NoWebGame.Combat.Interaction
{
    internal static class GainPermissions
    {
        internal const string Health = "AllowHealthGain";
        internal const string Mana = "AllowManaGain";
        internal const string Ally = "AllowAllyBenefit";
        internal static bool IsPermission(VariableDefinition key) =>
            key && (key.name == Health || key.name == Mana || key.name == Ally);

        // CharacterVariables에 명시한 키만 선공개한다. 일반 Stack 큐의 순서는 바꾸지 않는다.
        internal static void Publish(StackManager manager, IEnumerable<VariableDefinition> keys)
        {
            if (keys == null) return;
            foreach (var key in keys)
                if (IsPermission(key) && !manager.Storage.HasNameOf(key.name))
                    manager.ApplyStack(new StackKey(key), 1, global::NoWebGame.Systems.Time.Time.Ticker?.TickCount ?? 0);
        }

        // 소환체는 CharacterSpec이 없으므로 소유자의 현재 Stack과 독립적으로 기본 정의를 읽는다.
        internal static VariableDefinition[] Defaults() =>
            Resources.LoadAll<VariableDefinition>("GainPermissions");
    }
}
