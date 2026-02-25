using System;
using System.Linq;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients;

public class ParallelClusterClient : ClusterClientBase
{
    public ParallelClusterClient(string[] replicaAddresses) : base(replicaAddresses)
    {
    }

    public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
    {
        var requestTasks = ReplicaAddresses
            .Select(t => CreateAndRunRequestTask(t, query))
            .ToHashSet();
        var timeoutTask = Task.Delay(timeout);

        while (requestTasks.Count > 0 && !timeoutTask.IsCompleted)
        {
            var completedTask = await Task.WhenAny(requestTasks.Append(timeoutTask));
                
            if (completedTask == timeoutTask)
                throw new TimeoutException();
                
            if (completedTask.IsCompletedSuccessfully)
                return await (Task<string>)completedTask;
                
            requestTasks.Remove((Task<string>)completedTask);
        }

        throw new TimeoutException();
    }

    protected override ILog Log => LogManager.GetLogger(typeof(ParallelClusterClient));
}