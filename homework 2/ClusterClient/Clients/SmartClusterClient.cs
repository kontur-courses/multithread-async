using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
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
            var stopwatch = Stopwatch.StartNew();
            var tasks = new Dictionary<Task<string>, string>();
            var replicasToCall = ReplicaAddresses.Length;

            var ordered = SortedReplicas.ToList();
            var timeoutPerReplica = timeout.Divide(ordered.Count);
            var replicasLeft = ordered.Count;

            foreach (var replica in ordered)
            {
                if (stopwatch.Elapsed >= timeout)
                    break;

                var webRequest = CreateRequest(replica + "?query=" + query);
                Log.InfoFormat($"Processing {webRequest.RequestUri}");

                var requestTask = ProcessRequestAsync(webRequest);
                tasks[requestTask] = replica;


                var weight = ReplicaAddresses.Length - replicasToCall + 1;
                var targetTimeForNextStart = timeoutPerReplica * weight;

                var waitTime = targetTimeForNextStart - stopwatch.Elapsed;
                var waitTask = Task.Delay(waitTime);

                replicasToCall--;

                if (waitTime > TimeSpan.Zero)
                {
                    var completedTask = await Task.WhenAny(tasks.Keys.Concat(new[] { waitTask }));

                    if(completedTask == waitTask)
                        continue;

                    var addr = tasks[(Task<string>)completedTask];
                    tasks.Remove((Task<string>)completedTask);

                    try
                    {
                        RecordResponse(addr, stopwatch.ElapsedMilliseconds, true);
                        return await (Task<string>)completedTask;
                    }
                    catch (Exception ex)
                    {
                        RecordResponse(addr, 0, false);
                        Log.ErrorFormat($"Replica request failed: {ex.Message}");
                    }
                }
            }

            while (tasks.Count > 0 && stopwatch.Elapsed < timeout) 
            {
                var remainingTime = timeout - stopwatch.Elapsed;
                var waitTask = Task.Delay(remainingTime);

                var completedTask = await Task.WhenAny(tasks.Keys.Concat(new[] { waitTask }));

                if (completedTask == waitTask)
                    break;

                var addr = tasks[(Task<string>)completedTask];
                tasks.Remove((Task<string>)completedTask);


                try
                {
                    RecordResponse(addr, stopwatch.ElapsedMilliseconds, true);
                    return await (Task<string>)completedTask;
                }
                catch (Exception ex)
                {
                    RecordResponse(addr, 0, false);
                    Log.ErrorFormat($"Replica request failed: {ex.Message}");
                }
            }

            throw new TimeoutException("All replicas failed");
        }

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}
