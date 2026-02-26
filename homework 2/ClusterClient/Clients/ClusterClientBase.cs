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
        private class ReplicaStats
        {
            public double AverageMs;
            public int Count;
        }
        
        protected string[] ReplicaAddresses { get; set; }

        protected ClusterClientBase(string[] replicaAddresses)
        {
            ReplicaAddresses = replicaAddresses;
        }

        public abstract Task<string> ProcessRequestAsync(string query, TimeSpan timeout);
        protected abstract ILog Log { get; }
        
        private readonly ConcurrentDictionary<string, ReplicaStats> _stats = [];
        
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
        
        protected List<string> OrderReplicas()
        {
            return ReplicaAddresses
                .OrderBy(r => _stats.TryGetValue(r, out var s) ? s.AverageMs : double.MaxValue).ToList();
        }

        protected void UpdateStats(string replica, long elapsedMs)
        {
            _stats.AddOrUpdate(
                replica,
                _ => new ReplicaStats { AverageMs = elapsedMs, Count = 1 },
                (_, old) =>
                {
                    var newCount = old.Count + 1;
                    var newAvg = (old.AverageMs * old.Count + elapsedMs) / newCount;

                    return new ReplicaStats
                    {
                        AverageMs = newAvg,
                        Count = newCount
                    };
                });
        }
        
        protected async Task<string> ProcessWithStatsAsync(string replica, string query)
        {
            var request = CreateRequest($"{replica}?query={query}");
            var stopwatch = Stopwatch.StartNew();

            var result = await ProcessRequestAsync(request);

            stopwatch.Stop();
            UpdateStats(replica, stopwatch.ElapsedMilliseconds);

            return result;
        }
    }
}