using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class SmartClusterClient : ClusterClientBase
    {
        private readonly ConcurrentDictionary<string, long> _replicaTimings = new();

        public SmartClusterClient(string[] replicaAddresses) : base(replicaAddresses)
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
                .OrderBy(a => _replicaTimings.GetValueOrDefault(a, long.MaxValue))
                .ToList();

            Log.Debug($"Replica order: {string.Join(", ", sortedReplicas)}");

            var pendingRequests = new List<Task<string>>();

            foreach (var replicaAddress in sortedReplicas)
            {
                var timeoutPerReplica = (timeout - stopwatch.Elapsed) / replicasLeft--;

                Log.Debug($"Starting request to {replicaAddress}. Timeout per replica: " +
                          $"{timeoutPerReplica.TotalMilliseconds} ms");

                pendingRequests.Add(ProcessReplicaAsync(replicaAddress, query));
                var completedTask = await WaitForReplicaAndLogAsync(pendingRequests, timeoutPerReplica);
                _replicaTimings[replicaAddress] = stopwatch.ElapsedMilliseconds;

                if (completedTask is not { IsCompletedSuccessfully: true })
                {
                    continue;
                }
                
                Log.Info($"Replica responded successfully in {stopwatch.ElapsedMilliseconds} ms");
                return await completedTask;
            }

            Log.Debug("Initial replica attempts finished. Waiting for remaining pending requests");

            while (pendingRequests.Count > 0)
            {
                var remainingTime = timeout - stopwatch.Elapsed;

                if (remainingTime <= TimeSpan.Zero)
                {
                    Log.Debug("Global timeout reached while waiting for pending replicas");
                    break;
                }

                Log.Debug($"Waiting for pending replicas. Remaining: {pendingRequests.Count}");
                var completedTask = await WaitForReplicaAndLogAsync(pendingRequests, remainingTime);
                
                if (completedTask is not { IsCompletedSuccessfully: true })
                {
                    continue;
                }
                
                Log.Info($"Pending replica responded successfully in {stopwatch.ElapsedMilliseconds} ms");
                return await completedTask;
            }

            Log.Error("All replicas failed or timed out");
            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}