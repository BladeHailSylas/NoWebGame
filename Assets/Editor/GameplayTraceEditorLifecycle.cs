using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using UnityEditor;

namespace Editor
{
    /// <summary>Editor의 Play 종료와 assembly reload에서만 진단 writer를 종료합니다.</summary>
    [InitializeOnLoad]
    public static class GameplayTraceEditorLifecycle
    {
        static GameplayTraceEditorLifecycle()
        {
            EditorApplication.playModeStateChanged+=state=>
            { if(state==PlayModeStateChange.ExitingPlayMode)TraceRecorder.Stop(); };
            AssemblyReloadEvents.beforeAssemblyReload+=TraceRecorder.Stop;
            EditorApplication.quitting+=TraceRecorder.Stop;
        }
    }
}
