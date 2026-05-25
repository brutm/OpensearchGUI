using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OpenSearch.Client;
using OpenSearch.Net;
using OpenSearchGUI.Models;
using ModelConnectionInfo = OpenSearchGUI.Models.ConnectionInfo;

namespace OpenSearchGUI.Services;

public class OpenSearchService
{
    private OpenSearchClient? _client;
    private ModelConnectionInfo? _currentConnection;

    public bool IsConnected => _client != null;
    public ModelConnectionInfo? CurrentConnection => _currentConnection;

    public async Task<(bool success, string message)> ConnectAsync(ModelConnectionInfo info)
    {
        try
        {
            var uri = new Uri(info.DisplayUrl);
            var settings = new ConnectionSettings(uri)
                .RequestTimeout(TimeSpan.FromSeconds(15));

            if (!string.IsNullOrWhiteSpace(info.Username) && !string.IsNullOrWhiteSpace(info.Password))
                settings = settings.BasicAuthentication(info.Username, info.Password);

            if (!info.VerifySsl)
                settings = settings.ServerCertificateValidationCallback(CertificateValidations.AllowAll);

            var client = new OpenSearchClient(settings);
            var ping = await client.PingAsync();

            if (!ping.IsValid)
                return (false, ping.OriginalException?.Message ?? "Ping fallito");

            _client = client;
            _currentConnection = info;
            return (true, "Connessione riuscita");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool success, string message)> TestConnectionAsync(ModelConnectionInfo info)
    {
        try
        {
            var uri = new Uri(info.DisplayUrl);
            var settings = new ConnectionSettings(uri)
                .RequestTimeout(TimeSpan.FromSeconds(10));

            if (!string.IsNullOrWhiteSpace(info.Username) && !string.IsNullOrWhiteSpace(info.Password))
                settings = settings.BasicAuthentication(info.Username, info.Password);

            if (!info.VerifySsl)
                settings = settings.ServerCertificateValidationCallback(CertificateValidations.AllowAll);

            var client = new OpenSearchClient(settings);
            var ping = await client.PingAsync();

            if (ping.IsValid)
            {
                var health = await client.Cluster.HealthAsync();
                var clusterName = health.IsValid ? health.ClusterName : "sconosciuto";
                return (true, $"Connessione riuscita! Cluster: {clusterName}");
            }

            var error = ping.OriginalException?.Message ?? ping.ServerError?.ToString() ?? "Nessuna risposta dal server";
            return (false, error);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public void Disconnect()
    {
        _client = null;
        _currentConnection = null;
    }

    public async Task<ClusterHealth> GetClusterHealthAsync()
    {
        EnsureConnected();
        var resp = await _client!.Cluster.HealthAsync();
        return new ClusterHealth
        {
            ClusterName = resp.ClusterName,
            Status = resp.Status.ToString(),
            NumberOfNodes = resp.NumberOfNodes,
            NumberOfDataNodes = resp.NumberOfDataNodes,
            ActivePrimaryShards = resp.ActivePrimaryShards,
            ActiveShards = resp.ActiveShards,
            RelocatingShards = resp.RelocatingShards,
            InitializingShards = resp.InitializingShards,
            UnassignedShards = resp.UnassignedShards,
            ActiveShardsPercent = resp.ActiveShardsPercentAsNumber
        };
    }

    public async Task<List<IndexInfo>> GetIndicesAsync()
    {
        EnsureConnected();
        var resp = await _client!.Cat.IndicesAsync(r => r
            .SortByColumns("index"));

        if (!resp.IsValid)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? "Errore nel recupero degli indici");

        var indices = resp.Records.Select(r => new IndexInfo
        {
            Name = r.Index ?? string.Empty,
            DocsCount = long.TryParse(r.DocsCount, out var d) ? d : 0,
            StoreSizeBytes = ParseBytes(r.StoreSize),
            Status = r.Status ?? string.Empty,
            Health = r.Health ?? string.Empty,
            PrimaryShards = int.TryParse(r.Primary, out var p) ? p : 0,
            ReplicaShards = int.TryParse(r.Replica, out var rp) ? rp : 0
        }).ToList();

        // Prova a recuperare i conteggi logici tramite aggregazione
        try
        {
            var logicalStats = await _client!.LowLevel.SearchAsync<StringResponse>(PostData.String(
                "{\"size\":0,\"aggs\":{\"counts_per_index\":{\"terms\":{\"field\":\"_index\",\"size\":5000}}}}"));

            if (logicalStats.Success)
            {
                var jObj = JObject.Parse(logicalStats.Body);
                var buckets = jObj["aggregations"]?["counts_per_index"]?["buckets"]?.Children<JObject>();
                if (buckets != null)
                {
                    var counts = buckets.Cast<JObject>().ToDictionary(
                        b => b["key"]?.ToString() ?? "", 
                        b => (long?)b["doc_count"] ?? 0L);
                    foreach (var idx in indices)
                    {
                        if (counts.TryGetValue(idx.Name, out var logicalCount))
                            idx.DocsCount = logicalCount;
                        else
                            idx.DocsCount = 0;
                    }
                }
            }
        }
        catch { /* ignore logical count errors */ }

        return indices;
    }

    public async Task<SearchResult> SearchAsync(string indexName, string queryJson, int from = 0, int size = 20)
    {
        EnsureConnected();

        var requestBody = new JObject
        {
            ["from"] = from,
            ["size"] = size,
            ["track_total_hits"] = true
        };

        var userQuery = JObject.Parse(string.IsNullOrWhiteSpace(queryJson)
            ? "{\"query\":{\"match_all\":{}}}"
            : queryJson);

        foreach (var prop in userQuery.Properties())
        {
            requestBody[prop.Name] = prop.Value;
        }

        var resp = await _client!.LowLevel.SearchAsync<StringResponse>(
            indexName,
            PostData.String(requestBody.ToString(Formatting.None)));

        if (!resp.Success)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.Body);

        var jObj = JObject.Parse(resp.Body);
        var hits = jObj["hits"];
        var docs = hits?["hits"]?.Children<JObject>().Select(h => new DocumentResult
        {
            Id = h["_id"]?.ToString() ?? string.Empty,
            Index = h["_index"]?.ToString() ?? string.Empty,
            Source = h["_source"]?.ToString(Formatting.Indented) ?? "{}",
            Score = h["_score"]?.Value<float>() ?? 0f
        }).ToList() ?? new();

        var total = ParseTotalHits(hits?["total"], docs.Count);
        var took = jObj["took"]?.Value<double>() ?? 0;

        return new SearchResult { Total = total, TookMs = took, Documents = docs };
    }

    public async Task<string> GetDocumentAsync(string indexName, string id)
    {
        EnsureConnected();
        var resp = await _client!.LowLevel.GetAsync<StringResponse>(indexName, id);
        if (!resp.Success)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.Body);
        var jObj = JObject.Parse(resp.Body);
        return jObj["_source"]?.ToString(Formatting.Indented) ?? "{}";
    }

