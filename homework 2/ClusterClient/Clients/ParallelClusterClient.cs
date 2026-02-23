using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class ParallelClusterClient : ClusterClientBase
    {
        public ParallelClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
        }

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var tasks = ReplicaAddresses
                .Select(addr => CreateRequest(addr + "?query=" + query))
                .Select(req => ProcessRequestAsync(req))
                .ToList();

            var overallTimeoutTask = Task.Delay(timeout);

            while (tasks.Count > 0)
            {
                var completedTask = await Task.WhenAny(tasks.Concat(new[] { overallTimeoutTask }));

                if (completedTask == overallTimeoutTask)
                    throw new TimeoutException("No replica responded within timeout");

                tasks.Remove((Task<string>)completedTask);

                if (completedTask.IsCompletedSuccessfully)
                    return await (Task<string>)completedTask;

                Log.ErrorFormat("Replica failed: {0}", completedTask.Exception?.InnerException?.Message);
            }

            throw new Exception("All replicas failed");
        }

        protected override ILog Log => LogManager.GetLogger(typeof(ParallelClusterClient));
    }
}
