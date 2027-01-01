"""Gain 5단계. 실제 Stack 기여의 수명과 접수 시점 보정률을 독립적으로 판독한다."""
import sys
sys.dont_write_bytecode = True
import v02_trace_checks as trace
from v02_trace_checks import value, events, require, count
from run_gain_stage4 import stage4_cases, STAGE4_INPUTS, ledger, inspect_case
from unity_runner import Case, run_suite


def snapshots(rows, expected):
    results = ledger(rows)
    count(results, len(expected), "gain snapshots")
    for end, (resource, base, p, r, actual) in zip(results, expected):
        key = value(end, "gainId")
        # 부동소수점 오차와 중간 내림 없이 정수 곱셈으로 재계산한다.
        adjusted = base * max(0, 100 + p) * max(0, 100 + r) // 10000
        require(end["eventName"] == "GainApplied" and value(end, "resource") == resource and
                value(end, "requested") == base and value(end, "adjusted") == adjusted and
                value(end, "actual") == actual and value(end, "overflow") == adjusted - actual,
                key + " incorrect amount " + resource)
        for row in rows:
            if row["eventName"].startswith("Gain") and value(row, "gainId") == key:
                require((value(row, "providerPercent"), value(row, "receiverPercent")) == (p, r),
                        key + " changed boost snapshot")
    return results


def boosts(rows):
    def pair(p, r, actual):
        return [(kind, 100, p, r, actual) for kind in ("Health", "Shield")]

    expected = (pair(20, -25, 90) + [("SpecialShield", 100, 0, 0, 100), ("Mana", 100, 0, 0, 100)] +
                pair(20, 0, 120) + pair(0, -25, 75) + pair(20, -25, 90) +
                [("Health", 100, 20, -100, 0), ("Mana", 7, 0, 0, 7)])
    results = snapshots(rows, expected)
    require([value(r, "relation") for r in results] == ["Ally"] * 6 + ["Self"] * 4 + ["Ally"] * 2,
            "provider vs receiver relation")
    count(events(rows, "GainChainRequested"), 1, "zero chain")
    require(value(results[-2], "status") == "AcceptedZero" and
            value(events(rows, "GainChainRequested")[0], "gainId") == value(results[-2], "gainId"),
            "zero adjusted must trigger success")


def lifetime(rows):
    results = snapshots(rows, [("Shield", 100, 50, 0, 150), ("Shield", 100, 0, 0, 100)])
    first = events(rows, "GainQueued")[0]
    released = events(rows, "BuffReleased")
    require(any(value(row, "effectType") == "ShieldBoost" and row["reason"] == "Expired" and
                value(row, "gainBefore") == 50 and int(first["seq"]) < int(row["seq"]) < int(results[0]["seq"])
                for row in released), "expiry must occur after receipt and before application")
    for stat in ("HealBoost", "HealthGainBoost", "ShieldBoost", "ShieldGainBoost"):
        # ordinary 이벤트는 직접 Buff API 검사다. Stack 소유 기여만 비교한다.
        changes = [row for row in rows if row["eventName"] in ("BuffContributionChanged", "BuffReleased")
                   and row["phase"] != "ordinary" and value(row, "effectType") == stat]
        transitions = [(value(row, "gainBefore"), value(row, "gainAfter")) for row in changes]
        if stat == "ShieldBoost":
            require(transitions[:4] == [(0,50), (50,0), (0,50), (50,0)], "short shield lifetime")
            transitions = transitions[4:]
        require(transitions == [(0,12), (12,24), (24,0), (0,24), (24,15), (15,0)],
                stat + " contribution changes " + str(transitions))
        require(changes[-4]["reason"] == "Expired", stat + " missing expiration")
        require(all(value(row, "apBefore") == value(row, "apAfter") and
                    value(row, "drBefore") == value(row, "drAfter") for row in changes),
                stat + " changed AP or DR")


def stage5_cases():
    basic, extended = stage4_cases()
    trace.PROFILES.update({"Gain.Boosts": boosts, "Gain.BuffLifetime": lifetime})
    basic += [Case("V02IntegrationChecks.RunGainBoosts", "Gain.Boosts", "play"),
              Case("V02IntegrationChecks.RunGainBuffLifetime", "Gain.BuffLifetime", "play")]
    return basic, extended


def main():
    basic, extended = stage5_cases()
    return run_suite("Gain5", basic, extended, inspect_case,
                     required=STAGE4_INPUTS + ("Assets/ExitLab/Editor/V02IntegrationChecks.GainBuffs.cs",))


if __name__ == "__main__":
    sys.exit(main())
