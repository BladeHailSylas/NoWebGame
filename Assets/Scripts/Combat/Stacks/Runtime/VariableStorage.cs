using System;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using global::NoWebGame.Combat.Stacks.Definitions;
using global::NoWebGame.Moves;
using System.Collections.Generic;
using System.Linq;




using UnityEngine;

namespace NoWebGame.Combat.Stacks.Runtime
{
    public class VariableStorage
    {
        private readonly Dictionary<StackKey, VariableState> _raw = new();
        private readonly Dictionary<ushort, StackKey> _exclusiveWinners = new();
        private readonly Dictionary<StackKey, VariableState> _public = new();

        public void AddStorage(StackKey key,VariableState state)
        {
            AddStorageUnobserved(key,state);
            ObserveTrace((r,k)=>{},"ordinary",key);
        }
        internal void AddStorageUnobserved(StackKey key, VariableState state)
        {
            if (key.def is not VariableDefinition) return;
            //Debug.Log($"{key.def.displayName} 이(가) {state.Amount} 추가되었습니다.");
            _raw[key] = state;
            UpdateExclusiveGroups(key);
            RebuildPublic();
        }

        public void RemoveStorage(StackKey key,int amount=0)
        {
            RemoveStorageUnobserved(key,amount);
            ObserveTrace((r,k)=>{},"ordinary",key);
        }
        internal void RemoveStorageUnobserved(StackKey key, int amount = 0)
        {
            if (key.def is not VariableDefinition) return;
            //Debug.Log($"{key.def.displayName} 이(가) 삭제되었습니다.");
            _raw.Remove(key);
            UpdateExclusiveGroups(key);
            RebuildPublic();
        }

        public void Tell(bool ignoreExclusive = false)
        {
            if (!ignoreExclusive)
            {
                foreach (var key in _public.Keys)
                {
                    Debug.Log($"{key.def.displayName}이 공개되었습니다.");
                }
                return;
            }
            foreach (var key in _raw.Keys)
            {
                if (!_public.ContainsKey(key))
                {
                    Debug.Log($"{key.def.displayName}이 존재하지만 숨겨졌습니다.");
                    continue;
                }
                Debug.Log($"공개된 {key.def.displayName}이 존재합니다.");
            }
            
        }

        public SwitchVariable GetVariable(VariableDefinition def)
        {
            return TrySelect(def, out _, out var value) ? new SwitchVariable(def, value.Amount) : new SwitchVariable(def, 0);
        }

        public bool TrySelect(VariableDefinition def, out StackKey key, out VariableState state)
        {
            // 같은 종류의 적용자가 여럿이면 이름 순으로 선택하여 정확한 Key를 보존합니다.
            foreach (var pair in _public.OrderBy(p => p.Key.applierName, System.StringComparer.Ordinal))
                if (pair.Key.def == def && pair.Value.Amount > 0)
                { key = pair.Key; state = pair.Value; return true; }
            key = default; state = default; return false;
        }
        internal bool TryGetRaw(StackKey key, out VariableState state) => _raw.TryGetValue(key, out state);
        internal bool TryGetPublic(StackKey key, out VariableState state) => _public.TryGetValue(key, out state);

        public bool Has(StackDefinition def) //Don't check applier since VariableDefinition itself doesn't have its applier
        {
            var found = false;
            foreach (var key in _public.Keys)
            {
                found = key.def == def;
                if (found) break;
            }
            return found;
        }

        public bool HasNameOf(string name)
        {
            var found = false;
            foreach (var key in _public.Keys)
            {
                found = key.def.name == name;
                if (found) break;
            }
            return found;
        }

