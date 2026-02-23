using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class ParallelClusterClient : ClusterClientBase
    {
        public ParallelClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
            ReplicaAddresses = replicaAddresses;
        }

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var tasks = ReplicaAddresses
                .Select(address => CallRequest(address, query))
                .ToList();
            
            var timeoutTask = Task.Delay(timeout).ContinueWith<string>(_ => throw new TimeoutException());
            tasks.Add(timeoutTask);
            
            while (tasks.Count > 1)
            {
                var completedTask = await Task.WhenAny(tasks);
                if (completedTask == timeoutTask)
                    await timeoutTask;
                try
                {
                    return await completedTask;
                }
                catch
                {
                    tasks.Remove(completedTask);
                    if (tasks.Count == 1) throw new Exception();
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

        protected override ILog Log => LogManager.GetLogger(typeof(ParallelClusterClient));
    }
}
