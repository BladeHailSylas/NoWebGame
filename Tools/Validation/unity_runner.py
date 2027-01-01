"""Shared CLI for ExitLab suites. A suite supplies its cases and evidence reader."""
import argparse
import json
from dataclasses import dataclass
import os
from pathlib import Path
import re
import subprocess
import sys
import time
import traceback

from unity_workspace import exclusive, new_run, read, require, sync, workspace, write

ROOT = Path(__file__).resolve().parents[2]


@dataclass(frozen=True)
class Case:
    method: str
    expected: str
    mode: str = "standalone"  # standalone, quit, edit or play
    order: int = 0


def groups(cases, separate):
    if separate:
        for item in cases:
            yield "single", [item]
        return
    for mode in ("edit", "play"):
        items = [c for c in cases if c.mode == mode]
        items.sort(key=lambda item: item.order)
        if len(items) > 1:
            yield mode, items
        else:
            for item in items:
                yield "single", [item]
    for item in cases:
        if item.mode in ("standalone", "quit"):
            yield "single", [item]


def summary(out, report):
    write(out / "summary.json", report)
    lines = [f"# {report['suite']} - {report['status']}", "", "Unity " + report["version"],
             "", f"Processes: {len(report['jobs'])} / cases: {len(report['cases'])}"]
    if "sync" in report:
        s = report["sync"]
        lines += ["", f"Reused: {s['reused']} | Copied: {len(s['copied'])} | "
                  f"Unchanged: {s['unchanged']} | Removed: {len(s['removed'])}",
                  "", "[Sync details](sync.json)"]
    lines += ["", "| Method | Status | Checks | Log |", "|---|---|---:|---|"]
    for row in report["cases"]:
        link = "[log](" + row["log"] + ")" if "log" in row else "-"
        lines.append(f"| {row['method']} | {row['status']} | {row.get('checks','-')} | {link} |")
    for row in report["cases"]:
        if "error" in row:
            lines += ["", "## " + row["method"], "", row["error"]]
    lines += ["", "## Attempts", ""]
    for row in report["cases"]:
        for a in row.get("attempts", []):
            lines.append(f"- {row['method']} / {a['reason']} / {a['status']} / "
                         f"[log]({a['log']}) / [evidence]({a['evidence']}/)")
    if "error" in report:
        lines += ["", "## Runner", "", report["error"]]
    (out / "summary.md").write_text("\n".join(lines) + "\n", encoding="utf-8")