        public bool Has(StackKey stack) //It checks applier
        {
            var found = false;
            foreach (var key in _public.Keys)
            {
                found = key.Equals(stack);
                if (found) break;
            }
            return found;
        }
        private void UpdateExclusiveGroups(StackKey key)
        {
            if (key.def is not VariableDefinition va) 
                return;

            // 이 Variable이 속한 모든 exclusive 그룹을 갱신해야 한다
            foreach (var group in va.exclusiveGroup ?? System.Array.Empty<ExclusiveGroup>())
            {
                var gid = group.groupId;

                StackKey? winner = null;
                VariableState? winnerState = null;

                // Raw에 있는 모든 VariableKey 중 이 그룹에 속한 것들만 검사
                foreach (var (stackKey, variableState) in _raw)   // Raw: Dictionary<StackKey, VariableState>
                {
                    // 없는 Variable이면 무시
                    if (variableState.Amount <= 0)
                        continue;

                    // 이 Variable이 같은 그룹인지 검사
                    if (stackKey.def is not VariableDefinition vd || vd.exclusiveGroup == null)
                        continue;

                    // 이 Variable이 groupId와 동일한 그룹을 포함하는가?
                    var sameGroup = 
                        vd.exclusiveGroup
                            .Any(g => g.groupId == gid);
            
                    if (!sameGroup)
                        continue;
                    // 후보 비교 (AppliedAt → Priority)
                    if (winner == null)
                    {
                        winner = stackKey;
                        winnerState = variableState;
                    }
                    else
                    {
                        var ws = winnerState.Value;
                        // ① lastTick이 큰 쪽 승자
                        if (variableState.LastTick < ws.LastTick)
                        {
                            winner = stackKey;
                            winnerState = variableState;
                        }
                        // ② lastTick 동일하면 priority 비교
                        else if (variableState.LastTick == ws.LastTick)
                        {
                            int oldPri = ((VariableDefinition)winner.Value.def).exclusivePriority;
                            int newPri = vd.exclusivePriority;
                            if (newPri <= oldPri) continue;
                            winner = stackKey;
                            winnerState = variableState;
                        }
                    }
                }

                // 결과 반영
                if (winner != null)
                    _exclusiveWinners[gid] = winner.Value;
                else
                    _exclusiveWinners.Remove(gid); // 빈 그룹이면 제거
            }
        }
        internal void ObserveTrace(Action<TraceRecord,StackKey> link,string phase,StackKey? changedKey=null)
        {
            if(TraceRecorder.Current?.CanObserve(TraceCategory.VariableSwitch)!=true)return;
            try
            {
                foreach(var entry in _raw)
                {
                    var key=entry.Key;var raw=entry.Value;var visible=_public.TryGetValue(key,out var exposed);
                    GameplayTraceHooks.Observe(TraceCategory.VariableSwitch,default,"VariableVisibilityChanged",r=> {
                        link(r,key);r.phase=phase;r.reason="StorageProjection";r.links.definitionId=GameplayTraceHooks.Identity(key.def);
                        r.values=new[]{TraceValue.Text("storageId",GameplayTraceHooks.Identity(this)),TraceValue.Text("applierName",key.applierName),
                            TraceValue.Integer("rawAfter",raw.Amount),TraceValue.Integer("publicAfter",exposed.Amount),TraceValue.Boolean("publicPresentAfter",visible),
                            TraceValue.Text("appliedTick",raw.LastTick.ToString(System.Globalization.CultureInfo.InvariantCulture))};
                    });
                }
                var groups=new HashSet<ushort>(_exclusiveWinners.Keys);
                if(changedKey?.def is VariableDefinition definition)
                    foreach(var group in definition.exclusiveGroup??Array.Empty<ExclusiveGroup>())groups.Add(group.groupId);
                foreach(var group in groups)
                {
                    var present=_exclusiveWinners.TryGetValue(group,out var winner);
                    GameplayTraceHooks.Observe(TraceCategory.VariableSwitch,default,"VariableVisibilityChanged",r=> {
                        if(present)link(r,winner);r.phase=phase;r.reason="ExclusiveWinner";r.links.definitionId=GameplayTraceHooks.Identity(winner.def);
                        r.values=new[]{TraceValue.Integer("group",group),TraceValue.Text("winnerBefore",null),TraceValue.Text("winnerAfter",present?winner.applierName:null),TraceValue.Boolean("winnerPresentAfter",present),
                            TraceValue.Text("selectionRule","EarlierLastTickThenHigherPriority;PublicUnionOfWinners")};
                    });
                }
            }
            catch{TraceRecorder.Current?.ObservationFailed();}
        }
        private void RebuildPublic()
        {
            _public.Clear();

            // 1) exclusive가 아닌 Variable은 모두 추가
            foreach (var kv in _raw)
            {
                var key = kv.Key;
                var state = kv.Value;

                if (state.Amount <= 0)
                    continue;

                if (key.def is VariableDefinition { exclusiveGroup: { Length: > 0 } }) continue; // exclusive는 이 단계에서 보류

                // non-exclusive는 그대로 공개
                _public[key] = state;
            }

            // 2) exclusive winner만 추가
            foreach (var winnerKey in from kv in _exclusiveWinners let gid = kv.Key select kv.Value)
            {
                if (_raw.TryGetValue(winnerKey, out var state) && state.Amount > 0)
                {
                    _public[winnerKey] = state;
                }
            }
        }

    }

    public readonly struct VariableState
    {
        public readonly int Amount;
        public readonly long LastTick;

        public VariableState(int amount, long lastTick)
        {
            Amount = amount;
            LastTick = lastTick;
        }
    }
}
