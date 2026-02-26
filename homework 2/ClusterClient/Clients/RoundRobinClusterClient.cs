using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class RoundRobinClusterClient: ClusterClientBase
    {
        private readonly Dictionary<string, ReplicaStatisticsEntry> replicaStats;
        
        public RoundRobinClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
            replicaStats = replicaAddresses.ToDictionary(
                addr => addr,
                addr => new ReplicaStatisticsEntry(addr)
            );
        }
        
        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var start = Stopwatch.StartNew();
            
            var orderedReplicas = replicaStats.Values
                .OrderBy(x => x.AverageTime)
                .Select(x => x.Address)
                .ToArray();
            
            for (var i = 0; i < orderedReplicas.Length; i++)
            {
                var remainingTime = timeout - start.Elapsed;

                if (remainingTime <= TimeSpan.Zero)
                    throw new TimeoutException();

                var remainingReplicas = orderedReplicas.Length - i;
                var replicaTimeout = TimeSpan.FromMilliseconds(
                    remainingTime.TotalMilliseconds / remainingReplicas);

                var uri = orderedReplicas[i] + "?query=" + query;
                var webRequest = CreateRequest(uri);

                Log.InfoFormat($"Processing {webRequest.RequestUri}, timeout {replicaTimeout}");

                var requestTask = ProcessRequestAsync(webRequest);
                var delayTask = Task.Delay(replicaTimeout);

                var completed = await Task.WhenAny(requestTask, delayTask);

                if (completed != requestTask) continue;
                if (!requestTask.IsFaulted)
                    return requestTask.Result;
            }

            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}
