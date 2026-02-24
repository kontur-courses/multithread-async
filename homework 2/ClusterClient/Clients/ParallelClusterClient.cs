using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class ParallelClusterClient : ClusterClientBase
    {
        public ParallelClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
        }
        
        protected override ILog Log => LogManager.GetLogger(typeof(ParallelClusterClient));

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            using var cts = new CancellationTokenSource();
            var tasks = CreateRequestTasks(query, cts.Token);
            return await AwaitFirstSuccessAsync(tasks, timeout, cts);
        }

        private List<(Task<string> Task, string Address)> CreateRequestTasks(string query, CancellationToken token)
        {
            var tasks = new List<(Task<string>, string)>();
            foreach (var addr in ReplicaAddresses)
            {
                var task = ProcessSingleRequestAsync(addr, query, token);
                tasks.Add((task, addr));
            }
            return tasks;
        }

        private async Task<string> AwaitFirstSuccessAsync(List<(Task<string> Task, string Address)> tasks, TimeSpan timeout, CancellationTokenSource cts)
        {
            var timeoutTask = Task.Delay(timeout, cts.Token);

            while (tasks.Count > 0)
            {
                var completed = await Task.WhenAny(tasks.Select(t => t.Task).Append(timeoutTask));
                if (completed == timeoutTask)
                {
                    cts.Cancel();
                    throw new TimeoutException("Request timed out");
                }

                var index = tasks.FindIndex(t => t.Task == completed);
                var (_, address) = tasks[index];
                tasks.RemoveAt(index);

                try
                {
                    var result = await (Task<string>)completed;
                    cts.Cancel();
                    return result;
                }
                catch (Exception ex)
                {
                    Log.InfoFormat("Request to {0} failed: {1}", address, ex.Message);
                }
            }

            throw new Exception("All replicas failed to return a successful response");
        }

        private async Task<string> ProcessSingleRequestAsync(string replicaAddress, string query, CancellationToken token)
        {
            var uri = $"{replicaAddress}?query={Uri.EscapeDataString(query)}";
            var request = CreateRequest(uri);

            await using (token.Register(() => request.Abort()))
            {
                try
                {
                    return await ProcessRequestAsync(request).ConfigureAwait(false);
                }
                catch (Exception ex) when (token.IsCancellationRequested)
                {
                    throw new OperationCanceledException("Request was cancelled", ex, token);
                }
            }
        }
    }
}