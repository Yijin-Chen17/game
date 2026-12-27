using System.Text.Json;

namespace Tide.Sim;

public sealed record TheaterZone(
    string Id,
    string Name,
    string Hub,
    string Owner,
    bool Sea,
    double X,
    double Y,
    int GridSupply,
    int GridDemand,
    int PortCapacity,
    int Grain,
    int Fuel,
    int Goods);

public sealed record TheaterCorridor(
    string Id,
    string From,
    string To,
    string Name,
    int Days,
    int Capacity,
    bool Sea,
    bool Electrified,
    int GridLink)
{
    public bool Connects(string a, string b) => (From == a && To == b) || (From == b && To == a);
    public string Other(string id) => From == id ? To : From;
}

public sealed record TheaterTopology(
    string Id,
    string Name,
    string Version,
    TheaterZone[] Zones,
    TheaterCorridor[] Corridors)
{
    public const string FileName = "east_asia_1936.json";

    public TheaterZone Zone(string id) => Zones.Single(z => z.Id == id);
    public TheaterCorridor Corridor(string id) => Corridors.Single(c => c.Id == id);

    public static TheaterTopology Load(string json)
    {
        var map = JsonSerializer.Deserialize<TheaterTopology>(json, Scenario.JsonOptions)
            ?? throw new InvalidDataException("东亚战区拓扑为空");
        map.Validate();
        return map;
    }

    public void Validate()
    {
        if (Zones.Length != 15) throw new InvalidDataException($"战区节点数须为 15（12 陆区 + 3 海区），当前 {Zones.Length}");
        if (Zones.Count(z => !z.Sea) != 12 || Zones.Count(z => z.Sea) != 3)
            throw new InvalidDataException("战区结构必须为 12 陆区与 3 海区");
        var ids = Zones.Select(z => z.Id).ToHashSet(StringComparer.Ordinal);
        if (ids.Count != Zones.Length) throw new InvalidDataException("战区节点 ID 重复");
        if (Corridors.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != Corridors.Length)
            throw new InvalidDataException("廊道 ID 重复");
        foreach (var c in Corridors)
        {
            if (!ids.Contains(c.From) || !ids.Contains(c.To) || c.From == c.To)
                throw new InvalidDataException($"廊道端点无效 {c.Id}");
            if (c.Days is < 1 or > 30 || c.Capacity is < 1 or > 100000)
                throw new InvalidDataException($"廊道参数越界 {c.Id}");
        }
    }
}

public sealed record PathHop(
    string CorridorId,
    string CorridorName,
    string FromId,
    string ToId,
    int Days,
    int Capacity,
    bool Sea);

public sealed record RoutePlan(
    string FromId,
    string ToId,
    bool Reachable,
    int TotalDays,
    int BottleneckCapacity,
    int SeaTransshipments,
    string[] NodeIds,
    PathHop[] Hops,
    string Summary);

public sealed record RegionalGridStatus(
    string ZoneId,
    string ZoneName,
    int LocalSupply,
    int LocalDemand,
    int NetTransfer,
    int EffectiveMargin,
    string StatusLabel);

public sealed record PortCongestionStatus(
    string ZoneId,
    string PortName,
    int TotalBerthCapacity,
    int NavalBerthUsed,
    int CargoDemand,
    int UtilizationPercent,
    bool Congested);

public sealed record TheaterDirective(
    string QueryFrom = "IND",
    string QueryTo = "EC",
    string[]? BlockedZones = null,
    string[]? ClosedCorridors = null,
    Dictionary<string, string>? FormationZones = null)
{
    public static Dictionary<string, string> DefaultDeployments() => new(StringComparer.Ordinal)
    {
        ["G1"] = "EC",
        ["G2"] = "NE",
        ["G3"] = "CC",
        ["A1"] = "EC",
        ["A2"] = "SC",
        ["S1"] = "ES",
        ["S2"] = "SS"
    };

    public Dictionary<string, string> EffectiveDeployments
    {
        get
        {
            var map = DefaultDeployments();
            if (FormationZones != null)
                foreach (var (k, v) in FormationZones) map[k] = v;
            return map;
        }
    }
}

