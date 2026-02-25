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
            var replicas = GetReplicasOrderedBySpeed();

            for (var i = 0; i < replicas.Length; i++)
            {
                var remaining = timeout - stopwatch.Elapsed;
                var remainingReplicas = replicas.Length - i;
                var slice = TimeSpan
                    .FromMilliseconds(Math.Max(1, remaining.TotalMilliseconds / remainingReplicas));
                var addr = replicas[i];
                var request = CreateRequest(addr+ "?query=" + query);
                var attemptSw = Stopwatch.StartNew();
                var task = ProcessRequestAsync(request);
                var completed = await Task.WhenAny(task, Task.Delay(slice));
                attemptSw.Stop();
                if (completed != task)
                {
                    RecordReplicaPenalty(addr, (long)slice.TotalMilliseconds);
                    continue;
                }
                
                try
                {
                    var result = await task;
                    RecordReplicaTime(addr, attemptSw.ElapsedMilliseconds);
                    return result;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    RecordReplicaPenalty(addr, Math.Max(1, attemptSw.ElapsedMilliseconds * 2));
                }
            }
            throw lastError ?? new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}