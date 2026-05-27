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
                .RequestTimeout(TimeSpan.FromSeconds(60));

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

    public async Task IndexDocumentAsync(string indexName, string jsonBody, string? id = null)
    {
        EnsureConnected();
        StringResponse resp;
        var p = new IndexRequestParameters { Refresh = Refresh.True };
        if (string.IsNullOrWhiteSpace(id))
            resp = await _client!.LowLevel.IndexAsync<StringResponse>(indexName, PostData.String(jsonBody), p);
        else
            resp = await _client!.LowLevel.IndexAsync<StringResponse>(indexName, id, PostData.String(jsonBody), p);

        if (!resp.Success)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.Body);
    }

    public async Task UpdateDocumentAsync(string indexName, string id, string jsonBody)
    {
        EnsureConnected();
        var payload = $"{{\"doc\":{jsonBody}}}";
        var p = new UpdateRequestParameters { Refresh = Refresh.True };
        var resp = await _client!.LowLevel.UpdateAsync<StringResponse>(indexName, id, PostData.String(payload), p);
        if (!resp.Success)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.Body);
    }

    public async Task DeleteDocumentAsync(string indexName, string id)
    {
        EnsureConnected();
        var p = new DeleteRequestParameters { Refresh = Refresh.True };
        var resp = await _client!.LowLevel.DeleteAsync<StringResponse>(indexName, id, p);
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

    public async Task<bool> IndexExistsAsync(string indexName)
    {
        EnsureConnected();
        var resp = await _client!.Indices.ExistsAsync(indexName);
        return resp.Exists;
    }

    public async Task<string> GetMappingAsync(string indexName)
    {
        EnsureConnected();
        var resp = await _client!.LowLevel.Indices.GetMappingAsync<StringResponse>(indexName);
        if (!resp.Success)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.Body);

        var jObj = JObject.Parse(resp.Body);
        // OpenSearch restituisce { "nome_indice": { "mappings": { ... } } }
        // Estraiamo solo il contenuto di "mappings" per facilitare l'editing e il salvataggio
        var mapping = jObj[indexName]?["mappings"] ?? jObj.First?.First?["mappings"] ?? jObj;

        return mapping.ToString(Formatting.Indented);
    }

    public async Task UpdateMappingAsync(string indexName, string mappingJson)
    {
        EnsureConnected();
        var resp = await _client!.LowLevel.Indices.PutMappingAsync<StringResponse>(indexName, PostData.String(mappingJson));
        if (!resp.Success)
        {
            var errorInfo = !string.IsNullOrWhiteSpace(resp.Body) ? resp.Body : resp.OriginalException?.Message ?? "Errore sconosciuto";
            throw new InvalidOperationException($"Errore aggiornamento mapping: {errorInfo}");
        }
    }

    public async Task RefreshIndexAsync(string indexName)
    {
        EnsureConnected();
        await _client!.LowLevel.Indices.RefreshAsync<StringResponse>(indexName);
    }

    /// <summary>
    /// Restituisce il numero di documenti che contengono almeno uno dei campi specificati (per path, es. "properties.d").
    /// Il path viene normalizzato rimuovendo il prefisso "properties." ricorsivo per ottenere il nome del campo OpenSearch.
    /// </summary>
    public async Task<long> CountDocumentsWithFieldAsync(string indexName, string fieldPath)
    {
        EnsureConnected();
        // Normalizza il path: rimuove i segmenti "properties" lasciando solo i nomi campo
        var parts = fieldPath.Split('.').Where(p => p != "properties").ToArray();
        var osField = string.Join(".", parts);

        var query = $"{{\"query\":{{\"exists\":{{\"field\":\"{osField}\"}}}}}}";
        var resp = await _client!.LowLevel.CountAsync<StringResponse>(indexName, PostData.String(query));
        if (!resp.Success) return 0;
        return JObject.Parse(resp.Body)["count"]?.Value<long>() ?? 0;
    }

    public async Task ReindexAsync(string source, string target)
    {
        EnsureConnected();
        var resp = await _client!.ReindexOnServerAsync(r => r
            .Source(s => s.Index(source))
            .Destination(d => d.Index(target))
            .WaitForCompletion(true)
        );

        if (!resp.IsValid)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.DebugInformation);
    }

    public async Task CreateIndexWithMappingAsync(string indexName, string mappingJson, JToken settings)
    {
        EnsureConnected();
        var body = new JObject();
        body["mappings"] = JObject.Parse(mappingJson);
        body["settings"] = settings;

        var resp = await _client!.LowLevel.Indices.CreateAsync<StringResponse>(indexName, PostData.String(body.ToString(Formatting.None)));
        if (!resp.Success)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.Body);
    }

    public async Task ExportDocumentsAsync(string indexName, System.IO.Stream outputStream, Action<long>? onProgress = null)
    {
        EnsureConnected();
        using var writer = new System.IO.StreamWriter(outputStream);

        // Usiamo il LowLevel client per evitare problemi di deserializzazione del client ad alto livello (es. hits.total come oggetto o numero)
        var searchResponse = await _client!.LowLevel.SearchAsync<StringResponse>(
            indexName, 
            PostData.String("{\"size\":1000,\"query\":{\"match_all\":{}}}"), 
            new OpenSearch.Net.SearchRequestParameters { Scroll = TimeSpan.FromMinutes(1) });

        if (!searchResponse.Success)
            throw new InvalidOperationException(searchResponse.OriginalException?.Message ?? searchResponse.Body);

        var jObj = JObject.Parse(searchResponse.Body);
        long exported = 0;
        var scrollId = jObj["_scroll_id"]?.ToString();
        var hitsList = jObj["hits"]?["hits"]?.Children<JObject>().ToList();

        while (hitsList != null && hitsList.Count > 0)
        {
            foreach (var hit in hitsList)
            {
                var source = hit["_source"];
                if (source != null)
                {
                    await writer.WriteLineAsync(source.ToString(Formatting.None));
                    exported++;
                }
            }
            onProgress?.Invoke(exported);

            if (string.IsNullOrEmpty(scrollId)) break;

            var scrollResponse = await _client!.LowLevel.ScrollAsync<StringResponse>(
                PostData.String($"{{\"scroll\":\"1m\",\"scroll_id\":\"{scrollId}\"}}"));

            if (!scrollResponse.Success) break;

            jObj = JObject.Parse(scrollResponse.Body);
            scrollId = jObj["_scroll_id"]?.ToString();
            hitsList = jObj["hits"]?["hits"]?.Children<JObject>().ToList();
        }

        if (!string.IsNullOrEmpty(scrollId))
        {
            await _client!.LowLevel.ClearScrollAsync<StringResponse>(
                PostData.String($"{{\"scroll_id\":[\"{scrollId}\"]}}"));
        }

        await writer.FlushAsync();
    }

    public async Task ImportDocumentsAsync(string indexName, System.IO.Stream inputStream, Action<long>? onProgress = null)
    {
        EnsureConnected();
        using var reader = new System.IO.StreamReader(inputStream);
        var batch = new List<string>();
        long imported = 0;

        while (!reader.EndOfStream)
        {
            var line = await reader.ReadLineAsync();
            if (string.IsNullOrWhiteSpace(line)) continue;
            
            batch.Add(line);

            if (batch.Count >= 1000)
            {
                await SendBulkAsync(indexName, batch);
                imported += batch.Count;
                onProgress?.Invoke(imported);
                batch.Clear();
            }
        }

        if (batch.Any())
        {
            await SendBulkAsync(indexName, batch);
            imported += batch.Count;
            onProgress?.Invoke(imported);
        }
    }

    private async Task SendBulkAsync(string indexName, List<string> jsonDocuments)
    {
        var bulkBody = new List<string>();
        foreach (var doc in jsonDocuments)
        {
            bulkBody.Add(JsonConvert.SerializeObject(new { index = new { _index = indexName } }));
            bulkBody.Add(doc);
        }

        var resp = await _client!.LowLevel.BulkAsync<StringResponse>(PostData.MultiJson(bulkBody));
        if (!resp.Success)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.Body);
    }

    public async Task<JToken> GetRawIndexSettingsAsync(string indexName)
    {
        EnsureConnected();
        var resp = await _client!.LowLevel.Indices.GetSettingsAsync<StringResponse>(indexName);
        if (!resp.Success)
            throw new InvalidOperationException(resp.OriginalException?.Message ?? resp.Body);

        var jObj = JObject.Parse(resp.Body);
        var settings = jObj[indexName]?["settings"] ?? jObj.First?.First?["settings"] ?? new JObject();

        // Rimuoviamo settings creati internamente che non possono essere inclusi nel create
        if (settings is JObject sObj)
        {
            if (sObj["index"] != null)
            {
                var indexPart = sObj["index"] as JObject;
                if (indexPart != null)
                {
                    indexPart.Remove("creation_date");
                    indexPart.Remove("uuid");
                    indexPart.Remove("version");
                    indexPart.Remove("provided_name");
                    indexPart.Remove("creation_date_string");
                }
            }
        }

        return settings;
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

    public async Task<long> GetTotalDocsCountAsync(string indexName)
    {
        EnsureConnected();
        var resp = await _client!.CountAsync<DocumentResult>(c => c.Index(indexName));
        return resp.Count;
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
