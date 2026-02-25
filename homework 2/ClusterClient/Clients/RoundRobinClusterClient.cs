using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class RoundRobinClusterClient : ClusterClientBase
    {
        private readonly Dictionary<string, double> _replicaStatus = new();
        private const double PenaltyTimeInMs = 100;
        
        public RoundRobinClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
            foreach (var address in replicaAddresses)
            {
                _replicaStatus[address] = double.MaxValue;
            }
        }

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var timer = Stopwatch.StartNew();
            var replicasLeft = ReplicaAddresses.Length;

            var sortedReplicas = ReplicaAddresses
                .OrderBy(address => _replicaStatus.GetValueOrDefault(address, double.MaxValue))
                .ToList();

            foreach (var replicaAddress in sortedReplicas)
            {
                var timeLeft = timeout - timer.Elapsed;

                if (timeLeft <= TimeSpan.Zero)
                    throw new TimeoutException();

                var replicaTimeout = TimeSpan.FromTicks(timeLeft.Ticks / replicasLeft);
                replicasLeft--;

                var request = CreateRequest($"{replicaAddress}?query={Uri.EscapeDataString(query)}");
                var requestTask = ProcessRequestAsync(request);
                var timeoutTask = Task.Delay(replicaTimeout);

                var completedTask = await Task.WhenAny(requestTask, timeoutTask);

                if (completedTask == timeoutTask)
                {
                    _replicaStatus[replicaAddress] = replicaTimeout.TotalMilliseconds;
                    continue;
                }

                if (requestTask.Status == TaskStatus.RanToCompletion)
                {
                    _replicaStatus[replicaAddress] = replicaTimeout.TotalMilliseconds;
                    return await requestTask;
                }

                _replicaStatus[replicaAddress] = PenaltyTimeInMs;
            }

            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}