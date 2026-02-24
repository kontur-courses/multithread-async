using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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

        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var orderedReplicas = GetOrderedReplicas().ToArray();
            var totalTimeout = timeout;
            var stopwatch = Stopwatch.StartNew();
            var taskToAddress = new Dictionary<Task<string>, string>();
            var i = 0;

            while (i < orderedReplicas.Length)
            {
                if (!taskToAddress.Values.Contains(orderedReplicas[i]))
                {
                    var addr = orderedReplicas[i];
                    var task = RequestReplicaAsync(addr, query);
                    taskToAddress[task] = addr;
                }

                var remainingTime = totalTimeout - stopwatch.Elapsed;
                if (remainingTime <= TimeSpan.Zero)
                    throw new TimeoutException("Request timed out");

                var replicasLeft = orderedReplicas.Length - i;
                var stepTimeout = remainingTime / replicasLeft;

                var completedTask = await WaitForAnyTaskOrTimeoutAsync(taskToAddress.Keys, stepTimeout)
                    .ConfigureAwait(false);

                if (completedTask != null)
                {
                    var addr = taskToAddress[completedTask];
                    var result = await TryGetResultAsync(completedTask, addr).ConfigureAwait(false);
                    if (result != null)
                        return result;
                    
                    taskToAddress.Remove(completedTask);
                    
                    if (taskToAddress.Count == 0)
                        i++;
                }
                else
                    i++;
            }
            
            while (taskToAddress.Count > 0)
            {
                var remainingTime = totalTimeout - stopwatch.Elapsed;
                if (remainingTime <= TimeSpan.Zero)
                    throw new TimeoutException("Request timed out");

                var completedTask = await WaitForAnyTaskOrTimeoutAsync(taskToAddress.Keys, remainingTime)
                    .ConfigureAwait(false);
                if (completedTask == null)
                    throw new TimeoutException("Request timed out");

                var addr = taskToAddress[completedTask];
                var result = await TryGetResultAsync(completedTask, addr).ConfigureAwait(false);
                if (result != null)
                    return result;

                taskToAddress.Remove(completedTask);
            }

            throw new Exception("All replicas failed to return a successful response");
        }
        
        private async Task<string> RequestReplicaAsync(string replicaAddress, string query)
        {
            var uri = $"{replicaAddress}?query={Uri.EscapeDataString(query)}";
            var request = CreateRequest(uri);
            var stopwatch = Stopwatch.StartNew();

            using var response = await request.GetResponseAsync().ConfigureAwait(false);
            var httpResponse = (HttpWebResponse)response;
            if (httpResponse.StatusCode != HttpStatusCode.OK)
                throw new Exception($"Replica returned status {httpResponse.StatusCode}");

            using var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8);
            var result = await reader.ReadToEndAsync().ConfigureAwait(false);

            stopwatch.Stop();
            UpdateStatistics(replicaAddress, stopwatch.Elapsed);

            return result;
        }
        
        private async Task<Task<string>> WaitForAnyTaskOrTimeoutAsync(IEnumerable<Task<string>> tasks, TimeSpan timeout)
        {
            var timeoutTask = Task.Delay(timeout);
            var completed = await Task.WhenAny(tasks.Append(timeoutTask)).ConfigureAwait(false);
            return completed == timeoutTask ? null : (Task<string>)completed;
        }

        private async Task<string> TryGetResultAsync(Task<string> task, string address)
        {
            try
            {
                var result = await task.ConfigureAwait(false);
                Log.InfoFormat("Replica {0} succeeded", address);
                return result;
            }
            catch (Exception ex)
            {
                Log.InfoFormat("Replica {0} failed: {1}", address, ex.Message);
                return null;
            }
        }
    }
}