using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class RoundRobinClusterClient : ClusterClientBase
    {
        private readonly ConcurrentDictionary<string, long> _replicaTimings = new();
        
        public RoundRobinClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
            foreach (var replicaAddress in replicaAddresses)
            {
                _replicaTimings.TryAdd(replicaAddress, 0);
            }
        }

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var stopwatch = Stopwatch.StartNew();
            var replicasLeft = ReplicaAddresses.Length;
    
            var sortedReplicas = ReplicaAddresses
                .OrderBy(a => _replicaTimings.GetValueOrDefault(a, long.MaxValue));

            foreach (var replicaUri in sortedReplicas)
            {
                var timeoutPerReplica = (timeout - stopwatch.Elapsed) / replicasLeft--;

                Log.Debug($"Sending request to replica {replicaUri}. Timeout per replica: " +
                          $"{timeoutPerReplica.TotalMilliseconds} ms");

                var requestTask = ProcessReplicaAsync(replicaUri, query);
                var delay = Task.Delay(timeoutPerReplica);

                var completedTask = await Task.WhenAny(requestTask, delay);
                _replicaTimings[replicaUri] = stopwatch.ElapsedMilliseconds;

                var result = await HandleWhenAnyResultAsync(requestTask, completedTask, replicaUri);
                if (result != null)
                {
                    return result;
                }
            }
    
            Log.Debug("All replicas failed or timed out");
            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}
