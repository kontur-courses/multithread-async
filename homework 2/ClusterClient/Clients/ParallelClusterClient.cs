using System;
using System.Linq;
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
            var requests = ReplicaAddresses
                .Select(uri => ProcessReplicaAsync(uri, query))
                .ToList();

            while (requests.Count > 0)
            {
                var completedRequest = await WaitForReplicaAndLogAsync(requests, timeout, throwIfTimeout: true);

                if (completedRequest is { IsCompletedSuccessfully: true })
                {
                    return await completedRequest;
                }
            }

            Log.Error("All replicas failed");
            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(ParallelClusterClient));
    }
}