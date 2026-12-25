"""《潮汐 1936》GDD 02 的交战算例。仅使用 Python 3 标准库。
所有数值都是虚构的游戏参数。分开试算编队轮换和多线任务排期，不模拟国家经济或战争 AI。
"""
from dataclasses import dataclass
from typing import NamedTuple
from collections import Counter
from itertools import combinations


class Card(NamedTuple):
    observe: int
    command: int
    effect: int
    protection: int
    fuel: int
    goods: int


# 编号首字母 M 现代、E 战前、L 战时后期，末字母 G 陆、A 空、S 海。
CARDS = {
    "MG": Card(88, 86, 82, 80, 60, 18),
    "EG": Card(28, 28, 32, 24, 12, 6),
    "LG": Card(48, 50, 48, 40, 20, 9),
    "MA": Card(96, 94, 90, 90, 80, 36),
    "EA": Card(22, 24, 28, 20, 15, 7),
    "LA": Card(44, 46, 46, 36, 25, 10),
    "MS": Card(94, 90, 86, 88, 100, 22),
    "ES": Card(30, 32, 42, 30, 35, 10),
    "LS": Card(50, 50, 55, 42, 45, 14),
}

# 每项依次为占优方组织损失、完好损失，另一方组织损失、完好损失。
COST = {"压倒": (4, 0, 55, 10), "明显": (7, 1, 34, 6),
        "微弱": (11, 2, 23, 4), "僵持": (15, 3, 15, 3)}