public sealed record TheaterSnapshot(
    int Day,
    TheaterTopology Topology,
    TheaterDirective Directive,
    RoutePlan ActiveRoute,
    RoutePlan UnblockedBaselineRoute,
    RegionalGridStatus[] ChinaGrids,
    PortCongestionStatus[] MajorPorts,
    Dictionary<string, string> Deployments,
    int ChinaZonesCount,
    int NeighborZonesCount,
    int SeaZonesCount,
    string StrategicBriefing);

/// <summary>
/// Stage 07 (S7-A) P1 East Asia 12-land + 3-sea strategic map engine:
/// earliest-arrival multi-hop pathfinding under sea blockades and rail closures,
/// regional power grid load-balancing (West-to-East transmission), port berth contention,
/// and 7-formation cross-theater deployment.
/// </summary>
public static class TheaterMapEngine
{
    public static RoutePlan FindEarliestRoute(
        TheaterTopology map,
        string fromId,
        string toId,
        IEnumerable<string>? blockedZones = null,
        IEnumerable<string>? closedCorridors = null,
        bool landOnly = false)
    {
        if (fromId == toId)
            return new(fromId, toId, true, 0, 100000, 0, [fromId], [], $"起点与终点均为 {map.Zone(fromId).Name}。");

        var blocked = new HashSet<string>(blockedZones ?? [], StringComparer.Ordinal);
        var closed = new HashSet<string>(closedCorridors ?? [], StringComparer.Ordinal);
        if (blocked.Contains(fromId) || blocked.Contains(toId))
            return new(fromId, toId, false, 0, 0, 0, [], [],
                $"{map.Zone(fromId).Name} → {map.Zone(toId).Name}：端点位于封锁区内，无法通行。");

        // Adjacency list sorted deterministically by corridor ID.
        var adj = map.Zones.ToDictionary(z => z.Id, _ => new List<TheaterCorridor>(), StringComparer.Ordinal);
        foreach (var c in map.Corridors.OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            if (closed.Contains(c.Id)) continue;
            if (landOnly && c.Sea) continue;
            adj[c.From].Add(c);
            adj[c.To].Add(c);
        }

        // Dijkstra prioritizing: (1) earliest arrival days, (2) highest bottleneck capacity, (3) fewest hops.
        var best = new Dictionary<string, (int Days, int Cap, int Hops, string? PrevNode, TheaterCorridor? Edge)>(StringComparer.Ordinal)
        {
            [fromId] = (0, int.MaxValue, 0, null, null)
        };
        var settled = new HashSet<string>(StringComparer.Ordinal);

        while (true)
        {
            string? u = null;
            (int Days, int Cap, int Hops) uScore = (int.MaxValue, -1, int.MaxValue);
            foreach (var (nodeId, st) in best)
            {
                if (settled.Contains(nodeId)) continue;
                if (u == null || IsBetter(st.Days, st.Cap, st.Hops, nodeId, uScore.Days, uScore.Cap, uScore.Hops, u))
                {
                    u = nodeId;
                    uScore = (st.Days, st.Cap, st.Hops);
                }
            }
            if (u == null) break;
            settled.Add(u);
            if (u == toId) break;

            var cur = best[u];
            foreach (var edge in adj[u])
            {
                string v = edge.Other(u);
                if (settled.Contains(v) || blocked.Contains(v)) continue;
                int nd = cur.Days + edge.Days;
                int ncap = Math.Min(cur.Cap, edge.Capacity);
                int nhops = cur.Hops + 1;
                if (!best.TryGetValue(v, out var old) || IsBetter(nd, ncap, nhops, v, old.Days, old.Cap, old.Hops, v))
                {
                    best[v] = (nd, ncap, nhops, u, edge);
                }
            }
        }

        if (!best.TryGetValue(toId, out var final))
        {
            return new(fromId, toId, false, 0, 0, 0, [], [],
                $"{map.Zone(fromId).Name} → {map.Zone(toId).Name}：受封锁或断路影响，当前无可达路线！");
        }

        var hops = new List<PathHop>();
        var nodes = new List<string> { toId };
        string trace = toId;
        while (best[trace].PrevNode is string prev)
        {
            var e = best[trace].Edge!;
            hops.Add(new PathHop(e.Id, e.Name, prev, trace, e.Days, e.Capacity, e.Sea));
            nodes.Add(prev);
            trace = prev;
        }
        hops.Reverse();
        nodes.Reverse();

        int transshipments = 0;
        for (int i = 1; i < hops.Count; i++)
            if (hops[i].Sea != hops[i - 1].Sea) transshipments++;

        string chain = string.Join(" → ", nodes.Select(id => map.Zone(id).Name));
        string summary = $"耗时 {final.Days} 天 · 瓶颈日载 {final.Cap:N0} 份 · {hops.Count} 段（海陆换装 {transshipments} 次）：{chain}";
        return new(fromId, toId, true, final.Days, final.Cap, transshipments, nodes.ToArray(), hops.ToArray(), summary);
    }

