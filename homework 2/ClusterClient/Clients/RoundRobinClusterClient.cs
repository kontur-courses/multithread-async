using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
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
            
            for (var i = 0; i < ReplicaAddresses.Length; i++)
            {
                var timeRemain = timeout - timer.Elapsed;
                if (timeRemain <= TimeSpan.Zero)
                    break;
                
                var replicaTimeout = timeRemain / (ReplicaAddresses.Length - i);
                var uri = $"{ReplicaAddresses[i]}?query={query}";
                var request = CreateRequest(uri);
                var completedTask = ProcessRequestAsync(request);

                await Task.WhenAny(completedTask, Task.Delay(replicaTimeout));
                
                if (!completedTask.IsCompleted)
                    continue;

                try
                {
                    return await completedTask;
                }
                catch 
                {
                    Log.Warn("Failed to process replica.");
                }
            }
            throw new TimeoutException("Not a single replica was successfully answered within the allotted time.");
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}
