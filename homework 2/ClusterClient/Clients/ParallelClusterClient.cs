using System;
using System.Linq;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class ParallelClusterClient(string[] replicaAddresses)
        : ClusterClientBase(replicaAddresses)
    {
        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var tasks = ReplicaAddresses
                .Select(address =>
                {
                    var request = CreateRequest(address + "?query=" + query);
                    Log.InfoFormat($"Processing {request.RequestUri}");
                    return ProcessRequestAsync(request);
                })
                .ToList();

            var timeoutTask = Task.Delay(timeout);

            while (tasks.Count > 0)
            {
                var completed = await Task.WhenAny(tasks.Append(timeoutTask));

                if (completed == timeoutTask)
                    throw new TimeoutException();

                var finishedTask = (Task<string>)completed;
                tasks.Remove(finishedTask);

                if (finishedTask.Status == TaskStatus.RanToCompletion)
                    return finishedTask.Result;
            }

            throw new TimeoutException();
        }

        protected override ILog Log =>
            LogManager.GetLogger(typeof(ParallelClusterClient));
    }
}