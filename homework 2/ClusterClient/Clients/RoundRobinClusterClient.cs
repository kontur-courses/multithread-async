using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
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
            var timeoutPerRequest = new TimeSpan();
            var stopwatch = new Stopwatch();
            var remainingReplicas = ReplicaAddresses.Length;

            stopwatch.Start();

            foreach (var replica in SortedReplicas)
            {
                var remainingTime = timeout - stopwatch.Elapsed;
                if (remainingTime <= TimeSpan.Zero)
                    throw new TimeoutException("No replica responded within overall timeout");

                timeoutPerRequest = remainingTime.Divide(remainingReplicas);

                remainingReplicas--;

                var webRequest = CreateRequest(replica + "?query=" + query);
                Log.InfoFormat($"Processing {webRequest.RequestUri}");

                var requestTask = ProcessRequestAsync(webRequest);

                var completedTask = await Task.WhenAny(requestTask, Task.Delay(timeoutPerRequest));

                if (completedTask != requestTask)
                {
                    RecordResponse(replica, 0, false);
                    continue;
                }

                try
                {
                    RecordResponse(replica, stopwatch.ElapsedMilliseconds, true);
                    return requestTask.Result;
                }
                catch (Exception ex) 
                {
                    RecordResponse(replica, 0, false);
                    Log.ErrorFormat($"Replica {replica} failed: {ex.Message}");
                }
            }

            throw new TimeoutException("All replicas failed");
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}