@dataclass
class Side:
    code: str
    count: int = 1
    org: int = 100
    condition: int = 100
    obstruction: int = 0
    support: int = 0
    prepared: bool = False
    isolated: bool = False

    def active(self):
        return self.org >= 30 and self.condition >= 50

    def power(self, opponent):
        card = CARDS[self.code]
        n, c = (min(card.observe, 55), min(card.command, 50)) if self.isolated else card[:2]
        contact = max(20, min(120, 70 + n - CARDS[opponent.code].protection
                               - self.obstruction + self.support))
        ready = min(self.condition, 50 + self.org // 2)
        one = card.effect * (100 + c) * contact * ready // 1_000_000
        return self.count * one * (125 if self.prepared else 100) // 100


def classify(a, b):
    if not a and not b:
        return "僵持"
    high, low = max(a, b), min(a, b)
    if high >= 4 * low:
        return "压倒"
    if high >= 2 * low:
        return "明显"
    if 4 * high >= 5 * low:
        return "微弱"
    return "僵持"


def duel(left, right, days=7):
    """只算同类同状态编队的持续交战，假设双方足额供应、不主动撤出。"""
    domain = left.code[-1]
    assert domain == right.code[-1]
    assert all(1 <= s.count <= (3 if domain == "G" else 2) for s in (left, right))
    rows = []
    for day in range(1, days + 1):
        if not (left.active() and right.active()):
            break
        a, b = left.power(right), right.power(left)
        tier = classify(a, b)
        lo, lw, ro, rw = COST[tier]
        if tier == "压倒":
            high, low = max(a, b), min(a, b)
            ro += min(25, max(0, 5 * high // low - 35)) if low else 25
        if a < b:
            lo, lw, ro, rw = ro, rw, lo, lw
        for side, org_loss, wear in [(left, lo, lw), (right, ro, rw)]:
            side.org = max(0, side.org - org_loss)
            side.condition = max(0, side.condition - wear)
        rows.append((day, a, b, tier, left.org, left.condition, right.org, right.condition))
    return rows


def examples():
    for domain in "GAS":
        for age in "EL":
            yield "标准", Side("M" + domain), Side(age + domain)
    yield "密集防区", Side("MG", obstruction=40), Side("LG", count=3, prepared=True)
    yield "获得支援", Side("MG", obstruction=40, support=20), Side("LG", count=3, prepared=True)
    yield "协同受限", Side("MG", obstruction=40, isolated=True), Side("LG", count=3, prepared=True)
    yield "同代对照", Side("EG"), Side("EG")


def check_combat():
    for title, left, right in examples():
        rows = duel(left, right)
        print(title, left.code, right.code, "×", right.count, rows)
    print("密集防区敏感性检验：阻碍、支援、首日双方分值、档位、末日双方组织")
    for v in [0, 20, 40]:
        for bonus in [0, 20]:
            rows = duel(Side("MG", obstruction=v, support=bonus),
                        Side("LG", count=3, prepared=True))
            print(v, bonus, *rows[0][1:4], rows[-1][4], rows[-1][6])

    # 文档回归值：按 examples() 的次序核对首轮分数与末日状态。
    expected = [
        (183, 8, 1, 96, 20), (179, 27, 2, 92, 0),
        (209, 6, 1, 96, 20), (209, 16, 1, 96, 20),
        (196, 11, 1, 96, 20), (196, 26, 2, 92, 0),
        (118, 101, 5, 25, 25), (149, 101, 4, 56, 8),
        (55, 101, 3, 20, 71), (30, 30, 5, 25, 25),
    ]

    def result(rows):
        return (*rows[0][1:3], len(rows), rows[-1][4], rows[-1][6])

    cases = list(examples())
    assert len(cases) == len(expected)
    for (_, left, right), target in zip(cases, expected):
        assert result(duel(left, right)) == target
    assert [classify(k, 100) for k in (124, 125, 199, 200, 399, 400)] == [
        "僵持", "微弱", "微弱", "明显", "明显", "压倒"]
    print("10 组交战与 6 个优势档位边界通过")


# 1 对多国的独立架空测试。每项包含对方标签、首日和四天内所需的军种。
JOBS = (("日", 1, "GS"), ("苏", 2, "GA"), ("英", 3, "S"), ("德", 3, "G"),
        ("美", 4, "AS"), ("意", 5, "S"), ("法", 6, "GA"))


def schedules(jobs, capacity="GGGAASS", fuel=3600, goods=1100):
    """枚举能全程履约的任务集合。各组预先就位，任务后有一日整备转场。"""
    best = []
    for k in range(len(jobs), 0, -1):
        for choice in combinations(jobs, k):
            if jobs[0] not in choice:
                continue
            # 固定时窗仅在各起始日增加占用。按军种分别检查峰值即充分。
            if any(Counter(d for _, start, units in choice if start <= t < start + 5
                           for d in units) - Counter(capacity) for _, t, _ in choice):
                continue
            cards = [CARDS["M" + d] for _, _, units in choice for d in units]
            b, i = 4 * sum(c.fuel for c in cards), 4 * sum(c.goods for c in cards)
            if b <= fuel and i <= goods:
                best.append(("".join(j[0] for j in choice), b, i))
        if best:
            return best
    return []


def rotations(code, wave_size, waves):
    """一支现代编队不休整。对手从预备队按批次换上全新编队。"""
    modern = Side("M" + code[-1])
    result = []
    for _ in range(waves):
        if not modern.active():
            break
        other = Side(code, wave_size)
        rows = duel(modern, other)
        result.append((len(rows), modern.org, modern.condition, other.org))
        if other.active():
            break
    return result


def check_scheduling():
    for code, size in (("EG", 3), ("LG", 3), ("LA", 2), ("LS", 2)):
        print("连续轮换", code, size, rotations(code, size, 4))
    assert rotations("LG", 3, 3) == [(3, 79, 97, 0), (3, 54, 93, 9), (3, 21, 87, 31)]
    for n, expected_count in enumerate([1, 2, 3, 4, 4, 4, 5], start=1):
        choices = schedules(JOBS[:n])
        print("多线", n, choices)
        assert len(choices[0][0]) == expected_count
    assert set(schedules(JOBS)) == {("日苏英德法", 2400, 752), ("日苏德意法", 2400, 752)}
    shifted = tuple((tag, {"美": 8, "意": 9}.get(tag, day), units)
                    for tag, day, units in JOBS)
    verify_roster(shifted)
    for label, jobs, options, expected_count in [
        ("降低燃油", JOBS, {"fuel": 2200}, 4),
        ("降低工业品", JOBS, {"goods": 650}, 4),
        ("无限物资", JOBS, {"fuel": 99999, "goods": 99999}, 5),
        ("增加一支海军", JOBS, {"capacity": "GGGAASSS"}, 6),
        ("增加一支空军两支海军", JOBS, {"capacity": "GGGAAASSSS"}, 7),
        ("两项错峰", shifted, {}, 7),
    ]:
        choices = schedules(jobs, **options)
        print(label, choices)
        assert len(choices[0][0]) == expected_count


# 独立十日交战测试。各批次已经到场，本节不使用七封急电的四天履约规则。
FRONTS = {
    "G": ((1, "日"), (4, "苏"), (7, "德")),
    "S": ((1, "英"), (3, "美"), (5, "意"), (8, "日")),
    "A": ((1, "法"), (3, "美"), (5, "德"), (7, "英")),
}


def campaign(age="L", relieve=False, absent=""):
    held = {}
    costs = Counter()
    for d, arrivals in FRONTS.items():
        modern = Side("M" + d)
        queue = []
        cleared = 0
        for day in range(1, 11):
            if relieve and d == "G" and day == 7:
                modern = Side("MG")
            for start, tag in arrivals:
                if day == start and tag != absent:
                    queue.append(Side(age + d, 3 if d == "G" else 2))
            if not modern.active():
                break
            costs["B"] += CARDS[modern.code].fuel
            costs["I"] += CARDS[modern.code].goods
            if queue:
                duel(modern, queue[0], days=1)
                if not queue[0].active():
                    queue.pop(0)
                    cleared += 1
        held[d] = (modern.active() and not queue, cleared, modern.org, modern.condition)
    return held, dict(costs)


def check_fronts():
    for options, targets in [({"age": "E"}, 3), ({}, 2), ({"relieve": True}, 3),
                             ({"absent": "德"}, 3)]:
        fronts, costs = campaign(**options)
        print("十日联合交战", options, fronts, costs)
        assert sum(f[0] for f in fronts.values()) == targets


def verify_roster(shifted):
    """逐个检查文档中给出的七支编队全胜排班，包括转场日。"""
    assignment = {
        "G1": "日法", "G2": "苏", "G3": "德", "A1": "苏美",
        "A2": "法", "S1": "日意", "S2": "英美",
    }
    for tag, _, need in shifted:
        assert Counter(unit[0] for unit, jobs in assignment.items() if tag in jobs) == Counter(need)
    for unit, jobs in assignment.items():
        busy = set()
        for tag, start, _ in shifted:
            if tag in jobs:
                days = set(range(start, start + 5))
                assert not busy.intersection(days), (unit, tag, busy)
                busy.update(days)
    assert schedules(shifted) == [("日苏英德美意法", 3520, 1072)]
    print("七支编队排班、整备和预算通过")


if __name__ == "__main__":
    check_combat()
    check_scheduling()
    check_fronts()
