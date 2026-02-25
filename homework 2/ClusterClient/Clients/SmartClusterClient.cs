using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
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
            var sortedReplicas = ReplicaAddresses
                .OrderBy(addr => ReplicaTimes.TryGetValue(addr, out var time) ? time : 0)
                .ToArray();
            
            var tasks = new List<Task<string>>();
            var timer = Stopwatch.StartNew();

            for (var i = 0; i < sortedReplicas.Length; i++)
            {
                var timeRemain = timeout - timer.Elapsed;
                if (timeRemain <= TimeSpan.Zero)
                    break;
                
                var currentReplica = sortedReplicas[i];
                var replicaTimeout = timeRemain / (sortedReplicas.Length - i);
                var uri = $"{sortedReplicas[i]}?query={query}";
                var request = CreateRequest(uri);
                tasks.Add(ProcessAndMeasureAsync(currentReplica, request));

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
        
        private async Task<string> ProcessAndMeasureAsync(string replicaAddress, WebRequest request)
        {
            var timer = Stopwatch.StartNew();
            try
            {
                var result = await base.ProcessRequestAsync(request); 
                timer.Stop();
        
                ReplicaTimes.AddOrUpdate(
                    replicaAddress, 
                    timer.ElapsedMilliseconds,
                    (key, oldTime) => oldTime == double.MaxValue ? timer.ElapsedMilliseconds : (oldTime * 0.8 + timer.ElapsedMilliseconds * 0.2)
                );
        
                return result;
            }
            catch
            {
                ReplicaTimes[replicaAddress] = double.MaxValue;
                throw;
            }
        }
        
        private readonly ConcurrentDictionary<string, double> ReplicaTimes = new ConcurrentDictionary<string, double>();
        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}
