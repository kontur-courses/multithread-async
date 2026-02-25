using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        var preparedAddresses = GetFilteredAndSortedAddresses();
        var goodAddressesCount = preparedAddresses.Length;
        var requestTasks = new HashSet<Task<string>>();
        foreach (var replicaAddress in preparedAddresses)
        {
            if (ResponseStatisticsHistory.TryGetValue(replicaAddress, out var statistics) && !statistics.IsSuccessful)
            {
                goodAddressesCount--;
                continue;
            }
            
            var sw = Stopwatch.StartNew();
            var requestTask = CreateAndRunRequestTask(replicaAddress, query);
            _ = requestTask.ContinueWith(t => ResponseStatisticsHistory[replicaAddress]
                = new ResponseStatistics(t.IsCompletedSuccessfully, sw.Elapsed));
            requestTasks.Add(requestTask);
            var timeoutTask = Task.Delay(timeout / goodAddressesCount);
            var completedTask = await Task.WhenAny(requestTasks.Append(timeoutTask));
                
            if (completedTask == timeoutTask)
            {
                ResponseStatisticsHistory[replicaAddress] = new ResponseStatistics(true, sw.Elapsed);
                continue;
            }
                
            if (completedTask.IsCompletedSuccessfully)
                return await (Task<string>)completedTask;
                
            goodAddressesCount--;
            requestTasks.Remove((Task<string>)completedTask);
        }

        throw new TimeoutException();
    }

    protected override ILog Log => LogManager.GetLogger(typeof(SmartClusterClient));
}