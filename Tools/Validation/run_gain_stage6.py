"""Gain 6단계 통합 회귀. 실행별 원장과 Trace를 별도로 판독한다."""
import csv
import json
import subprocess
import sys
from collections import Counter
from pathlib import Path

sys.dont_write_bytecode = True
import v02_trace_checks as trace
from v02_trace_checks import count, events, require, value
from run_gain_stage4 import ledger, STAGE4_INPUTS, inspect_case
from run_gain_stage5 import stage5_cases
from unity_runner import Case, run_suite

HERE = Path(__file__).resolve().parent


def restart(rows):
    outcomes = ledger(rows)
    count(outcomes,12,"three new combat worlds")
    require(len({r["clockId"] for r in outcomes})==3,"clock reused")
    for i in range(3):
        group=outcomes[4*i:4*i+4]
        require(len({r["clockId"] for r in group})==1,"cross-session receipt")
        require([(value(r,"status"),value(r,"actual"),value(r,"overflow")) for r in group] ==
                [("Rejected",0,0),("Applied",10,15),("Applied",1,0),("Discarded",0,0)],"cap and restart")
        require(group[0]["reason"]=="PermissionDenied" and group[-1]["reason"]=="Released",
                "denied or released reason")


def order(rows):
    results = ledger(rows)
    count(results, 48, "eight combinations x six receipts")
    damage = events(rows, "DamageQueued")
    count(damage, 40, "two setup and three concurrent hits per combination")
    for i in range(8):
        batch = results[i*6:i*6+6]
        tick = int(value(batch[0], "receivedTick"))
        require(all(int(value(r, "receivedTick")) == tick and int(r["tick"]) == tick+1 for r in batch),
                "different receipt or resolution ticks")
        hits = damage[i*5:i*5+5]
        require(all(int(r["tick"]) == tick-(4 if i>=4 else 2) for r in hits[:2]), "delay or preparation")
        require([r["links"]["targetId"] for r in hits[2:]] == [r["links"]["targetId"] for r in batch[:3]]
                and all(int(r["tick"]) == tick for r in hits[2:]), "damage and gain receipt mismatch")
        requests = events(rows,"GainRequested")[i*6:i*6+6]
        for hit, gain in zip(hits[2:], requests[:3]):
            require((int(hit["seq"]) < int(gain["seq"])) == bool(i%2), "registration direction")
        require(len({value(r,"sourceId") for r in batch}) == 1+(i//2)%2, "caster combination")
        expected = [(20,0,0),(20,20,0),(30,30,0)]
        expected += [(20,20,0),(15,0,15)] if i%2 else [(15,15,0),(20,5,15)]
        expected += [(10,10,0)]
        require([(value(r,"requested"),value(r,"actual"),value(r,"overflow")) for r in batch] == expected,
                "order or cap mismatch " + str(i))
        require(batch[0]["reason"] == "Dead" and value(batch[0],"status") == "Rejected",
                "lethal gain must be rejected")


def paths(rows):
    outcomes = ledger(rows)
    applied = [r for r in outcomes if r["eventName"] == "GainApplied"]
    require([value(r,"actual") for r in applied] == [11,11,11,11,7], "area and retarget")
    targets = Counter(r["links"]["targetId"] for r in applied[:4])
    require(len(targets)==2 and set(targets.values())=={2} and applied[4]["links"]["targetId"] not in targets,
            "per-target area or retarget")
    ticks = [int(r["tick"]) for r in applied[:4]]
    require(ticks == [ticks[0],ticks[0],ticks[0]+15,ticks[0]+15], "area cadence")
    count([r for r in events(rows,"ChainRequested") if value(r,"source")=="gainPaths"],3,"path requests")
    require(not any(value(r,"requested")==19 for r in outcomes), "missing owner fallback")
    count([r for r in outcomes if r["eventName"]=="GainRejected" and r["reason"]=="InvalidTarget"],1,
          "exit point cannot receive gain")


def sessions(rows):
    outcomes = ledger(rows)
    count(outcomes,1006,"session result count")
    clocks = Counter(r["clockId"] for r in outcomes)
    require(Counter(clocks.values()) == {17:29,513:1}, "mixed sessions")
    for clock in clocks:
        group = [r for r in outcomes if r["clockId"] == clock]
        require([int(value(r,"sequence")) for r in group] == list(range(1,len(group)+1)), "receipt sequence")
        require(group[-1]["eventName"]=="GainDiscarded" and group[-1]["reason"]=="Released",
                "pending receipt on release")
        for i, r in enumerate(group[:-1]):
            kind = ("Health","Shield","SpecialShield","Mana")[i%4]
            require(value(r,"resource")==kind and value(r,"actual")== (0 if i%4==0 else 3)
                    and value(r,"overflow")== (3 if i%4==0 else 0) and int(r["tick"])==1, "stress result")


def reader(folder, script, *args):
    proc = subprocess.run([sys.executable,"-B",str(HERE/script),*args],cwd=HERE,
                          capture_output=True,timeout=600)
    (folder/(script+".log")).write_bytes(proc.stdout+proc.stderr)
    require(proc.returncode==0, "reader regression: "+script)


def archived_readers(folder):
    # 기존 보관본은 읽기 전용이다. 보관본의 절대 경로를 현재 작업 공간에 맞춰 복원한다.
    root = HERE.parents[2]
    def find(directory, case):
        matches = list(directory.glob(case+"-*.json"))
        if len(matches)!=1:
            return None
        domain = matches[0]
        data = json.loads(domain.read_text(encoding="utf-8-sig"))
        raw = directory/"trace"/Path(data["traceFile"]).name
        if data["caseId"]!=case or not raw.is_file():
            return None
        return dict(caseId=case,domain=str(domain),trace=str(raw))

    old = root/"G0/logs"
    v3 = [find(old/"V02CombatCycleChecks.ThirtyCycles/v1","T12.Compound30"),
          find(old/"V02SessionChecks.ThreeSessionGameplay/v1","T13.GameplaySession1")]
    v4 = find(root/"audit-results/v02-final-20261211/smoke/v1","V4.TriggerRetryAsset")
    status = {"v03":"NOT_EVALUATED","v04":"NOT_EVALUATED"}
    try:
        if all(v3):
            manifest = folder/"v03-archive.json"
            manifest.write_text(json.dumps(v3),encoding="utf-8")
            status["v03"]="FAIL"
            reader(folder,"test_v03_trace_checks.py","--manifest",str(manifest))
            status["v03"]="PASS"
        if v4:
            status["v04"]="FAIL"
            reader(folder,"test_v04_retry_trace_checks.py","--domain",v4["domain"],"--trace",v4["trace"])
            status["v04"]="PASS"
    finally:
        (folder/"archive-status.json").write_text(json.dumps(status,indent=2),encoding="utf-8")
        print("Archived reader checks", status, flush=True)


def inspect(folder, expected):
    if expected in ("legacy.txt","g5-short-results.txt"):
        total = 0
        for name in ([expected,"g34-results.txt"] if expected.startswith("g5") else [expected]):
            lines = (folder/name).read_text(encoding="utf-8-sig").splitlines()
            require(lines and all(x.startswith(("PASS ","PASS:")) for x in lines), "legacy evidence "+name)
            total += len(lines)
        return total
    total = inspect_case(folder,expected)
    if expected=="Gain.Sessions":
        def read(name):
            with (folder/name).open(encoding="utf-8-sig",newline="") as stream:
                return list(csv.reader(stream))
        a,b = read("off-results.csv"),read("on-results.csv")
        require(a==b and len(a)==1006,"trace changed outcome")
        for mode in ("off","on"):
            costs = read(mode+"-cost.csv")[1:]
            require(len(costs)==30 and all(row[-1]=="0" and int(row[2])==(512 if i==29 else 16)
                    for i,row in enumerate(costs)), "drain or session size")
        reader(folder,"test_v02_trace_checks.py")
    if expected=="integration":
        manifest = []
        for path in (folder/"v1").glob("*.json"):
            d = json.loads(path.read_text(encoding="utf-8-sig"))
            manifest.append(dict(caseId=d["caseId"],domain=str(path),trace=d["traceFile"]))
        path=folder/"reader-manifest.json"
        path.write_text(json.dumps(manifest),encoding="utf-8")
        reader(folder,"test_v02_integration_trace_checks.py","--manifest",str(path))
        archived_readers(folder)
    return total


def main():
    basic, extended = stage5_cases()
    trace.PROFILES.update({"Gain.Restart":restart,"Gain.Order":order,"Gain.Paths":paths,"Gain.Sessions":sessions})
    basic += [Case("V02IntegrationChecks.RunGainRestart","Gain.Restart","play"),
              Case("V02IntegrationChecks.RunGainOrder","Gain.Order","play"),
              Case("V02IntegrationChecks.RunGainPaths","Gain.Paths","play"),
              Case("GainRegressionChecks.RunSessions","Gain.Sessions","quit")]
    extended += [Case("GainRegressionChecks."+method,"legacy.txt","quit")
                 for method in ("Relations","Contracts","Pipeline","Cast","Buffs","Triggers")]
    extended.append(Case("GameplayTraceIntegrationChecks.RunShort","g5-short-results.txt"))
    return run_suite("Gain6",basic,extended,inspect,required=STAGE4_INPUTS+(
        "Assets/ExitLab/Editor/V02IntegrationChecks.GainBuffs.cs",
        "Assets/ExitLab/Editor/V02IntegrationChecks.GainRegression.cs",
        "Assets/ExitLab/GainRegression.cs","Assets/ExitLab/Editor/GainRegressionChecks.cs"))


if __name__=="__main__":
    sys.exit(main())
