"""Benchmarks, stress tests and soaks the engine. Standard library only; see Docs/markdown/Performance.md.

    python Tools/Bench/bench.py build
    python Tools/Bench/bench.py run [--suite core] [--reps 3] [--label x]
    python Tools/Bench/bench.py compare <run A> <run B>
    python Tools/Bench/bench.py report <run>
    python Tools/Bench/bench.py stress <scenario|all>
    python Tools/Bench/bench.py sweep [--scene Scenes/LookDev.obsc]
    python Tools/Bench/bench.py soak [--seconds 600] [--reloads 20]

Every measurement is one Release Engine.exe process writing one JSON. Results go to Tools/Bench/out/<time>-<label>/.
"""
import argparse
import csv
import ctypes
import datetime
import json
import math
import os
import statistics
import subprocess
import sys
import time

import scenes

TARGET_MS = 16.7  # p95 frame time: 60 FPS at 1920x1080 on the development PC
SPIKE_MS = 50.0  # breakables are also over budget when their slowest frame is above this
MAX_N = 65536
TIMEOUT = 180

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
EXE_DIR = os.path.join(ROOT, "Engine", "bin", "Release", "net10.0-windows")
EXE = os.path.join(EXE_DIR, "Engine.exe")
OUT = os.path.join(HERE, "out")
# Scopes that only contain other scopes, or that are waiting: never "the top scope".
CONTAINERS = {"Present"}


class RunFailed(Exception):
    pass


# ---------------------------------------------------------------------------------------------- one measurement

def commit():
    def git(*args):
        return subprocess.run(["git", *args], cwd=ROOT, capture_output=True, text=True).stdout.strip()
    return git("rev-parse", "--short", "HEAD") + ("+dirty" if git("status", "--porcelain", "--", "Engine", "Vista") else "")


def measure(scene, out, args=(), label="", timeout=TIMEOUT, expected=None):
    """Runs the engine once and returns its result JSON. Raises RunFailed; a failed run is never skipped silently."""
    if not os.path.isfile(EXE):
        raise SystemExit("No Release build: python Tools/Bench/bench.py build")
    out = os.path.abspath(out)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    if os.path.exists(out):
        os.remove(out)
    command = [EXE, "--scene", scene, "--play", "--size", "1920x1080", "--bench", out,
               "--bench-label", f"{label} {commit()}".strip(), *args]
    # The working directory must be the exe's folder (ISSUES.md).
    process = subprocess.Popen(command, cwd=EXE_DIR)
    try:
        code = process.wait(timeout)
    except subprocess.TimeoutExpired:
        process.kill()  # only the process started here
        process.wait()
        raise RunFailed(f"timed out after {timeout:.0f} s")
    if code != 0 or not os.path.isfile(out):
        raise RunFailed(f"exit code {code}, {'no' if not os.path.isfile(out) else 'a'} result")
    with open(out, encoding="utf-8") as f:
        result = json.load(f)
    if result["configuration"] != "Release":
        raise RunFailed("the result is from a Debug build")
    for key, value in (expected or {}).items():
        counts = result["counts"]
        found = counts.get(key, counts["components"].get(key, 0))
        if found != value:
            raise RunFailed(f"the scene lost objects: {key} is {found}, expected {value}")
    return result


def scope_times(result):
    """'cpu:Name' / 'gpu:Name' -> average ms."""
    times = {}
    for scope in result["scopes"]:
        times["cpu:" + scope["name"]] = scope["cpu"]["avg"]
        if scope["gpu"]:
            times["gpu:" + scope["name"]] = scope["gpu"]["avg"]
    return times


def leaf_scopes(result):
    """The scopes that don't contain others, most expensive first: (name, cpu ms, gpu ms)."""
    scopes = result["scopes"]
    leaves = []
    for i, scope in enumerate(scopes):
        inside = i + 1 < len(scopes) and scopes[i + 1]["depth"] > scope["depth"]
        if inside or scope["name"] in CONTAINERS:
            continue
        leaves.append((scope["name"], scope["cpu"]["avg"], scope["gpu"]["avg"] if scope["gpu"] else 0.0))
    return sorted(leaves, key=lambda s: -max(s[1], s[2]))


def top_scope(result):
    leaves = leaf_scopes(result)
    if not leaves:
        return "-"
    name, cpu, gpu = leaves[0]
    return f"{name} {'GPU' if gpu > cpu else 'CPU'} {max(cpu, gpu):.2f}"


