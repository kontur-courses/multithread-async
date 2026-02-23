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
            var replicaTimeout = timeout/ReplicaAddresses.Length;
            foreach (var replica in ReplicaAddresses )
            {
                var webRequest = CreateRequest(replica + "?query=" + query);
                Log.InfoFormat($"Processing {webRequest.RequestUri}");
                var resultTask = ProcessRequestAsync(webRequest);
                
                await Task.WhenAny(resultTask, Task.Delay(replicaTimeout));
                if (resultTask.IsFaulted || !resultTask.IsCompleted)
                {
                    continue;
                }
                return await resultTask;
            }
            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}
