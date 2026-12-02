using System;
using Unity.Profiling;
namespace NoWebGame.Diagnostics.Runtime.GameplayTrace
{
    internal static class TraceProfiling
    {
        private static readonly ProfilerMarker Producer=new("GameplayTrace.Producer");
        [ThreadStatic] private static int _depth;
        internal static void Begin(){if(_depth++==0)Producer.Begin();}
        internal static void End(){if(--_depth==0)Producer.End();}
    }
}
