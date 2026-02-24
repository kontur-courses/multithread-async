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
            ReplicaAddresses = replicaAddresses;
        }

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var replicaTimeout = timeout / ReplicaAddresses.Length;

            foreach (var address in ReplicaAddresses)
            {
                var task = CallRequest(address, query);
                var timeoutTask = Task.Delay(replicaTimeout);
                var completedTask = await Task.WhenAny(task, timeoutTask);
                if (completedTask == timeoutTask)
                    continue;
                try
                {
                    return await task;
                }
                catch
                {
                    
                }
            }
            throw new TimeoutException();
        }
        
        private Task<string> CallRequest(string address, string query)
        {
            var uri = new UriBuilder(address)
            {
                Query = $"query={query}"
            }.Uri.AbsoluteUri;
            
            return ProcessRequestAsync(CreateRequest(uri));
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}