def execute(project, out, report, mode, cases, inspect_case, reason="initial"):
    index = len(report["jobs"]) + 1
    log = out / f"unity-{index:02d}-{mode}.log"
    # 후속 실행은 별도 경로를 사용해 이전 시도의 증빙과 완료 마커를 보존한다.
    base = out if reason == "initial" else out / f"attempt-{index:02d}"
    base.mkdir(exist_ok=True)
    method = cases[0].method
    for c in cases:
        (base / c.method).mkdir()
    if mode == "single":
        pointer = base / method
    else:
        pointer = base
        (base / (mode + "-plan.txt")).write_text("\n".join(c.method for c in cases), encoding="utf-8")
        method = {"edit": "ValidationBatch.RunEdit", "play": "V02IntegrationChecks.RunBatch"}[mode]
    pointer_file = project / "g1-output-path.txt"
    require(pointer_file.resolve() == pointer_file, "Unexpected output link")
    pointer_file.write_text(str(pointer), encoding="utf-8")
    cmd = [report["editor"], "-batchmode", "-nographics", "-projectPath", str(project),
           "-logFile", str(log), "-executeMethod", "ExitLab." + method]
    if cases[0].mode in ("edit", "quit"):
        cmd.append("-quit")
    job = dict(reason=reason, entry=method, log=log.name, methods=[c.method for c in cases])
    report["jobs"].append(job)
    rows = {r["method"]: r for r in report["cases"]}
    for c in cases:
        rows[c.method]["log"] = log.name
    summary(out, report)
    print("Running:" if reason == "initial" else reason + ":", ", ".join(job["methods"]), flush=True)
    start = time.monotonic()
    env = dict(os.environ, EXITLAB_VALIDATION_RETRY="1" if reason == "retry" else "0")
    process = subprocess.Popen(cmd, cwd=project, env=env, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    try:
        code = process.wait(timeout=1200 * len(cases))
    except (subprocess.TimeoutExpired, KeyboardInterrupt):
        process.kill()
        process.wait()
        raise
    job.update(exitCode=code, seconds=round(time.monotonic() - start, 2))
    compile_error = False
    if log.exists():
        with log.open(encoding="utf-8", errors="replace") as stream:
            compile_error = any("error CS" in line for line in stream)
    pending, retry = [], []
    for c in cases:
        row = rows[c.method]
        folder = base / c.method
        row.pop("error", None)
        row.pop("checks", None)
        row["evidence"] = folder.relative_to(out).as_posix()
        try:
            if mode != "single" and not (folder / "started.flag").exists():
                row.update(status="INCOMPLETE", error="Not started. See " + log.name)
                pending.append(c)
                continue
            driver = folder / "v2-driver-result.json"
            result = json.loads(read(driver)) if driver.exists() else {}
            diagnostics = result.get("diagnostics") or []
            runtime = [d for d in diagnostics if d.get("category") != "EditorSearchStartup"]
            if runtime or result.get("errors") or result.get("error"):
                raise RuntimeError(str(result.get("error") or runtime or result["errors"]))
            if mode != "single":
                require((folder / "completed.flag").exists(), "Unity group stopped before completion")
            elif code != 0:
                raise RuntimeError("Unity exit " + str(code))
            # 단언 또는 Trace 실패가 환경 오류에 가려지지 않도록 먼저 판독한다.
            row["checks"] = inspect_case(folder, c.expected)
            row["status"] = "PASS"
            if diagnostics:
                require(result.get("completed") is True, "Incomplete driver")
                row.update(status="ENV_ERROR", error="Unity Editor Search startup exception")
                if sum(a["status"] == "ENV_ERROR" for a in row.get("attempts", [])) < report["environmentRetries"]:
                    retry.append(c)
        except Exception as exc:
            row.update(status="FAIL", error=str(exc))
        finally:
            attempt = {k: v for k, v in row.items() if k not in ("attempts", "method")}
            row.setdefault("attempts", []).append(dict(attempt, reason=reason))
            print(c.method, row["status"], row.get("error", ""), flush=True)
    if code or compile_error:
        report["error"] = ("Compiler error" if compile_error else f"Unity exit {code}") + " - " + log.name
    summary(out, report)
    return compile_error, pending, retry


def run_suite(suite, basic, extended, inspect_case, *, required=()):
    cli = argparse.ArgumentParser(description=suite)
    cli.add_argument("--unity", type=Path)
    cli.add_argument("--out", type=Path)
    for option in ("extended", "clean", "rehash", "separate"):
        cli.add_argument("--" + option, action="store_true")
    cli.add_argument("--environment-retries", type=int, choices=range(4), default=1)
    args = cli.parse_args()
    version = read(ROOT / "ProjectSettings/ProjectVersion.txt").splitlines()[0].split()[-1]
    editor = args.unity or Path(os.environ.get("ProgramFiles", r"C:\Program Files")) / "Unity/Hub/Editor" / version / "Editor/Unity.exe"
    cases = list(basic) + (list(extended) if args.extended else [])
    require(re.fullmatch(r"[\w.-]+", suite) and cases, "Invalid suite")
    require(len({c.method.casefold() for c in cases}) == len(cases), "Duplicate case")
    for c in cases:
        require(re.fullmatch(r"\w+(?:\.\w+)+", c.method) and c.mode in {"edit","play","standalone","quit"},
                "Invalid method or mode: " + c.method)
    home = workspace(ROOT, args.out)
    out = new_run(home, suite)
    print("Output:", out, flush=True)
    report = dict(suite=suite, status="INCOMPLETE", editor=str(editor.resolve()), version=version,
                  environmentRetries=args.environment_retries, planned=len(cases), cases=[dict(method=c.method, status="INCOMPLETE") for c in cases], jobs=[])
    summary(out, report)
    try:
        require(editor.is_file(), "Unity not found. Use --unity for " + version)
        with exclusive(home):
            project, info = sync(ROOT, home, out, version, args.clean, args.rehash, required)
            report["sync"] = info
            print("Project:", project, "| copied", len(info["copied"]), "| removed", len(info["removed"]), flush=True)
            queue = [(mode, batch, "initial") for mode, batch in groups(cases, args.separate)]
            while queue:
                mode, batch, reason = queue.pop(0)
                compiler, pending, retry = execute(project, out, report, mode, batch, inspect_case, reason)
                if compiler:
                    break
                # 미시작 항목은 한 번만 복구한다. 재시도는 환경 오류에만 허용한다.
                queue.extend(("single", [case], "resume") for case in pending)
                queue.extend(("single", [case], "retry") for case in retry)
        statuses = {row["status"] for row in report["cases"]}
        if "error" in report or "FAIL" in statuses:
            report["status"] = "FAIL"
            return 1
        if statuses != {"PASS"}:
            report["status"] = "INCOMPLETE" if "INCOMPLETE" in statuses else "ENV_ERROR"
            return 2
        report["status"] = "PASS"
        return 0
    except (Exception, KeyboardInterrupt) as exc:
        report["error"] = repr(exc)
        (out / "runner-error.txt").write_text(traceback.format_exc(), encoding="utf-8")
        print(repr(exc), file=sys.stderr)
        return 2
    finally:
        summary(out, report)
        print(report["status"], out / "summary.md", flush=True)
