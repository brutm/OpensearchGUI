namespace OpenSearchGUI.Models;

public class ClusterHealth
{
    public string ClusterName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int NumberOfNodes { get; set; }
    public int NumberOfDataNodes { get; set; }
    public int ActivePrimaryShards { get; set; }
    public int ActiveShards { get; set; }
    public int RelocatingShards { get; set; }
    public int InitializingShards { get; set; }
    public int UnassignedShards { get; set; }
    public double ActiveShardsPercent { get; set; }
}