def metrics(result):
    return {"p50": result["wall"]["p50"], "p95": result["wall"]["p95"],
            "gpu": result["gpu"]["p50"] if result["gpu"] else 0.0, "cpu": result["cpuWork"]["p50"],
            "bytes": result["bytesPerFrame"]}


# ---------------------------------------------------------------------------------------------- machine

def cpu_busy_percent(seconds=1.0):
    def times():
        idle, kernel, user = ctypes.c_ulonglong(), ctypes.c_ulonglong(), ctypes.c_ulonglong()
        ctypes.windll.kernel32.GetSystemTimes(ctypes.byref(idle), ctypes.byref(kernel), ctypes.byref(user))
        return idle.value, kernel.value + user.value  # kernel time includes idle time
    idle0, total0 = times()
    time.sleep(seconds)
    idle1, total1 = times()
    return 100.0 * (1 - (idle1 - idle0) / max(1, total1 - total0))


def warn_if_not_idle():
    warnings = []
    busy = cpu_busy_percent()
    if busy > 15:
        warnings.append(f"CPU is {busy:.0f} % busy")
    tasks = subprocess.run(["tasklist", "/FO", "CSV", "/NH"], capture_output=True, text=True).stdout.splitlines()
    others = sorted({row[0] for row in csv.reader(tasks) if row and row[0].lower() in ("engine.exe", "anvil.exe")})
    if others:
        warnings.append("running: " + ", ".join(others))
    for warning in warnings:
        print(f"WARNING: the machine isn't idle ({warning}); numbers will be noisy")
    return warnings


def new_run_dir(label):
    name = datetime.datetime.now().strftime("%Y%m%d-%H%M%S") + (f"-{label}" if label else "")
    path = os.path.join(OUT, name)
    os.makedirs(path, exist_ok=True)
    return path


def find_run(name):
    for path in (name, os.path.join(OUT, name)):
        if os.path.isfile(os.path.join(path, "summary.json")):
            with open(os.path.join(path, "summary.json"), encoding="utf-8") as f:
                return path, json.load(f)
    raise SystemExit(f"no run '{name}' (looked for summary.json there and under {OUT})")


# ---------------------------------------------------------------------------------------------- run / compare / report

def command_build(_):
    return subprocess.run(["dotnet", "build", os.path.join(ROOT, "Engine", "Engine.csproj"), "-c", "Release", "-v", "q",
                           "-nologo"], cwd=ROOT).returncode


def load_suite(name):
    with open(os.path.join(HERE, "suites.json"), encoding="utf-8") as f:
        suites = json.load(f)
    if name not in suites:
        raise SystemExit(f"no suite '{name}'; there are: {', '.join(suites)}")
    return suites[name]


