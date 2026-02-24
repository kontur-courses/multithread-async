using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class SmartClusterClient : ClusterClientBase
    {
        public SmartClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
            ReplicaAddresses = replicaAddresses;
        }

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var replicaTimeout = timeout / ReplicaAddresses.Length;
            var runningTasks = new List<Task<string>>();

            foreach (var address in ReplicaAddresses)
            {
                var task = CallRequest(address, query);
                var timeoutTask = Task.Delay(replicaTimeout).ContinueWith<string>(_ => throw new TimeoutException());
                runningTasks.Add(task);
                runningTasks.Add(timeoutTask);
                var completedTask = await Task.WhenAny(runningTasks);

                runningTasks.Remove(timeoutTask);
                if (completedTask == timeoutTask)
                {
                    continue;
                }

                if (completedTask.Status == TaskStatus.RanToCompletion)
                {
                    return completedTask.Result;
                }
                runningTasks.Remove(completedTask);
            }
            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}
