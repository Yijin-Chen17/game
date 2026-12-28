"""Static capture registration and executable macOS audit-log regression checks."""
from pathlib import Path
import re
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def verify(mode, lines, success, task="capture-city-rail"):
    child = subprocess.run(["awk", "-v", f"mode={mode}", "-v", f"task={task}", "-f", "scripts/verify-client.awk"],
                           cwd=ROOT, input=lines, text=True, capture_output=True)
    if (child.returncode == 0) != success or child.stdout != lines:
        raise AssertionError((lines, child.returncode, child.stdout, child.stderr))


def verify_routes(client, captures, registered):
    if 'else if (!TryStartCapture(args)) OpenMainMenu(inGamePauseMode: false);' not in client or \
            'args.Contains("--capture' in client:
        raise AssertionError("capture dispatch must stay connected to the main scene")
    routes = re.findall(r'args\.Contains\("--(capture[-a-z0-9]*)"\)\) (Capture\w*\(.*?\));', captures)
    names = sorted(name for name, _ in routes)
    if not names or names != registered or len(names) != len(set(names)):
        raise AssertionError((set(names) ^ set(registered), "check ordering and duplicates"))
    handlers = dict(routes)
    city_views = [x.removeprefix("capture-") for x in registered if x.startswith("capture-city-")]
    if sorted(re.findall(r'"(city-[a-z-]+)" => \[', captures)) != city_views or any(
            handlers[f"capture-{x}"] != f'CaptureCityPolicy("{x}")' for x in city_views):
        raise AssertionError("city capture name or click path mismatch")
    for name, handler in routes:
        if handler.startswith("CaptureGovernanceForecast("):
            view = name.removeprefix("capture-governance-")
            expected = 'CaptureGovernanceForecast()' if view == "forecast" else f'CaptureGovernanceForecast("{view}")'
            if handler != expected:
                raise AssertionError(f"forecast handler mismatch for {name}")
    return names


def check():
    client = (ROOT / "game/Main.cs").read_text(encoding="utf-8")
    registered = (ROOT / "scripts/capture-tasks.txt").read_text(encoding="ascii").splitlines()
    captures = (ROOT / "game/Main.Captures.cs").read_text(encoding="utf-8")
    names = verify_routes(client, captures, registered)
    for broken in (captures + captures, captures.replace('--capture-bank-history', '--capture-bank-receipt'),
                   captures.replace('CaptureCityPolicy("city-rail")', 'CaptureCityPolicy("city-price")'),
                   captures.replace('CaptureGovernanceForecast("urban")', 'CaptureGovernanceForecast("turn")')):
        try:
            verify_routes(client, broken, registered)
        except AssertionError:
            continue
        raise AssertionError("broken capture registration accepted")
    for runner in ("tide", "tide.ps1"):
        if "capture-tasks.txt" not in (ROOT / "scripts" / runner).read_text(encoding="utf-8-sig"):
            raise AssertionError(f"missing shared task list in {runner}")
    ui = (ROOT / "tests/ui-markers.expected").read_text(encoding="ascii").splitlines()
    source = (ROOT / "game/Main.UiAudit.cs").read_text(encoding="utf-8")
    if not ui or len(ui) != len(set(ui)) or re.findall(r"AUDIT_[A-Z0-9_]+_OK", source) != ui:
        raise AssertionError("UI client and interaction expectations disagree")
    summary = "AUDIT_SUMMARY checked=100 blocked=0 tiny=0 overlaps=0\n"
    steps = [name + " detail=1\n" for name in ui]
    audit = "".join(steps) + summary
    for i in range(len(ui)):
        verify("audit-ui", "".join(steps[:i] + steps[i+1:]) + summary, False)
    for bad in (summary, steps[0] + audit, summary + "".join(steps),
                "".join(reversed(steps)) + summary, audit.replace(ui[-1], ui[-1] + "_FALSE")):
        verify("audit-ui", bad, False)
    for task in registered:
        filename = "prototype" + task.removeprefix("capture") + ".png"
        message = f"TIDE_CAPTURE {filename} Ok\n"
        verify("capture", message, True, task)
        verify("capture", message.replace(filename, "prototype-wrong.png"), False, task)
        verify("capture", message.replace(".png", "Xpng"), False, task)
        verify("capture", message.replace("Ok", "Failed") + message, False, task)
    if 'mode=capture -v task="$task"' not in (ROOT / "scripts/tide").read_text():
        raise AssertionError("capture validator did not receive the task name")
    windows = (ROOT / "scripts/tide.ps1").read_text(encoding="utf-8-sig")
    if not all(x in windows for x in ('[regex]::Escape($fileName)', '$Task.ToLowerInvariant().Substring(7)', '-cmatch $prefix', '-Marker $marker')):
        raise AssertionError("Windows capture must match the requested task")
    verify("audit-ui", summary.replace("blocked=0", "blocked=1") + audit, False)
    shot = "TIDE_CAPTURE prototype-city-rail.png Ok\n"
    verify("capture", shot, False, "")
    verify("capture", shot, False, "capture")
    for mode, valid, wrong in (("audit-ui", audit, shot), ("capture", shot, audit)):
        verify(mode, "Godot\n" + valid, True)
        for invalid in ("", "Godot\n", wrong, valid * 2, "ERROR: callback failed\n" + valid, valid + "SCRIPT ERROR: failure\n"):
            verify(mode, invalid, False)
    for field in ("blocked", "tiny", "overlaps"):
        verify("audit-ui", audit.replace(f"{field}=0", f"{field}=1"), False)
    verify("audit-ui", audit.replace("checked=100", "checked=0"), False)
    verify("capture", shot.replace("Ok", "Failed"), False)
    markers = (ROOT / "tests/smoke-markers.expected").read_text(encoding="ascii").splitlines()
    routes = (ROOT / "tests/smoke.expected").read_text(encoding="ascii").splitlines()
    smoke = (ROOT / "game/Main.Smoke.cs").read_text(encoding="utf-8")
    if not routes or not markers or re.findall(r'GD.Print\("(TIDE_[A-Z0-9_]*SMOKE_OK)"\)', smoke) != markers:
        raise AssertionError("Smoke client and expectation file disagree")
    for path in ("scripts/verify-client.awk", "scripts/tide.ps1"):
        body = (ROOT / path).read_text(encoding="utf-8-sig")
        if not all(f"tests/{name}" in body for name in ("smoke.expected", "smoke-markers.expected", "ui-markers.expected")):
            raise AssertionError(f"Missing shared client expectation in {path}")
    output = routes + markers
    valid = "\n".join(output) + "\n"
    verify("smoke", "Godot\n" + valid, True)
    for i in range(len(output)):
        verify("smoke", "\n".join(output[:i] + output[i+1:]) + "\n", False)
    for invalid in (valid + markers[0] + "\n", valid.replace(markers[-1], markers[-1] + "_FALSE"),
                    valid.replace(routes[0], routes[0] + " 1"), valid + "ERROR: failed\n",
                    "SCRIPT ERROR: failed\n" + valid):
        verify("smoke", invalid, False)
    print(f"PASS {len(names)} matching capture tasks, {4*len(names)+2} capture, 19 client, {len(ui)+6} UI rejection and {len(output)+6} smoke log checks")


if __name__ == "__main__":
    check()
