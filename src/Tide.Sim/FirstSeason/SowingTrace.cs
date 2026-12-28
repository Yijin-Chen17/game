namespace Tide.Sim;

/// <summary>Observed dispatch-day traffic and all fuel unloaded at the farm from that day.
/// Includes manual deliveries. Neither a timetable nor end-of-season inventory proves arrival.</summary>
public sealed record SowingTrace(int Reserved, int TrackCapacity = 0, int TrackUsed = 0, int OpposingGrain = 0,
    int PortSent = 0, int ReadyBySowing = 0, int Late = 0, int? LastArrival = null, int? LastBatch = null,
    int FarmHeldAtSowing = 0)
{
    internal bool Valid(int day, Rules rules) =>
        FarmHeldAtSowing >= 0 && (FarmHeldAtSowing == 0 || day >= rules.SowDay) &&
        day >= rules.ReserveDay && Reserved >= 0 && TrackCapacity >= TrackUsed && TrackUsed >= OpposingGrain &&
        OpposingGrain >= 0 && PortSent >= 0 && ReadyBySowing >= 0 && Late >= 0 &&
        (ReadyBySowing == 0 && Late == 0
            ? LastArrival == null && LastBatch == null
            : LastBatch > 0 && LastArrival >= rules.ReserveDay && LastArrival <= day &&
              (LastArrival >= rules.SowDay) == (Late > 0));

    internal SowingTrace Receive(Shipment batch, int unloaded, int day, int sowDay) => this with
    {
        ReadyBySowing = ReadyBySowing + (day < sowDay ? unloaded : 0),
        Late = Late + (day >= sowDay ? unloaded : 0),
        LastArrival = day, LastBatch = batch.Id
    };

    public string FarmHoldSummary() => FarmHeldAtSowing > 0 ? $"农区另有预留 {FarmHeldAtSowing:N0} 份，播种后释放。" : "";

    public string TrackSummary() => TrackCapacity == 0 ? "主干停运" :
        $"主干 {TrackUsed:N0}/{TrackCapacity:N0}，其中反向粮 {OpposingGrain:N0}";

    public string ArrivalSummary() => LastArrival is int d
        ? $"末批 #{LastBatch} 于 D{d} 晚卸货，D{d + 1} 晨可用"
        : "未见农区卸油记录";
}
