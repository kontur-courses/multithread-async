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
    public class RoundRobinClusterClient : ClusterClientBase
    {
        private ConcurrentDictionary<string, TimeSpan> _stats;
        
        public RoundRobinClusterClient(string[] replicaAddresses) : base(replicaAddresses)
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
            var orderedReplicas = ReplicaAddresses
                .OrderBy(addr => _stats.GetValueOrDefault(addr, TimeSpan.MaxValue))
                .ToArray();
            
            for (int i = 0; i < ReplicaAddresses.Length; i++)
            {
                var replicaTimeout = timeout / (ReplicaAddresses.Length - i);
                var address = orderedReplicas[i];
                var task = CallRequest(address, query);
                var timeoutTask = Task.Delay(replicaTimeout);
                var sw = Stopwatch.StartNew();
                var completedTask = await Task.WhenAny(task, timeoutTask);

                sw.Stop();
                _stats[address] = sw.Elapsed;
                timeout -= sw.Elapsed;
                if (completedTask == timeoutTask)
                {
                    continue;
                }

                try
                {
                    return await task;
                }
                catch
                {
                    _stats[address] = TimeSpan.MaxValue;
                }
            }
            throw new TimeoutException();
        }
        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
    }
}
