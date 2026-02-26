using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients
{
    public class ParallelClusterClient : ClusterClientBase
    {
        public ParallelClusterClient(string[] replicaAddresses) : base(replicaAddresses)
        {
        }

        public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
        {
            var tasks = ReplicaAddresses.Select(async replica =>
            {
                var webRequest = CreateRequest(replica + "?query=" + query);
                Log.InfoFormat($"Processing {webRequest.RequestUri}");
                return await ProcessRequestAsync(webRequest);
            }).ToList();
            
            var timeoutTask = Task.Delay(timeout);
            
            while (tasks.Count != 0)
            {
                var completed = await Task.WhenAny(tasks.Append(timeoutTask));

                if (completed == timeoutTask)
                    throw new TimeoutException();

                var result = (Task<string>)completed;
                tasks.Remove(result);
                try
                {
                    return await result;
                }
                catch (Exception e)
                {
                    
                }
            }
            throw new Exception();
        }

        protected override ILog Log => LogManager.GetLogger(typeof(ParallelClusterClient));
    }
}