    public static RegionalGridStatus[] EvaluateChinaGrids(TheaterTopology map, IEnumerable<string>? closedCorridors = null)
    {
        var closed = new HashSet<string>(closedCorridors ?? [], StringComparer.Ordinal);
        var chinaZones = map.Zones.Where(z => z.Owner == "CHN").ToArray();
        var margin = chinaZones.ToDictionary(z => z.Id, z => z.GridSupply - z.GridDemand, StringComparer.Ordinal);
        var transfer = chinaZones.ToDictionary(z => z.Id, _ => 0, StringComparer.Ordinal);

        // Multi-hop West-to-East / Surplus-to-Deficit grid diffusion over intact electrified links.
        var links = map.Corridors.Where(c => !c.Sea && c.GridLink > 0 && !closed.Contains(c.Id))
            .OrderBy(c => c.Id, StringComparer.Ordinal).ToArray();
        var linkUsed = links.ToDictionary(c => c.Id, _ => 0, StringComparer.Ordinal);
        for (int pass = 0; pass < 3; pass++)
        {
            foreach (var c in links)
            {
                if (!margin.ContainsKey(c.From) || !margin.ContainsKey(c.To)) continue;
                int rem = c.GridLink - linkUsed[c.Id];
                if (rem <= 0) continue;
                int diff = margin[c.From] - margin[c.To];
                if (Math.Abs(diff) < 8) continue;
                int send = Math.Min(rem, Math.Abs(diff) / 2);
                if (send <= 0) continue;
                if (diff > 0)
                {
                    margin[c.From] -= send; margin[c.To] += send;
                    transfer[c.From] -= send; transfer[c.To] += send;
                }
                else
                {
                    margin[c.To] -= send; margin[c.From] += send;
                    transfer[c.To] -= send; transfer[c.From] += send;
                }
                linkUsed[c.Id] += send;
            }
        }

        return chinaZones.Select(z =>
        {
            int eff = margin[z.Id];
            string lbl = eff >= 20 ? "充裕" : eff >= 8 ? "平衡" : "偏紧";
            return new RegionalGridStatus(z.Id, z.Name, z.GridSupply, z.GridDemand, transfer[z.Id], eff, lbl);
        }).ToArray();
    }

    public static PortCongestionStatus[] EvaluateMajorPorts(
        TheaterTopology map,
        Dictionary<string, string> deployments,
        RoutePlan activeRoute,
        bool escortActive)
    {
        var portIds = new[] { "EC", "SC", "NE", "NC" };
        var results = new List<PortCongestionStatus>();
        foreach (string pid in portIds)
        {
            var z = map.Zone(pid);
            // Naval berthing contention when fleets homeport or operate from this coastal zone.
            int naval = 0;
            if (pid == "EC" && (deployments.GetValueOrDefault("S1") == "ES" || escortActive)) naval += 1200;
            if (pid == "SC" && deployments.GetValueOrDefault("S2") == "SS") naval += 900;
            if (pid == "NE" && deployments.GetValueOrDefault("S1") == "YS") naval += 900;

            bool routeUsesPort = activeRoute.Reachable && activeRoute.NodeIds.Contains(pid) && activeRoute.Hops.Any(h => h.Sea);
            int cargo = pid switch
            {
                "EC" => routeUsesPort ? 3200 : 1800,
                "SC" => routeUsesPort ? 2800 : 1400,
                "NE" => 1200,
                _ => 1100
            };
            int util = z.PortCapacity > 0 ? Math.Min(150, 100 * (naval + cargo) / z.PortCapacity) : 0;
            results.Add(new(pid, z.Hub, z.PortCapacity, naval, cargo, util, util >= 85));
        }
        return results.ToArray();
    }

