using System.Collections.Generic;

namespace OpenSearchGUI.Models;

public class DocumentResult
{
    public string Id { get; set; } = string.Empty;
    public string Index { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public float Score { get; set; }
}

public class SearchResult
{
    public long Total { get; set; }
    public double TookMs { get; set; }
    public List<DocumentResult> Documents { get; set; } = new();
}
