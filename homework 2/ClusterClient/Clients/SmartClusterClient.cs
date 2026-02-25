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
            var tasks = new List<Task<string>>();
            var timer = Stopwatch.StartNew();

            for (var i = 0; i < ReplicaAddresses.Length; i++)
            {
                var timeRemain = timeout - timer.Elapsed;
                if (timeRemain <= TimeSpan.Zero)
                    break;

                var replicaTimeout = timeRemain / (ReplicaAddresses.Length - i);
                var uri = $"{ReplicaAddresses[i]}?query={query}";
                var request = CreateRequest(uri);
                tasks.Add(ProcessRequestAsync(request));

                var timeoutTask = Task.Delay(replicaTimeout);

                while (tasks.Count > 0)
                {
                    var tasksToWait = new List<Task>(tasks);
                    tasksToWait.Add(timeoutTask);
                    
                    var winner = await Task.WhenAny(tasksToWait);
                    if (winner == timeoutTask) break;

                    var completedTask = (Task<string>)winner;
                    tasks.Remove(completedTask);
                    try
                    {
                        return await completedTask;
                    }
                    catch
                    {
                        Log.Warn("Failed to process replica.");
                        if (tasks.Count == 0) break;
                    }
                }
            }
            throw new TimeoutException("Not a single replica was successfully answered within the allotted time.");
        }

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}
