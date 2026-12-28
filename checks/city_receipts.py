"""Compare every C# household audit day with the independent GDD 07 Python city."""
import csv
from itertools import product
from pathlib import Path
import sys

from society import Plan, city


def check(path):
    total = 0
    with Path(path).open(encoding="utf-8-sig", newline="") as source:
        rows = csv.reader(source)
        names = next(rows)
        for mask, capacity, rail_day, budget in product(range(64), (75, 86, 100), (15, 22, 29), (12000, 30000)):
            settings = [bool(mask & (1 << i)) for i in range(6)]
            plan = Plan(*settings, capacity=capacity, rail_day=rail_day, budget=budget)
            for day in city(plan):
                expected = [mask, capacity, rail_day, budget, day["day"], day["received"],
                            day["available"], day["price"], day["reference"], day["sold"],
                            day["blocked"], day["gap"], day["lack"], *day["missed"],
                            day["aid"], day["cash"], day["paid"], day["trainees"],
                            day["farm"], day["grain"], day["loss"], day["fuel"],
                            day["discount"], day["longest"]]
                actual = list(map(int, next(rows, [])))
                if expected != actual:
                    diff = {name: (a, b) for name, a, b in zip(names, expected, actual) if a != b}
                    raise ValueError(f"{plan} D{day['day']} expected/actual {diff}, fields {len(actual)}")
                total += 1
        if next(rows, None) is not None:
            raise ValueError("Unexpected extra records")
    print(f"PASS {total // 90} policies, {total} days, {total * 22} daily values compared")


if __name__ == "__main__":
    check(sys.argv[1])
