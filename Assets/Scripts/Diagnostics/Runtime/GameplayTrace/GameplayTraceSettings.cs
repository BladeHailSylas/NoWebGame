using UnityEngine;

namespace NoWebGame.Diagnostics.Runtime.GameplayTrace
{
    /// <summary>독립 기록 설정입니다. 기존 AttackTraceSettings와 게임 객체의 수명을 제어하지 않습니다.</summary>
    [DisallowMultipleComponent]
    public sealed class GameplayTraceSettings : MonoBehaviour
    {
        public bool traceEnabled;
        public TraceCategory categories=TraceCategory.All;
        public bool detailed;
        public string actorFilter="";
        public string sourceLabel="unknown";
        public string testId="T01", runId="1";
        [Tooltip("Snapshot에 포함할 Entity입니다. 수동 marker 때만 읽으며 매 프레임 순회하지 않습니다.")]
        public NoWebGame.Entities.Core.Entity[] snapshotTargets=System.Array.Empty<NoWebGame.Entities.Core.Entity>();
        [SerializeField,TextArea(3,12)] private string recordingStatus;
        [SerializeField] private string outputFile;
        private static GameplayTraceSettings _owner;
        private float _nextStatus;
        internal static void ResetOwner() { _owner=null; }
        private void OnEnable() { if(Application.isPlaying)Attach(); }
        internal void Attach()
        {
            if(_owner && _owner!=this) { recordingStatus="Another GameplayTraceSettings owns this session.";return; }
            _owner=this;_nextStatus=0;Apply();
        }
        private void Update()
        {
            if(_owner!=this || !Application.isPlaying)return;
            try { Apply();TraceRecorder.Pulse();
            if(UnityEngine.Time.unscaledTime<_nextStatus)return;
            _nextStatus=UnityEngine.Time.unscaledTime+1;
            var session=TraceRecorder.Current;outputFile=session?.FilePath??"";
            recordingStatus=session==null ? "Not started. "+TraceRecorder.LastStartError : JsonUtility.ToJson(session.Health(),true);
            } catch { recordingStatus="Trace status unavailable; game state was not changed."; }
        }
        private void Apply()
        {
            try {
            if(traceEnabled && TraceRecorder.Current==null && string.IsNullOrEmpty(TraceRecorder.LastStartError))
            {
                var options=TraceRecorder.DefaultOptions();options.SourceLabel=sourceLabel;
                options.Categories=categories;options.Detailed=detailed;options.ActorFilter=actorFilter;
                TraceRecorder.Start(options);
            }
            TraceRecorder.Configure(traceEnabled,categories,detailed,actorFilter);
            } catch { recordingStatus="Trace settings could not start. Gameplay was not changed."; }
        }
        private void OnDisable()
        {
            if(_owner==this)_owner=null;
            // scene 이동/설정 객체 비활성화만으로 세션을 종료하지 않습니다. 종료는 Play 종료 또는 명시 Stop입니다.
        }
        [ContextMenu("Trace/Start scenario")]
        private void StartScenario() { if(Application.isPlaying && _owner==this)GameplayTraceSnapshot.Capture("ScenarioStarted",testId,runId,snapshotTargets); }
        [ContextMenu("Trace/Record observation marker")]
        private void ObserveScenario() { if(Application.isPlaying && _owner==this)GameplayTraceSnapshot.Capture("ScenarioSnapshot",testId,runId,snapshotTargets); }
        [ContextMenu("Trace/End scenario")]
        private void EndScenario() { if(Application.isPlaying && _owner==this)GameplayTraceSnapshot.Capture("ScenarioEnded",testId,runId,snapshotTargets); }
        [ContextMenu("Trace/Close session")]
        private void CloseSession() { if(Application.isPlaying && _owner==this)TraceRecorder.Stop(); }
        [ContextMenu("Trace/Start new session")]
        private void NewSession()
        {
            if(!Application.isPlaying || _owner!=this)return;
            var options=TraceRecorder.DefaultOptions();options.SourceLabel=sourceLabel;options.Categories=categories;
            options.Detailed=detailed;options.ActorFilter=actorFilter;TraceRecorder.Start(options);
            TraceRecorder.Configure(traceEnabled,categories,detailed,actorFilter);
        }
    }
}
