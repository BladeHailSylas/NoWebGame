using System;
using System.Globalization;

namespace NoWebGame.Diagnostics.Runtime.GameplayTrace
{
    [Flags]
    public enum TraceCategory
    {
        InputAI=1, CastCommit=2, Mechanism=4, Stack=8, Buff=16, CC=32, Trigger=64,
        VariableSwitch=128, Stats=256, Lifetime=512, Time=1024, Scenario=2048, Health=4096,
        All=8191
    }
    public enum TraceWriterState { Starting, Running, Draining, Closed, Faulted, CapacityStopped, CloseTimedOut, WriterUnavailable }

    /// <summary>0 Tick과 시계 미확인을 구분합니다. 게임 시계를 읽거나 진행시키지 않습니다.</summary>
    public readonly struct TraceClock
    {
        public readonly bool Known;
        public readonly long Tick;
        public readonly string ClockId;
        public TraceClock(long tick, string clockId = null) { Known=true; Tick=tick; ClockId=clockId; }
    }

    [Serializable]
    public sealed class TraceLinks
    {
        public string rootId, commandId, parentCommandId, effectId, damageId, causedByEffectId;
        public string causeSeq, requestId, stateId, receiptId, actorId, targetId, ownerId, definitionId;
    }

    /// <summary>임의 객체 대신 허용된 scalar만 받습니다. 이름은 이벤트 catalog의 필드 경로입니다.</summary>
    [Serializable]
    public sealed class TraceValue
    {
        public string name, kind, text, invalidReason;
        public bool known=true, valid=true, boolean;
        public double number;
        public int integer;
        public static TraceValue Text(string name, string value) => new() { name=name, kind="text", text=value, known=value!=null };
        public static TraceValue Integer(string name, int value) => new() { name=name, kind="integer", integer=value };
        public static TraceValue Boolean(string name, bool value) => new() { name=name, kind="boolean", boolean=value };
        public static TraceValue Number(string name, double value) => new() { name=name, kind="number", number=value };
    }

    [Serializable]
    public sealed class TraceRecord
    {
        public int schemaVersion=1, configEpoch;
        public string sessionId, seq, tick, clockId, frame, category, eventName, phase, reason, coverage;
        public bool tickKnown, clockKnown, frameKnown, truncated;
        public TraceLinks links;
        public TraceValue[] values;
        public TraceHealthSnapshot health;
        public TraceSessionInfo session;
    }

    [Serializable]
    public sealed class TraceSessionInfo
    {
        public string sourceLabel, unityVersion, applicationVersion, startedUtc, filePath;
        public int queueRecords, queueBytes, recordBytes, flushMilliseconds, closeMilliseconds;
        public string sessionBytes, categories, actorFilter;
        public bool detailed;
        public string filteredCountScope="RecordCallsOnly; IsEnabled gates are not counted";
    }

    [Serializable]
    public sealed class TraceHealthSnapshot
    {
        public string state, lastError, samplePhase, lastAttemptedSeq, lastWrittenSeq, lastFlushedSeq;
        public string attempted, accepted, written, filtered, dropped, encodeFailed, outputFailed, wrongThread, identityOverflow;
        public string firstLostSeq, lastLostSeq, bytesWritten;
        public int queuedRecords, queuedBytes;
        public bool lossDetailTruncated, incomplete;
    }

    public sealed class TraceOptions
    {
        public string DirectoryPath, SourceLabel="unknown", UnityVersion="unknown", ApplicationVersion="unknown";
        public int QueueRecords=8192, QueueBytes=8*1024*1024, RecordBytes=16*1024, FlushMilliseconds=1000, CloseMilliseconds=250;
        public long SessionBytes=256L*1024*1024;
        public TraceCategory Categories=TraceCategory.All;
        public bool Detailed;
        public string ActorFilter="";
        internal TraceOptions CopyAndValidate()
        {
            var copy=(TraceOptions)MemberwiseClone();
            copy.Categories=TraceCategories.Normalize(copy.Categories);
            if(string.IsNullOrWhiteSpace(DirectoryPath) || QueueRecords<1 || QueueBytes<1 || RecordBytes<2048 ||
               FlushMilliseconds<1 || CloseMilliseconds<0 || CloseMilliseconds>1000 || SessionBytes<(long)RecordBytes*2 ||
               (copy.Categories & ~TraceCategory.All)!=0) throw new ArgumentException("Invalid trace limits or path");
            return copy;
        }
    }
    internal static class TraceCategories
    {
        // Inspector의 Everything(-1)만 정의된 전체 집합으로 변환합니다. 다른 미정의 비트는 계속 거부합니다.
        internal static TraceCategory Normalize(TraceCategory value) => (int)value == -1 ? TraceCategory.All : value;
    }
    internal static class TraceNumbers
    {
        internal static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
