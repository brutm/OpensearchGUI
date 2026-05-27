using System;

namespace OpenSearchGUI.Models;

public class ConnectionInfo
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New Connection";
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 9200;
    public string? BasePath { get; set; }
    public bool UseSsl { get; set; } = false;
    public bool VerifySsl { get; set; } = true;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public List<string> FavoriteIndices { get; set; } = new();
    public List<FavoriteQuery> FavoriteQueries { get; set; } = new();

    public string DisplayUrl
    {
        get
        {
            var scheme = UseSsl ? "https" : "http";
            var path = string.IsNullOrWhiteSpace(BasePath)
                ? string.Empty
                : "/" + BasePath.Trim('/');
            return $"{scheme}://{Host}:{Port}{path}";
        }
    }

    public override string ToString() => Name;
}
