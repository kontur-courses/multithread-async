using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class SmartClusterClient : ClusterClientBase
    {
        private readonly Dictionary<string, ReplicaStatisticsEntry> replicaStats;

        public SmartClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
            replicaStats = replicaAddresses.ToDictionary(
                addr => addr,
                addr => new ReplicaStatisticsEntry(addr)
            );
        }

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            var runningTasks = new List<(Task<string> task, string address, Stopwatch timer)>();
            
            var orderedReplicas = replicaStats.Values
                .OrderBy(x => x.AverageTime)
                .Select(x => x.Address)
                .ToArray();

            var addressesLeft = orderedReplicas.Length;

            foreach (var replica in orderedReplicas)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                    throw new TimeoutException();

                var replicaTimeout = remaining / addressesLeft;

                var request = CreateRequest($"{replica}?query={query}");
                Log.InfoFormat($"Processing {request.RequestUri}");

                var timer = Stopwatch.StartNew();
                var task = ProcessRequestAsync(request);
                runningTasks.Add((task, replica, timer));
                
                var finished = await WaitOneAsync(runningTasks, replicaTimeout);
                if (finished != null)
                {
                    var (resultTask, resultReplica, resultTimer) = finished.Value;
                    resultTimer.Stop();
                    replicaStats[resultReplica].RecordResponseTime(resultTimer.ElapsedMilliseconds);
                    return await resultTask;
                }

                addressesLeft--;
            }
            
            while (runningTasks.Count > 0)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                    throw new TimeoutException();

                var finished = await WaitOneAsync(runningTasks, remaining);
                if (finished == null) continue;

                var (resultTask, resultReplica, resultTimer) = finished.Value;
                resultTimer.Stop();
                replicaStats[resultReplica].RecordResponseTime(resultTimer.ElapsedMilliseconds);
                return await resultTask;
            }

            throw new TimeoutException();
        }

        private async Task<(Task<string>, string, Stopwatch)?> WaitOneAsync(
            List<(Task<string> task, string address, Stopwatch timer)> runningTasks,
            TimeSpan timeout)
        {
            if (timeout <= TimeSpan.Zero)
                return null;

            var delayTask = Task.Delay(timeout);
            var tasksList = runningTasks.Select(x => x.task).Append(delayTask).ToList();

            var completed = await Task.WhenAny(tasksList);

            if (completed == delayTask)
                return null;

            var finishedTask = (Task<string>)completed;
            var result = runningTasks.First(x => x.task == finishedTask);
            runningTasks.Remove(result);

            return finishedTask.IsCompletedSuccessfully ? (finishedTask, result.address, result.timer) : null;
        }
    }
}