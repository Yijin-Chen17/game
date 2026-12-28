"""《潮汐 1936》GDD 07   R1 城区生活、R2 银行清算。全部为架空游戏单位。"""
from dataclasses import dataclass, replace
from itertools import product


@dataclass(frozen=True)
class Plan:
    rail: bool = False
    jobs: bool = False
    desk: bool = False
    aid: bool = False
    cap: bool = False
    saving: bool = False
    budget: int = 30000
    capacity: int = 86
    rail_day: int = 22
    shock: int = 8


# 30 个外贸家庭，50 个正常在岗家庭，20 个领取固定给付的家庭
def city(plan=Plan(), days=90, *, aid_review=None, purchases=None, first_pay_delay=0):
    assert days >= 1 and 0 < plan.capacity <= 100 and plan.rail_day >= plan.shock >= 1
    setup = 3500*plan.rail + 1800*plan.jobs + 400*plan.desk + 2500*plan.saving
    assert setup <= plan.budget
    treasury = plan.budget-setup
    funds = [36]*30 + [40]*50 + [30]*20
    initial = sum(funds)+plan.budget
    payroll = retailer = farm = delivered = 0
    due = [0] * 20
    unserved = [0]*100
    grain = 28
    price = 10
    history = []
    for day in range(1,days+1):
        crisis = day >= plan.shock
        rail = plan.rail and day >= plan.rail_day
        saving = plan.saving and day >= plan.rail_day
        # 当日可售量已于昨晚到达。增加的电车配额、运输燃料均属于前一日配送班次。
        farm += 100
        received = min(farm, 100 if not crisis or rail else plan.capacity, 300-grain)
        farm -= received
        grain += received
        available = grain
        # 20 电的电运需求，原有 12 电余量，节能工程再释放 8 电。
        power_loss = max(0,20*rail-12-8*saving)
        fuel = 0 if rail else received
        if day == 1 or (crisis and (day-plan.shock)%7 == 0):
            cost = 12 if crisis and not rail else 10
            price = cost + (max(0,100-available)+4)//5
        ask = min(price,10) if plan.cap else price
        training = plan.jobs and plan.shock <= day < plan.shock+10
        converted = plan.jobs and day >= plan.shock+10
        paid_work = 80 if not crisis else 50
        for i in range(100):
            pay = 14 if i < 80 else 11
            if crisis and i < 30:
                pay = 0
                if converted and i < 20:
                    due[i] += 13
                    if day >= plan.shock + 10 + first_pay_delay:
                        pay, due[i] = due[i], 0
                        paid_work += 1
            funds[i] += pay
            payroll += pay
        day_aid = gap = blocked = lack = sold = 0
        missed = [0,0,0]
        # 上次连续未获供应者优先，同分以每日轮转顺序分配。
        for i in sorted(range(100),key=lambda i:(-unserved[i],(i-17*(day-1))%100)):
            need = max(0,ask-funds[i])
            if not plan.desk and 11 <= day <= 12 and i >= 80:
                blocked += 1
            elif need and (not plan.aid or need > treasury or
                           (aid_review is not None and not aid_review(day, i, converted))):
                gap += 1
            elif not grain:
                lack += 1
            else:
                if purchases is not None:
                    purchases[day, i+1] = need
                treasury -= need
                day_aid += need
                funds[i] -= ask-need
                retailer += ask
                grain -= 1
                sold += 1
                unserved[i]=0
                continue
            unserved[i]+=1
            missed[0 if i < 30 else 1 if i < 80 else 2]+=1
        delivered += sold
        assert grain+farm+delivered == 28+100*day
        assert sum(funds)+retailer+treasury+setup == initial+payroll
        assert sum(missed)==blocked+gap+lack==100-sold
        assert min(funds)>=0 and treasury>=0 and 0<=grain<=300
        history.append(dict(day=day, received=received, available=available, price=ask,
            reference=price, sold=sold, blocked=blocked, gap=gap, lack=lack, missed=missed,
            aid=day_aid, cash=treasury, paid=paid_work, trainees=20*training,
            farm=farm, grain=grain, loss=power_loss, fuel=fuel,
            discount=(price-ask)*sold, longest=max(unserved)))
    return history


def summary(plan):
    h=city(plan)
    tot=lambda key:sum(x[key] for x in h)
    return dict(sold=tot("sold"), blocked=tot("blocked"), gap=tot("gap"), lack=tot("lack"),
        peak=max(r["price"] for r in h), jobs=h[-1]["paid"], spent=plan.budget-h[-1]["cash"],
        discount=tot("discount"), fuel=tot("fuel"), loss=tot("loss"), stock=h[-1]["grain"],
        farm=h[-1]["farm"], longest=max(r["longest"] for r in h))


# R2 单家银行。单位为试验账元，资本等于资产减负债。
def bank(bridge=0, writeoff=0, recap=0):
    assert 0<=writeoff<=100 and bridge>=0 and recap>=0
    reserve, loans, deposits, debt = 20,100,110,0
    def state():
        return reserve,loans,deposits,debt,reserve+loans-deposits-debt
    ledger=[state()]
    debt+=bridge
    reserve+=bridge
    ledger.append(state())
    paid=min(35,reserve)
    reserve-=paid
    deposits-=paid
    ledger.append(state())
    loans-=writeoff
    ledger.append(state())
    reserve+=recap
    ledger.append(state())
    assert ledger[2][-1]==10 and ledger[-1][-1]==10-writeoff+recap
    return 35-paid,ledger


