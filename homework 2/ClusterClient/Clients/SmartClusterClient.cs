using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class SmartClusterClient(string[] replicaAddresses) : ClusterClientBase(replicaAddresses)
    {
        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var stopwatch = Stopwatch.StartNew();
            var runningTasks = new List<(string Addr, Task<string> Task, Stopwatch Timer)>();
            Exception lastError = null;
            var replicas = GetReplicasOrderedBySpeed();

            for (var i = 0; i < replicas.Length; i++)
            {
                var remaining = timeout - stopwatch.Elapsed;
                var remainingReplicas = replicas.Length - i;
                var slice = TimeSpan
                    .FromMilliseconds(Math.Max(1, remaining.TotalMilliseconds / remainingReplicas));
                var addr = replicas[i];
                var request = CreateRequest(addr + "?query=" + query);

                var tmr = Stopwatch.StartNew();
                var task = ProcessRequestAsync(request);
                runningTasks.Add((addr, task, tmr));
                var sliceEnd = stopwatch.Elapsed + slice;

                while (true)
                {
                    for (var k = runningTasks.Count - 1; k >= 0; k--)
                    {
                        var runningTask = runningTasks[k];
                        if (!runningTask.Task.IsCompleted) continue;

                        runningTasks.RemoveAt(k);
                        runningTask.Timer.Stop();
                        try
                        {
                            var result = await runningTask.Task;
                            RecordReplicaTime(runningTask.Addr, runningTask.Timer.ElapsedMilliseconds);
                            return result;
                        }
                        catch (Exception ex)
                        {
                            lastError = ex;
                            RecordReplicaPenalty(runningTask.Addr, Math.Max(1, runningTask.Timer.ElapsedMilliseconds * 2));
                        }
                    }
                    
                    var now = stopwatch.Elapsed;
                    var leftTotal = timeout - now;
                    var leftSlice = sliceEnd - now;
                    if (leftSlice <= TimeSpan.Zero)
                        break; 

                    if (runningTasks.Count == 0)
                        break;

                    var delay = Task.Delay(leftSlice < leftTotal ? leftSlice : leftTotal);
                    var any = await Task.WhenAny(runningTasks.Select(x => x.Task).Append(delay));
                    if (any == delay)
                        break;
                }
            }
            throw lastError ?? new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}