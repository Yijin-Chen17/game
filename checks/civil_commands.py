"""Run the built headless civilian commands, optionally comparing a known-good run."""
import argparse
from pathlib import Path
import re
import subprocess

ROOT = Path(__file__).resolve().parents[1]
DLL = ROOT / "src/Tide.Headless/bin/Debug/net10.0/Tide.Headless.dll"
NAMES = (
    "civil-audit", "civil-sequence-audit", "civil-renewal-audit", "civil-facility-pilot",
    "civil-economy-audit", "civil-investment-planning-audit", "civil-recent-ledger-audit",
    "civil-opportunity-audit", "civil-competition-audit", "city-policy-audit",
    "city-receipts-audit", "governance-forecast-audit",
)


def invoke(*args, expected=0):
    proc = subprocess.run(["dotnet", str(DLL), *args], cwd=ROOT, text=True,
                          encoding="utf-8", capture_output=True)
    if proc.returncode != expected:
        raise RuntimeError(f"{args}: exit {proc.returncode} (want {expected}) {proc.stderr} {proc.stdout[-500:]}")
    return proc.stdout


def stable(path):
    data = path.read_text(encoding="utf-8-sig")
    # Only timing measurements and timestamp-dependent serialized sizes vary.
    # The save-growth upper bound and PASS/FAIL stay part of the comparison.
    data = re.sub(r"\d+\.\d+ ms", "<time> ms", data)
    return re.sub(r"文件为 \d+ / \d+ 字节，90点净增加约 \d+ 字节", "文件大小<实测>", data)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("out", type=Path, help="new output directory")
    parser.add_argument("--compare", type=Path, help="previous output directory")
    options = parser.parse_args()
    if not DLL.exists():
        raise SystemExit("Build Tide.Headless first")
    folder = options.out.resolve()
    folder.mkdir(parents=True, exist_ok=False)
    help_text = invoke("--help")
    (folder / "help.txt").write_text(help_text, encoding="utf-8")
    if options.compare and help_text != (options.compare / "help.txt").read_text(encoding="utf-8"):
        raise ValueError("CLI help changed")
    for name in NAMES:
        if help_text.count("Tide.Headless " + name + " ") != 1:
            raise ValueError(f"{name} missing or repeated in help")
        csv = name == "city-receipts-audit"
        path = folder / (name + (".csv" if csv else ".md"))
        args = [] if csv or name == "civil-facility-pilot" else ["--plan", "port-escort"]
        result = invoke(name, *args, "--out", str(path))
        if path.stat().st_size == 0 or (not csv and result.strip() != path.read_text(encoding="utf-8-sig").strip()):
            raise ValueError(f"{name} empty output or inconsistent console/file report")
        if options.compare and stable(path) != stable(options.compare / path.name):
            raise ValueError(f"{name} differs from reference")
        print("PASS", name, path.stat().st_size)
    invoke("city-receipts-audit", expected=1)
    invoke("civil-unknown-command", expected=1)
    invoke("civil-sequence-audit", "--days", "0", expected=1)
    if invoke("CIVIL-FACILITY-PILOT", "--days", "7") != invoke("civil-facility-pilot", "--days", "7"):
        raise ValueError("case-insensitive dispatch changed")
    print("PASS all commands, help, output files, invalid arguments and mixed case")


if __name__ == "__main__":
    main()
