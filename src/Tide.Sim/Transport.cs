namespace Tide.Sim;

public sealed partial class Campaign
{
    private sealed record Freight(int Id,string Order,string Origin,string Target,Cargo Item,
        int Priority,bool Locked,int Created)
    {
        public int Left {get;set;}
    }
    private readonly List<Freight> queue = [];

    public FreightSnapshot[] PendingFreight => queue
        .Select(j => new FreightSnapshot(j.Id, j.Order, j.Origin, j.Target, j.Item, j.Priority, j.Locked, j.Created, j.Left))
        .ToArray();

    private void Enqueue(string order,string origin,string target,Cargo item,int amount,int priority,bool locked)
    {
        queue.Add(new(++nextOrder,order,origin,target,item,priority,locked,Day){Left=amount});
    }

    internal void RestoreFreight(FreightSnapshot[] items)
    {
        queue.Clear();
        foreach (var item in items)
        {
            if (item.Left <= 0 || !warehouses.ContainsKey(item.Origin) || !warehouses.ContainsKey(item.Target) || item.Origin == item.Target)
                throw new InvalidDataException($"运输队列快照无效 {item.Order}");
            queue.Add(new(item.Id, item.Order, item.Origin, item.Target, item.Item, item.Priority, item.Locked, item.Created) { Left = item.Left });
        }
    }

    internal void ScheduleManualFreight(string orderCode, string origin, string target, Cargo item, int amount, int priority, bool locked)
    {
        if (string.IsNullOrWhiteSpace(orderCode)) throw new ArgumentException("运输单号为空");
        if (!warehouses.ContainsKey(origin) || !warehouses.ContainsKey(target) || origin == target)
            throw new ArgumentException("起终点无效");
        if (amount <= 0 || amount > Scenario.Capacity) throw new ArgumentException("运量越界");
        if (queue.Any(j => j.Order == orderCode)) throw new InvalidOperationException($"存在未完成同名运单 {orderCode}");
        if (item == Cargo.Fuel)
        {
            var source = warehouses[origin];
            if (source.Available(Cargo.Fuel) < amount) throw new InvalidOperationException("可预留燃油不足");
            source.Hold(amount);
        }
        Enqueue(orderCode, origin, target, item, amount, priority, locked);
    }

    internal (int CanceledAmount, int ReleasedFuel) CancelManualFreight(string orderCode)
    {
        var matches = queue.Where(j => j.Order == orderCode).ToList();
        if (matches.Count == 0) return (0, 0);
        int canceled = 0, released = 0;
        foreach (var job in matches)
        {
            canceled += job.Left;
            if (job.Item == Cargo.Fuel && warehouses.TryGetValue(job.Origin, out var source))
            {
                int release = Math.Min(job.Left, source.Held);
                if (release > 0)
                {
                    source.Release(release);
                    released += release;
                }
            }
            queue.Remove(job);
        }
        return (canceled, released);
    }

    private void Dispatch(DayPolicy policy)
    {
        // One capacity pool per physical track, even when trains run in opposite directions.
        var remaining=Scenario.Routes.Where(e=>!e.Sea).ToDictionary(e=>e.Id,e=>e.Capacity);
        foreach(string id in policy.Closed??[]) remaining[id]=0;
        foreach(string to in new[]{"S","F"})
        {
            int quantity=Scenario.Site(to).Ration;
            if(quantity>0) Enqueue($"G-{to}-{Day}","A",to,Cargo.Grain,quantity,1,false);
        }
        foreach(var job in queue.OrderBy(j=>j.Priority).ThenBy(j=>j.Created).ThenBy(j=>j.Id))
        {
            string from=job.Origin,to=job.Target;
            var direct=Scenario.Edge(from,to);
            // The prototype has only one intermediate domestic station per origin/destination pair.
            if(job.Locked && Plan.ViaFactory && from=="S") to="F";
            else if(!job.Locked && (policy.Closed?.Contains(direct.Id)??false))
            {
                string via=warehouses.Keys.Single(k=>k!=from && k!=to);
                if(policy.Closed.Contains(Scenario.Edge(via,to).Id))continue;
                to=via;
            }
            var route=Scenario.Edge(from,to);
            var source=warehouses[from];
            int available=job.Item==Cargo.Fuel?Math.Min(source.Held,R.TrainSize):source.Available(job.Item);
            int n=Math.Min(job.Left,Math.Min(available,remaining[route.Id]));
            if(n>0)
            {
                if(job.Item==Cargo.Fuel)source.Release(n);
                var batch=new Shipment(++nextBatch,job.Order,job.Item,n,from,to,job.Target,Day,Day+route.Days,false,route.Id);
                Move(Phase.Dispatch,source,job.Item,-n,$"{from} → {to} 发运",BatchRef(batch),true);
                transit.Add(batch);
                remaining[route.Id]-=n;
                job.Left-=n;
            }
            // M5: Optional relief-route overflow only when the player explicitly enables AllowRelief.
            if(job.Left>0 && Plan.AllowRelief && job.Item==Cargo.Fuel)
            {
                foreach(var relief in Scenario.ReliefEdges(from,to,job.Item))
                {
                    if(job.Left==0)break;
                    int rAvail=Math.Min(source.Held,R.TrainSize);
                    int rn=Math.Min(job.Left,Math.Min(rAvail,remaining[relief.Id]));
                    if(rn<=0)continue;
                    source.Release(rn);
                    var rBatch=new Shipment(++nextBatch,job.Order,job.Item,rn,from,to,job.Target,Day,Day+relief.Days,false,relief.Id);
                    Move(Phase.Dispatch,source,job.Item,-rn,$"{from} → {to} 备用线发运",BatchRef(rBatch),true);
                    transit.Add(rBatch);
                    remaining[relief.Id]-=rn;
                    job.Left-=rn;
                }
            }
        }
        queue.RemoveAll(j=>j.Left==0);
    }

    private static string BatchRef(Shipment b) => $"{b.Order}/{b.Id}";

    private void Unload()
    {
        var portLimit=Scenario.Edge("O","S").Capacity;
        List<Shipment> pending=[];
        foreach(var b in transit.OrderBy(b=>b.Due).ThenBy(b=>b.Id))
        {
            if(b.Due>Day){pending.Add(b);continue;}
            var target=warehouses[b.To];
            int n=Math.Min(b.Amount,target.Space(b.Cargo));
            if(b.Imported)
            {
                n=Math.Min(n,portLimit);
                portLimit-=n;
            }
            if(n<b.Amount) pending.Add(b with { Amount=b.Amount-n });
            if(n==0)continue;
            Move(Phase.Arrival,target,b.Cargo,n,b.Imported?"合同卸货":"到站入库",BatchRef(b),!b.Imported);
            if(b.To==b.Destination || b.Cargo==Cargo.Fuel && Day>=R.SowDay) continue;
            // Only enqueue the next leg at night. It cannot depart until the next day.
            if(b.Cargo==Cargo.Fuel) target.Hold(n);
            Enqueue(b.Order,b.To,b.Destination,b.Cargo,n,0,true);
        }
        transit.Clear();
        transit.AddRange(pending);
    }
}
