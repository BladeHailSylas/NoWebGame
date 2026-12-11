using NoWebGame.Entities.Core;
using NoWebGame.Combat.Runtime;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
namespace ExitLab
{
    // 격리된 부하 검사에서 실제 StatsBridge까지 피해를 전달하는 수신자입니다.
    public sealed class GameplayTraceLoadEntity : Entity, IVulnerable
    {
        public Context Context;
        public int Hits;
        internal override Context TraceContext => Context;
        public new void TakeDamage(DamageData data){Hits++;Context.Stats.TakeDamage(data);}
    }
}
