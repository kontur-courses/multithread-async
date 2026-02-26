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
            var tasks = ReplicaAddresses
                .Select(addr => CreateRequest($"{addr}?query={query}"))
                .Select(ProcessRequestAsync)
                .ToList();
            
            var timeoutTask = Task.Delay(timeout);
            
            var tasksToWait = new List<Task>(tasks);
            tasksToWait.Add(timeoutTask);
            
            while (tasksToWait.Count > 1)
            {
                var winner = await Task.WhenAny(tasksToWait);
                if (winner == timeoutTask) break;
                
                var completedTask = (Task<string>)winner;
                tasksToWait.Remove(completedTask);
                try
                {
                    return await completedTask;
                }
                catch 
                {
                    Log.Warn("Failed to process replica.");
                }
            }
            throw new TimeoutException("Not a single replica was successfully answered within the allotted time.");
        }

        protected override ILog Log => LogManager.GetLogger(typeof(ParallelClusterClient));
    }
}
