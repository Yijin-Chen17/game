"""《潮汐 1936》GDD 08。只读取已有试验流水，另有独立的十二期微型剧本。"""
from dataclasses import dataclass, replace
from fractions import Fraction as F
from itertools import product

import industry
import society
from history_trade import review


def grade(values, weights, floor=F(1,2), target=F(4,5)):
    """先判共同底线，后调用本函数。使用分数，展示时才舍入。"""
    assert len(weights)==len(values) and min(weights)>=0 and sum(weights)>0
    used=[(v,w) for v,w in zip(values,weights) if w]
    if any(v is None for v,w in used):
        return None,None
    score=sum(w*F(v) for v,w in used)/sum(weights)
    return score,score>=target and all(v>=floor for v,w in used)


def evaluate(node, facts, mode="adaptive"):
    """叶子为去重后目标编号，条目值为达到比例或未知。组合结论为真、假、待核。"""
    if mode=="sandbox":
        return None
    seen=set()

    def visit(expr):
        if isinstance(expr,str):
            if expr in seen:
                raise ValueError("同一成果重复记入")
            seen.add(expr)
            return facts[expr]
        op,children=expr[:2]
        values=[visit(c) for c in children]
        if op=="weighted":
            return grade(values,expr[2])[1]
        k={"all":len(values),"any":1}.get(op)
        if op=="k":
            k=expr[2]
        if not k or not 1<=k<=len(values):
            raise ValueError("不合法的组合")
        yes=sum(v==1 for v in values)
        if yes>=k:
            return True
        return None if yes+values.count(None)>=k else False

    answer=visit(node)
    return None if answer is None else answer==1


def v1(plan):
    h=industry.simulate(plan)
    total=lambda k:sum(r[k] for r in h)
    local=0
    for row in reversed(h):
        if plan.project!="domestic" or row["extra"]<2:
            break
        local+=1
    early=sum(r["shipped"]-r["late"] for r in h[:60])
    supply=total("civil")==360 and total("jobs")>=513
    scores=(min(F(1),F(h[-1]["stock"],18)),
            min(F(1),F(local,30),F(total("shipped"),55)),
            min(F(1),F(early,20),F(total("shipped"),40)))
    return supply,scores,review(h)[0]


def v1city(plan):
    h=society.city(plan)
    bought=sum(r["sold"] for r in h)
    return (bought>=8800, h[-1]["paid"]>=70, sum(r["loss"] for r in h)==0,
            plan.budget-h[-1]["cash"]<=15000)


@dataclass(frozen=True)
class Turn:
    t: int
    orders: str
    closed: bool
    approved: bool
    outputs: str
    route: int
    local: int
    works: int
    courses: int
    talks: int
    duty: int


def harbour(orders, closure="storm", partner=True):
    """期初确定可行性。期末批准的合作从下期可用。停航原因与批准均已向双方正式通报。"""
    assert closure in ("storm","self","open")
    works=courses=talks=duty=route=local=0
    history=[]
    for t,cmd in enumerate(orders,1):
        assert 1<=t<=12 and len(cmd)<=2 and len(set(cmd))==len(cmd)
        assert set(cmd)<=set("厂运课议勤地")
        closed=closure!="open" and 6<=t<=10
        approved=partner and works>=2 and courses>=4 and talks>=2
        assert not ("运" in cmd and "地" in cmd)
        done=cmd.replace("运","") if closed else cmd
        if not approved:
            done=done.replace("地","")
        works+="厂" in done
        courses+="课" in done
        talks+="议" in done
        duty+="勤" in done
        route+="运" in done
        local+="地" in done
        history.append(Turn(t,cmd,closed,approved,done,route,local,works,courses,talks,duty))
    return history


def judge(history, closure, mode="adaptive", accept=None):
    """开局原案考核九期海运。外部停航或伙伴获准接手可以提出变更，须于当期下令前同意。"""
    assert mode in ("adaptive","fixed","sandbox")
    if mode=="sandbox":
        return None
    switched=None
    for r in history:
        trigger=(closure=="storm" and r.closed) or r.approved
        if mode=="adaptive" and accept==r.t and trigger and closure!="self":
            switched=r.t
    last=history[-1]
    recognized=sum("地" in r.outputs for r in history if switched and r.t>=switched)
    outcome=last.route>=9 or (switched is not None and last.route+recognized>=9 and recognized>=2)
    return dict(original=last.route>=9, switched=switched, recognized=recognized,
                current=outcome,industry=last.works>=4,
                sharing=last.approved and last.local>=2, security=last.duty>=4)


TRACES={
    "直运": "运厂 运厂 运厂 运厂 运勤 运勤 运勤 运勤 运议 运议 运议 运议",
    "交接": "运厂 运厂 运课 运课 运课 课议 议厂 地厂 地勤 地勤 运勤 运勤",
    "迟备": "运厂 运厂 运厂 运厂 运勤 课勤 课勤 课勤 课议 议 运 运",
    "分工": "厂课 厂课 运课 运课 运议 议厂 地厂 地勤 地勤 地勤 运勤 运议",
}
TRACES={k:v.split() for k,v in TRACES.items()}


def term_guard(days,mode="adaptive"):
    """连续三十天无可执行治理与低覆盖，且复核排除恢复路径。None 表示证据未齐。"""
    if mode=="sandbox":
        return None
    streak=0
    for day,(authority,served,total,recovery) in enumerate(days,1):
        assert 0<=served<=total
        risk=authority is False and total>0 and 5*served<total
        streak=streak+1 if risk else 0
        if streak>=30 and recovery is False:
            return day
    return None


