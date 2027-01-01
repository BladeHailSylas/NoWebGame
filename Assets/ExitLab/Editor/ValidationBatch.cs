using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ExitLab
{
    // 명시적으로 등록한 메서드만 한 프로세스에서 실행한다. 입력 파일의 임의 코드를 호출하지 않는다.
    public static class ValidationBatch
    {
        internal const string Pointer = "g1-output-path.txt";

        internal static string[] ReadPlan(string root, string mode)
        {
            if (!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))
                throw new InvalidOperationException("Validation copy only");
            var methods = File.ReadAllLines(Path.Combine(root, mode + "-plan.txt"));
            if (methods.Length == 0) throw new InvalidOperationException("Empty plan");
            return methods;
        }

        internal static void BeginCase(string root, string method)
        {
            var folder = Path.Combine(root, method);
            if (!Directory.Exists(folder)) throw new DirectoryNotFoundException(folder);
            File.WriteAllText(Pointer, folder);
            File.WriteAllText(Path.Combine(folder, "started.flag"), method);
        }

        internal static void CompleteCase(string root, string method) =>
            File.WriteAllText(Path.Combine(root, method, "completed.flag"), method);

        public static void RunEdit()
        {
            string root = File.ReadAllText(Pointer).Trim();
            foreach (string method in ReadPlan(root, "edit"))
            {
                Action run = method switch
                {
                    "DamageBoundaryChecks.RunGain" => DamageBoundaryChecks.RunGain,
                    "DamageBoundaryChecks.RunApplication" => DamageBoundaryChecks.RunApplication,
                    "DamageBoundaryChecks.RunStress" => DamageBoundaryChecks.RunStress,
                    "DamageBoundaryChecks.RunCalculation" => DamageBoundaryChecks.RunCalculation,
                    _ => throw new ArgumentException("Unknown edit case " + method)
                };
                BeginCase(root, method);
                run();
                CompleteCase(root, method);
            }
        }
    }

    public static partial class V02IntegrationChecks
    {
        // Play Mode 전환 때 어셈블리가 다시 로드될 수 있으므로 계획의 경로만 보존한다.
        public static void RunBatch()
        {
            Guard();
            SessionState.SetString(Key+".batch", Output);
            Run();
        }

        static IEnumerable<object> RunPlan(string root)
        {
            bool previousCompleted=false;
            foreach (string method in ValidationBatch.ReadPlan(root, "play"))
            {
                IEnumerable<object> scenario = method switch
                {
                    "V02IntegrationChecks.RunGainReceivers" => GainReceivers(),
                    "V02IntegrationChecks.RunGainRestart" => GainRestart(),
                    "V02IntegrationChecks.RunGainOrder" => GainOrder(),
                    "V02IntegrationChecks.RunGainPaths" => GainPaths(),
                    "V02IntegrationChecks.RunGainBoosts" => GainBoosts(),
                    "V02IntegrationChecks.RunGainBuffLifetime" => GainBuffLifetime(),
                    "V02IntegrationChecks.RunGainFlow" => GainFlow(),
                    "V02IntegrationChecks.RunGainDelivery" => GainDelivery(),
                    "V02IntegrationChecks.RunDeathWindow" => DeathWindow(),
                    "V02IntegrationChecks.RunBodies" => Extra("Bodies"),
                    "V02IntegrationChecks.RunFlight" => Extra("Flight"),
                    "V02IntegrationChecks.RunOverlap" => Extra("Overlap"),
                    "V02IntegrationChecks.Run" => Main(),
                    _ => throw new ArgumentException("Unknown play case " + method)
                };
                if (previousCompleted) diagnostics.Clear();
                ValidationBatch.BeginCase(root, method);
                deadline = EditorApplication.timeSinceStartup + 300;
                foreach (var step in scenario) yield return step;
                // 각 시나리오가 End()에서 객체와 Trace를 모두 정리했을 때만 다음 사례를 시작한다.
                if (world != null || evidence != null || errors.Count != 0)
                    throw new InvalidOperationException("Unfinished scenario " + method);
                var result = new DriverResult { completed=true, status="Completed",
                    stage=SessionState.GetString(Key+".stage",""), errors=errors.ToArray(), diagnostics=diagnostics.ToArray() };
                File.WriteAllText(Path.Combine(Output,"v2-driver-result.json"),JsonUtility.ToJson(result,true));
                ValidationBatch.CompleteCase(root, method);
                // 마지막 결과는 Finish가 다시 쓰므로 다음 사례의 시작 시점에만 비운다.
                previousCompleted=true;
            }
        }
    }
}
