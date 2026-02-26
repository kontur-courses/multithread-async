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
            var replicas = OrderReplicas().ToList();
            foreach (var replica in replicas)
            {
                var task = ProcessWithStatsAsync(replica, query);
                
                await Task.WhenAny(task, Task.Delay(timeout / ReplicaAddresses.Length));

                if (task.IsCompletedSuccessfully)
                    return task.Result;
            }

            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}
