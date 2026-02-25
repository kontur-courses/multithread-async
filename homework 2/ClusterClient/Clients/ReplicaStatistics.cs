using System.Collections.Concurrent;
using System.Linq;

namespace ClusterClient.Clients
{
    public static class ReplicaStatistics
    {
        private static readonly ConcurrentDictionary<string, ConcurrentBag<long>> _responseTimes = new();
        private const int MaxStoredTimes = 100;

        public static void RecordResponseTime(string replicaAddress, long elapsedMilliseconds)
        {
            var bag = _responseTimes.GetOrAdd(replicaAddress, _ => new ConcurrentBag<long>());
            bag.Add(elapsedMilliseconds);
            
            var newBag = new ConcurrentBag<long>(bag.TakeLast(MaxStoredTimes));
            _responseTimes.TryUpdate(replicaAddress, newBag, bag);
        }

        private static double GetAverageResponseTime(string replicaAddress)
        {
            if (!_responseTimes.TryGetValue(replicaAddress, out var times) || times.IsEmpty)
            {
                return double.MaxValue;
            }
            return times.Average();
        }

        public static string[] OrderBySpeed(string[] replicaAddresses)
        {
            return replicaAddresses.OrderBy(GetAverageResponseTime).ToArray();
        }
    }
}
