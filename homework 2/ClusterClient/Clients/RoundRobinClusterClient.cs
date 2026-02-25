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
            var orderedReplicas = ReplicaStatistics.OrderBySpeed(ReplicaAddresses);
            
            var deadline = DateTime.UtcNow + timeout;
            var addressesLeft = orderedReplicas.Length;

            foreach (var replica in orderedReplicas)
            {
                var remaining = deadline - DateTime.UtcNow;
                var replicaTimeout = remaining / addressesLeft;
                
                var webRequest = CreateRequest(replica + "?query=" + query);
                Log.InfoFormat($"Processing {webRequest.RequestUri}");
                
                var timer = Stopwatch.StartNew();
                var resultTask = ProcessRequestAsync(webRequest);

                await Task.WhenAny(resultTask, Task.Delay(replicaTimeout));
                timer.Stop();
                
                if (resultTask.IsCompletedSuccessfully)
                {
                    ReplicaStatistics.RecordResponseTime(replica, timer.ElapsedMilliseconds);
                    return await resultTask;
                }
                addressesLeft--;
            }
            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}