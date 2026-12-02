using System;
using System.Runtime.CompilerServices;

namespace NoWebGame.Diagnostics.Runtime.GameplayTrace
{
    /// <summary>진단 전용으로 개수를 제한한 identity입니다. 게임 Equals/GetHashCode는 호출하지 않습니다.</summary>
    public sealed class TraceIdentityRegistry
    {
        private sealed class Entry { internal string Id; }
        private ConditionalWeakTable<object, Entry> _entries=new();
        private readonly int _limit;
        private long _next;
        private int _count;
        public TraceIdentityRegistry(int limit=8192) { if(limit<1)throw new ArgumentOutOfRangeException(nameof(limit)); _limit=limit; }
        public string GetOrCreate(object value)
        {
            if(value==null)return null;
            if(_entries.TryGetValue(value,out var entry))return entry.Id;
            // 자동 GC 회수량은 추측하지 않고 명시적 Release까지 보수적으로 상한에 포함합니다.
            if(_count>=_limit)return null;
            var id="o"+TraceNumbers.Text(++_next);
            _entries.Add(value,new Entry{Id=id});_count++;return id;
        }
        public void Release(object value) { if(value!=null && _entries.Remove(value))_count--; }
        public void Clear() { _entries=new ConditionalWeakTable<object,Entry>(); _count=0; }
    }
}
