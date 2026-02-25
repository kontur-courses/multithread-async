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
                .Select(address =>
                {
                    var request = CreateRequest(address + "?query=" + query);
                    return ProcessRequestAsync(request);
                })
                .ToList();
            
            var timeoutTask = Task.Delay(timeout);
            
            while (tasks.Count != 0)
            {
                var completed = await Task.WhenAny(tasks.Append(timeoutTask));

                if (completed == timeoutTask)
                    throw new TimeoutException();

                var finishedTask = (Task<string>)completed;
                tasks.Remove(finishedTask);

                if (finishedTask.IsCompletedSuccessfully)
                    return finishedTask.Result;
            }

            throw new Exception("All replicas failed");
        }

        protected override ILog Log => LogManager.GetLogger(typeof(ParallelClusterClient));
    }
}