    public async Task UpdateDocumentAsync(string indexName, string id, string jsonBody)
    {
        EnsureConnected();
        var payload = $"{{\"doc\":{jsonBody}}}";
        var resp = await _client!.LowLevel.UpdateAsync<StringResponse>(indexName, id, PostData.String(payload));
        if (!resp.Success)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.Body);
    }

    public async Task DeleteDocumentAsync(string indexName, string id)
    {
        EnsureConnected();
        var resp = await _client!.LowLevel.DeleteAsync<StringResponse>(indexName, id);
        if (!resp.Success)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.Body);
    }

    public async Task CreateIndexAsync(string indexName, int shards = 1, int replicas = 1)
    {
        EnsureConnected();
        var resp = await _client!.Indices.CreateAsync(indexName, c => c
            .Settings(s => s
                .NumberOfShards(shards)
                .NumberOfReplicas(replicas)));
        if (!resp.IsValid)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.ServerError?.ToString());
    }

    public async Task DeleteIndexAsync(string indexName)
    {
        EnsureConnected();
        var resp = await _client!.Indices.DeleteAsync(indexName);
        if (!resp.IsValid)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.ServerError?.ToString());
    }

    public async Task<string> GetMappingAsync(string indexName)
    {
        EnsureConnected();
        var resp = await _client!.LowLevel.Indices.GetMappingAsync<StringResponse>(indexName);
        if (!resp.Success)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.Body);
        return JObject.Parse(resp.Body).ToString(Formatting.Indented);
    }

    public async Task<string> GetIndexSettingsAsync(string indexName)
    {
        EnsureConnected();
        var resp = await _client!.LowLevel.Indices.GetSettingsAsync<StringResponse>(indexName);
        if (!resp.Success)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.Body);
        return JObject.Parse(resp.Body).ToString(Formatting.Indented);
    }

    public async Task<string> ExecuteRawQueryAsync(string indexName, string queryJson)
    {
        EnsureConnected();
        var resp = await _client!.LowLevel.SearchAsync<StringResponse>(indexName, PostData.String(queryJson));
        if (!resp.Success)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.Body);
        return JObject.Parse(resp.Body).ToString(Formatting.Indented);
    }

    private void EnsureConnected()
    {
        if (_client == null)
            throw new InvalidOperationException("Non connesso a nessun cluster OpenSearch.");
    }

    private static long ParseBytes(string? sizeStr)
    {
        if (string.IsNullOrWhiteSpace(sizeStr)) return 0;
        sizeStr = sizeStr.Trim().ToLowerInvariant();
        if (sizeStr.EndsWith("gb")) return (long)(double.Parse(sizeStr[..^2]) * 1024 * 1024 * 1024);
        if (sizeStr.EndsWith("mb")) return (long)(double.Parse(sizeStr[..^2]) * 1024 * 1024);
        if (sizeStr.EndsWith("kb")) return (long)(double.Parse(sizeStr[..^2]) * 1024);
        if (sizeStr.EndsWith("b")) return long.TryParse(sizeStr[..^1], out var b) ? b : 0;
        return 0;
    }

    private static long ParseTotalHits(JToken? totalToken, int fallbackCount)
    {
        if (totalToken == null)
            return fallbackCount;

        if (totalToken.Type == JTokenType.Integer)
            return (long?)totalToken ?? fallbackCount;

        if (totalToken.Type == JTokenType.Object)
            return (long?)totalToken["value"] ?? fallbackCount;

        return fallbackCount;
    }
}
