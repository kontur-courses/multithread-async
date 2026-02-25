using System;
using System.Threading.Tasks;
using log4net;

namespace ClusterClient.Clients;

public class RoundRobinClusterClient : ClusterClientBase
{
    public RoundRobinClusterClient(string[] replicaAddresses) : base(replicaAddresses)
    {
    }

    public override async Task<string> ProcessRequestAsync(string query, TimeSpan timeout)
    {
        foreach (var replicaAddress in ReplicaAddresses)
        {
            var requestTask = CreateAndRunRequestTask(replicaAddress, query);
            await Task.WhenAny(requestTask, Task.Delay(timeout / ReplicaAddresses.Length));
            if (requestTask.IsCompletedSuccessfully)
                return requestTask.Result;
        }

        throw new TimeoutException();
    }

    protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
}