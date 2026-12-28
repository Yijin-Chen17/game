"""Independent R1 policy exits. Only the eligibility test changes on and after review."""
from society import PLANS, city


def compare(plan, start, *, waiting=False):
    retained = {}
    baseline = city(plan, purchases=retained)
    for mode in ("retain", "unpaid", "end", "two_wages"):
        def eligible(day, i, converted):
            if day < start or mode == "retain":
                return True
            if mode == "two_wages":
                # Independent fixture: ten days of training, then two daily wages.
                return not (i < 20 and converted and day >= plan.shock + 12)
            return (mode == "unpaid" and day >= plan.shock and i < 30
                    and not (converted and i < 20))
        revised = {}
        result = city(plan, aid_review=eligible, purchases=revised)
        if waiting:
            # Fix the D(start) roster, then read receipts from the complete city.
            def cohort(purchases):
                return {k: v for k, v in purchases.items() if k[0] >= start and start >= plan.shock
                        and (20 if plan.jobs else 0) < k[1] <= 30}
            retained, revised = cohort(retained), cohort(revised)
        lost = retained.keys() - revised.keys()
        gained = revised.keys() - retained.keys()
        continuing = retained.keys() & revised.keys()
        components = (-sum(retained[k] for k in lost), sum(revised[k] for k in gained),
                      sum(revised[k]-retained[k] for k in continuing))
        assert result[:start-1] == baseline[:start-1]
        if waiting:
            assert sum(components) == sum(revised.values()) - sum(retained.values())
            yield (mode, len(revised), sum(revised.values()), len(lost), len(gained), *components,
                   result[-1]["cash"], min(gained, default=None))
            continue
        assert sum(components) == sum(r["aid"] for r in result) - sum(r["aid"] for r in baseline)
        window = result[start-1:]
        yield (mode, window[0]["sold"], sum(r["sold"] for r in window),
               sum(r["aid"] for r in window), sum(r["gap"] for r in window),
               sum(r["lack"] for r in window), result[-1]["cash"], result[-1]["longest"], len(lost), len(gained), *components)


if __name__ == "__main__":
    for name in ("联合节能", "紧预算节能", "电运补差", "仅补差"):
        for start in (1, 15, 18, 22, 37, 90):
            for result in compare(PLANS[name], start):
                print(name, start, *result)
            for result in compare(PLANS[name], start, waiting=True):
                print("待岗", name, start, *result)
