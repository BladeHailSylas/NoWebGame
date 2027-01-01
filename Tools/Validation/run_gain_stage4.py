"""Gain 4단계. Unity 단언과 별도로 실제 요청 순서와 인과 관계를 판독한다."""
import sys
sys.dont_write_bytecode = True
from collections import Counter, defaultdict
import v02_trace_checks as trace
from v02_trace_checks import value, events, require, count
from run_gain_stage3 import stage3_cases, inspect_case, check_receivers
from unity_runner import Case, run_suite


def ledger(rows):
    groups = defaultdict(list)
    for row in rows:
        if row["eventName"].startswith("Gain"):
            key = value(row, "gainId")
            require(key and row["links"]["receiptId"] == key, "gain identity")
            groups[key].append(row)
    require(groups, "missing gain ledger")
    results = []
    children = [r for r in events(rows, "ChainRequested") if value(r, "source") == "onSuccess"]
    require(all(r["links"]["receiptId"] in groups for r in children), "orphan child")
    requests = events(rows, "GainRequested")
    for key, records in groups.items():
        names = [r["eventName"] for r in records]
        terminals = [r for r in records if r["eventName"] in ("GainRejected", "GainDiscarded", "GainApplied")]
        count(terminals, 1, key + " terminal")
        end = terminals[0]
        results.append(end)
        first = records[0]
        received = int(value(first, "receivedTick"))
        queued = "GainQueued" in names
        expected = ["GainRequested", "GainDecision"] + (["GainQueued"] if queued else [])
        require(all(int(r["tick"]) == received for r in records[:len(expected)]), key + " receipt tick")
        require(all(r["clockId"] == first["clockId"] and value(r, "resource") == value(first, "resource")
                    and value(r, "requested") == value(first, "requested")
                    and value(r, "lifetime") == value(first, "lifetime") for r in records), key + " identity changed")
        expected.append(end["eventName"])
        status = value(end, "status")
        actual = value(end, "actual")
        linked = [r for r in children if r["links"]["receiptId"] == key]
        if end["eventName"] == "GainApplied":
            require(queued and int(end["tick"]) == received + 1, key + " N+1")
            require(actual >= 0 and value(end, "overflow") >= 0 and
                    value(end, "after") - value(end, "before") == actual and
                    actual + value(end, "overflow") == value(end, "adjusted"), key + " amount")
            require(status == ("Applied" if actual else "AcceptedZero"), key + " status")
            for damage in events(rows, "DamageBatchApplied"):
                if damage["clockId"] == end["clockId"] and damage["tick"] == end["tick"]:
                    require(int(damage["seq"]) < int(end["seq"]), key + " damage before gain")
            if "GainChainRequested" in names:
                expected.append("GainChainRequested")
                count(linked, 1, key + " child")
                command = linked[0]["links"]["commandId"]
                issued = [r for r in requests if r["links"]["commandId"] == command]
                count(issued, 1, key + " executed child")
                require(command and int(records[-1]["seq"]) < int(linked[0]["seq"]) < int(issued[0]["seq"]),
                        key + " early or missing child")
            elif "GainChainSkipped" in names:
                expected.append("GainChainSkipped")
                require(records[-1]["reason"] == "MissingCaster" and not linked, key + " missing caster")
            else:
                require(not linked, key + " unannounced child")
        else:
            require(not linked and actual == 0 and end["eventName"] == "Gain" + status, key + " unsuccessful")
            if not queued:
                require(status == "Rejected" and int(end["tick"]) == received, key + " immediate rejection")
        require(names == expected, key + " unexpected order " + str(names))
    return results


def flow(rows):
    results = ledger(rows)
    # 같은 자원이라도 요청별 판정과 실제 자식 명령을 따로 센다.
    require(Counter(value(r,"status") for r in results) ==
            Counter(Applied=7, AcceptedZero=1, Rejected=2, Discarded=1), "flow verdicts")
    parents = events(rows, "GainChainRequested")
    require([(value(r,"resource"), value(r,"status")) for r in parents] ==
            [("Health","AcceptedZero"), ("Health","Applied"), ("Shield","Applied"),
             ("SpecialShield","Applied")], "one follow-up per successful parent")
    skipped = events(rows, "GainChainSkipped")
    count(skipped, 1, "destroyed caster")
    require(value(skipped[0],"actual") == 11 and value(skipped[0],"resource") == "Shield", "kept gain")
    mana = [r for r in results if value(r,"resource") == "Mana"]
    require([value(r,"actual") for r in mana] == [7,7,7,0], "child executions")
    require(all(int(m["seq"]) > int(p["seq"]) for p,m in zip(parents,mana)), "child before parent")
    count(events(rows,"DamageBatchApplied"), 2, "damage and lethal source")


def delivery(rows):
    results = ledger(rows)
    require([(value(r,"resource"),value(r,"actual")) for r in results] ==
            [("Shield",13),("SpecialShield",17),("Shield",3),("Shield",5)], "area, flight and detect")
    requests = events(rows,"GainRequested")
    require(int(requests[1]["tick"]) > int(requests[0]["tick"]), "flight receipt must be later")
    for request, origin in zip(requests, ("_onInterval", "onHit", "followUps", "followUps")):
        command = request["links"]["commandId"]
        parents = [r for r in events(rows, "ChainRequested") if r["links"]["commandId"] == command]
        count(parents, 1, "indirect command " + origin)
        require(command and value(parents[0], "source") == origin and int(parents[0]["seq"]) < int(request["seq"]),
                "indirect origin " + origin)
        require(any(int(hit["seq"]) < int(request["seq"]) and hit["tick"] == request["tick"] and
                    hit["links"]["targetId"] == request["links"]["targetId"] and hit["reason"] == "Allowed"
                    for hit in events(rows, "EffectHit")), "indirect effect must reach receiver")


def receivers(rows):
    check_receivers(rows)
    ledger(rows)


def stage4_cases():
    basic, extended = stage3_cases()
    trace.PROFILES.update({"Gain.Flow": flow, "Gain.Delivery": delivery, "Gain.Receivers": receivers})
    basic += [Case("V02IntegrationChecks.RunGainFlow", "Gain.Flow", "play"),
              Case("V02IntegrationChecks.RunGainDelivery", "Gain.Delivery", "play")]
    return basic, extended


STAGE4_INPUTS = (
        "Assets/Scripts/Combat/Mechanisms/GainMechanism.cs",
        "Assets/ExitLab/Editor/V02IntegrationChecks.GainFlow.cs",
        "Assets/ExitLab/Editor/V02IntegrationChecks.Gain.cs",
        "Assets/ExitLab/GainReceiverChecks.cs", "Assets/ExitLab/Editor/ValidationBatch.cs")


def main():
    basic, extended = stage4_cases()
    return run_suite("Gain4", basic, extended, inspect_case, required=STAGE4_INPUTS)


if __name__ == "__main__":
    sys.exit(main())
