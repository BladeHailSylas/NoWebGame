using System;
using System.IO;
using System.Linq;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using UnityEngine;

namespace ExitLab
{
    public static class GainRegressionChecks
    {
        static string Output()
        {
            if(!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))
                throw new InvalidOperationException("Validation copy only");
            return File.ReadAllText("g1-output-path.txt").Trim();
        }

        public static void RunSessions()
        {
            var output=Output();
            if(TraceRecorder.Current!=null)throw new Exception("Fresh process required");
            var off=GainRegression.Sessions(output,"off");
            var evidence=new V1CheckEvidence("Gain.Sessions");
            try
            {
                evidence.Check(TraceRecorder.Current!=null,"trace active");
                var on=GainRegression.Sessions(output,"on");
                evidence.Check(off.Count==1006 && off.SequenceEqual(on),"30 sessions and identical receipts");
                evidence.completed=true;
            }
            catch(Exception ex){evidence.Fail(ex);}
            finally{evidence.Finish();}
            evidence.RequireDomainSuccess();
        }

        // 기존 진입점이 반환한 직후 이번 실행의 결과 디렉터리에 개별 원장을 복사한다.
        static void Legacy(Action run,string relative)
        {
            string output=Output();
            run();
            var path=Path.GetFullPath(Path.Combine(Application.dataPath,"../..",relative));
            File.Copy(path,Path.Combine(output,"legacy.txt"));
        }
        public static void Relations()=>Legacy(EntityRelationChecks.Run,"audit-results/target-relation-stage1-tests.txt");
        public static void Contracts()=>Legacy(TargetContractChecks.Run,"audit-results/target-refactor/stage2-contract-checks.txt");
        public static void Pipeline()=>Legacy(RelativeTargetPipelineChecks.Run,"target-stage2-tests.txt");
        public static void Cast()=>Legacy(CastCommitChecks.Run,"cast-commit-edit.txt");
        public static void Buffs()=>Legacy(StackBuffChecks.Run,"stack-s2-results.txt");
        public static void Triggers()=>Legacy(StackTriggerChecks.Run,"stack-s3-results.txt");
    }
}
