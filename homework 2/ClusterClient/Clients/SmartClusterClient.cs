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
        private readonly Dictionary<string, double> _replicaStatus = new();
        private const double PenaltyTimeInMs = 100;
        private const int TaskCheckIntervalInMs = 10;

        public SmartClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
            foreach (var address in replicaAddresses)
            {
                _replicaStatus[address] = double.MaxValue;
            }
        }

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var timer = Stopwatch.StartNew();
            var replicasLeft = ReplicaAddresses.Length;
            var pendingTasks = new List<(Task<string> Task, string Address)>();

            var sortedReplicas = ReplicaAddresses
                .OrderBy(address => _replicaStatus.GetValueOrDefault(address, double.MaxValue))
                .ToList();

            foreach (var replicaAddress in sortedReplicas)
            {
                var timeLeft = timeout - timer.Elapsed;
                if (timeLeft <= TimeSpan.Zero)
                    throw new TimeoutException();

                var replicaTimeout = TimeSpan.FromTicks(timeLeft.Ticks / replicasLeft);
                replicasLeft--;

                var request = CreateRequest($"{replicaAddress}?query={Uri.EscapeDataString(query)}");
                var requestTask = ProcessRequestAsync(request);
                pendingTasks.Add((requestTask, replicaAddress));

                var timeoutTask = Task.Delay(replicaTimeout);
                var completedTask = await Task.WhenAny(
                    pendingTasks.Select(pt => pt.Task)
                        .Append(timeoutTask).ToArray());

                if (completedTask == timeoutTask)
                    continue;


                var finishedItem = ExtractCompletedTask(pendingTasks, completedTask);


                if (finishedItem.Task.Status == TaskStatus.RanToCompletion)
                {
                    _replicaStatus[finishedItem.Address] = timer.ElapsedMilliseconds;
                    return finishedItem.Task.Result;
                }

                _replicaStatus[finishedItem.Address] = PenaltyTimeInMs;
            }

            while (pendingTasks.Count != 0)
            {
                var timeLeft = timeout - timer.Elapsed;
                if (timeLeft <= TimeSpan.Zero)
                    throw new TimeoutException();

                var checkTask = Task.Delay(TaskCheckIntervalInMs);
                var doneTask = await Task.WhenAny(
                    pendingTasks
                        .Select(pt => pt.Task)
                        .Append(checkTask)
                        .ToList());


                if (doneTask == checkTask)
                    continue;

                var finishedItem = ExtractCompletedTask(pendingTasks, doneTask);

                if (finishedItem.Task.Status == TaskStatus.RanToCompletion)
                {
                    _replicaStatus[finishedItem.Address] = timer.ElapsedMilliseconds;
                    return finishedItem.Task.Result;
                }

                _replicaStatus[finishedItem.Address] = PenaltyTimeInMs;
            }

            throw new TimeoutException();
        }

        private static (Task<string> Task, string Address) ExtractCompletedTask(
            List<(Task<string> Task, string Address)> pendingTasks, Task completedTask)
        {
            var finishedIndex = pendingTasks.FindIndex(pt => pt.Task == completedTask);
            if (finishedIndex == -1) throw new InvalidOperationException();
            var finishedItem = pendingTasks[finishedIndex];
            pendingTasks.RemoveAt(finishedIndex);
            return finishedItem;
        }

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
    }
}