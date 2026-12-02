using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace NoWebGame.Diagnostics.Runtime.GameplayTrace
{
    /// <summary>메인 스레드에서 값만 수집하고 파일 쓰기는 한 worker가 담당합니다.</summary>
    public sealed class TraceSession
    {
        private readonly struct Line
        {
            internal readonly string Text;
            internal readonly int Bytes;
            internal readonly long Seq;
            internal Line(string text,int bytes,long seq) { Text=text;Bytes=bytes;Seq=seq; }
        }
        private static int _writerLease;
        private readonly ConcurrentQueue<Line> _queue=new();
        private readonly AutoResetEvent _wake=new(false);
        private readonly ManualResetEventSlim _drained=new(false), _done=new(false), _footerReady=new(false);
        private readonly TraceOptions _options;
        private readonly Func<Stream> _open;
        private readonly Func<TraceRecord,string> _encode;
        private readonly int _producerThread;
        private readonly TraceIdentityRegistry _identities=new();
        private readonly Stopwatch _pulseClock=Stopwatch.StartNew();
        private TraceCategory _categories;
        private bool _detailed, _recording=true;
        private string _actorFilter;
        private int _epoch=1, _state=(int)TraceWriterState.Starting, _accepting=1, _closeRequested, _closeCalled, _timedOut, _capacity;
        private int _queuedCount, _queuedBytes;
        private long _seq, _attempted, _accepted, _written, _filtered, _dropped, _encodeFailed, _outputFailed, _wrongThread, _identityOverflow;
        private long _firstLost, _lastLost, _lastWritten, _lastFlushed, _bytesWritten, _plannedBytes, _lastGapReported;
        private string _lastError="", _terminal;
        private long _terminalSeq;
        public string SessionId { get; }
        internal int CoverageEpoch => _epoch;
        public string FilePath { get; }
        public bool WorkerFinished => _done.IsSet;
        public TraceWriterState State => (TraceWriterState)Volatile.Read(ref _state);

        public TraceSession(TraceOptions options) : this(options,null,null) { }
        // 사본 fault 검사는 reflection으로 이 좁은 경계를 사용합니다. 게임 코드에는 노출하지 않습니다.
        internal TraceSession(TraceOptions options, Func<Stream> open, Func<TraceRecord,string> encode)
        {
            _options=options.CopyAndValidate();
            _producerThread=Thread.CurrentThread.ManagedThreadId;
            _categories=_options.Categories;_detailed=_options.Detailed;_actorFilter=_options.ActorFilter??"";
            _encode=encode ?? (row=>JsonUtility.ToJson(row,false));
            SessionId=Guid.NewGuid().ToString("N");
            var started=DateTime.UtcNow;
            FilePath=Path.Combine(_options.DirectoryPath,started.ToString("yyyyMMddTHHmmssfffZ")+"_"+SessionId+".jsonl");
            _open=open ?? (()=> { Directory.CreateDirectory(_options.DirectoryPath);return new FileStream(FilePath,FileMode.CreateNew,FileAccess.Write,FileShare.Read); });
            if(Interlocked.CompareExchange(ref _writerLease,1,0)!=0)
            { _accepting=0;_state=(int)TraceWriterState.WriterUnavailable;_lastError="PreviousWriterStillActive";_done.Set();return; }
            try
            {
                var row=new TraceRecord { eventName="SessionStarted",phase="started",
                    truncated=_options.SourceLabel?.Length>256 || _options.UnityVersion?.Length>64 || _options.ApplicationVersion?.Length>64 || FilePath.Length>1024,
                    session=new TraceSessionInfo {
                    sourceLabel=Limit(_options.SourceLabel,256),unityVersion=Limit(_options.UnityVersion,64),applicationVersion=Limit(_options.ApplicationVersion,64),
                    startedUtc=started.ToString("O"),filePath=Limit(FilePath,1024),queueRecords=_options.QueueRecords,queueBytes=_options.QueueBytes,
                    recordBytes=_options.RecordBytes,flushMilliseconds=_options.FlushMilliseconds,closeMilliseconds=_options.CloseMilliseconds,
                    sessionBytes=TraceNumbers.Text(_options.SessionBytes),categories=_categories.ToString(),actorFilter=Limit(_actorFilter,128),detailed=_detailed } };
                if(!Submit(TraceCategory.Health,row,default,false))
                { _state=(int)TraceWriterState.Faulted;_accepting=0;Interlocked.Exchange(ref _writerLease,0);_done.Set();return; }
                new Thread(WriteLoop) { IsBackground=true,Name="GameplayTrace writer" }.Start();
            }
            catch { _accepting=0;_state=(int)TraceWriterState.Faulted;Interlocked.Exchange(ref _writerLease,0);_done.Set();throw; }
        }

        private readonly System.Collections.Generic.HashSet<string> _observedEntities = new();
        internal bool FirstEntityObservation(string id) => id!=null && _observedEntities.Add(id);
        internal bool CanObserve(TraceCategory category) => Volatile.Read(ref _accepting)!=0 && _recording &&
            (category is TraceCategory.Lifetime or TraceCategory.Scenario || (_categories & category)!=0);
        internal void ObservationFailed()
        {
            try { Interlocked.Increment(ref _encodeFailed); Lose(NextSequence(), "ObservationCaptureFailed"); } catch { }
        }
        public bool IsEnabled(TraceCategory category, bool detail=false, TraceLinks links=null)
        {
            if(Volatile.Read(ref _accepting)==0)return false;
            if(category==TraceCategory.Health)return true;
            if(!_recording || (detail && !_detailed))return false;
            if(category is TraceCategory.Lifetime or TraceCategory.Scenario)return true;
            if((_categories & category)==0)return false;
            return string.IsNullOrEmpty(_actorFilter) || (links!=null &&
                (_actorFilter==links.actorId || _actorFilter==links.ownerId || _actorFilter==links.targetId));
        }
        public void Record(TraceCategory category,TraceRecord record,TraceClock clock=default,bool detail=false)
        { Submit(category,record,clock,detail); }
        private bool Submit(TraceCategory category,TraceRecord record,TraceClock clock,bool detail)
        {
            try
            {
                if(Thread.CurrentThread.ManagedThreadId!=_producerThread)
                { Interlocked.Increment(ref _wrongThread);Lose(NextSequence(),"WrongProducerThread");return false; }
                if(Volatile.Read(ref _accepting)==0) { Lose(NextSequence(),"NotAccepting");return false; }
                if(!IsEnabled(category,detail,record?.links)) { Interlocked.Increment(ref _filtered);return false; }
                var seq=NextSequence();
                string line;
                try { Prepare(record,category,clock,seq);line=_encode(record); }
                catch { Interlocked.Increment(ref _encodeFailed);Lose(seq,"EncodingFailed");return false; }
                if(string.IsNullOrEmpty(line) || line.IndexOfAny(new[]{'\r','\n'})>=0)
                { Interlocked.Increment(ref _encodeFailed);Lose(seq,"InvalidJSONLine");return false; }
                var bytes=Encoding.UTF8.GetByteCount(line)+1;
                if(bytes>_options.RecordBytes) { Lose(seq,"RecordTooLarge");return false; }
                // 단일 생산자와 concurrent queue를 사용하며 사용자 lock/디스크 대기는 없습니다.
                if(_plannedBytes+bytes>_options.SessionBytes-_options.RecordBytes)
                { _capacity=1;_accepting=0;_state=(int)TraceWriterState.CapacityStopped;Lose(seq,"FileCapacity");return false; }
                if(Volatile.Read(ref _queuedCount)>=_options.QueueRecords || Volatile.Read(ref _queuedBytes)+bytes>_options.QueueBytes)
                { Lose(seq,"QueueCapacity");return false; }
                Interlocked.Increment(ref _queuedCount);Interlocked.Add(ref _queuedBytes,bytes);
                try { _queue.Enqueue(new Line(line,bytes,seq)); }
                catch { Interlocked.Decrement(ref _queuedCount);Interlocked.Add(ref _queuedBytes,-bytes);Lose(seq,"QueueAllocationFailed");return false; }
                _plannedBytes+=bytes;Interlocked.Increment(ref _accepted);
                // IO 실패와 enqueue가 경합했더라도 마지막 불필요한 참조를 남기지 않습니다.
                if(_done.IsSet)ClearQueue();
                _wake.Set();return true;
            }
            catch { _lastError="UnexpectedRecorderFailure";Interlocked.Increment(ref _encodeFailed);return false; }
        }
        private long NextSequence() { Interlocked.Increment(ref _attempted);return Interlocked.Increment(ref _seq); }
        private void Lose(long seq,string reason)
        {
            Interlocked.Increment(ref _dropped);
            var first=Interlocked.Read(ref _firstLost);
            while((first==0 || seq<first) && Interlocked.CompareExchange(ref _firstLost,seq,first)!=first)first=Interlocked.Read(ref _firstLost);
            var last=Interlocked.Read(ref _lastLost);
            while(seq>last && Interlocked.CompareExchange(ref _lastLost,seq,last)!=last)last=Interlocked.Read(ref _lastLost);
            _lastError=reason;
        }
        private void Prepare(TraceRecord row,TraceCategory category,TraceClock clock,long seq)
        {
            if(row==null || string.IsNullOrEmpty(row.eventName))throw new ArgumentException("Event required");
            row.schemaVersion=1;row.sessionId=SessionId;row.seq=TraceNumbers.Text(seq);row.category=category.ToString();row.configEpoch=_epoch;
            row.tickKnown=clock.Known;row.tick=clock.Known?TraceNumbers.Text(clock.Tick):"";
            row.clockKnown=!string.IsNullOrEmpty(clock.ClockId);row.clockId=Limit(clock.ClockId,64);
            row.coverage=_epoch!=1 ? "ConfigChangedOrPartial" :
                _categories!=TraceCategory.All || !string.IsNullOrEmpty(_actorFilter) ? "FilteredFromSessionStart" : "FromTraceSessionStart";
            row.truncated|=row.eventName.Length>96 || row.phase?.Length>64 || row.reason?.Length>256;
            row.eventName=Limit(row.eventName,96);row.phase=Limit(row.phase,64);row.reason=Limit(row.reason,256);
            if(row.values==null)return;
            if(row.values.Length>64) { Array.Resize(ref row.values,64);row.truncated=true; }
            foreach(var value in row.values)
            {
                if(value==null)continue;
                if(value.text?.Length>1024){value.text=Limit(value.text,1024);row.truncated=true;}
                row.truncated|=value.name?.Length>96 || value.kind?.Length>24;
                value.name=Limit(value.name,96);value.kind=Limit(value.kind,24);
                if(double.IsNaN(value.number) || double.IsInfinity(value.number))
                { value.valid=false;value.invalidReason=double.IsNaN(value.number)?"NaN":value.number>0?"PositiveInfinity":"NegativeInfinity";value.number=0; }
            }
        }
        private static string Limit(string value,int max)
        {
            if(value==null)return "";if(value.Length<=max)return value;
            if(char.IsHighSurrogate(value[max-1]))max--;return value.Substring(0,max);
        }
        public void Configure(bool enabled,TraceCategory categories,bool detailed,string actorFilter)
        {
            try
            {
                categories=TraceCategories.Normalize(categories);
                if(Thread.CurrentThread.ManagedThreadId!=_producerThread || (categories & ~TraceCategory.All)!=0)return;
                actorFilter=Limit(actorFilter,128);
                if(enabled==_recording && categories==_categories && detailed==_detailed && actorFilter==_actorFilter)return;
                _epoch++;_identities.Clear();_observedEntities.Clear();
                Record(TraceCategory.Health,new TraceRecord{eventName="ConfigChanged",phase="observed",values=new[]{
                    TraceValue.Boolean("enabledBefore",_recording),TraceValue.Boolean("enabledAfter",enabled),
                    TraceValue.Text("categoriesBefore",_categories.ToString()),TraceValue.Text("categoriesAfter",categories.ToString()),
                    TraceValue.Boolean("detailed",detailed),TraceValue.Text("actorFilter",actorFilter)}});
                _recording=enabled;_categories=categories;_detailed=detailed;_actorFilter=actorFilter;
            }
            catch { _lastError="ConfigurationObservationFailed"; }
        }
        public string Identity(object value)
        {
            if(!_recording || Volatile.Read(ref _accepting)==0 || Thread.CurrentThread.ManagedThreadId!=_producerThread)return null;
            try { var id=_identities.GetOrCreate(value);if(value!=null && id==null)Interlocked.Increment(ref _identityOverflow);return id; }
            catch { Interlocked.Increment(ref _identityOverflow);return null; }
        }
        public void ReleaseIdentity(object value) { try { if(Thread.CurrentThread.ManagedThreadId==_producerThread)_identities.Release(value); }catch{_lastError="IdentityReleaseFailed";} }
        public void Pulse(TraceClock clock=default)
        {
            try
            {
                if(Thread.CurrentThread.ManagedThreadId!=_producerThread || _pulseClock.ElapsedMilliseconds<1000 || Volatile.Read(ref _accepting)==0)return;
                _pulseClock.Restart();var dropped=Interlocked.Read(ref _dropped);
                if(dropped!=_lastGapReported)
                { Record(TraceCategory.Health,new TraceRecord{eventName="TraceGap",reason="SeeHealthLossSummary",health=Health()},clock);_lastGapReported=dropped; }
                Record(TraceCategory.Health,new TraceRecord{eventName="HealthCheckpoint",health=Health()},clock);
            }
            catch { _lastError="HealthObservationFailed"; }
        }
        public TraceHealthSnapshot Health()
        {
            return new TraceHealthSnapshot{state=State.ToString(),lastError=_lastError,samplePhase="LiveApproximate",
                lastAttemptedSeq=TraceNumbers.Text(Interlocked.Read(ref _seq)),lastWrittenSeq=TraceNumbers.Text(Interlocked.Read(ref _lastWritten)),lastFlushedSeq=TraceNumbers.Text(Interlocked.Read(ref _lastFlushed)),
                attempted=TraceNumbers.Text(Interlocked.Read(ref _attempted)),accepted=TraceNumbers.Text(Interlocked.Read(ref _accepted)),written=TraceNumbers.Text(Interlocked.Read(ref _written)),
                filtered=TraceNumbers.Text(Interlocked.Read(ref _filtered)),dropped=TraceNumbers.Text(Interlocked.Read(ref _dropped)),encodeFailed=TraceNumbers.Text(Interlocked.Read(ref _encodeFailed)),
                outputFailed=TraceNumbers.Text(Interlocked.Read(ref _outputFailed)),wrongThread=TraceNumbers.Text(Interlocked.Read(ref _wrongThread)),identityOverflow=TraceNumbers.Text(Interlocked.Read(ref _identityOverflow)),
                firstLostSeq=TraceNumbers.Text(Interlocked.Read(ref _firstLost)),lastLostSeq=TraceNumbers.Text(Interlocked.Read(ref _lastLost)),bytesWritten=TraceNumbers.Text(Interlocked.Read(ref _bytesWritten)),
                queuedRecords=Volatile.Read(ref _queuedCount),queuedBytes=Volatile.Read(ref _queuedBytes),lossDetailTruncated=Interlocked.Read(ref _dropped)>0,
                incomplete=Interlocked.Read(ref _dropped)>0 || Interlocked.Read(ref _encodeFailed)>0 || Interlocked.Read(ref _outputFailed)>0 || _timedOut!=0 || _capacity!=0 || _identityOverflow>0 || State==TraceWriterState.WriterUnavailable};
        }
        public void Close()
        {
            try
            {
                if(Thread.CurrentThread.ManagedThreadId!=_producerThread)return;
                if(Interlocked.Exchange(ref _closeCalled,1)!=0)return;
                _accepting=0;_closeRequested=1;_identities.Clear();
                if(_done.IsSet)return;
                if(_capacity==0)_state=(int)TraceWriterState.Draining;
                var timer=Stopwatch.StartNew();_wake.Set();
                if(!_drained.Wait(_options.CloseMilliseconds)) { TimeoutClose();return; }
                if(_outputFailed>0) { _footerReady.Set();return; }
                var row=new TraceRecord{eventName="SessionEnded",phase="drained",reason=_capacity!=0?"CapacityStopped":"DrainComplete",health=Health()};
                row.health.samplePhase="BeforeFooter; flush completion is available in live health";
                _terminalSeq=NextSequence();
                try
                {
                    Prepare(row,TraceCategory.Health,default,_terminalSeq);var line=_encode(row);
                    var bytes=Encoding.UTF8.GetByteCount(line)+1;
                    if(line.IndexOfAny(new[]{'\r','\n'})>=0 || bytes>_options.RecordBytes || _bytesWritten+bytes>_options.SessionBytes)throw new InvalidOperationException("FooterTooLarge");
                    _terminal=line;Interlocked.Increment(ref _accepted);
                }
                catch { Interlocked.Increment(ref _encodeFailed);Lose(_terminalSeq,"FooterEncodingFailed"); }
                _footerReady.Set();
                var left=Math.Max(0,_options.CloseMilliseconds-(int)timer.ElapsedMilliseconds);
                if(!_done.Wait(left))TimeoutClose();
            }
            catch { _lastError="CloseObservationFailed";TimeoutClose(); }
        }
        private void TimeoutClose()
        { _timedOut=1;_lastError="CloseTimedOut";_state=(int)TraceWriterState.CloseTimedOut;_footerReady.Set(); }
        private void WriteLoop()
        {
            try
            {
                using(var stream=_open())
                {
                    if(_closeRequested==0 && _capacity==0)_state=(int)TraceWriterState.Running;
                    var flush=Stopwatch.StartNew();
                    while(true)
                    {
                        var found=_queue.TryDequeue(out var line);
                        if(found){Interlocked.Decrement(ref _queuedCount);Interlocked.Add(ref _queuedBytes,-line.Bytes);}
                        if(found)WriteLine(stream,line.Text,line.Seq);
                        if(flush.ElapsedMilliseconds>=_options.FlushMilliseconds)
                        { stream.Flush();Interlocked.Exchange(ref _lastFlushed,Interlocked.Read(ref _lastWritten));flush.Restart(); }
                        if(!found && Volatile.Read(ref _closeRequested)!=0)
                        {
                            stream.Flush();Interlocked.Exchange(ref _lastFlushed,Interlocked.Read(ref _lastWritten));_drained.Set();
                            _footerReady.Wait();
                            if(_terminal!=null && _timedOut==0) { WriteLine(stream,_terminal,_terminalSeq);stream.Flush();Interlocked.Exchange(ref _lastFlushed,Interlocked.Read(ref _lastWritten)); }
                            break;
                        }
                        if(!found)_wake.WaitOne(Math.Min(_options.FlushMilliseconds,100));
                    }
                }
                if(_timedOut==0)_state=(int)(_capacity!=0?TraceWriterState.CapacityStopped:TraceWriterState.Closed);
            }
            catch(Exception error)
            {
                _accepting=0;Interlocked.Increment(ref _outputFailed);_lastError="IO:"+error.GetType().Name;
                _state=(int)TraceWriterState.Faulted;
            }
            finally
            {
                ClearQueue();
                _drained.Set();Interlocked.Exchange(ref _writerLease,0);_done.Set();
            }
        }
        private void WriteLine(Stream stream,string text,long seq)
        {
            var bytes=Encoding.UTF8.GetBytes(text+"\n");stream.Write(bytes,0,bytes.Length);
            Interlocked.Add(ref _bytesWritten,bytes.Length);Interlocked.Exchange(ref _lastWritten,seq);Interlocked.Increment(ref _written);
        }
        private void ClearQueue()
        { while(_queue.TryDequeue(out var line)){Interlocked.Decrement(ref _queuedCount);Interlocked.Add(ref _queuedBytes,-line.Bytes);} }
    }
}
