using System.Collections.Generic;
using System.Linq;

namespace ClusterClient.Clients;

public class ReplicaStatisticsEntry(string address, int maxHistory = 10)
{
    public string Address { get; } = address;
    private readonly Queue<long> lastTimes = new();

    public void RecordResponseTime(long ms)
    {
        lastTimes.Enqueue(ms);
        if (lastTimes.Count > maxHistory)
            lastTimes.Dequeue();
    }

    public double AverageTime => lastTimes.Any() ? lastTimes.Average() : double.MaxValue;
}