using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using UnityEngine;

namespace ExitLab
{
    // V1에서 추가한 검사만 사용하는 증거 DTO입니다. 검사 실행/Play 전환/Editor 종료는 담당하지 않습니다.
    [Serializable]
    internal sealed class V1CheckEvidence
    {
        [Serializable] internal sealed class Assertion
        {
            public string label, expected, actual;
            public bool passed;
        }
        public string caseId, runId, traceFile, outcomeVerdict = "NotEvaluated", processVerdict = "PendingExternalTrace";
        public bool completed;
        public List<Assertion> assertions = new();
        public List<string> failures = new(), cleanupErrors = new(), evidenceErrors = new();
        [NonSerialized] private TraceSession ownedSession;

        public V1CheckEvidence(string id)
        {
            caseId = id; runId = Guid.NewGuid().ToString("N");
            try
            {
                if (TraceRecorder.Current == null || TraceRecorder.Current.WorkerFinished)
                {
                    TraceRecorder.Start(new TraceOptions { DirectoryPath = Path.Combine(Output, "trace"), SourceLabel = id });
                    ownedSession = TraceRecorder.Current;
                }
                traceFile = TraceRecorder.Current?.FilePath;
                TraceRecorder.Mark("ScenarioStarted", caseId, runId);
            }
            catch (Exception e) { evidenceErrors.Add(e.ToString()); }
        }
        internal static string Output => Path.Combine(File.ReadAllText("g1-output-path.txt").Trim(), "v1");
        public void Check(bool passed, string label, object expected = null, object actual = null)
        {
            assertions.Add(new Assertion { label = label, passed = passed, expected = Convert.ToString(expected, System.Globalization.CultureInfo.InvariantCulture), actual = Convert.ToString(actual, System.Globalization.CultureInfo.InvariantCulture) });
            if (!passed) throw new InvalidOperationException(caseId + ": " + label);
        }
        public void Fail(Exception error) { failures.Add(error.ToString()); }
        // 각 소유 자원은 별도로 호출합니다. 하나의 정리 실패가 다음 정리 시도를 막지 않습니다.
        public void Cleanup(Action release)
        {
            try { release(); } catch (Exception e) { cleanupErrors.Add(e.ToString()); }
        }
        public void Finish(string outputOverride = null)
        {
            outcomeVerdict = failures.Count != 0 || assertions.Exists(a => !a.passed) ? "Fail" : completed ? "Pass" : "Incomplete";
            try { TraceRecorder.Mark("ScenarioEnded", caseId, runId); }
            catch (Exception e) { evidenceErrors.Add(e.ToString()); }
            if (ownedSession != null)
            {
                Cleanup(() => TraceRecorder.Stop());
                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (!ownedSession.WorkerFinished && DateTime.UtcNow < deadline) Thread.Sleep(1);
                if (!ownedSession.WorkerFinished || ownedSession.Health().incomplete) evidenceErrors.Add("Trace close incomplete");
            }
            // 도메인/정리 결과를 먼저 확정합니다. 출력 실패가 원래 FAIL을 덮어쓰지 않습니다.
            try
            {
                var directory = outputOverride ?? Output; Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, caseId + "-" + runId + ".json"), JsonUtility.ToJson(this, true));
            }
            catch (Exception e) { evidenceErrors.Add(e.ToString()); }
        }
        internal static void CheckFailureBoundaries()
        {
            // 의도된 실패를 Console에 던지지 않고, 호출자가 세 실패 원인을 독립적으로 받는지 확인합니다.
            var e = new V1CheckEvidence("B01.B03.InjectedFailure");
            bool released = false;
            try { e.Check(false, "injected domain failure", true, false); }
            catch (Exception error) { e.Fail(error); }
            e.Cleanup(() => throw new InvalidOperationException("injected cleanup failure"));
            e.Cleanup(() => released = true);
            Directory.CreateDirectory(Output);
            var blocked = Path.Combine(Output, "intentional-file-not-directory");
            File.WriteAllText(blocked, "evidence failure injection");
            e.Finish(blocked);
            bool rejected = false;
            try { e.RequireDomainSuccess(); } catch (Exception) { rejected = true; }
            if (!released || !rejected || e.outcomeVerdict != "Fail" || e.failures.Count != 1 || e.cleanupErrors.Count != 1 || e.evidenceErrors.Count != 1 || e.processVerdict != "PendingExternalTrace")
                throw new Exception("V1 failure boundary contract violated");
            File.WriteAllText(Path.Combine(Output, "failure-boundary-contract.json"), JsonUtility.ToJson(e, true));
        }

        public void RequireDomainSuccess()
        {
            if (!completed || outcomeVerdict != "Pass" || cleanupErrors.Count != 0 || evidenceErrors.Count != 0)
                throw new Exception(JsonUtility.ToJson(this));
        }
    }
}
