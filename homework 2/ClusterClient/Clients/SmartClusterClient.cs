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
        }

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var replicas = OrderReplicas().ToArray();
            var tasks = new List<Task<string>>();
            var timeoutTask = Task.Delay(timeout);

            foreach (var replica in replicas)
            {
                var task = ProcessWithStatsAsync(replica, query);
                tasks.Add(task);

                await Task.WhenAny(task, Task.Delay(timeout / replicas.Length), timeoutTask);

                if (task.IsCompletedSuccessfully)
                    return task.Result;
            }
            
            var final = await Task.WhenAny(tasks.Append(timeoutTask));

            if (final == timeoutTask)
                throw new TimeoutException();

            return await (Task<string>)final;
        }

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}
