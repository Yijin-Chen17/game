namespace Tide.Sim;

/// <summary>GDD 07 S01–S07. Emit daily totals for checks/city_receipts.py, independently
/// reconcile them with every household's cash, delivery and queue history.</summary>
public static class CityReceiptAudit
{
    public static int Write(TextWriter output)
    {
        int count = 0;
        output.WriteLine("mask,capacity,railDay,budget,day,received,available,price,reference,sold,blocked,gap,lack,miss0,miss1,miss2,aid,cash,paid,trainees,farm,grain,loss,fuel,discount,longest");
        foreach (int mask in Enumerable.Range(0, 64))
        foreach (int capacity in new[] { 75, 86, 100 })
        foreach (int railDay in new[] { 15, 22, 29 })
        foreach (int budget in new[] { 12000, 30000 })
        {
            bool On(int bit) => (mask & (1 << bit)) != 0;
            var plan = new CityPolicy(On(0), On(1), On(2), On(3), On(4), On(5), budget, capacity, railDay);
            var trace = IndustrySocietyEngine.TraceCity(plan);
            var run = trace.LongestRun();
            if (run != null && (run.First.PreviousMisses != 0 || run.First.Household != run.Last.Household ||
                Enumerable.Range(run.First.Day, run.Days).Any(day =>
                    trace.For(day, run.First.Household).Outcome == PurchaseOutcome.Purchased)))
                throw new InvalidDataException($"最长未购区间不连续 {plan}");
            var prefix = IndustrySocietyEngine.TraceCity(plan, 21);
            if (!prefix.Receipts.AsSpan().SequenceEqual(trace.Receipts.AsSpan(0, 2100)))
                throw new InvalidDataException($"前 21 日明细不一致 {plan}");
            var balances = Enumerable.Range(1, 100).Select(n => n <= 30 ? 36 : n <= 80 ? 40 : 30).ToArray();
            int[] missed = new int[100], seen = new int[100];
            int publicCash = budget - CityPolicyComparison.SetupCost(plan);
            foreach (var row in trace.History)
            {
                _ = CityPriceLedger.Read(plan, trace, row.Day);
                var ledger = CityAidLedger.Read(trace, row.Day);
                int n = 0;
                int units = row.Available, sales = 0, aid = 0, training = 0, paid = 0;
                foreach (var r in trace.Receipts.AsSpan((row.Day - 1) * 100, 100))
                {
                    int id = r.Household - 1;
                    if (seen[id] == row.Day || r.BudgetBefore != publicCash || r.AvailableGoods != units ||
                        r.AvailableFunds != balances[id] + r.Income || r.PreviousMisses != missed[id] ||
                        r.Remaining < 0 || (r.InTraining && r.Income > 0))
                        throw new InvalidDataException($"第 {row.Day} 日账不符 {plan} {r}");
                    seen[id] = row.Day;
                    balances[id] = r.Remaining;
                    if (r.InTraining) training++;
                    if (r.Income > 0 && id < 80) paid++;
                    if (r.Outcome == PurchaseOutcome.Purchased)
                    {
                        if (r.Paid + r.Aid != row.AskPrice) throw new InvalidDataException("成交金额不符");
                        units--;
                        sales++;
                        if (r.Aid > 0 && (n >= ledger.Entries.Length || ledger.Entries[n++] != r))
                            throw new InvalidDataException($"补差流水与成交顺序不符 {plan} {r}");
                        aid += r.Aid;
                        publicCash -= r.Aid;
                        missed[id] = 0;
                    }
                    else missed[id]++;
                }
                if (row.LongestUnserved != missed.Max() || sales != row.Sold || sales + row.Blocked + row.Gap + row.Lack != 100 ||
                    n != ledger.Entries.Length || ledger.Total != row.DayAid ||
                    publicCash != row.Cash || aid != row.DayAid || units != row.StoreStock ||
                    training != row.Trainees || paid != row.PaidJobs)
                    throw new InvalidDataException($"汇总与逐笔不一致 {plan} 第 {row.Day} 日");
                output.WriteLine(string.Join(",", new[] { mask, capacity, railDay, budget, row.Day, row.Received,
                    row.Available, row.AskPrice, row.ReferencePrice, row.Sold, row.Blocked, row.Gap, row.Lack,
                    row.MissedByGroup[0], row.MissedByGroup[1], row.MissedByGroup[2], row.DayAid, row.Cash,
                    row.PaidJobs, row.Trainees, row.FarmStock, row.StoreStock, row.PowerLoss, row.FuelUsed,
                    row.Discount, row.LongestUnserved }));
            }
            count++;
        }
        return count;
    }
}
