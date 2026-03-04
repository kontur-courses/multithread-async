using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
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
            var sortedReplicas = ReplicaAddresses.OrderBy(a => _replicaTimings.GetValueOrDefault(a, long.MaxValue));
            var remainingReplicas = ReplicaAddresses.Length;
            var pendingRequests = new List<Task<string>>();

            foreach (var replicaAddress in sortedReplicas)
            {
                var timeoutPerReplica = (timeout - stopwatch.Elapsed) / remainingReplicas--;

                pendingRequests.Add(ProcessRequestAsync(CreateRequest(replicaAddress + "?query=" + query)));

                var delay = Task.Delay(timeoutPerReplica);
                var completedTask = await Task.WhenAny(pendingRequests.Append(delay)) as Task<string>;
                _replicaTimings[replicaAddress] = stopwatch.ElapsedMilliseconds;

                if (completedTask == null)
                    continue;

                pendingRequests.Remove(completedTask);

                if (completedTask.IsCompletedSuccessfully)
                    return await completedTask;
            }

            while (pendingRequests.Count > 0)
            {
                var remainingTime = timeout - stopwatch.Elapsed;
                if (remainingTime <= TimeSpan.Zero)
                    break;

                var completedTask =
                    await Task.WhenAny(pendingRequests.Append(Task.Delay(remainingTime))) as Task<string>;

                if (completedTask == null)
                    break;

                pendingRequests.Remove(completedTask);

                if (completedTask.IsCompletedSuccessfully)
                    return await completedTask;
            }

            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}