def command_run(options):
    suite = load_suite(options.suite)
    if options.only:
        suite = [e for e in suite if e["name"] in options.only.split(",")]
    warnings = warn_if_not_idle()
    directory = new_run_dir(options.label)
    results = {entry["name"]: [] for entry in suite}
    failures = []
    # A B C, A B C, A B C: heat and background load spread over every scene.
    for rep in range(options.reps):
        for entry in suite:
            name = entry["name"]
            args = list(entry.get("args", []))
            if rep == 0:
                args += ["--shot", os.path.join(directory, f"{name}.png")]
            try:
                result = measure(entry["scene"], os.path.join(directory, f"{name}-{rep + 1}.json"), args, options.label)
                results[name].append(result)
                print(f"[{rep + 1}/{options.reps}] {name}: p95 {result['wall']['p95']:.2f} ms, {result['bound']}-bound", flush=True)
            except RunFailed as error:
                failures.append(f"{name} (rep {rep + 1}): {error}")
                print(f"[{rep + 1}/{options.reps}] {name}: FAILED, {error}", flush=True)

    summary = {"label": options.label, "commit": commit(), "suite": options.suite, "reps": options.reps,
               "warnings": warnings, "failures": failures, "scenes": {}}
    for name, runs in results.items():
        if not runs:
            continue
        values = {key: [metrics(r)[key] for r in runs] for key in metrics(runs[0])}
        scopes = {}
        for key in sorted({k for r in runs for k in scope_times(r)}):
            scopes[key] = statistics.median(scope_times(r).get(key, 0.0) for r in runs)
        median_run = sorted(runs, key=lambda r: r["wall"]["p95"])[len(runs) // 2]
        summary["machine"] = median_run["machine"]
        summary["scenes"][name] = {
            "runs": len(runs),
            "median": {k: statistics.median(v) for k, v in values.items()},
            "spread": {k: max(v) - min(v) for k, v in values.items()},
            "bound": median_run["bound"],
            "hitches": statistics.median(r["hitches"] for r in runs),
            "counts": median_run["counts"],
            "scopes": scopes,
            "top": leaf_scopes(median_run)[:10],
        }
    with open(os.path.join(directory, "summary.json"), "w", encoding="utf-8") as f:
        json.dump(summary, f, indent=1)
    print()
    print(table(summary))
    print(f"\nSaved {directory}")
    for failure in failures:
        print("FAILED: " + failure)
    return 1 if failures else 0


def table(summary):
    lines = ["| Scene | Runs | p50 ms | p95 ms (spread) | GPU ms | CPU ms | KB/frame | Bound | Hitches |",
             "|---|---|---|---|---|---|---|---|---|"]
    for name, scene in summary["scenes"].items():
        m, s = scene["median"], scene["spread"]
        lines.append(f"| {name} | {scene['runs']} | {m['p50']:.2f} | {m['p95']:.2f} ({s['p95']:.2f}) | {m['gpu']:.2f} | "
                     f"{m['cpu']:.2f} | {m['bytes'] / 1024:.1f} | {scene['bound']} | {scene['hitches']:.0f} |")
    return "\n".join(lines)


def verdict(a, b, spread_a, spread_b):
    """A change counts only when it is larger than both 5 % and twice the spread."""
    difference = b - a
    threshold = max(0.05 * abs(a), 2 * max(spread_a, spread_b))
    if abs(difference) <= threshold:
        return "same"
    return "worse" if difference > 0 else "better"


def command_compare(options):
    _, a = find_run(options.a)
    _, b = find_run(options.b)
    regressed = False
    for name in a["scenes"]:
        if name not in b["scenes"]:
            print(f"{name}: missing from {options.b}")
            regressed = True
            continue
        sa, sb = a["scenes"][name], b["scenes"][name]
        parts = []
        for key, label, unit in (("p50", "p50", "ms"), ("p95", "p95", "ms"), ("gpu", "GPU", "ms"), ("bytes", "bytes/frame", "B")):
            va, vb = sa["median"][key], sb["median"][key]
            result = verdict(va, vb, sa["spread"][key], sb["spread"][key])
            regressed |= result == "worse"
            form = ".0f" if unit == "B" else ".2f"
            parts.append(f"{label} {va:{form}} -> {vb:{form}} {result}")
        print(f"{name}: " + " | ".join(parts))
        keys = set(sa["scopes"]) | set(sb["scopes"])
        changed = sorted(keys, key=lambda k: -abs(sb["scopes"].get(k, 0) - sa["scopes"].get(k, 0)))[:5]
        for key in changed:
            va, vb = sa["scopes"].get(key, 0), sb["scopes"].get(key, 0)
            print(f"    {key:<36} {va:8.3f} -> {vb:8.3f} ms ({vb - va:+.3f})")
    return 1 if regressed else 0


def command_report(options):
    path, summary = find_run(options.run)
    machine = summary.get("machine", {})
    lines = [f"# Benchmark {os.path.basename(path)}", "",
             f"Commit {summary['commit']}, suite {summary['suite']}, {summary['reps']} runs per scene (medians).",
             f"{machine.get('cpu', '')}, {machine.get('gpu', '')}, {machine.get('os', '')}, {machine.get('dotnet', '')}.", ""]
    lines += [f"**Warning:** {w}" for w in summary["warnings"]] + [f"**Failed:** {f}" for f in summary["failures"]]
    lines.append(table(summary))
    for name, scene in summary["scenes"].items():
        lines += ["", f"## {name}", "", "| Scope | CPU ms | GPU ms |", "|---|---|---|"]
        lines += [f"| {scope} | {cpu:.3f} | {gpu:.3f} |" for scope, cpu, gpu in scene["top"]]
    text = "\n".join(lines) + "\n"
    with open(os.path.join(path, "report.md"), "w", encoding="utf-8") as f:
        f.write(text)
    print(text)
    return 0


# ---------------------------------------------------------------------------------------------- stress

def stress_run(scenario, n, directory, rep=1):
    _, _, warmup, frames, _ = scenes.SCENARIOS[scenario]
    path, expected = scenes.generate(scenario, n)
    return measure(path, os.path.join(directory, f"{scenario}_{n}-{rep}.json"),
                   ["--bench-warmup", str(warmup), "--bench-frames", str(frames)], "stress", expected=expected)


def over_budget(scenario, result):
    spikes = scenes.SCENARIOS[scenario][4]
    return result["wall"]["p95"] > TARGET_MS or spikes and result["wall"]["max"] > SPIKE_MS


def stress_scenario(scenario, directory):
    start = scenes.SCENARIOS[scenario][1]
    results, doubled, stop = {}, [], ""

    def within(n):
        results[n] = stress_run(scenario, n, directory)
        r = results[n]
        over = over_budget(scenario, r)
        print(f"  {scenario} n={n}: p95 {r['wall']['p95']:.2f} ms, max {r['wall']['max']:.1f} ms, "
              f"{'OVER' if over else 'ok'}, {top_scope(r)}", flush=True)
        return not over

    good, bad = 0, 0
    try:
        n = start
        while True:
            ok = within(n)
            doubled.append(n)
            if ok:
                good = n
                if n >= MAX_N:
                    stop = f"reached {MAX_N} within budget"
                    break
                if bad:
                    break
                n = min(MAX_N, n * 2)
            else:
                bad = n
                if good or n == 1:
                    break
                n = max(1, n // 2)
        while good and bad and bad - good > max(1, good // 10):
            middle = (good + bad) // 2
            if within(middle):
                good = middle
            else:
                bad = middle
    except RunFailed as error:
        stop = f"n={n}: {error}"
        print(f"  {scenario}: {stop}", flush=True)

    final = None
    if good:
        try:
            runs = [results[good]] + [stress_run(scenario, good, directory, rep) for rep in (2, 3)]
            final = sorted(runs, key=lambda r: r["wall"]["p95"])[1]
        except RunFailed as error:
            stop += f" repeat at n={good}: {error}"

    # Growth of each scope between the two largest doublings: 1 is linear, above 1.3 an algorithm problem.
    pairs = sorted(n for n in results if n * 2 in results)
    growth = {}
    if pairs:
        low, high = scope_times(results[pairs[-1]]), scope_times(results[pairs[-1] * 2])
        for key, value in high.items():
            if value >= 0.2 and low.get(key, 0) > 0.02 and key.split(":")[1] not in CONTAINERS:
                growth[key] = math.log2(value / low[key])
    top_n = final or (results[max(results)] if results else None)
    return {
        "scenario": scenario, "maxN": good, "stop": stop, "finalP95": final["wall"]["p95"] if final else None,
        "bound": top_n["bound"] if top_n else None, "top": top_scope(top_n) if top_n else "-",
        "growthBetween": [pairs[-1], pairs[-1] * 2] if pairs else None,
        "growth": dict(sorted(growth.items(), key=lambda kv: -kv[1])),
        "table": [{"n": n, "p50": r["wall"]["p50"], "p95": r["wall"]["p95"], "max": r["wall"]["max"], "hitches": r["hitches"],
                   "cpu": r["cpuWork"]["p50"], "gpu": r["gpu"]["p50"] if r["gpu"] else 0, "top": top_scope(r)}
                  for n, r in sorted(results.items())],
    }


def stress_markdown(data):
    lines = [f"### {data['scenario']}: {data['maxN']} within {TARGET_MS} ms p95" + (f" ({data['stop']})" if data["stop"] else ""),
             "", "| n | p50 | p95 | max | CPU | GPU | hitches | top scope |", "|---|---|---|---|---|---|---|---|"]
    lines += [f"| {r['n']} | {r['p50']:.2f} | {r['p95']:.2f} | {r['max']:.1f} | {r['cpu']:.2f} | {r['gpu']:.2f} | "
              f"{r['hitches']} | {r['top']} |" for r in data["table"]]
    if data["growth"]:
        low, high = data["growthBetween"]
        text = ", ".join(f"{k} **{v:.2f}**" if v > 1.3 else f"{k} {v:.2f}" for k, v in list(data["growth"].items())[:8])
        lines += ["", f"Growth from n={low} to n={high} (1 = linear): {text}"]
    return "\n".join(lines) + "\n"


def command_stress(options):
    names = list(scenes.SCENARIOS) if options.scenario == "all" else options.scenario.split(",")
    unknown = [n for n in names if n not in scenes.SCENARIOS]
    if unknown:
        raise SystemExit(f"no scenario {unknown}; there are: {', '.join(scenes.SCENARIOS)}")
    warn_if_not_idle()
    directory = new_run_dir("stress")
    report = []
    for name in names:
        data = stress_scenario(name, directory)
        report.append(data)
        with open(os.path.join(directory, "stress.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1)
        with open(os.path.join(directory, "stress.md"), "w", encoding="utf-8") as f:
            f.write("\n".join(stress_markdown(d) for d in report))
        print(stress_markdown(data), flush=True)
    print("Saved " + directory)
    return 0


# ---------------------------------------------------------------------------------------------- sweep / soak

SWEEP_OFF = ["g_ssao_draw", "g_SSReflection", "g_FroxelsEnabled", "g_taa", "g_fxaa", "g_BloomEnable", "g_AutoExposure",
             "g_environmentmapping", "g_forwardenable", "g_drawdecals", "p_physics"]
SWEEP_ON = ["g_occlusionculling", "g_batchbymaterial"]


def command_sweep(options):
    def set_to(*pairs):
        return [a for pair in pairs for a in ("--set", pair)]
    rows = [("reference", [])]
    rows += [(f"{name}=false", set_to(f"{name}=false")) for name in SWEEP_OFF]
    # FXAA only runs without TAA: its own cost is this row against g_taa=false.
    rows += [("g_taa=false g_fxaa=false", set_to("g_taa=false", "g_fxaa=false"))]
    rows += [(f"{name}=true", set_to(f"{name}=true")) for name in SWEEP_ON]
    rows += [(size, ["--size", size]) for size in ("1280x720", "2560x1440")]
    warn_if_not_idle()
    directory = new_run_dir("sweep")
    results = [[] for _ in rows]
    for rep in range(options.reps):
        for i, (name, args) in enumerate(rows):
            try:
                results[i].append(measure(options.scene, os.path.join(directory, f"{i:02}-{rep + 1}.json"),
                                          ["--bench-frames", "600", *args], "sweep"))
                print(f"[{rep + 1}/{options.reps}] {name}", flush=True)
            except RunFailed as error:
                print(f"[{rep + 1}/{options.reps}] {name}: FAILED, {error}", flush=True)

    values = [{k: statistics.median(metrics(r)[k] for r in runs) for k in metrics(runs[0])} if runs else None for runs in results]
    reference = values[0]
    if reference is None:
        raise SystemExit("the reference run failed")
    spread = {k: max(metrics(r)[k] for r in results[0]) - min(metrics(r)[k] for r in results[0]) for k in reference}
    lines = [f"Sweep on {options.scene}; reference p95 {reference['p95']:.2f} ms, GPU {reference['gpu']:.2f} ms, "
             f"CPU {reference['cpu']:.2f} ms (spread of the reference: GPU {spread['gpu']:.2f}, CPU {spread['cpu']:.2f}).", "",
             "| Run | GPU ms | GPU difference | CPU ms | CPU difference | p95 ms |", "|---|---|---|---|---|---|"]
    for (name, _), value in zip(rows, values):
        if value is None:
            lines.append(f"| {name} | failed | | | | |")
        else:
            lines.append(f"| {name} | {value['gpu']:.2f} | {value['gpu'] - reference['gpu']:+.2f} | {value['cpu']:.2f} | "
                         f"{value['cpu'] - reference['cpu']:+.2f} | {value['p95']:.2f} |")
    text = "\n".join(lines) + "\n"
    with open(os.path.join(directory, "sweep.md"), "w", encoding="utf-8") as f:
        f.write(text)
    print(text)
    print("Saved " + directory)
    return 0


def command_soak(options):
    warn_if_not_idle()
    directory = new_run_dir("soak")
    lines, findings = [], []

    def growth(name, first, last):
        change = (last - first) / first * 100 if first else 0
        if change > 10:
            findings.append(f"{name} grew {change:.0f} %")
        return change

    mb = 1024 * 1024
    if options.seconds:
        r = measure(options.scene, os.path.join(directory, "soak.json"), ["--bench-seconds", str(options.seconds)],
                    "soak", timeout=options.seconds + TIMEOUT)
        soak = r["soak"]
        memory = soak["memory"]
        # The memory of the first and last minute (samples every 10 s), not of single instants.
        first = [m for m in memory if m["Seconds"] <= 60] or memory[:1]
        last = [m for m in memory if m["Seconds"] >= memory[-1]["Seconds"] - 60]
        ws = [statistics.median(m["WorkingSet"] for m in part) for part in (first, last)]
        heap = [statistics.median(m["ManagedHeap"] for m in part) for part in (first, last)]
        lines += [f"{options.seconds:.0f} s of {options.scene}, {r['frames']} frames, {r['gc']['gen2']} gen 2 collections.", "",
                  "| | first minute | last minute | change |", "|---|---|---|---|",
                  f"| p95 ms | {soak['firstMinuteP95']:.2f} | {soak['lastMinuteP95']:.2f} | "
                  f"{growth('p95', soak['firstMinuteP95'], soak['lastMinuteP95']):+.0f} % |",
                  f"| working set MB | {ws[0] / mb:.0f} | {ws[1] / mb:.0f} | {growth('working set', ws[0], ws[1]):+.0f} % |",
                  f"| managed heap MB | {heap[0] / mb:.1f} | {heap[1] / mb:.1f} | {growth('managed heap', heap[0], heap[1]):+.0f} % |", ""]
    if options.reloads:
        r = measure(options.scene, os.path.join(directory, "reloads.json"),
                    ["--bench-frames", "60", "--bench-reloads", str(options.reloads)], "reloads", timeout=TIMEOUT * 3)
        reloads = r["reloads"]
        lines += [f"{len(reloads)} reloads:", "", "| reload | working set MB | heap MB | build ms | swap ms | longest frame ms |",
                  "|---|---|---|---|---|---|"]
        lines += [f"| {x['Reload']} | {x['WorkingSet'] / mb:.0f} | {x['ManagedHeap'] / mb:.1f} | {x['BuildMs']:.1f} | "
                  f"{x['ActivationMs']:.1f} | {x['LongestFrameMs']:.1f} |" for x in reloads]
        if len(reloads) > 3:
            for key, name in (("WorkingSet", "working set"), ("ManagedHeap", "managed heap")):
                third, last = reloads[2][key], reloads[-1][key]
                print(f"{name} after reload 3 -> {len(reloads)}: {third / mb:.1f} -> {last / mb:.1f} MB")
                if (last - third) / third > 0.10:
                    findings.append(f"{name} keeps rising after the third reload (+{(last - third) / third * 100:.0f} %)")
    lines += ["", "Findings: " + ("; ".join(findings) if findings else "none (nothing grew by more than 10 %).")]
    text = "\n".join(lines) + "\n"
    with open(os.path.join(directory, "soak.md"), "w", encoding="utf-8") as f:
        f.write(text)
    print(text)
    print("Saved " + directory)
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("build").set_defaults(run=command_build)
    p = commands.add_parser("run")
    p.add_argument("--suite", default="core")
    p.add_argument("--only", help="comma-separated scene names of the suite")
    p.add_argument("--reps", type=int, default=3)
    p.add_argument("--label", default="")
    p.set_defaults(run=command_run)
    p = commands.add_parser("compare")
    p.add_argument("a")
    p.add_argument("b")
    p.set_defaults(run=command_compare)
    p = commands.add_parser("report")
    p.add_argument("run")
    p.set_defaults(run=command_report)
    p = commands.add_parser("stress")
    p.add_argument("scenario", help="a scenario, a comma-separated list, or all")
    p.set_defaults(run=command_stress)
    p = commands.add_parser("sweep")
    p.add_argument("--scene", default="Scenes/LookDev.obsc")
    p.add_argument("--reps", type=int, default=3)
    p.set_defaults(run=command_sweep)
    p = commands.add_parser("soak")
    p.add_argument("--scene", default="Scenes/PunchDemolition.obsc")
    p.add_argument("--seconds", type=float, default=600)
    p.add_argument("--reloads", type=int, default=20)
    p.set_defaults(run=command_soak)
    options = parser.parse_args()
    sys.exit(options.run(options))


if __name__ == "__main__":
    main()
