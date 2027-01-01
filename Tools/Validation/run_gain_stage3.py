"""Gain 3단계 검사 목록과 증빙 판정. 프로젝트 준비와 실행은 공통 모듈에서 처리한다."""
import json
import sys

sys.dont_write_bytecode = True
import v02_trace_checks as trace
from unity_runner import Case, run_suite
from unity_workspace import require, write


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def check_receivers(rows):
    # 3단계 판정은 수신 결과를 Unity 단언으로 확인한다. 4단계는 별도 판독기를 추가한다.
    # 여기서는 두 치명타 및 기존 Damage 기록과의 정합성을 판독한다.
    deaths = trace.events(rows, "DamageBatchApplied")
    trace.count(deaths, 2, "source death and receiver death")
    trace.require(all(trace.value(r, "hpAfter") == 0 for r in deaths), "both deaths required")
    trace.require(int(deaths[0]["tick"]) < int(deaths[1]["tick"]), "death tick order")


def inspect_case(folder, expectation):
    if expectation.endswith(".txt"):
        lines = (folder / expectation).read_text(encoding="utf-8-sig").splitlines()
        require(lines and all(s.startswith("PASS ") for s in lines), "Check " + expectation)
        require(len(lines) >= {"gain.txt": 34, "batch.txt": 57, "boundary.txt": 14}[expectation],
                "Incomplete assertions: " + expectation)
        return len(lines)
    driver = folder / "v2-driver-result.json"
    if folder.name.startswith("V02IntegrationChecks."):
        require(driver.exists() and read(driver)["completed"], "Incomplete Play Mode driver")
    files = sorted((folder / "v1").glob("*.json"))
    require(files, "Missing Unity evidence")
    seen, total = set(), 0
    for file in files:
        domain = read(file)
        case = domain["caseId"]
        require(case not in seen and case in trace.PROFILES, "Unexpected or duplicate case " + case)
        seen.add(case)
        verdict = trace.evaluate(domain, domain["traceFile"])
        write(folder / (case + "-verdict.json"), verdict)
        require(verdict["verdict"] == "Pass", case + ": " + str(verdict.get("errors")))
        assertions = domain["assertions"]
        require(assertions and all(a["passed"] for a in assertions), "Failed assertions " + case)
        if case == "Gain.Receivers":
            labels = {a["label"] for a in assertions}
            matrix = {f"matrix mask={m} source={s} resource={r}"
                      for m in range(8) for s in ("Receiver", "Ally") for r in range(4)}
            require(matrix <= labels, "Incomplete 64-case permission matrix")
            require("destroyed receiver cannot gain" in labels, "Missing lifetime checks")
        total += len(assertions)
    if expectation == "integration":
        require(len(seen) == 15 and all(x.startswith("V2.") for x in seen),
                "Expected 15 integration scenarios")
    else:
        require(seen == {expectation}, "Unexpected domain list: " + str(seen))
    return total


def stage3_cases():
    trace.PROFILES["Gain.Receivers"] = check_receivers
    basic = [
        Case("DamageBoundaryChecks.RunGain", "gain.txt", "edit"),
        Case("V02IntegrationChecks.RunGainReceivers", "Gain.Receivers", "play"),
        Case("DamageBoundaryChecks.RunApplication", "Damage.Batch", "edit"),
        Case("V02IntegrationChecks.RunDeathWindow", "Damage.Window", "play"),
    ]
    extended = [
        Case("DamageBoundaryChecks.RunCalculation", "batch.txt", "edit"),
        Case("DamageBoundaryChecks.RunPlayMode", "boundary.txt"),
        Case("V02IntegrationChecks.RunBodies", "Damage.Bodies", "play"),
        Case("V02IntegrationChecks.RunFlight", "Damage.Flight", "play"),
        Case("V02IntegrationChecks.RunOverlap", "Damage.Overlap", "play"),
        # RunStress는 TraceRecorder.Current가 비어 있을 때 시작해야 한다.
        Case("DamageBoundaryChecks.RunStress", "Damage.Stress", "edit", order=-1),
        Case("V02IntegrationChecks.Run", "integration", "play"),
    ]
    return basic, extended


def main():
    basic, extended = stage3_cases()
    return run_suite("Gain3", basic, extended, inspect_case, required=(
        "Assets/ExitLab/GainReceiverChecks.cs",
        "Assets/ExitLab/Editor/V02IntegrationChecks.Gain.cs",
        "Assets/ExitLab/Editor/ValidationBatch.cs",
    ))


if __name__ == "__main__":
    sys.exit(main())
