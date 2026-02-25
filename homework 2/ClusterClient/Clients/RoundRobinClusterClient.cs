using System;
using System.Diagnostics;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class RoundRobinClusterClient(string[] replicaAddresses) : ClusterClientBase(replicaAddresses)
    {
        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var stopwatch = Stopwatch.StartNew();
            Exception lastError = null;

            for (var i = 0; i < ReplicaAddresses.Length; i++)
            {
                var remaining = timeout - stopwatch.Elapsed;
                var remainingReplicas = ReplicaAddresses.Length - i;
                var slice = TimeSpan
                    .FromMilliseconds(Math.Max(1, remaining.TotalMilliseconds / remainingReplicas));

                var request = CreateRequest(ReplicaAddresses[i] + "?query=" + query);
                var task = ProcessRequestAsync(request);
                var completed = await Task.WhenAny(task, Task.Delay(slice));
                if (completed != task)
                    continue; 

                if (task.Status == TaskStatus.RanToCompletion)
                    return task.Result;
                
                try { await task; }
                catch (Exception ex) { lastError = ex; }
            }
            throw lastError ?? new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}