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
        
        protected async Task<Task<string>> WaitForReplicaAndLogAsync(
            List<Task<string>> requests,
            TimeSpan timeout,
            bool throwIfTimeout = false)
        {
            ArgumentNullException.ThrowIfNull(requests);

            Log.Debug($"Waiting for replica response. Pending replicas: {requests.Count}");
            var completedRequest = await WaitWithTimeout(requests, timeout);

            if (completedRequest == null)
            {
                Log.Debug("Global timeout reached. No replica responded in time");
                return throwIfTimeout 
                    ? throw new TimeoutException() 
                    : null;
            }

            requests.Remove(completedRequest);
            Log.Debug($"Replica task completed. Remaining replicas: {requests.Count}");

            if (completedRequest.IsCompletedSuccessfully)
            {
                Log.Info("Replica responded successfully");
                return completedRequest;
            }

            Log.Error("Replica failed", completedRequest.Exception?.InnerException);
            return completedRequest;
        }
        
        protected async Task<string> HandleWhenAnyResultAsync(Task<string> requestTask, Task completedTask, string replicaUri)
        {
            if (completedTask == requestTask)
            {
                if (!requestTask.IsCompletedSuccessfully)
                {
                    Log.Error($"Replica {replicaUri} failed", requestTask.Exception?.InnerException);
                    return null;
                }

                Log.Info($"Replica {replicaUri} responded successfully");
                return await requestTask;
            }

            Log.Debug($"Replica {replicaUri} timed out");
            return null;
        }
        
        protected async Task<string> ProcessReplicaAsync(string uri, string query)
        {
            var request = CreateRequest($"{uri}?query={query}");
            Log.Info($"Processing {request.RequestUri}");
            return await ProcessRequestAsync(request);
        }
        
        private async Task<Task<T>> WaitWithTimeout<T>(IEnumerable<Task<T>> tasks, TimeSpan timeout)
        {
            var delay = Task.Delay(timeout);
            var completed = await Task.WhenAny(tasks.Append(delay));

            if (completed == delay)
            {
                return null;
            }

            return (Task<T>)completed;
        }
    }
}