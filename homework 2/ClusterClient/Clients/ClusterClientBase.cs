using System;
using System.Collections.Concurrent;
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
    public abstract class ClusterClientBase
    {
        protected string[] ReplicaAddresses { get; set; }

        private static readonly ConcurrentDictionary<string, long> _responseTimes
        = new ConcurrentDictionary<string, long>();

        protected ClusterClientBase(string[] replicaAddresses)
        {
            ReplicaAddresses = replicaAddresses;
        }

        protected IEnumerable<string> SortedReplicas =>
         ReplicaAddresses.OrderBy(r => _responseTimes.GetOrAdd(r, _ => 1000));

        protected void RecordResponse(string replica, long elapsedMs, bool success)
        {
            if (success)
                _responseTimes.AddOrUpdate(replica, elapsedMs, (_, avg) => (avg + elapsedMs) / 2);
            else
                _responseTimes.AddOrUpdate(replica, 2000, (_, avg) => Math.Min(avg * 2, 30000));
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
    }
}