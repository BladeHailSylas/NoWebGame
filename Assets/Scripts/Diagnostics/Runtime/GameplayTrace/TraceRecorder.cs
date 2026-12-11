using System;
using System.IO;
using UnityEngine;

namespace NoWebGame.Diagnostics.Runtime.GameplayTrace
{
    /// <summary>게임 호출부는 이 예외 격리 경계를 사용합니다. 기록의 성공 여부는 게임 분기에 사용하지 않습니다.</summary>
    public static class TraceRecorder
    {
        public static TraceSession Current { get; private set; }
        public static string LastStartError { get; private set; }="";
        public static bool IsEnabled(TraceCategory category,bool detail=false,TraceLinks links=null)
            => Current?.IsEnabled(category,detail,links)==true;
        public static void Start(TraceOptions options)
        {
            try
            {
                Stop();Current=null;LastStartError="";
                Current=new TraceSession(options);
            }
            catch(Exception error){LastStartError=error.GetType().Name;}
        }
        public static void Stop() { try { Current?.Close(); }catch { LastStartError="StopFailed"; } }
        public static void Record(TraceCategory category,TraceRecord record,TraceClock clock=default,bool detail=false)
        { try { Current?.Record(category,record,clock,detail); }catch { LastStartError="RecordBoundaryFailure"; } }
        public static void Configure(bool enabled,TraceCategory categories,bool detailed,string actorFilter)
        { try { Current?.Configure(enabled,categories,detailed,actorFilter); }catch { LastStartError="ConfigurationFailed"; } }
        public static void Pulse() { try { Current?.Pulse(); }catch { LastStartError="HealthFailed"; } }
        public static void Mark(string eventName,string testId,string runId,TraceValue[] snapshot=null,TraceClock clock=default)
        {
            if(!IsEnabled(TraceCategory.Scenario))return;
            try
            {
                if(eventName is not ("ScenarioStarted" or "ScenarioSnapshot" or "ScenarioEnded"))return;
                var count=Math.Min(snapshot?.Length??0,60);
                var values=new TraceValue[count+3];
                values[0]=TraceValue.Text("testId",testId);values[1]=TraceValue.Text("runId",runId);
                values[2]=TraceValue.Text("snapshotCoverage",snapshot==null?"MarkerOnlyNoSnapshotRequested":"CallerSuppliedValuesOnly");
                if(count>0)Array.Copy(snapshot,0,values,3,count);
                Record(TraceCategory.Scenario,new TraceRecord{eventName=eventName,phase="observed",values=values,truncated=(snapshot?.Length??0)>count},clock);
            }
            catch { LastStartError="MarkerFailed"; }
        }
        public static TraceOptions DefaultOptions() => new() { DirectoryPath=Path.Combine(Application.persistentDataPath,"GameplayTraces"),
            UnityVersion=Application.unityVersion,ApplicationVersion=Application.version };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlay()
        {
            Stop();Current=null;LastStartError="";GameplayTraceSettings.ResetOwner();
            Application.quitting-=Stop;Application.quitting+=Stop;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void FindSettingsAfterLoad()
        {
            // Domain Reload/Scene Reload OFF에서도 설정의 OnEnable 호출 여부에 의존하지 않습니다.
            try
            {
                foreach(var settings in UnityEngine.Object.FindObjectsByType<GameplayTraceSettings>(FindObjectsInactive.Exclude,FindObjectsSortMode.InstanceID))
                    if(settings.isActiveAndEnabled)settings.Attach();
            }
            catch { LastStartError="SettingsDiscoveryFailed"; }
        }
    }
}
