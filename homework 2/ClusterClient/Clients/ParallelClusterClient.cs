using System;
using System.Collections.Generic;
using System.Linq;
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
            var requests = ReplicaAddresses
                .Select(uri => CreateRequest(uri + "?query=" + query))
                .Select(ProcessRequestAsync)
                .ToList();

            var delay = Task.Delay(timeout);

            while (requests.Count > 0)
            {
                var completedTask = await Task.WhenAny(requests.Concat([delay]));

                if (completedTask == delay)
                    throw new TimeoutException();

                requests.Remove((Task<string>)completedTask);

                if (completedTask.IsCompletedSuccessfully)
                    return await (Task<string>)completedTask;
            }

            return null;
        }

        protected override ILog Log => LogManager.GetLogger(typeof(ParallelClusterClient));
    }
}