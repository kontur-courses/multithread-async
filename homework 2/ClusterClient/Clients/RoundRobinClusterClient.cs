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
            var timer = Stopwatch.StartNew();
            var replicasLeft = ReplicaAddresses.Length;

            foreach (var replicaAddress in ReplicaAddresses)
            {
                var timeLeft = timeout - timer.Elapsed;
                
                if (timeLeft <= TimeSpan.Zero)
                    throw new TimeoutException();
                
                var request = CreateRequest($"{replicaAddress}?query={Uri.EscapeDataString(query)}");
                var requestTask = ProcessRequestAsync(request);
                var timeoutTask = Task.Delay(TimeSpan.FromTicks(timeLeft.Ticks / replicasLeft));
                replicasLeft--;
                var completedTask = await Task.WhenAny(requestTask, timeoutTask);
                
                if (completedTask == timeoutTask)
                    continue;
                if (requestTask.Status != TaskStatus.RanToCompletion)
                    continue;
             
                return await requestTask;
            }
            
            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}
