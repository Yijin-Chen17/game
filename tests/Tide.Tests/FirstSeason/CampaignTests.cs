using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public class CampaignTests
{
    private static Scenario Load() => Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory,"content","base",Scenario.FileName)));
    private static Campaign New(string id="port-escort")
    {
        var s=Load();
        return new Campaign(s,s.Select(id));
    }
    private static DayReport Through(Campaign world,int day)
    {
        while(world.Day<day)world.Step();
        return world.Latest!;
    }

    [Theory]
    [InlineData("port-escort",6000,4900,1000,0,2000,7950,true)]
    [InlineData("port-stay",5000,3900,0,0,2000,8150,true)]
    [InlineData("rail-escort",2000,1000,0,2000,2000,4050,false)]
    [InlineData("rail-stay",4000,2934,0,0,2000,8150,true)]
    [InlineData("small",5000,3900,0,0,2000,8150,true)]
    [InlineData("grain-first",6000,5900,1000,0,1000,7550,false)]
    public void GoldenRoutes(string id,int feb,int march,int end,int gap,int sown,int score,bool won)
    {
        var w=New(id);
        Assert.Equal(6000,Through(w,31).At("S").Fuel);
        Assert.Equal(feb,Through(w,60).At("S").Fuel);
        Assert.Equal(march,w.Step().At("S").Fuel);
        var d=Through(w,90);
        Assert.Equal((end,gap,sown,score/100m,won),(d.At("S").Fuel,d.TotalFuelGap,d.Planted,d.Satisfaction,w.Won));
        Assert.Equal(new DateOnly(1936,3,30),d.Date);
        Assert.True(w.Complete);
        Assert.Throws<InvalidOperationException>(()=>w.Step());
    }

    [Fact]
    public void CalendarAndBudgetPeriods()
    {
        var w=New();
        Assert.Equal(8904,w.Step().At("S").Fuel);
        Assert.Equal(new DateOnly(1936,2,29),Through(w,60).Date);
        foreach(var electric in new[]{true,false})
        {
            int day=1;
            foreach(int count in w.Scenario.Periods)
            {
                Assert.Equal(electric?2000:3000,Enumerable.Range(day,count).Sum(i=>w.Scenario.NetBudget(i,electric)));
                day+=count;
            }
        }
    }

    [Fact]
    public void GrainLedgerIncludesTransitOnlyOnce()
    {
        var d=Through(New(),90);
        Assert.Equal((480,180,2600,140),(d.At("S").Grain,d.At("F").Grain,d.At("A").Grain,d.DomesticTransit(Cargo.Grain)));
        Assert.Equal(3400,d.StoredGrain+d.DomesticTransit(Cargo.Grain));
    }

    [Fact]
    public void HeldOilCannotCoverBasicTraffic()
    {
        var d=Through(New("rail-escort"),61);
        Assert.Equal((66,61,1000,1000),(d.FuelGap,d.FirstFuelGap,d.At("S").Fuel,d.At("S").Held));
    }

    [Fact]
    public void FirstTrainIsUnloadedAtNight()
    {
        var w=New();
        var first=Through(w,61);
        Assert.Equal(1000,first.DomesticTransit(Cargo.Fuel));
        Assert.Equal(0,w.Step().At("A").Fuel);
        Assert.Equal(1000,w.Step().At("A").Fuel);
        Assert.Equal(2000,w.Step().At("A").Fuel);
        var sow=w.Step();
        Assert.Equal((2000,0),(sow.Planted,sow.At("A").Fuel));
        Assert.Equal(4900,first.At("S").Fuel);
    }

    [Fact]
    public void IncreasedGrainOccupiesBothDirections()
    {
        var w=New("grain-first");
        var d=Through(w,61);
        var trains=d.Transit.Where(b=>b.Departed==61 && b.To=="S");
        Assert.Equal(1060,trains.Sum(t=>t.Amount));
        Assert.Equal(0,d.DomesticTransit(Cargo.Fuel));
        var late=Through(w,65);
        Assert.Equal((1000,1000),(late.Planted,late.At("A").Fuel));
    }

    [Fact]
    public void NightArrivalDoesNotRepairEarlierShortage()
    {
        var s=Load();
        s.Nodes[0]=s.Site("S") with {Fuel=3000};
        var w=new Campaign(s,s.Select("port-stay"));
        var d=Through(w,60);
        Assert.Equal(104,d.FuelGap);
        Assert.Equal(2000,d.At("S").Fuel);
        Assert.Equal(32,d.FirstFuelGap);
    }

    [Fact]
    public void FullWarehouseRetriesOnlyUnloadedRemainder()
    {
        var s=Load() with { Capacity=9000 };
        // Low consumption leaves at most a fraction of the tanker capacity free.
        s=s with {Rules=s.Rules with {RoadBudget=230,RegularCargo=2000}};
        var w=new Campaign(s,s.Select("port-stay"));
        var d=Through(w,60);
        Assert.Equal(9000,d.At("S").Fuel);
        var pending=Assert.Single(d.Transit,b=>b.Imported);
        Assert.Equal(1500,pending.Amount);
        Assert.Equal(500,Assert.Single(d.Entries,e=>e.Reason=="合同卸货").Change);
        var next=w.Step();
        var remaining=Assert.Single(next.Transit,b=>b.Imported);
        Assert.Equal(pending.Id,remaining.Id);
        Assert.Equal(453,remaining.Amount);
        Assert.DoesNotContain(w.Step().Transit,b=>b.Imported);
    }


    [Theory]
    [InlineData(false,20,true,106)]
    [InlineData(true,40,false,140)]
    public void PowerPriorityChangesRailAndManufacturing(bool factory,int goods,bool rail,int demand)
    {
        var w=New("rail-stay");
        Through(w,60);
        var d=w.Step(new(160,factory));
        Assert.Equal((goods,rail,demand),(d.GoodsOutput,d.Electric,d.FuelDemand));
    }

    [Fact]
    public void ClosedDirectTrackBlocksLockedOrderAndReroutesGrain()
    {
        var w=New();
        Through(w,60);
        var d=w.Step(new(Closed:["SA"]));
        Assert.Equal(2000,d.At("S").Held);
        Assert.Contains(d.Transit,b=>b.Departed==61 && b.To=="F" && b.Destination=="S");
        Assert.Equal(0,d.DomesticTransit(Cargo.Fuel));
    }

    [Fact]
    public void TransferRequiresAnotherMorning()
    {
        var s=Load();
        var w=new Campaign(s,s.Plans[0] with {ViaFactory=true,Reserve=200});
        var d=Through(w,62);
        Assert.Equal(200,d.At("F").Held);
        Assert.Equal(0,d.At("A").Fuel);
        Assert.Contains(w.Step().Transit,b=>b.From=="F"&&b.To=="A"&&b.Amount==200&&b.Due==64);
        Assert.Equal(200,w.Step().At("A").Fuel);
        Assert.Equal(200,w.Step().Planted);
    }

    [Fact]
    public void CrisisAndTrustControlFeesAndSmallDeal()
    {
        var s=Load();
        Plan Change(Plan p)=>p with {Interview=false,Visit=Visit.Demonstration};
        var w=new Campaign(s,Change(s.Plans[0]));
        var d=Through(w,32);
        Assert.Equal((50,55),(d.Trust,d.Crisis));
        Assert.Contains(d.Entries,e=>e.Change==-3000);
        var other=new Campaign(s,Change(s.Select("small")));
        Through(other,32);
        Assert.Null(other.ActiveContract);
    }

    [Fact]
    public void ReplayIsIndependentOfPresentationAndMutationOfEarlierReports()
    {
        var a=New();
        var b=New();
        while(!a.Complete)
        {
            var left=a.Step();
            var right=b.Step();
            Assert.Equal(JsonSerializer.Serialize(left),JsonSerializer.Serialize(right));
            right.Stocks[0]=right.Stocks[0] with {Fuel=0};
        }
    }

    [Fact]
    public void InvalidContentAndInputsRejectedBeforeAdvancing()
    {
        var w=New();
        Assert.Throws<ArgumentException>(()=>w.Step(new(-1)));
        Assert.Equal(0,w.Day);
        var s=Load();
        Assert.Throws<InvalidDataException>(()=>new Campaign(s,s.Select("small") with {Escort=true}));
        Assert.Throws<InvalidDataException>(()=>new Campaign(s,s.Plans[0] with {Id="../x"}));
        s.Routes[0]=s.Routes[0] with {Days=0};
        Assert.Throws<InvalidDataException>(s.Validate);
    }
}
