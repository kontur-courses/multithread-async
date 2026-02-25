using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public abstract class ClusterClientBase
    {
        protected static ConcurrentDictionary<string, ResponseStatistics> ResponseStatisticsHistory { get; } = [];

        protected string[] ReplicaAddresses { get; set; }

        protected ClusterClientBase(string[] replicaAddresses)
        {
            ReplicaAddresses = replicaAddresses;
        }

        public abstract Task<string> ProcessRequestAsync(string query, TimeSpan timeout);
        protected abstract ILog Log { get; }

        protected static HttpWebRequest CreateRequest(string uriStr)
        {
            var request = WebRequest.CreateHttp(Uri.EscapeUriString(uriStr));
            request.Proxy = null;
            request.KeepAlive = true;
            request.ServicePoint.UseNagleAlgorithm = false;
            request.ServicePoint.ConnectionLimit = 100500;
            return request;
        }

        protected async Task<string> ProcessRequestAsync(WebRequest request)
        {
            var timer = Stopwatch.StartNew();
            using (var response = await request.GetResponseAsync())
            {
                var result = await new StreamReader(response.GetResponseStream(), Encoding.UTF8).ReadToEndAsync();
                Log.InfoFormat("Response from {0} received in {1} ms", request.RequestUri, timer.ElapsedMilliseconds);
                return result;
            }
        }
        
        protected Task<string> CreateAndRunRequestTask(string replicaAddress, string query)
        {
            var uri = new UriBuilder(replicaAddress)
            {
                Query = $"query={query}"
            };
            var request = CreateRequest(uri.ToString());
            Log.InfoFormat($"Processing {request.RequestUri}");
            return ProcessRequestAsync(request);
        }

        protected string[] GetFilteredAndSortedAddresses()
        {
            return ReplicaAddresses
                .Where(t => !ResponseStatisticsHistory.TryGetValue(t, out var statistics)
                            || statistics.IsSuccessful)
                .OrderBy(t => ResponseStatisticsHistory.TryGetValue(t, out var statistics)
                    ? statistics.ResponseTime
                    : TimeSpan.Zero)
                .ToArray();
        }
    }
}