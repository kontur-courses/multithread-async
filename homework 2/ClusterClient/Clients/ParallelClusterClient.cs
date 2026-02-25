using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class ParallelClusterClient(string[] replicaAddresses) : ClusterClientBase(replicaAddresses)
    {
        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var stopwatch = Stopwatch.StartNew();
            var tasks = ReplicaAddresses
                .Select(addr =>
                {
                    var request = CreateRequest(addr + "?query=" + query);
                    return ProcessRequestAsync(request);
                })
                .ToList();

            Exception lastError = null;
            while (tasks.Count > 0)
            {
                var remaining = timeout - stopwatch.Elapsed;
                var timeoutTask = Task.Delay(remaining);
                var completed = await Task.WhenAny(tasks.Append(timeoutTask));
                if (completed == timeoutTask)
                    throw new TimeoutException();
                
                var finished = (Task<string>)completed;
                if (finished.Status == TaskStatus.RanToCompletion)
                    return finished.Result;

                try { await finished; }
                catch (Exception ex) { lastError = ex; }
                tasks.Remove(finished);
            }
            throw lastError ?? new Exception("Ни одна реплика не ответила");
        }

        protected override ILog Log => LogManager.GetLogger(typeof(ParallelClusterClient));
    }
}