if __name__=="__main__":
    axes="自和工经权共"
    mask_cases=0
    for mask in range(1,64):
        chosen=[a for i,a in enumerate(axes) if mask&(1<<i)]
        for values in product((0,1,None),repeat=len(chosen)):
            facts=dict(zip(chosen,values))
            assert evaluate(("all",chosen),facts)==(False if 0 in values else None if None in values else True)
            assert evaluate(("any",chosen),facts)==(True if 1 in values else None if None in values else False)
            mask_cases+=1
    print("六方向非空子集 63，状态向量",mask_cases)
    assert mask_cases==4095
    assert evaluate(None,None,"sandbox") is None
    try:
        evaluate(("k",["工","工"],2),{"工":1})
    except ValueError:
        pass
    else:
        raise AssertionError("重复记分")
    sample={"自":1,"和":1,"工":1,"经":None}
    assert evaluate(("k",list(sample),3),sample) is True
    assert evaluate(("all",["经",("k",list("自和工"),2)]),sample) is None
    assert evaluate(("all",["自",("weighted",["工","经"],[6,4])]),
                    {"自":1,"工":1,"经":F(11,20)}) is True
    # 原始评审要求与权重互不改写。
    records=[v1(p) for p in industry.PLANS]
    weights=[w for w in product(range(11),repeat=3) if sum(w)==10]
    print("V1    底线    自立/工业/经贸    通过的权重组合    共同核验")
    for p,(ok,v,events) in zip(industry.PLANS,records):
        print(p.name,ok,*map(str,v),sum(ok and grade(v,w)[1] for w in weights),events)
    counts=[sum(ok and grade(v,w)[1] for ok,v,_ in records) for w in weights]
    assert len(weights)==66
    print("已有达标方案",sum(c>0 for c in counts),"样本未达标",sum(c==0 for c in counts))
    assert counts.count(0)==15
    variants=[v1(replace(industry.PLANS[4],reserve=r)) for r in range(18)]
    left=[w for w in weights if not any(ok and grade(v,w)[1] for ok,v,_ in records+variants)]
    print("增加留料 0—17 后，仍无样本的权重",left)
    assert left==[(0,1,9)]
    assert variants[6][1]==(1,1,F(7,10))
    assert variants[6][2]==[(70,"提议核验"),(119,"撤回草案")]
    assert grade(variants[6][1],(0,5,5))==(F(17,20),True)
    assert grade(records[4][1],(0,5,5))==(F(31,40),False)
    assert not any(ok and v[1]==v[2]==1 for ok,v,_ in records)
    for w in [(0,5,5),(2,4,4),(0,6,4),(0,4,6),(5,0,5)]:
        print(w,[(p.name,str(grade(v,w)[0])) for p,(ok,v,_) in zip(industry.PLANS,records)
                 if ok and grade(v,w)[1]])
    assert grade([F(1),F(1,2)],[6,4])[1]
    assert not grade([F(1),F(1,2)],[599,401])[1]
    assert grade([None,F(1)],[1,1])==(None,None)
    assert grade([None,F(1)],[0,1])[1]
    print("R1 对照，共四项目标")
    for name,p in society.PLANS.items():
        print(name,v1city(p))
    assert v1city(society.PLANS["联合"])==(True,True,False,True)
    assert v1city(society.PLANS["联合节能"])==(True,True,True,False)

    print("V2 海港项目")
    for n,cmd in TRACES.items():
        h=harbour(cmd)
        print(n,h[-1],judge(h,"storm",accept=6))
    relay=TRACES["交接"]
    h=harbour(relay)
    assert (h[-1].route,h[-1].local)==(7,3)
    assert not h[6].approved and h[7].approved
    assert not judge(h,"storm","fixed",6)["current"]
    assert judge(h,"storm",accept=9)["current"]
    assert not judge(h,"storm",accept=10)["current"]
    assert not judge(h,"storm",accept=5)["current"]
    assert not judge(harbour(relay,"self"),"self",accept=8)["current"]
    assert judge(harbour(relay,"open"),"open",accept=8)["current"]
    assert not judge(harbour(relay,"storm",False),"storm",accept=6)["current"]
    assert judge(h,"storm","sandbox",6) is None
    assert not judge(harbour(TRACES["迟备"]),"storm",accept=6)["current"]
    split=judge(harbour(TRACES["分工"]),"storm",accept=6)
    assert all(split[k] for k in ("current","industry","sharing","security"))
    count=0
    for cmd,reason,partner in product(TRACES.values(),("open","storm","self"),(True,False)):
        events=harbour(cmd,reason,partner)
        snapshot=tuple(events)
        assert events[:6]==harbour(cmd[:6],reason,partner)
        for mode,accept in product(("adaptive","fixed","sandbox"),[None,*range(1,13)]):
            result=judge(events,reason,mode,accept)
            assert tuple(events)==snapshot
            assert (result is None)==(mode=="sandbox")
            if result:
                assert result["original"]==(events[-1].route>=9)
                if mode=="fixed" or reason=="self":
                    assert result["current"]==result["original"]
            count+=1
    print("V2 组合数",count)
    assert count==936
    bad=(False,19,100,False)
    assert term_guard([bad]*29) is None
    assert term_guard([bad]*30)==30
    assert term_guard([bad]*99,"sandbox") is None
    assert term_guard(None,"sandbox") is None
    assert judge(None,"open","sandbox") is None
    assert term_guard([(False,19,100,True)]*31+[bad])==32
    for safe in [(True,19,100,False),(False,20,100,False),(None,19,100,False),(False,0,0,False)]:
        assert term_guard([bad]*29+[safe]+[bad]*29) is None
    for recovery in [True,None]:
        assert term_guard([(False,19,100,recovery)]*60) is None
    print("治理复核边界通过")
