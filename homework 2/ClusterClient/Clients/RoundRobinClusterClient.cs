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
            var sortedReplicas = ReplicaAddresses.OrderBy(a => _replicaTimings.GetValueOrDefault(a, long.MaxValue));
            var remainingReplicas = ReplicaAddresses.Length;

            foreach (var replicaAddress in sortedReplicas)
            {
                var timeoutPerReplica = (timeout - stopwatch.Elapsed) / remainingReplicas--;

                var request = CreateRequest(replicaAddress + "?query=" + query);
                var requestTask = ProcessRequestAsync(request);
                var delay = Task.Delay(timeoutPerReplica);

                var completedTask = await Task.WhenAny(requestTask, delay);
                _replicaTimings[replicaAddress] = stopwatch.ElapsedMilliseconds;

                if (completedTask == delay)
                    continue;

                if (!completedTask.IsCompletedSuccessfully)
                    continue;

                return await requestTask;
            }

            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}