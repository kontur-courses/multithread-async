using System;
using System.Linq;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class ParallelClusterClient(string[] replicaAddresses) : ClusterClientBase(replicaAddresses)
    {
        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var requestTasks = ReplicaAddresses
                .Select(baseUri => ProcessRequestAsync(CreateRequest(baseUri + "?query=" + query)))
                .ToList();

            var timeoutTask = Task.Delay(timeout);

            while (requestTasks.Count > 0)
            {
                var completedTask = await Task.WhenAny(requestTasks.Concat([timeoutTask]).ToArray());

                if (timeoutTask.IsCompleted)
                {
                    Log.Error("Request timed out");
                    throw new TimeoutException("Request timed out");
                }

                requestTasks.Remove((Task<string>)completedTask);

                try
                {
                    var result = await (Task<string>)completedTask;
                    if (string.IsNullOrEmpty(result)) continue;
                    Log.Info("Request completed");
                    return result;
                }
                catch (Exception e)
                {
                    Log.Debug($"Request failed: {e.Message}");
                }
            }

            throw new TimeoutException("All replicas were timed out");
        }

        protected override ILog Log => LogManager.GetLogger(typeof(ParallelClusterClient));
    }
}