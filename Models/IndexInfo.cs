namespace OpenSearchGUI.Models;

public class IndexInfo
{
    public string Name { get; set; } = string.Empty;
    public long DocsCount { get; set; }
    public long StoreSizeBytes { get; set; }
    public string Status { get; set; } = string.Empty;
    public string Health { get; set; } = string.Empty;
    public int PrimaryShards { get; set; }
    public int ReplicaShards { get; set; }
    public bool IsFavorite { get; set; }

    public string StoreSizeDisplay => StoreSizeBytes switch
    {
        < 1024 => $"{StoreSizeBytes} B",
        < 1024 * 1024 => $"{StoreSizeBytes / 1024.0:F1} KB",
        < 1024 * 1024 * 1024 => $"{StoreSizeBytes / (1024.0 * 1024):F1} MB",
        _ => $"{StoreSizeBytes / (1024.0 * 1024 * 1024):F2} GB"
    };
}
