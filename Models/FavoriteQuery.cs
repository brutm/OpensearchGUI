using System;

namespace OpenSearchGUI.Models;

public class FavoriteQuery
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string QueryJson { get; set; } = string.Empty;
    public string IndexName { get; set; } = string.Empty; // Se vuoto, è globale
    public bool IsGlobal { get; set; }
}
