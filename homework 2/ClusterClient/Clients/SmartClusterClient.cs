using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class SmartClusterClient(string[] replicaAddresses) : ClusterClientBase(replicaAddresses)
    {
        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var tasks = new List<Task<string>>();
            var taskTimeout = Task.Delay(timeout);

            foreach (var address in ReplicaAddresses)
            {
                var request = CreateRequest($"{address}?query={query}");
                var task = ProcessRequestAsync(request);
                tasks.Add(task);
                var completed = await Task.WhenAny(task, Task.Delay(timeout / ReplicaAddresses.Length), taskTimeout);

                if (completed == taskTimeout)
                    throw new TimeoutException();

                if (completed == task && task.IsCompletedSuccessfully)
                    return task.Result;
            }

            while (tasks.Count != 0)
            {
                var completed = await Task.WhenAny(tasks.Append(taskTimeout));
                if (completed == taskTimeout)
                    throw new TimeoutException();

                var finishedTask = (Task<string>)completed;
                tasks.Remove(finishedTask);
                if (finishedTask.IsCompletedSuccessfully)
                    return finishedTask.Result;
            }

            throw new TimeoutException();
        }
        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}
