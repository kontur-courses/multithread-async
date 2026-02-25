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

            var runningTasks = new List<Task<string>>();
            Exception lastError = null;

            for (var i = 0; i < ReplicaAddresses.Length; i++)
            {
                var remaining = timeout - stopwatch.Elapsed;
                var remainingReplicas = ReplicaAddresses.Length - i;
                var slice = TimeSpan
                    .FromMilliseconds(Math.Max(1, remaining.TotalMilliseconds / remainingReplicas));
                var request = CreateRequest(ReplicaAddresses[i] + "?query=" + query);

                var requestTask = ProcessRequestAsync(request);
                runningTasks.Add(requestTask);
                var sliceEnd = stopwatch.Elapsed + slice;

                while (true)
                {
                    for (var k = runningTasks.Count - 1; k >= 0; k--)
                    {
                        var runningTask = runningTasks[k];
                        if (!runningTask.IsCompleted) continue;
                        if (runningTask.Status == TaskStatus.RanToCompletion)
                            return runningTask.Result;

                        try { await runningTask; }
                        catch (Exception ex) { lastError = ex; }
                        runningTasks.RemoveAt(k);
                    }

                    var now = stopwatch.Elapsed;
                    var leftTotal = timeout - now;

                    var leftSlice = sliceEnd - now;
                    if (leftSlice <= TimeSpan.Zero)
                        break; 

                    if (runningTasks.Count == 0)
                        break;

                    var delay = Task.Delay(leftSlice < leftTotal ? leftSlice : leftTotal);
                    var any = await Task.WhenAny(runningTasks.Append(delay));
                    if (any == delay)
                        break;
                }
            }
            throw lastError ?? new TimeoutException();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}