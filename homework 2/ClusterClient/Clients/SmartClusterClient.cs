using System;
using System.Collections.Generic;
using System.Diagnostics;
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
            var timer = Stopwatch.StartNew();
            var replicasLeft = ReplicaAddresses.Length;
            var pendingTasks = new List<Task<string>>();

            foreach (var replicaAddress in ReplicaAddresses)
            {
                var timeLeft = timeout - timer.Elapsed;
                if (timeLeft <= TimeSpan.Zero)
                    throw new TimeoutException();
                
                var request = CreateRequest($"{replicaAddress}?query={Uri.EscapeDataString(query)}");
                pendingTasks.Add(ProcessRequestAsync(request));
    
                var timeoutTask = Task.Delay(TimeSpan.FromTicks(timeLeft.Ticks / replicasLeft));
                replicasLeft--;
                var completedTask = await Task.WhenAny(pendingTasks.Append(timeoutTask).ToArray());
                
                if (completedTask == timeoutTask)
                    continue;
                
                var finishedTask = (Task<string>)completedTask;
                pendingTasks.Remove(finishedTask);

                if (finishedTask.Status == TaskStatus.RanToCompletion)
                {
                    return finishedTask.Result;
                }
            }

            while (pendingTasks.Count != 0)
            {
                var timeLeft = timeout - timer.Elapsed;
                if (timeLeft <= TimeSpan.Zero)
                    throw new TimeoutException();

                var checkTask = Task.Delay(10);
                var doneTask = await Task.WhenAny(pendingTasks.Append(checkTask).ToArray());
                
                if (doneTask == checkTask)
                    continue;
                
                var finishedTask = (Task<string>)doneTask;
                pendingTasks.Remove(finishedTask);

                if (finishedTask.Status == TaskStatus.RanToCompletion)
                {
                    return finishedTask.Result;
                }
            }
            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}
