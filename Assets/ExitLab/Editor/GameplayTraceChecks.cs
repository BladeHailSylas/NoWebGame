using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace ExitLab
{
    /// <summary>격리 사본 전용. 기록 성공을 게임 상태의 oracle로 사용하지 않습니다.</summary>
    [InitializeOnLoad]
    public static class GameplayTraceChecks
    {
        private static readonly List<string> Results=new();
        private static readonly List<TraceSession> Sessions=new();
        private static string Output;
        static GameplayTraceChecks()
        {
            EditorApplication.playModeStateChanged+=state=>
            {
                if(!SessionState.GetBool("GameplayTrace.G1.Play",false))return;
                try
                {
                    if(state==PlayModeStateChange.EnteredPlayMode)
                    {
                        Output=File.ReadAllText("g1-output-path.txt").Trim();Results.Clear();
                        TraceRecorder.Start(Options("play-lifecycle"));var session=TraceRecorder.Current;
                        var go=new GameObject("G1 settings fixture");var settings=go.AddComponent<GameplayTraceSettings>();
                        var serialized=new SerializedObject(settings);
                        serialized.FindProperty("categories").intValue=-1;
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                        TraceRecorder.Stop();
                        typeof(TraceRecorder).GetProperty("Current").SetValue(null,null);
                        settings.traceEnabled=true;
                        typeof(GameplayTraceSettings).GetMethod("Attach",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(settings,null);
                        session=TraceRecorder.Current;
                        TraceRecorder.Mark("ScenarioStarted","G1-Lifecycle","1");
                        TraceRecorder.Mark("ScenarioSnapshot","G1-Lifecycle","1");
                        TraceRecorder.Mark("ScenarioEnded","G1-Lifecycle","1");
                        SessionState.SetString("GameplayTrace.G1.File",session.FilePath);
                        EditorApplication.ExitPlaymode();
                    }
                    if(state==PlayModeStateChange.EnteredEditMode)
                    {
                        SessionState.SetBool("GameplayTrace.G1.Play",false);
                        Output=File.ReadAllText("g1-output-path.txt").Trim();Results.Clear();
                        var rows=File.ReadAllLines(SessionState.GetString("GameplayTrace.G1.File","")).Select(JsonUtility.FromJson<TraceRecord>).ToArray();
                        Check(rows[0].session.categories=="All","serialized Inspector Everything starts as All");
                        Check(rows[0].eventName=="SessionStarted" && rows.Last().eventName=="SessionEnded","real Play exit closes independent session");
                        Check(rows.Count(r=>r.category=="Scenario")==3,"settings host retains explicit scenario markers");
                        Check(rows.Where(r=>r.category=="Scenario").All(r=>r.values.Any(v=>v.name=="snapshotCoverage")),"G1 markers disclose absence of automatic gameplay snapshot providers");
                        File.WriteAllLines(Path.Combine(Output,"g1-play-results.txt"),Results);EditorApplication.Exit(0);
                    }
                }
                catch(Exception error){SessionState.SetBool("GameplayTrace.G1.Play",false);Debug.LogException(error);EditorApplication.Exit(1);}
            };
        }
        public static void RunPlayMode()
        {
            if(!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))throw new Exception("Validation copy only");
            SessionState.SetBool("GameplayTrace.G1.Play",true);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);EditorApplication.EnterPlaymode();
        }
        private static void Check(bool value,string label) { if(!value)throw new Exception(label);Results.Add("PASS "+label); }
        private static void Wait(Func<bool> ready,string label)
        { var end=DateTime.UtcNow.AddSeconds(5);while(!ready() && DateTime.UtcNow<end)Thread.Sleep(1);Check(ready(),label); }
        private static TraceOptions Options(string name) => new() { DirectoryPath=Path.Combine(Output,name),SourceLabel="G1 validation",FlushMilliseconds=10,CloseMilliseconds=250 };
        private static TraceSession New(TraceOptions options,Func<Stream> open=null,Func<TraceRecord,string> encode=null)
        {
            var constructor=typeof(TraceSession).GetConstructor(BindingFlags.NonPublic|BindingFlags.Instance,null,
                new[]{typeof(TraceOptions),typeof(Func<Stream>),typeof(Func<TraceRecord,string>)},null);
            var session=(TraceSession)constructor.Invoke(new object[]{options,open,encode});Sessions.Add(session);return session;
        }
        private static TraceRecord Event(string name="Probe",TraceLinks links=null,params TraceValue[] values)
            => new(){eventName=name,links=links,values=values};
        private static TraceRecord[] Rows(TraceSession session) => File.ReadAllLines(session.FilePath).Select(JsonUtility.FromJson<TraceRecord>).ToArray();
        private static void Close(TraceSession session) { session.Close();Wait(()=>session.WorkerFinished,"writer released after close"); }

        public static void Run()
        {
            if(!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))throw new Exception("Validation copy only");
            Output=File.ReadAllText("g1-output-path.txt").Trim();Directory.CreateDirectory(Output);
            Results.Clear();Sessions.Clear();
            var ticker=NoWebGame.Systems.Time.Time.Ticker;var tick=ticker?.TickCount;
            try
            {
                EverythingSelection();NormalAndFilter();QueueLimits();EncodingFailures();IOFailures();TimeoutAndLease();IdentityAndFacade();HealthAndSnapshot();
                Check(ReferenceEquals(ticker,NoWebGame.Systems.Time.Time.Ticker) && ticker?.TickCount==tick,"trace does not replace or advance game clock");
                NamespaceMigrationChecks.Run();CastLifecycleChecks.RunWithRegression();
                Debug.Log("GameplayTraceChecks PASS "+Results.Count);
            }
            catch(Exception error){Results.Add("FAIL "+error);throw;}
            finally
            {
                TraceRecorder.Stop();foreach(var session in Sessions)session.Close();
                File.WriteAllLines(Path.Combine(Output,"g1-results.txt"),Results,new UTF8Encoding(false));
            }
        }
        private static void EverythingSelection()
        {
            var options=Options("everything");options.Categories=(TraceCategory)(-1);
            var session=New(options);
            Check(options.Categories==(TraceCategory)(-1),"normalization preserves caller options");
            session.Record(TraceCategory.Mechanism,Event("EverythingAtStart"));
            session.Configure(true,TraceCategory.CastCommit,false,"");
            session.Record(TraceCategory.Mechanism,Event("FilteredBeforeEverything"));
            session.Configure(true,(TraceCategory)(-1),false,"");
            session.Record(TraceCategory.Mechanism,Event("EverythingAfterConfigure"));
            session.Configure(true,(TraceCategory)(-1),false,"");
            session.Configure(true,(TraceCategory)16384,false,"");
            session.Record(TraceCategory.Stats,Event("InvalidConfigurePreserved"));
            Close(session);var rows=Rows(session);
            Check(rows[0].session.categories=="All","Everything header uses defined All");
            Check(rows.Any(r=>r.eventName=="EverythingAtStart") && rows.Any(r=>r.eventName=="EverythingAfterConfigure"),"Everything starts and enables runtime categories");
            Check(!rows.Any(r=>r.eventName=="FilteredBeforeEverything"),"ordinary category filter remains effective");
            Check(rows.Count(r=>r.eventName=="ConfigChanged")==2,"repeated Everything does not reset configuration epoch");
            Check(rows.Any(r=>r.eventName=="InvalidConfigurePreserved"),"undefined bits do not replace valid configuration");
            var invalid=Options("invalid-category");invalid.Categories=(TraceCategory)16384;
            var rejected=false;try { new TraceSession(invalid); }catch(ArgumentException){rejected=true;}
            Check(rejected,"undefined category bits still reject startup");
        }
        private static void NormalAndFilter()
        {
            var session=New(Options("normal"));
            Wait(()=>session.Health().written=="1","header written asynchronously");
            var text="한글 😀 \"quote\" \\ path\nnew line\t\u0001";
            session.Record(TraceCategory.Stats,Event("Values",null,TraceValue.Text("text",text),TraceValue.Number("dr",.15),TraceValue.Number("nan",double.NaN)),new TraceClock(long.MaxValue,"clock1"));
            session.Record(TraceCategory.Time,Event("ClockZero"),new TraceClock(0,"clock2"));
            session.Record(TraceCategory.Time,Event("ClockUnknown"));
            session.Record(TraceCategory.Stats,Event("LongText",null,TraceValue.Text("long",new string('가',1100))));
            session.Configure(true,TraceCategory.CC,false,"target1");
            session.Record(TraceCategory.Stats,Event("FilteredCategory"));
            session.Record(TraceCategory.CC,Event("FilteredActor",new TraceLinks{actorId="other"}));
            session.Record(TraceCategory.CC,Event("TargetAccepted",new TraceLinks{targetId="target1"}));
            session.Record(TraceCategory.CC,Event("FilteredDetail",new TraceLinks{ownerId="target1"}),detail:true);
            session.Record(TraceCategory.Lifetime,Event("LifecycleAlwaysOn"));
            session.Configure(false,TraceCategory.CC,false,"target1");
            session.Record(TraceCategory.CC,Event("Disabled",new TraceLinks{targetId="target1"}));
            session.Record(TraceCategory.Health,Event("HealthWhileDisabled"));
            session.Configure(true,TraceCategory.All,true,"");
            session.Record(TraceCategory.Stats,Event("Resume"));Close(session);
            var rows=Rows(session);
            Check(session.State==TraceWriterState.Closed && !session.Health().incomplete,"normal close complete in live health");
            Check(rows[0].eventName=="SessionStarted" && rows.Last().eventName=="SessionEnded","header and terminal record independent of Console");
            Check(rows.All(r=>r.sessionId==session.SessionId) && rows.Select(r=>long.Parse(r.seq)).SequenceEqual(Enumerable.Range(1,rows.Length).Select(n=>(long)n)),"FIFO sequence without filter-created gaps");
            Check(!rows.Any(r=>r.eventName.StartsWith("Filtered") || r.eventName=="Disabled") && session.Health().filtered=="4","category actor detail and disabled filters counted");
            Check(rows.Any(r=>r.eventName=="TargetAccepted") && rows.Any(r=>r.eventName=="LifecycleAlwaysOn") && rows.Any(r=>r.eventName=="HealthWhileDisabled"),"target match and mandatory lifecycle health categories");
            var value=rows.Single(r=>r.eventName=="Values");
            Check(value.values[0].text==text && value.values[1].number==.15,"Unicode escaping and gameplay double preserved");
            Check(!value.values[2].valid && value.values[2].invalidReason=="NaN" && value.values[2].number==0,"nonfinite value carries reason and placeholder");
            Check(value.tick==long.MaxValue.ToString() && value.clockKnown && value.clockId=="clock1","long tick string and clock preserved");
            Check(rows.Single(r=>r.eventName=="ClockZero").tickKnown && !rows.Single(r=>r.eventName=="ClockUnknown").tickKnown,"zero and unknown ticks distinct");
            Check(rows.Single(r=>r.eventName=="LongText").truncated,"long strings explicitly truncated");
            Check(rows.Single(r=>r.eventName=="Resume").configEpoch==4 && rows.Single(r=>r.eventName=="Resume").coverage=="ConfigChangedOrPartial","configuration epochs expose coverage discontinuity");
            Check(session.Health().lastWrittenSeq==rows.Last().seq && session.Health().lastFlushedSeq==rows.Last().seq,"live written and flushed watermarks include terminal line");
            Check(rows.Last().health.samplePhase.StartsWith("BeforeFooter"),"footer counters honestly describe pre-footer snapshot");
            Check(!File.ReadAllBytes(session.FilePath).Take(3).SequenceEqual(new byte[]{239,187,191}),"UTF8 output has no BOM");
            var second=New(Options("normal"));Close(second);
            Check(second.SessionId!=session.SessionId && second.FilePath!=session.FilePath && Rows(second)[0].seq=="1","new session never reuses file or sequence");
        }
        private static void QueueLimits()
        {
            using var gate=new ManualResetEventSlim(false);using var entered=new ManualResetEventSlim(false);
            var captured=new MemoryStream();var options=Options("count");options.QueueRecords=2;
            var session=New(options,()=>{entered.Set();gate.Wait();return captured;});
            Wait(()=>entered.IsSet,"writer open gate entered");
            session.Record(TraceCategory.Stack,Event("Accepted"));session.Record(TraceCategory.Stack,Event("Overflow"));
            Check(session.Health().queuedRecords==2 && session.Health().dropped=="1","record cap drops newest without waiting for blocked writer");
            gate.Set();Close(session);
            var rows=Encoding.UTF8.GetString(captured.ToArray()).Split('\n').Where(x=>x.Length>0).Select(JsonUtility.FromJson<TraceRecord>).ToArray();
            Check(rows.Any(r=>r.eventName=="Accepted") && !rows.Any(r=>r.eventName=="Overflow"),"older queued records retained");
            Check(rows.Last().health.dropped=="1" && rows.Last().health.lossDetailTruncated && session.Health().incomplete,"loss visible in footer and live health");
            Check(rows.Last().seq=="4" && rows[1].seq=="2","dropped sequence gap retained");

            using var bytesGate=new ManualResetEventSlim(false);var byteOptions=Options("bytes");byteOptions.QueueBytes=2048;byteOptions.RecordBytes=8192;
            var byteSession=New(byteOptions,()=>{bytesGate.Wait();return new MemoryStream();});
            byteSession.Record(TraceCategory.Stats,Event("BytesOverflow",null,TraceValue.Text("text",new string('가',1000))));
            Check(byteSession.Health().dropped=="1" && byteSession.Health().queuedBytes<=2048,"UTF8 byte cap independent of record count cap");
            bytesGate.Set();Close(byteSession);

            var recordOptions=Options("record");recordOptions.RecordBytes=4096;
            var record=New(recordOptions);record.Record(TraceCategory.Stats,Event("Oversize",null,Enumerable.Range(0,8).Select(n=>TraceValue.Text("v"+n,new string('x',1000))).ToArray()));
            Close(record);Check(record.Health().dropped=="1" && !Rows(record).Any(r=>r.eventName=="Oversize"),"oversize JSON record discarded as one unit");

            var capacityOptions=Options("capacity");capacityOptions.RecordBytes=4096;capacityOptions.SessionBytes=8192;
            var capacity=New(capacityOptions);for(int i=0;i<20;i++)capacity.Record(TraceCategory.Stack,Event("Capacity"));Close(capacity);
            Check(capacity.State==TraceWriterState.CapacityStopped && new FileInfo(capacity.FilePath).Length<=8192,"session byte ceiling includes reserved footer");
            Check(capacity.Health().incomplete && Rows(capacity).Last().reason=="CapacityStopped","file-capacity stop cannot look complete");
        }
        private static void EncodingFailures()
        {
            var session=New(Options("encoding"),encode:row=>row.eventName=="Inject"?throw new InvalidOperationException():JsonUtility.ToJson(row));
            session.Record(TraceCategory.Stack,Event("Inject"));session.Record(TraceCategory.Stack,Event("AfterFailure"));
            var thread=new Thread(()=>session.Record(TraceCategory.Stack,Event("WrongThread")));thread.Start();thread.Join();
            Close(session);
            Check(session.Health().encodeFailed=="1" && session.Health().wrongThread=="1" && session.Health().dropped=="2","encoder and wrong-thread failures isolated and counted");
            Check(Rows(session).Any(r=>r.eventName=="AfterFailure") && !Rows(session).Any(r=>r.eventName=="WrongThread"),"valid records continue after encoder failure without worker Unity calls");
            var footer=New(Options("footer"),encode:row=>row.eventName=="SessionEnded"?throw new InvalidOperationException():JsonUtility.ToJson(row));
            Close(footer);Check(footer.Health().incomplete && !Rows(footer).Any(r=>r.eventName=="SessionEnded"),"footer encoding failure stays incomplete");
            var invalid=New(Options("invalid-line"),encode:row=>row.eventName=="BadLine"?"{}\n{}":JsonUtility.ToJson(row));
            invalid.Record(TraceCategory.Stack,Event("BadLine"));Close(invalid);
            Check(invalid.Health().encodeFailed=="1","physical newline injection rejected");
        }
        private sealed class FaultStream : MemoryStream
        {
            internal bool WriteFails,FlushFails,DisposeFails;
            public override void Write(byte[] buffer,int offset,int count) { if(WriteFails)throw new IOException("InjectedWrite");base.Write(buffer,offset,count); }
            public override void Flush() { if(FlushFails)throw new IOException("InjectedFlush");base.Flush(); }
            protected override void Dispose(bool disposing){base.Dispose(disposing);if(DisposeFails)throw new IOException("InjectedDispose");}
        }
        private static void IOFailures()
        {
            var folderFile=Path.Combine(Output,"blocked-directory");File.WriteAllText(folderFile,"file");var bad=Options("ignored");bad.DirectoryPath=folderFile;
            var open=New(bad);Wait(()=>open.WorkerFinished,"path creation failure terminates only writer");
            Check(open.State==TraceWriterState.Faulted && open.Health().outputFailed=="1","invalid directory exposed in independent health");
            var original=Path.Combine(Output,"existing.jsonl");File.WriteAllText(original,"keep");
            var collision=New(Options("collision"),()=>new FileStream(original,FileMode.CreateNew));Wait(()=>collision.WorkerFinished,"collision worker ends");
            Check(File.ReadAllText(original)=="keep" && collision.State==TraceWriterState.Faulted,"existing file collision never overwrites prior recording");
            foreach(var kind in new[]{"write","flush","dispose"})
            {
                var stream=new FaultStream{WriteFails=kind=="write",FlushFails=kind=="flush",DisposeFails=kind=="dispose"};
                var session=New(Options(kind),()=>stream);
                if(kind=="dispose")Close(session);else Wait(()=>session.WorkerFinished,kind+" failure worker ends");
                Check(session.State==TraceWriterState.Faulted && session.Health().incomplete && session.Health().outputFailed=="1",kind+" exception never escapes gameplay producer");
                if(kind=="flush")Check(session.Health().lastFlushedSeq=="0" && session.Health().lastWrittenSeq!="0","written does not imply flushed");
            }
        }
        private static void TimeoutAndLease()
        {
            using var gate=new ManualResetEventSlim(false);using var entered=new ManualResetEventSlim(false);var stream=new MemoryStream();
            var options=Options("timeout");options.CloseMilliseconds=20;
            var stalled=New(options,()=>{entered.Set();gate.Wait();return stream;});Wait(()=>entered.IsSet,"stalled writer entered");
            var time=System.Diagnostics.Stopwatch.StartNew();stalled.Close();time.Stop();
            Check(stalled.State==TraceWriterState.CloseTimedOut && time.ElapsedMilliseconds<500,"close timeout bounds caller wait");
            var next=New(Options("lease"));
            Check(next.State==TraceWriterState.WriterUnavailable && next.WorkerFinished,"late writer prevents unbounded replacement threads");
            gate.Set();Wait(()=>stalled.WorkerFinished,"timed-out writer eventually releases lease");
            Check(!Encoding.UTF8.GetString(stream.ToArray()).Contains("SessionEnded"),"timed-out close has no misleading normal footer");
            var healthy=New(Options("after-timeout"));Close(healthy);Check(healthy.State==TraceWriterState.Closed,"new session starts after old writer actually ends");
        }
        private sealed class DangerousKey
        {
            public override int GetHashCode()=>throw new Exception("Game hash must not run");
            public override bool Equals(object obj)=>throw new Exception("Game equality must not run");
        }
        private static void IdentityAndFacade()
        {
            var ids=new TraceIdentityRegistry(2);var a=new DangerousKey();var b=new DangerousKey();
            var first=ids.GetOrCreate(a);Check(first==ids.GetOrCreate(a) && ids.GetOrCreate(b)!=first,"identity does not invoke gameplay equality/hash");
            Check(ids.GetOrCreate(new object())==null,"identity capacity bounded");ids.Release(a);
            Check(ids.GetOrCreate(a)!=first,"released identity is not reused");ids.Clear();Check(ids.GetOrCreate(a)!=first,"coverage reset keeps IDs unique");
            TraceRecorder.Start(new TraceOptions{DirectoryPath=""});Check(TraceRecorder.Current==null && TraceRecorder.LastStartError!="","facade isolates invalid startup options");
            TraceRecorder.Start(Options("facade"));var session=TraceRecorder.Current;
            TraceRecorder.Mark("ScenarioStarted","T05","1");TraceRecorder.Mark("ScenarioSnapshot","T05","1",new[]{TraceValue.Number("dr",.8)});
            TraceRecorder.Mark("ScenarioEnded","T05","1");TraceRecorder.Stop();Wait(()=>session.WorkerFinished,"facade session closes");
            Check(Rows(session).Count(r=>r.category=="Scenario")==3,"manual scenario markers and explicit value snapshot recorded");
            var go=new GameObject("G1 default settings");try{var settings=go.AddComponent<GameplayTraceSettings>();Check(!settings.traceEnabled,"new settings default OFF without modifying scene assets");}finally{UnityEngine.Object.DestroyImmediate(go);}
        }
        private static void HealthAndSnapshot()
        {
            var startup=New(Options("startup-encode"),encode:row=>throw new IOException("InjectedEncoding"));
            Check(startup.State==TraceWriterState.Faulted && startup.WorkerFinished && startup.Health().incomplete,"header failure releases writer lease without pretending a session started");
            using var gate=new ManualResetEventSlim(false);var memory=new MemoryStream();
            var session=New(Options("snapshot"),()=>{gate.Wait();return memory;});
            var value=TraceValue.Integer("hp",20);session.Record(TraceCategory.Stats,Event("Frozen",null,value));value.integer=99;
            gate.Set();Wait(()=>session.Health().written=="2","snapshot records drained");
            Wait(()=>session.Health().lastFlushedSeq=="2","periodic flush occurs without Close");
            session.Record(TraceCategory.Stack,null);
            Thread.Sleep(1050);session.Pulse();Close(session);
            var rows=Encoding.UTF8.GetString(memory.ToArray()).Split('\n').Where(x=>x.Length>0).Select(JsonUtility.FromJson<TraceRecord>).ToArray();
            Check(rows.Single(r=>r.eventName=="Frozen").values[0].integer==20,"queued strings do not observe later DTO mutations");
            Check(rows.Any(r=>r.eventName=="TraceGap") && rows.Any(r=>r.eventName=="HealthCheckpoint"),"health heartbeat exposes loss after recording recovers");
            Check(session.Health().encodeFailed=="1","invalid DTO observation cannot escape caller");
        }
    }
}
