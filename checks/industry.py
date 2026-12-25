"""潮汐 1936 · GDD 04 独立工业试验，使用 Python 3 标准库和虚构参数。"""
from dataclasses import dataclass
from typing import Optional


@dataclass(frozen=True)
class Plan:
    name: str
    reserve: int = 0       # 出口后必须剩下的控制件
    project: str = ""      # domestic 或 trade
    start: int = 1
    export_first: bool = False
    restart: int = 0       # 应急回收的早晨，只能用一次
    blackout_start: int = 0
    blackout_days: int = 0


PLANS = [
    Plan("订单优先", export_first=True),
    Plan("按需维修"),
    Plan("保留18件", reserve=18),
    Plan("全保运行", reserve=90),
    Plan("立即立项", reserve=18, project="domestic"),
    Plan("延后立项", reserve=18, project="domestic", start=61),
    Plan("应急回收", reserve=18, project="domestic", start=61, restart=61),
    Plan("易货补料", reserve=18, project="trade"),
    Plan("易货中断", reserve=18, project="trade", blackout_start=91, blackout_days=45),
]


def simulate(plan: Plan, days: int = 180, initial: int = 90, imported: int = 0,
             line_delay: int = 60, downtime: Optional[set] = None):
    """同地仓库。民用控制件与运输队保养、机组交付竞争；外部补料要经本地加工。"""
    assert plan.project in ("", "trade", "domestic")
    assert days > 0 and initial >= 0 and imported >= 0 and line_delay > 0
    downtime = downtime or set()
    x = initial
    life = [1, 2, 3, 4, 5, 6]
    waiting = []
    history = []
    began = None
    due = []
    for day in range(1, days+1):
        opening = x
        # 独立试验只给一台封存的民用示范机，回收后永久失去该展品。
        recovered = 6 if day == plan.restart else 0
        x += recovered
        investment = 0
        if plan.project and day >= plan.start and began is None:
            cost = 18 if plan.project == "domestic" else 6
            if x >= cost:
                began = day
                investment = cost
                x -= cost
        project_day = day - began if began is not None else -1
        disrupted = plan.blackout_start <= day < plan.blackout_start + plan.blackout_days
        active = day not in downtime
        local = 2 if active else 0
        extra = 0
        if active and plan.project == "domestic" and project_day >= line_delay:
            extra = 2
        if active and plan.project == "trade" and project_day >= 30 and not disrupted:
            extra = 1
        x += local + extra + imported
        if day % 3 == 0:
            due.append(day)
        shipped = late = 0

        def export():
            nonlocal x, shipped, late
            if active and due and x >= plan.reserve + 3:
                x -= 3
                shipped = 1
                late = int(due.pop(0) < day)

        if plan.export_first:
            export()
        civil = min(x, 2)
        x -= civil
        service = 0
        serviced = None
        if waiting and x > 0:
            serviced = waiting.pop(0)
            x -= 1
            service = 1
            life[serviced] = 6
        if not plan.export_first:
            export()

        # 刚完成保养的机组次晨归队。按剩余可用日最少、编号最小依次安排。
        ready = sorted((v, i) for i,v in enumerate(life)
                       if v > 0 and i != serviced)
        working = ready[:3]
        for _, i in working:
            life[i] -= 1
            if life[i] == 0:
                waiting.append(i)
        assert opening + local + extra + imported + recovered == x + investment + civil + service + 3*shipped
        assert x >= 0 and len(waiting) == life.count(0) == len(set(waiting))
        history.append(dict(day=day, opening=opening, stock=x, start=began,
                            invest=investment, recovered=recovered, local=local, extra=extra, civil=civil,
                            repair=service, jobs=len(working), waiting=len(waiting),
                            shipped=shipped, late=late, backlog=len(due)))
    return history


def summary(h):
    def first_missing(key, target):
        return next((r["day"] for r in h if r[key] < target), None)

    def total(key):
        return sum(r[key] for r in h)

    return (first_missing("civil", 2), first_missing("jobs", 3), total("civil"),
            total("jobs"), total("repair"), total("shipped"), total("late"),
            h[-1]["stock"], h[-1]["waiting"], h[-1]["start"])


