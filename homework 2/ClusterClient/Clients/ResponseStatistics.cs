using System;

namespace ClusterClient.Clients;

public record ResponseStatistics(bool IsSuccessful, TimeSpan ResponseTime);