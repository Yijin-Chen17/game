#!/usr/bin/env python3
"""Read-only diagnostics for existing Tide balance report; not a game balance gate."""
from dataclasses import dataclass
from collections import Counter, defaultdict
from pathlib import Path
import argparse
from datetime import datetime, timezone
import math

@dataclass(frozen=True)
class Route:
    name: str
    endpoint: str
    metrics: tuple[float, ...]
    ending: str

# Higher is better for first six resource/welfare measures; lower for crisis and shortage days.
# Coalition stage is descriptive only: its direction depends on the intended strategy.
LABELS = ('fuel', 'control units', 'treasury', 'satisfaction', 'coverage', 'readiness', 'crisis', 'coalition', 'shortages')
CAPS = {0: 80000, 1: 2000, 2: 999999, 4: 100, 5: 100}

def read_report(path: Path) -> list[Route]:
    routes = []
    for raw in path.read_text(encoding='utf-8-sig').splitlines():
        if not raw.startswith('| '):
            continue
        cols = [col.strip() for col in raw.strip().strip('|').split('|')]
        if len(cols) != 12 or not cols[1][:4].isdigit():
            continue
        values = tuple(float(v.replace(',', '').removesuffix('%')) for v in cols[2:11])
        routes.append(Route(cols[0], cols[1], values, cols[11]))
    if not routes:
        raise ValueError('No balance report route rows found')
    return routes

def dominates(a: Route, b: Route) -> bool:
    if a.endpoint != b.endpoint:
        return False
    scores = [(a.metrics[i] - b.metrics[i]) * (1 if i < 6 else -1) for i in (0, 1, 2, 3, 4, 5, 6, 8)]
    return all(d >= 0 for d in scores) and any(d > 0 for d in scores)

def report(rows: list[Route]) -> str:
    groups = defaultdict(list)
    for row in rows:
        groups[row.endpoint].append(row)
    lines = ['Snapshot-only heuristic; compare like end dates. Dominance excludes coalition, route objectives and intermediate trajectories.']
    for endpoint, routes in sorted(groups.items()):
        lines.append(f'\n{endpoint}: {len(routes)} routes, {len(set(r.ending for r in routes))} world orders')
        for idx, cap in CAPS.items():
            count = sum(r.metrics[idx] >= cap for r in routes)
            lines.append(f'  {LABELS[idx]} cap {cap:,}: {count}/{len(routes)}')
        duplicates = Counter((r.metrics, r.ending) for r in routes)
        lines.append(f'  Exact duplicate terminal profiles (groups): {sum(c > 1 for c in duplicates.values())}')
        nondominated = [r for r in routes if not any(dominates(other, r) for other in routes)]
        lines.append(f'  Nondominated endpoint profiles: {len(nondominated)}/{len(routes)}')
        for r in nondominated:
            lines.append(f'    {r.name}')
    return '\n'.join(lines)

def compare_reports(previous: list[Route], current: list[Route]) -> str:
    """Compare matched named routes without mixing campaign endpoints."""
    def indexed(rows):
        result = {(r.endpoint, r.name): r for r in rows}
        if len(result) != len(rows):
            raise ValueError("Duplicate route names at same endpoint; cannot match uniquely")
        return result
    old, new = indexed(previous), indexed(current)
    common = old.keys() & new.keys()
    lines = [f"Matched routes: {len(common)}; added: {len(new.keys()-old.keys())}; removed: {len(old.keys()-new.keys())}"]
    if not common:
        return lines[0] + "\nNo comparable routes; no balance trend inferred."
    for endpoint in sorted({k[0] for k in common}):
        keys = sorted(k for k in common if k[0] == endpoint)
        lines.append(f"\n{endpoint}: matched {len(keys)} routes")
        for idx, cap in CAPS.items():
            before = sum(old[k].metrics[idx] >= cap for k in keys)
            after = sum(new[k].metrics[idx] >= cap for k in keys)
            lines.append(f"  {LABELS[idx]} cap: {before} -> {after} ({after-before:+d})")
        changed = sum((old[k].metrics, old[k].ending) != (new[k].metrics, new[k].ending) for k in keys)
        lines.append(f"  Changed terminal profiles: {changed}/{len(keys)}")
    return "\n".join(lines)

def age_hours(path: Path) -> float:
    return max(0.0, (datetime.now(timezone.utc).timestamp() - path.stat().st_mtime)/3600)

def self_test() -> None:
    a = Route('a', '1949-12', (100, 20, 30, 40, 50, 60, 1, 0, 2), 'one')
    b = Route('b', '1949-12', (100, 20, 30, 40, 50, 60, 2, 9, 2), 'two')
    c = Route('c', '1954-12', b.metrics, 'three')
    assert dominates(a, b) and not dominates(b, a)
    assert not dominates(a, c) and not dominates(a, a)
    assert '2 routes' in report([a, b, c])
    assert 'Matched routes: 2; added: 1; removed: 0' in compare_reports([a,b],[a,b,c])
    assert 'No comparable routes' in compare_reports([a],[c])
    changed = Route('a', '1949-12', (80000,20,30,40,50,60,1,0,2),'one')
    assert 'fuel cap: 0 -> 1 (+1)' in compare_reports([a],[changed])
    try:
        compare_reports([a,a],[a])
    except ValueError:
        pass
    else:
        raise AssertionError('Duplicate key must be rejected')

if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('report', nargs='?', type=Path, default=Path(__file__).resolve().parents[1] / 'artifacts/balance-report.md')
    parser.add_argument('--self-test', action='store_true')
    parser.add_argument('--compare', type=Path, metavar='PREVIOUS_REPORT', help='Compare matched terminal route profiles to a prior report')
    parser.add_argument('--max-age-hours', type=float, help='Exit 2 when report is older than this freshness threshold')
    args = parser.parse_args()
    if args.self_test:
        self_test()
        print('Self-test PASS')
    hours = age_hours(args.report)
    print(f'Report artifact age: {hours:.1f} hours (mtime only, not build provenance)')
    rows = read_report(args.report)
    print(report(rows))
    if args.compare:
        print('\n' + compare_reports(read_report(args.compare), rows))
    if args.max_age_hours is not None:
        if not math.isfinite(args.max_age_hours) or args.max_age_hours < 0:
            parser.error('--max-age-hours must be a finite nonnegative number')
        if hours > args.max_age_hours:
            print('STALE report; regenerate before using these results as current game evidence.')
            raise SystemExit(2)
