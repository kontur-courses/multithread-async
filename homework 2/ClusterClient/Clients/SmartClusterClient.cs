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
            var allTasks = new List<Task<string>>();
            var timeoutTask = Task.Delay(timeout);

            foreach (var address in ReplicaAddresses)
            {
                var request = CreateRequest($"{address}?query={query}");

                var task = ProcessRequestAsync(request);
                allTasks.Add(task);

                var completed = await Task.WhenAny(task, Task.Delay(timeout / ReplicaAddresses.Length), timeoutTask);

                if (completed == timeoutTask)
                    throw new TimeoutException();

                if (completed == task && task.IsCompletedSuccessfully)
                    return task.Result;
            }

            while (allTasks.Count != 0)
            {
                var completed = await Task.WhenAny(allTasks.Append(timeoutTask));

                if (completed == timeoutTask)
                    throw new TimeoutException();

                var finishedTask = (Task<string>)completed;
                allTasks.Remove(finishedTask);

                if (finishedTask.IsCompletedSuccessfully)
                    return finishedTask.Result;
            }

            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}