    public static int EstimateRedeployDays(TheaterTopology map, string formationId, string fromZoneId, string toZoneId,
        IEnumerable<string>? blockedZones = null, IEnumerable<string>? closedCorridors = null)
    {
        bool isAir = formationId.StartsWith('A');
        if (isAir) return fromZoneId == toZoneId ? 0 : 1; // Modern aviation redeploys across China in 1 day.
        bool isGround = formationId.StartsWith('G');
        var plan = FindEarliestRoute(map, fromZoneId, toZoneId, blockedZones, closedCorridors, landOnly: isGround);
        return plan.Reachable ? plan.TotalDays : -1;
    }

    public static TheaterSnapshot EvaluateSession(CampaignSession session, TheaterTopology map, TheaterDirective? overrideDir = null)
    {
        var dir = overrideDir ?? session.TheaterDirective;
        var blocked = dir.BlockedZones ?? [];
        var closed = dir.ClosedCorridors ?? [];
        var deployments = dir.EffectiveDeployments;

        var activeRoute = FindEarliestRoute(map, dir.QueryFrom, dir.QueryTo, blocked, closed);
        var baselineRoute = FindEarliestRoute(map, dir.QueryFrom, dir.QueryTo);
        var grids = EvaluateChinaGrids(map, closed);
        var r = session.Scenario.Rules;
        bool escortActive = session.World.Plan.Escort && session.World.ActiveContract != "small"
            && session.World.Day >= r.SailDay && session.World.Day <= session.World.FleetBusyThrough;
        var ports = EvaluateMajorPorts(map, deployments, activeRoute, escortActive);

        int chn = map.Zones.Count(z => z.Owner == "CHN");
        int nbr = map.Zones.Count(z => !z.Sea && z.Owner != "CHN");
        int sea = map.Zones.Count(z => z.Sea);

        string brief;
        if (!activeRoute.Reachable)
            brief = $"战区警报：{map.Zone(dir.QueryFrom).Name} 至 {map.Zone(dir.QueryTo).Name} 已被完全切断，请立即解除封锁或调派海军打开航道！";
        else if (blocked.Length > 0 || closed.Length > 0)
        {
            int delay = activeRoute.TotalDays - baselineRoute.TotalDays;
            brief = delay > 0
                ? $"绕行生效：受封锁/断路影响，{map.Zone(dir.QueryFrom).Name} → {map.Zone(dir.QueryTo).Name} 自动改道（耗时 {baselineRoute.TotalDays} → {activeRoute.TotalDays} 天，瓶颈 {activeRoute.BottleneckCapacity:N0}/日）。"
                : $"通道畅通：当前封锁未影响 {map.Zone(dir.QueryFrom).Name} → {map.Zone(dir.QueryTo).Name} 最早到达路线（{activeRoute.TotalDays} 天）。";
        }
        else
        {
            var tightPort = ports.FirstOrDefault(p => p.Congested);
            brief = tightPort != null
                ? $"港口提示：{tightPort.PortName}泊位利用率达 {tightPort.UtilizationPercent}%（军港与油轮卸货争用），建议将部分油运改经华南珠三角分流。"
                : $"东亚十五区战区运转正常：全国 7 大区域电网经西电东送均无过载，{map.Zone(dir.QueryFrom).Name} → {map.Zone(dir.QueryTo).Name} 最快 {activeRoute.TotalDays} 天可达。";
        }

        return new TheaterSnapshot(
            session.World.Day, map, dir, activeRoute, baselineRoute,
            grids, ports, deployments, chn, nbr, sea, brief);
    }

    private static bool IsBetter(int d1, int c1, int h1, string id1, int d2, int c2, int h2, string id2)
    {
        if (d1 != d2) return d1 < d2;
        if (c1 != c2) return c1 > c2;
        if (h1 != h2) return h1 < h2;
        return string.CompareOrdinal(id1, id2) < 0;
    }
}
