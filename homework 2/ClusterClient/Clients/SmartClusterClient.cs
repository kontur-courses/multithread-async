using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients;

public class SmartClusterClient : ClusterClientBase
{
    public SmartClusterClient(string[] replicaAddresses) : base(replicaAddresses)
    {
    }

    public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
    {
        var requestTasks = new HashSet<Task<string>>();
        foreach (var replicaAddress in ReplicaAddresses)
        {
            var timeoutTask = Task.Delay(timeout / ReplicaAddresses.Length);
            var requestTask = CreateAndRunRequestTask(replicaAddress, query);
            requestTasks.Add(requestTask);
            var completedTask = await Task.WhenAny(requestTasks.Append(timeoutTask));
                
            if (completedTask == timeoutTask)
                continue;
                
            if (completedTask.IsCompletedSuccessfully)
                return await (Task<string>)completedTask;
                
            requestTasks.Remove((Task<string>)completedTask);
        }

        throw new TimeoutException();
    }

    protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
}