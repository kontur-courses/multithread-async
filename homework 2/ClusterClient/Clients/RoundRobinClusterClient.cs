using System;
using System.Collections.Generic;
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
            foreach (var address in ReplicaAddresses)
            {
                var request = CreateRequest($"{address}?query={query}");
                var requestTask = ProcessRequestAsync(request);
                
                await Task.WhenAny(requestTask, Task.Delay(timeout / ReplicaAddresses.Length));

                if (requestTask.IsCompletedSuccessfully)
                    return requestTask.Result;
            }

            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}
