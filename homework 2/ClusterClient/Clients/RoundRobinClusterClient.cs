using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class RoundRobinClusterClient : ClusterClientBase
    {
        public RoundRobinClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
        }

        protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var orderedReplicas = GetOrderedReplicas().ToArray();
            var totalTimeout = timeout;
            var remainingTime = totalTimeout;
            var stopwatch = Stopwatch.StartNew();

            for (var i = 0; i < orderedReplicas.Length; i++)
            {
                var replicasLeft = orderedReplicas.Length - i;
                var perReplicaTimeout = remainingTime / replicasLeft;

                var result = await TryRequestReplicaAsync(orderedReplicas[i], query, perReplicaTimeout).ConfigureAwait(false);
                if (result != null)
                    return result;

                remainingTime = totalTimeout - stopwatch.Elapsed;
                if (remainingTime <= TimeSpan.Zero)
                    throw new TimeoutException("Request timed out");
            }

            throw new Exception("All replicas failed to return a successful response");
        }
        
        private async Task<string?> TryRequestReplicaAsync(string replicaAddress, string query, TimeSpan timeout)
        {
            var uri = $"{replicaAddress}?query={Uri.EscapeDataString(query)}";
            var request = CreateRequest(uri);
            using var timeoutCts = new CancellationTokenSource();
            var delayTask = Task.Delay(timeout, timeoutCts.Token);
            var stopwatch = Stopwatch.StartNew();

            try
            { 
                var responseTask = request.GetResponseAsync();
                var completedTask = await Task.WhenAny(responseTask, delayTask).ConfigureAwait(false);

                if (completedTask == delayTask)
                {
                    timeoutCts.Cancel();
                    request.Abort();
                    try
                    {
                        await responseTask;
                    }
                    catch (Exception ex)
                    {
                        Log.InfoFormat("Replica {0} timed out: {1}", replicaAddress, ex.Message);
                    }

                    return null;
                }

                timeoutCts.Cancel();
                using var response = await responseTask.ConfigureAwait(false);
                var httpResponse = (HttpWebResponse)response;

                if (httpResponse.StatusCode != HttpStatusCode.OK)
                {
                    Log.InfoFormat("Replica {0} returned status {1}", replicaAddress, httpResponse.StatusCode);
                    return null;
                }

                using var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8);
                var result = await reader.ReadToEndAsync().ConfigureAwait(false);
                Log.InfoFormat("Replica {0} succeeded", replicaAddress);

                stopwatch.Stop();
                UpdateStatistics(replicaAddress, stopwatch.Elapsed); 

                return result;
            }
            catch (Exception ex)
            {
                Log.InfoFormat("Replica {0} failed: {1}", replicaAddress, ex.Message);
                return null;
            }
        }
    }
}