def depot(org=21, wear=57, repairable=8, arrival=6, days=20):
    """受损编队已到达后方。无额外任务锁时，次晨起可重新接令。"""
    assert 0 < wear <= 100 and 0 <= repairable <= 100 - wear
    missing = 100 - wear - repairable
    stock = 0
    log = []
    for day in range(1, days+1):
        org = min(100, org+15)
        fix = min(5, repairable)
        repairable -= fix
        install = min(5-fix, missing, stock)
        stock -= install
        missing -= install
        wear += fix+install
        if day == arrival:
            stock += missing
        assert wear+repairable+missing == 100
        log.append((day, org, wear, fix*4, install, day >= 2 and org >= 60 and wear >= 70))
    return log


def regressions():
    expected = [
        (66, 201, 30, 20, 0, 0), (72, 219, 33, 19, 0, 0),
        (96, 291, 45, 15, 0, 0), (None, 540, 90, 0, 0, 0),
        (None, 540, 91, 60, 33, 41), (96, 291, 45, 15, 0, 0),
        (72, 393, 66, 38, 23, 18), (None, 540, 91, 41, 18, 20),
        (None, 540, 91, 26, 3, 20)]
    assert len(expected) == len(PLANS)
    for p, target in zip(PLANS,expected):
        h = simulate(p)
        s = summary(h)
        assert (s[1], *s[3:8]) == target and s[2] == 360
        assert h[-1]["backlog"] + s[5] == 60
        assert all(0 <= d["jobs"] <= 3 and d["repair"] <= 1 for d in h)
    base = simulate(PLANS[1])
    assert next(r["day"] for r in base if r["backlog"]) == 60
    assert next(r["day"] for r in base if not r["stock"]) == 64
    assert next(r["day"] for r in base if not r["jobs"]) == 76
    assert base[70]["waiting"] == 4
    early = simulate(PLANS[4])
    assert min(r["stock"] for r in early) == 8 and max(r["backlog"] for r in early) == 11
    assert max(r["day"] for r in early if r["backlog"]) == 132
    assert simulate(PLANS[5])[-1]["start"] is None
    assert simulate(PLANS[5])[60]["opening"] == 14
    assert max(r["day"] for r in simulate(PLANS[6]) if r["jobs"] < 3) == 123
    assert sum(d["recovered"] for d in simulate(PLANS[6])) == 6
    assert sum(d["extra"] for d in simulate(PLANS[-1])) == 105
    assert simulate(PLANS[1],downtime={1})[0]["local"] == 0
    for duration, expected_row in [(30, (540,60,0,101)), (45, (540,60,13,71)),
                                   (60, (540,60,33,41)), (75, (540,57,46,20)),
                                   (90, (519,49,38,18)), (120, (429,34,23,18))]:
        s = summary(simulate(PLANS[4], line_delay=duration))
        assert (s[3], *s[5:8]) == expected_row
        print("试制周期", duration, "出勤、交付、迟交、余量", expected_row)
    for imported in (0,1,2):
        s = summary(simulate(PLANS[1], imported=imported))
        assert (s[3], s[5], s[7]) == [(219,19,0),(540,59,2),(540,60,179)][imported]
        print("假设旧供应每日仍到货", imported, "出勤、交付、余量", s[3], s[5], s[7])
    old = depot(wear=87,repairable=13,arrival=0)
    assert old[2] == (3,66,100,12,0,True) and sum(r[3] for r in old) == 52
    for day in (0,2,6,12):
        log = depot(arrival=day)
        first = next((r[0]+1 for r in log if r[-1]), None)
        full = next((r[0] for r in log if r[2] == 100), None)
        print("补充到达当晚", day, "最早接令晨", first, "满修当晚", full)
        assert (first,full) == {0:(None,None),2:(4,9),6:(8,13),12:(14,19)}[day]
        assert sum(r[3] for r in log) == 32
    for stock in (0,6,18,45,90,120):
        for plan in PLANS:
            for delay in (30,60,90):
                h = simulate(plan,initial=stock,line_delay=delay)
                assert h[-1]["backlog"] + sum(r["shipped"] for r in h) == 60
    print("9 种策略、维修案例及 162 组库存与工期组合通过")


if __name__ == "__main__":
    print("策略 | 首次缺勤日 | 出勤组日 | 第60日交付 | 期末交付 | 迟交 | 期末余量")
    for plan in PLANS:
        trace = simulate(plan)
        stats = summary(trace)
        print(plan.name, stats[1] or "无", stats[3], sum(r["shipped"] for r in trace[:60]),
              *stats[5:8], sep=" | ")
    regressions()
