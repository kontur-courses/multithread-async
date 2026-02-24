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
            private readonly Dictionary<string, ReplicaStats> statistics = new();
            private readonly object statsLock = new();

            public SmartClusterClient(string[] replicaAddresses)
                : base(replicaAddresses)
            {
            }

            public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
            {
                var startTime = DateTime.UtcNow;
                var tasks = new List<(string Address, Task<string> Task, Stopwatch Timer)>();

                var orderedAddresses = GetOrderedReplicas();

                for (int i = 0; i < orderedAddresses.Length; i++)
                {
                    var elapsed = DateTime.UtcNow - startTime;
                    var remaining = timeout - elapsed;

                    if (remaining <= TimeSpan.Zero)
                        throw new TimeoutException();

                    var remainingReplicas = orderedAddresses.Length - i;
                    var perReplicaTimeout = TimeSpan.FromMilliseconds(
                        remaining.TotalMilliseconds / remainingReplicas);

                    var address = orderedAddresses[i];

                    var stopwatch = Stopwatch.StartNew();
                    var task = ProcessReplica(address, query);

                    tasks.Add((address, task, stopwatch));

                    var delayTask = Task.Delay(perReplicaTimeout);
                    var completed = await Task.WhenAny(
                        tasks.Select(t => t.Task).Cast<Task>().Append(delayTask));

                    if (completed != delayTask)
                    {
                        var finished = tasks.First(t => t.Task == completed);
                        var result = await finished.Task;

                        if (result != null)
                        {
                            finished.Timer.Stop();
                            UpdateStatistics(finished.Address, finished.Timer.ElapsedMilliseconds);
                            return result;
                        }

                        tasks.Remove(finished);
                    }
                }

                var remainingFinal = timeout - (DateTime.UtcNow - startTime);
                if (remainingFinal <= TimeSpan.Zero)
                    throw new TimeoutException();

                var timeoutTask = Task.Delay(remainingFinal);

                while (tasks.Any())
                {
                    var completed = await Task.WhenAny(
                        tasks.Select(t => t.Task).Cast<Task>().Append(timeoutTask));

                    if (completed == timeoutTask)
                        throw new TimeoutException();

                    var finished = tasks.First(t => t.Task == completed);
                    var result = await finished.Task;

                    if (result != null)
                    {
                        finished.Timer.Stop();
                        UpdateStatistics(finished.Address, finished.Timer.ElapsedMilliseconds);
                        return result;
                    }

                    tasks.Remove(finished);
                }

                throw new TimeoutException();
            }

            private async Task<string> ProcessReplica(string address, string query)
            {
                try
                {
                    var request = CreateRequest(address + "?query=" + query);
                    Log.InfoFormat($"Processing {request.RequestUri}");
                    return await ProcessRequestAsync(request);
                }
                catch
                {
                    return null;
                }
            }

            private string[] GetOrderedReplicas()
            {
                lock (statsLock)
                {
                    return ReplicaAddresses
                        .OrderBy(addr =>
                            statistics.TryGetValue(addr, out var stat)
                                ? stat.AverageResponseTime
                                : double.MaxValue)
                        .ToArray();
                }
            }

            private void UpdateStatistics(string address, long elapsedMs)
            {
                lock (statsLock)
                {
                    if (!statistics.TryGetValue(address, out var stat))
                    {
                        statistics[address] = new ReplicaStats
                        {
                            AverageResponseTime = elapsedMs,
                            Count = 1
                        };
                    }
                    else
                    {
                        stat.AverageResponseTime =
                            (stat.AverageResponseTime * stat.Count + elapsedMs) / (stat.Count + 1);

                        stat.Count++;
                    }
                }
            }

            protected override ILog Log =>
                LogManager.GetLogger(typeof(SmartClusterClient));

            private class ReplicaStats
            {
                public double AverageResponseTime;
                public int Count;
            }
        }
    }
