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
            var deadline = DateTime.UtcNow + timeout;
            var addressesLeft = ReplicaAddresses.Length;

            foreach (var replica in ReplicaAddresses)
            {
                var remaining = deadline - DateTime.UtcNow;
                var replicaTimeout = remaining / addressesLeft;
                
                var webRequest = CreateRequest(replica + "?query=" + query);
                Log.InfoFormat($"Processing {webRequest.RequestUri}");
                var resultTask = ProcessRequestAsync(webRequest);

                await Task.WhenAny(resultTask, Task.Delay(replicaTimeout));
                if (resultTask.IsCompletedSuccessfully) return await resultTask;
                addressesLeft--;
            }
            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}
