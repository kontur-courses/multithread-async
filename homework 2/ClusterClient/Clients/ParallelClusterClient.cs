using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class ParallelClusterClient : ClusterClientBase
    {
        public ParallelClusterClient(string[] replicaAddresses)
            : base(replicaAddresses)
        {
        }

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var tasks = ReplicaAddresses
                .Select(address => ProcessReplica(address, query))
                .ToList();

            var timeoutTask = Task.Delay(timeout);

            while (tasks.Any())
            {
                var completed = await Task.WhenAny(tasks.Cast<Task>().Append(timeoutTask));

                if (completed == timeoutTask)
                    throw new TimeoutException();

                var task = (Task<string>)completed;
                tasks.Remove(task);

                if (task.Result != null)
                    return task.Result;
            }

            throw new TimeoutException();
        }

        private async Task<string> ProcessReplica(string address, string query)
        {
            try
            {
                var request = CreateRequest(address + "?query=" + query);
                Log.InfoFormat($"Processing {request.RequestUri}");
                return await ProcessRequestAsync(request);
            }
            catch
            {
                return null;
            }
        }

        protected override ILog Log =>
            LogManager.GetLogger(typeof(ParallelClusterClient));
    }
}
