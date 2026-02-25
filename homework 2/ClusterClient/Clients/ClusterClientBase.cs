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
        protected string[] ReplicaAddresses { get; }
        private readonly object statsLock = new ();
        private readonly Dictionary<string, (double AvgMs, int Count)> stats = new();
        private readonly Dictionary<string, int> originalIndex;


        protected ClusterClientBase(string[] replicaAddresses)
        {
            ReplicaAddresses = replicaAddresses;
            originalIndex = replicaAddresses
                .Select((a, i) => (Addr: a, Index: i))
                .ToDictionary(x => x.Addr, x => x.Index);
        }
        
        protected string[] GetReplicasOrderedBySpeed()
        {
            lock (statsLock)
            {
                return ReplicaAddresses
                    .OrderBy(a => stats.TryGetValue(a, out var s) ? s.AvgMs : double.MaxValue)
                    .ThenBy(a => originalIndex[a])
                    .ToArray();
            }
        }
        
        protected void RecordReplicaTime(string address, long elapsedMs)
        {
            lock (statsLock)
            {
                if (!stats.TryGetValue(address, out var s))
                {
                    stats[address] = (elapsedMs, 1);
                    return;
                }
                var newAvg = (s.AvgMs * s.Count + elapsedMs) / (s.Count + 1);
                stats[address] = (newAvg, s.Count + 1);
            }
        }

        protected void RecordReplicaPenalty(string address, long penaltyMs) 
            => RecordReplicaTime(address, penaltyMs);
        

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