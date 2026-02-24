using System;
using System.Collections.Concurrent;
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
        private ConcurrentDictionary<string, TimeSpan> _stats;
        
        public SmartClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
            ReplicaAddresses = replicaAddresses;
            _stats = new ();
            foreach (var addr in replicaAddresses)
            {
                _stats.TryAdd(addr, TimeSpan.MaxValue);
            }
        }

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var runningTasks = new Dictionary<Task<string>, string>();

            var orderedReplicas = ReplicaAddresses
                .OrderBy(addr => _stats.GetValueOrDefault(addr, TimeSpan.MaxValue))
                .ToArray();
            
            for (int i = 0; i < ReplicaAddresses.Length; i++)
            {
                var replicaTimeout = timeout / (ReplicaAddresses.Length - i);
                var address = orderedReplicas[i];
                var task = CallRequest(address, query);
                var timeoutTask = Task.Delay(replicaTimeout).ContinueWith<string>(_ => throw new TimeoutException());
                runningTasks.Add(task, address);
                runningTasks.Add(timeoutTask, "timeout");
                var sw = Stopwatch.StartNew();
                var completedTask = await Task.WhenAny(runningTasks.Keys);
                sw.Stop();
                
                runningTasks.Remove(timeoutTask);
                
                timeout -= sw.Elapsed;
                if (completedTask == timeoutTask)
                {
                    continue;
                }

                try
                {
                    _stats[runningTasks[completedTask]] = sw.Elapsed;
                    return await completedTask;
                }
                catch
                {
                    _stats[runningTasks[completedTask]] = TimeSpan.MaxValue;
                }
                runningTasks.Remove(completedTask);
            }
            throw new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}
