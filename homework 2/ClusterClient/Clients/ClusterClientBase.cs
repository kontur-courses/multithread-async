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
    public abstract class ClusterClientBase
    {
        protected string[] ReplicaAddresses { get; set; }

        private readonly Dictionary<string, List<TimeSpan>> _responseHistory =
            new Dictionary<string, List<TimeSpan>>();

        private readonly object _historyLock = new object();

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


        protected void UpdateStatistics(string replicaAddress,
            TimeSpan responseTime)
        {
            lock (_historyLock)
            {
                if (!_responseHistory.ContainsKey(replicaAddress))
                    _responseHistory[replicaAddress] = [];

                var list = _responseHistory[replicaAddress];
                list.Add(responseTime);
                if (list.Count > 10)
                    list.RemoveAt(0);
            }
        }

        protected IEnumerable<string> GetOrderedReplicas()
        {
            lock (_historyLock)
            {
                return ReplicaAddresses.OrderBy(addr =>
                {
                    if (_responseHistory.TryGetValue(addr, out var times) && times.Count > 0)
                        return times.Average(t => t.TotalMilliseconds);
                    return double.MaxValue;
                });
            }
        }
    }
}