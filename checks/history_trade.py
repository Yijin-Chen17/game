"""GDD 05 · H2 读取 GDD 04 的实交记录，评估三国是否提出共同核验。"""
from industry import PLANS, simulate

BUYERS = ("日本", "英国", "美国")


def review(history, extension=0, delay=1, buyers=BUYERS):
    """每份合同有原交付日和约定核验日。各方只观察自身收到的回执。"""
    assert extension >= 0 and delay >= 1 and len(set(buyers)) == len(buyers)
    shipped = []
    streak = {buyer: 0 for buyer in buyers}
    events = []
    weekly = []
    opened = False
    clear = 0
    for row in history:
        day = row["day"]
        if row["shipped"]:
            shipped.append(day + delay)
        if day % 7:
            continue
        counts = {}
        for offset, buyer in enumerate(buyers):
            late = []
            for n in range(offset, day // 3, len(buyers)):
                due = 3 * (n + 1) + extension + delay
                if day > due and (n >= len(shipped) or shipped[n] > day):
                    late.append(day - due)
            counts[buyer] = len(late)
            alarm = len(late) >= 2 and max(late) >= 7
            streak[buyer] = streak[buyer] + 1 if alarm else 0
        voters = [buyer for buyer in buyers if streak[buyer] >= 2]
        weekly.append((day, counts, voters))
        if not opened and len(voters) >= 3:
            opened = True
            events.append((day, "提议核验"))
        clear = clear + 1 if not any(counts.values()) else 0
        if opened and clear >= 2:
            events.append((day, "撤回草案"))
            opened = False
    return events, weekly


if __name__ == "__main__":
    for plan in PLANS:
        trace = simulate(plan)
        print(plan.name,review(trace)[0],review(trace,extension=30)[0])
    for x in review(simulate(PLANS[4]))[1]:
        if 49 <= x[0] <= 84 or 126 <= x[0] <= 154:
            print(x)
    baseline = simulate(PLANS[4])
    assert review(baseline)[0] == [(63,"提议核验"),(140,"撤回草案")]
    assert not review(baseline,extension=30)[0]
    assert review(simulate(PLANS[7]))[0] == [(119,"提议核验")]
    assert review(simulate(PLANS[8]))[0] == [(105,"提议核验")]
    assert not review(baseline,buyers=BUYERS[:2])[0]
    for plan in PLANS:
        trace = simulate(plan)
        for extension in (0,7,14,30):
            for delay in (1,3,7):
                events, weeks = review(trace,extension,delay)
                assert all(day%7 == 0 for day,_ in events)
                assert all(len(names) <= 3 for _,_,names in weeks)
                assert [e for e in events if e[0] <= 90] == review(trace[:90],extension,delay)[0]
                assert events == review(trace,extension,delay)[0]
    print("108 组核验议程，前 90 日截断对照和重复执行一致")
