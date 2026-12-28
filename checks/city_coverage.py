"""Independent R1 replay. Turn aid on for a single opening, without changing earlier orders."""
from pathlib import Path
import sys
from society import Plan, city


def verify(report):
    lines = Path(report).read_text(encoding="utf-8-sig").splitlines()
    for day in (13, 15, 37):
        enabled = day == 37
        budget = 12000 if enabled else 30000
        before, after = {}, {}
        common = dict(rail=True, jobs=True, desk=True, saving=True)
        old = city(Plan(**common, aid=enabled, budget=budget), day, purchases=before)[-1]
        trial = city(Plan(**common, aid=True, budget=30000), day, purchases=after,
                     aid_review=lambda d, *_: enabled or d == day)[-1]
        # Earlier days must still match, including each household's paid subsidy.
        assert {k: v for k, v in before.items() if k[0] < day} == {k: v for k, v in after.items() if k[0] < day}
        extra = max(0, trial["aid"] - old["cash"] - old["aid"])
        row = [enabled, day, old["sold"], trial["sold"], trial["aid"], extra,
               len(after.keys() - before.keys()), len(before.keys() - after.keys())]
        expected = "|" + "|".join(map(str, row)) + "|"
        assert lines.count(expected) == 1, expected
        print("PASS", expected)


def verify_saving(report):
    lines = Path(report).read_text(encoding="utf-8-sig").splitlines()
    for budget in (30000, 12000):
        build, defer = {}, {}
        def run(save, receipts):
            plan = Plan(rail=True, jobs=True, desk=True, saving=save, aid=True, budget=budget)
            return sum(r["loss"] for r in city(plan, purchases=receipts))
        power = run(False, defer) - run(True, build)
        gained = sorted(defer.keys() - build.keys())
        row = [budget, len(gained), len(build.keys() - defer.keys()), len({h for _, h in gained}),
               sum(defer.values()) - sum(build.values()), power]
        row += [*gained[0], *gained[-1]] if gained else [""] * 4
        expected = "|" + "|".join(map(str, row)) + "|"
        assert lines.count(expected) == 1, expected
        print("PASS S06", expected)


def verify_budget(report):
    from dataclasses import replace
    lines = Path(report).read_text(encoding="utf-8-sig").splitlines()
    full = Plan(rail=True, jobs=True, desk=True, saving=True, aid=True)
    for title, plan, days in (("先建", full, 15), ("先建", full, 90),
                              ("缓建", replace(full, saving=False), 90), ("单补", Plan(aid=True), 90)):
        def run(budget):
            return city(replace(plan, budget=budget), days)
        # Independent check: start at actual spend and try each budget until no cash rejection remains.
        high = run(500000)
        spent = 500000 - high[-1]["cash"]
        budget = spent
        while any(r["gap"] for r in run(budget)):
            budget += 1
            assert budget <= spent + 32
        trace = run(budget)
        assert any(r["gap"] for r in run(budget - 1))
        aid = sum(r["aid"] for r in trace)
        row = [title, days, budget, spent - aid, aid, trace[-1]["cash"]]
        row += [sum(r[k] for r in trace) for k in ("sold", "lack", "blocked")]
        expected = "|" + "|".join(map(str, row)) + "|"
        assert lines.count(expected) == 1, expected
        print("PASS budget", expected)


def verify_prices(report):
    lines = Path(report).read_text(encoding="utf-8-sig").splitlines()
    for budget in (12000, 30000):
        for aid in (True, False):
            a, b = [city(Plan(rail=True, jobs=True, desk=True, saving=True, aid=aid, cap=cap, budget=budget))
                    for cap in (False, True)]
            def delta(key):
                return sum(y[key] - x[key] for x, y in zip(a, b))
            def first(key):
                return next((x["day"] for x, y in zip(a, b) if x[key] != y[key]), "")
            money = sum(y["sold"] * y["price"] - x["sold"] * x["price"] for x, y in zip(a, b))
            row = [budget, aid, delta("sold"), money - delta("aid"), delta("aid"), money,
                   delta("discount"), delta("gap"), delta("lack"), first("sold"), first("aid")]
            expected = "|" + "|".join(map(str, row)) + "|"
            assert lines.count(expected) == 1, expected
            print("PASS price", expected)


def verify_work_access(report):
    lines = Path(report).read_text(encoding="utf-8-sig").splitlines()
    for budget in (30000, 12000):
        for saving in (False, True):
            def run(on):
                receipts = {}
                p = Plan(rail=True, aid=True, jobs=on, desk=on, saving=saving, budget=budget)
                last = city(p, purchases=receipts)[-1]
                return receipts.keys(), budget - last["cash"], last["paid"]
            a, old_cost, old_jobs = run(False)
            b, cost, jobs = run(True)
            gain, loss = b - a, a - b
            row = [budget, saving, len(a), len(b), old_cost, cost, old_jobs, jobs,
                   len(gain), len(loss), *min(gain), *min(loss)]
            expected = "|" + "|".join(map(str, row)) + "|"
            assert lines.count(expected) == 1, expected
            print("PASS access", expected)


def verify_payroll(report):
    lines = Path(report).read_text(encoding="utf-8-sig").splitlines()
    for budget in (30000, 12000):
        for aid in (False, True):
            for delay in (0, 1, 7):
                plan = Plan(rail=True, jobs=True, desk=True, saving=True, aid=aid, budget=budget)
                original, trial = {}, {}
                city(plan, purchases=original)
                history = city(plan, first_pay_delay=delay, purchases=trial)
                start = history[17]
                row = [budget, aid, delay, start["aid"], start["paid"], 18 + delay, 260 * (delay + 1)]
                row += [sum(d[k] for d in history) for k in ("sold", "aid", "gap")]
                row += [next((d["day"] for d in history if d["gap"]), "")]
                lost = original.keys() - trial.keys()
                waiting = sorted(k for k in lost if 21 <= k[1] <= 30)
                row += [sum(h <= 20 for _, h in lost), len(waiting)]
                row += [sum(trial[k] - original[k] for k in trial.keys() & original.keys()),
                        -sum(original[k] for k in lost), sum(trial[k] for k in trial.keys() - original.keys())]
                row += list(waiting[0]) if waiting else ["", ""]
                expected = "|" + "|".join(map(str, row)) + "|"
                assert lines.count(expected) == 1, expected
                print("PASS payroll", expected)


def verify_payroll_exits(report):
    lines = Path(report).read_text(encoding="utf-8-sig").splitlines()
    for budget in (30000, 12000):
        plan = Plan(rail=True, jobs=True, desk=True, saving=True, aid=True, budget=budget)
        for delay in (0, 1, 7):
            for label, cutoff in (("原定", 20), ("实收", 20 + delay)):
                bills = {}
                history = city(plan, first_pay_delay=delay, purchases=bills,
                               aid_review=lambda d, i, converted: not (i < 20 and d >= cutoff))
                row = [budget, delay, label, cutoff, len(bills), sum(bills.values())]
                row += [sum(d[k] for d in history) for k in ("gap", "lack")]
                row += [sum(lo < h <= hi for _, h in bills) for lo, hi in ((0, 20), (20, 30), (30, 100))]
                expected = "|" + "|".join(map(str, row)) + "|"
                assert lines.count(expected) == 1, expected
                print("PASS exit", expected)


if __name__ == "__main__":
    verify_payroll_exits(sys.argv[1])
    verify_payroll(sys.argv[1])
    verify_work_access(sys.argv[1])
    verify(sys.argv[1])
    verify_saving(sys.argv[1])
    verify_budget(sys.argv[1])
    verify_prices(sys.argv[1])
