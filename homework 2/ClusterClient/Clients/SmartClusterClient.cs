using System;
using System.Collections.Generic;
using System.Diagnostics;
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
            var orderedReplicas = ReplicaStatistics.OrderBySpeed(ReplicaAddresses);
            
            var deadline = DateTime.UtcNow + timeout;
            var runningTasks = new List<(Task<string> task, string address, Stopwatch timer)>();
            var addressesLeft = orderedReplicas.Length;

            foreach (var replica in orderedReplicas)
            {
                var remaining = deadline - DateTime.UtcNow;
                var replicaTimeout = remaining / addressesLeft;
                
                var webRequest = CreateRequest(replica + "?query=" + query);
                Log.InfoFormat($"Processing {webRequest.RequestUri}");
                
                var timer = Stopwatch.StartNew();
                var task = ProcessRequestAsync(webRequest);
                runningTasks.Add((task, replica, timer));

                var finished = await WaitOneAsync(runningTasks, replicaTimeout);
                if(finished != null)
                {
                    var (resultTask, resultReplica, resultTimer) = finished.Value;
                    resultTimer.Stop();
                    ReplicaStatistics.RecordResponseTime(resultReplica, resultTimer.ElapsedMilliseconds);
                    return resultTask.Result;
                }
                addressesLeft--;
            }
            
            while (runningTasks.Count > 0)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                     throw new TimeoutException();
            
                var finished = await WaitOneAsync(runningTasks, remaining);
                if (finished == null) continue;
                var (resultTask, resultReplica, resultTimer) = finished.Value;
                resultTimer.Stop();
                ReplicaStatistics.RecordResponseTime(resultReplica, resultTimer.ElapsedMilliseconds);
                return resultTask.Result;
            }
            throw new TimeoutException();
        }
        
        protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
        
        private async Task<(Task<string>, string, Stopwatch)?> WaitOneAsync
            (List<(Task<string> task, string address, Stopwatch timer)> runningTasks, TimeSpan timeout)
        {
            if (timeout <= TimeSpan.Zero)
                return null;

            var delayTask = Task.Delay(timeout);
            var tasksList = runningTasks.Select(Task (x) => x.task).Append(delayTask).ToList();
            var completed = await Task.WhenAny(tasksList);
            
            if (completed == delayTask)
                return null;

            var finishedTask = (Task<string>)completed;
            var result = runningTasks.First(x => x.task == finishedTask);
            runningTasks.Remove(result);
            
            return finishedTask.IsCompletedSuccessfully ? (finishedTask, result.address, result.timer) : null;
        }
    }
}