PLANS={
    "不追加": Plan(),
    "仅限价": Plan(cap=True),
    "仅补差": Plan(aid=True),
    "仅转岗": Plan(jobs=True),
    "仅电运": Plan(rail=True),
    "电运补差": Plan(rail=True,aid=True),
    "转岗补差": Plan(jobs=True,aid=True),
    "联合": Plan(rail=True,jobs=True,aid=True,desk=True),
    "联合节能": Plan(rail=True,jobs=True,aid=True,desk=True,saving=True),
    "紧预算节能": Plan(rail=True,jobs=True,aid=True,desk=True,saving=True,budget=12000),
    "紧预算缓建": Plan(rail=True,jobs=True,aid=True,desk=True,budget=12000),
}

# R3 独立农季样例。产出仅供秋季验收，不能在春季预支。
def harvest(beans=20,oil=2000,press=40,first="grain"):
    assert 0<=beans<=100 and oil>=0 and press>=0 and first in ("grain","beans")
    plots=min(100,oil//20)
    g=100-beans
    powered=min(g,plots) if first=="grain" else max(0,plots-beans)
    gross_g=6*g+4*powered
    gross_b=3*beans+3*(plots-powered)
    batches=min(press,(gross_b-beans)//5)
    carry=gross_b-beans-batches*5
    food=gross_g-g
    meal=3*batches
    assert food+100+carry+meal+2*batches==gross_g+gross_b
    return food,batches,meal,carry,oil-20*plots


if __name__=="__main__":
    print("R1 方案 成交 受理失败 资金不足 售罄 最高价 期末有薪岗位 财政支出 限价差额 配送油 占用加工电 门店余量 产地余量 最长未购天数")
    for name,p in PLANS.items():
        print(name,*summary(p).values())
    print("R2 (拆借,净损失,注资) 待结算 (结算资产,贷款净额,存款,借入,资本)")
    for args in [(0,0,0),(15,0,0),(15,18,0),(15,18,8)]:
        pending,ledger=bank(*args)
        print(args,pending,ledger[-1])
    assert bank()[0]==15 and bank(15,18)[1][-1][-1]==-8
    assert bank(15,18,8)[1][-1][-1]==0
    print("R3 (豆田,农用燃料,加工批次,优先作物) (主粮,食用油,饲料副产品,待加工,剩余燃料)")
    for args in [(20,),(25,),(30,),(25,1600),(25,1600,40,"beans"),(25,2000,12)]:
        print("农季",args,harvest(*args))
    assert harvest(25)==(675,25,75,0,0)
    assert harvest(25,1600)==(675,13,39,0,0)
    assert harvest(25,1600,40,"beans")== (595,25,75,0,0)
    assert harvest(25,2000,12)==(675,12,36,65,0)
    for beans,oil,press,first in product(range(101),(0,1600,2000,2222),(0,12,40),("grain","beans")):
        assert min(harvest(beans,oil,press,first))>=0
    h=city(PLANS["联合节能"])
    assert sum(x["sold"] for x in h)==8832 and h[-1]["cash"]==12681
    assert [sum(x["missed"][i] for x in h) for i in range(3)]==[48,86,34]
    assert summary(PLANS["不追加"])["sold"]==6566
    assert summary(PLANS["仅电运"])["sold"]==6606
    assert h[16]["paid"]==50 and h[16]["trainees"]==20
    assert h[17]["paid"]==70 and h[17]["trainees"]==0
    assert (h[16]["aid"],h[17]["aid"])==(450,190)
    assert (h[14]["price"],h[14]["aid"],h[14]["missed"])==(15,360,[6,8,0])
    assert summary(PLANS["紧预算节能"])["sold"]==8300
    assert summary(PLANS["紧预算缓建"])["sold"]==8550
    assert summary(PLANS["联合"])["loss"]==552
    assert [summary(replace(PLANS["联合节能"],rail_day=d))["sold"] for d in (15,22,29)]==[8930,8832,8734]
    print("联合节能逐日摘录  日 可售 单价 资金不足 售罄 成交 补差 剩余预算 三类未购得户数")
    for d in (7,8,9,10,11,12,15,17,18,21,22,28,29,90):
        print(d, *(h[d-1][k] for k in ("available","price","gap","lack","sold","aid","cash","missed")))
    n=0
    for bits in product((False,True),repeat=6):
        for cap,opening,budget in product((75,86,100),(15,22,29),(12000,30000)):
            p=Plan(*bits,capacity=cap,rail_day=opening,budget=budget)
            trace=city(p)
            assert trace[:21]==city(p,21)
            assert all(r["loss"]==0 for r in trace if not p.rail or p.saving)
            assert not p.desk or not any(r["blocked"] for r in trace)
            assert not p.cap or max(r["price"] for r in trace)<=10
            assert not any(r["paid"]+r["trainees"]>80 for r in trace)
            n+=1
    print("城区组合数",n,"农季组合数",101*4*3*2)
    assert n==1152
