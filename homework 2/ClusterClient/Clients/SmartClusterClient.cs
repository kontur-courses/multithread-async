using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class SmartClusterClient : ClusterClientBase
    {
        public SmartClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
        }
        
        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            var runningTasks = new List<Task<string>>();
            var addressesLeft = ReplicaAddresses.Length;

            foreach (var replica in ReplicaAddresses)
            {
                var remaining = deadline - DateTime.UtcNow;
                var replicaTimeout = remaining / addressesLeft;
                
                var webRequest = CreateRequest(replica + "?query=" + query);
                Log.InfoFormat($"Processing {webRequest.RequestUri}");
                var task = ProcessRequestAsync(webRequest);
                runningTasks.Add(task);

                var finished = await WaitOneAsync(runningTasks, replicaTimeout);
                if(finished != null)
                    return finished;
                addressesLeft--;
            }
            
            while (runningTasks.Count > 0)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                     throw new TimeoutException();
            
                var finished = await WaitOneAsync(runningTasks, remaining);
                if (finished != null)
                    return finished;
            }
            throw new TimeoutException();
        }
        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
        
        private async Task<string> WaitOneAsync(List<Task<string>> runningTasks, TimeSpan timeout)
        {
            if (timeout <= TimeSpan.Zero)
                return null;

            var delayTask = Task.Delay(timeout);
            var completed = await Task.WhenAny(
                runningTasks.Append(delayTask));
            if (completed == delayTask)
                return null;

            var finished = (Task<string>)completed;
            runningTasks.Remove(finished);
            return finished.IsCompletedSuccessfully ? finished.Result : null;
        }
    }
}
