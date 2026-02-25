using System;
using System.Diagnostics;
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
        var preparedAddresses = GetFilteredAndSortedAddresses();
        var goodAddressesCount = preparedAddresses.Length;
        var sw = new Stopwatch();
        foreach (var replicaAddress in preparedAddresses)
        {
            if (ResponseStatisticsHistory.TryGetValue(replicaAddress, out var statistics) && !statistics.IsSuccessful)
            {
                goodAddressesCount--;
                continue;
            }
            
            sw.Restart();
            var requestTask = CreateAndRunRequestTask(replicaAddress, query);
            var completedTask = await Task.WhenAny(requestTask, Task.Delay(timeout / goodAddressesCount));

            if (!completedTask.IsCompletedSuccessfully)
                goodAddressesCount--;
            
            ResponseStatisticsHistory[replicaAddress] =
                new ResponseStatistics(completedTask.IsCompletedSuccessfully, sw.Elapsed);

            if (requestTask.IsCompletedSuccessfully)
                return requestTask.Result;
        }

        throw new TimeoutException();
    }

    protected override ILog Log => LogManager.GetLogger(typeof(RoundRobinClusterClient));
}