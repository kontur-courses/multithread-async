using System;
using System.Diagnostics;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class RoundRobinClusterClient : ClusterClientBase
    {
        public RoundRobinClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
        }

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var stopwatch = Stopwatch.StartNew();
            var remainingReplicas = ReplicaAddresses.Length;

            foreach (var replicaAddress in ReplicaAddresses)
            {
                var timeoutPerReplica = (timeout - stopwatch.Elapsed) / remainingReplicas--;

                var request = CreateRequest(replicaAddress + "?query=" + query);
                var requestTask = ProcessRequestAsync(request);
                var delay = Task.Delay(timeoutPerReplica);

                var completedTask = await Task.WhenAny(requestTask, delay);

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