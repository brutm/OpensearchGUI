using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OpenSearchGUI.Models;

namespace OpenSearchGUI.Services;

public class AiService
{
    private readonly HttpClient _httpClient;
    private readonly SettingsStorage _settingsStorage;

    public AiService()
    {
        _httpClient = new HttpClient();
        _settingsStorage = new SettingsStorage();
    }

    public async Task<string> GenerateQueryAsync(string prompt, string? indexMapping = null)
    {
        var settings = _settingsStorage.Load();
        if (string.IsNullOrWhiteSpace(settings.GitHubToken))
            throw new InvalidOperationException("Token GitHub Copilot non configurato nelle impostazioni.");

        var request = new HttpRequestMessage(HttpMethod.Post, "https://models.inference.ai.azure.com/chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.GitHubToken);

        var systemPrompt = "Sei un esperto di OpenSearch e Elasticsearch. Genera SOLO il codice JSON della query DSL richiesto dall'utente. " +
                           "Non aggiungere spiegazioni, non usare blocchi di codice markdown, restituisci solo il JSON puro.";

        if (!string.IsNullOrEmpty(indexMapping))
        {
            systemPrompt += $"\n\nUsa questo mapping dell'indice per riferimento:\n{indexMapping}";
        }

        var body = new
        {
            model = settings.AiModel,
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = $"Genera una query DSL per: {prompt}" }
            },
            temperature = 0.1
        };

        request.Content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");

        var response = await _httpClient.SendAsync(request);
        var responseContent = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"Errore API IA ({response.StatusCode}): {responseContent}");
        }

        try
        {
            var jObj = JObject.Parse(responseContent);
            var result = jObj["choices"]?[0]?["message"]?["content"]?.ToString() ?? string.Empty;
            return CleanJsonResponse(result);
        }
        catch (Exception ex)
        {
            throw new Exception("Errore nel parsing della risposta dell'IA: " + ex.Message);
        }
    }

    private string CleanJsonResponse(string raw)
    {
        var clean = raw.Trim();
        if (clean.StartsWith("```json"))
            clean = clean.Substring(7);
        if (clean.StartsWith("```"))
            clean = clean.Substring(3);
        if (clean.EndsWith("```"))
            clean = clean.Substring(0, clean.Length - 3);

        return clean.Trim();
    }

    public async Task<string> GenerateMappingUpdateAsync(string prompt, string currentMapping)
    {
        var settings = _settingsStorage.Load();
        if (string.IsNullOrWhiteSpace(settings.GitHubToken))
            throw new InvalidOperationException("Token GitHub Copilot non configurato nelle impostazioni.");

        var request = new HttpRequestMessage(HttpMethod.Post, "https://models.inference.ai.azure.com/chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.GitHubToken);

        var systemPrompt = "Sei un esperto di OpenSearch e Elasticsearch. " +
                           "Dato il mapping attuale di un indice, proponi una versione aggiornata in base alla richiesta dell'utente. " +
                           "Genera SOLO il codice JSON completo del mapping (comprese le radici se necessario, o solo il blocco properties). " +
                           "Non aggiungere spiegazioni, non usare blocchi di codice markdown, restituisci solo il JSON puro. " +
                           "Assicurati che il JSON sia valido e segua le convenzioni di OpenSearch.";

        var body = new
        {
            model = settings.AiModel,
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = $"Mapping Attuale:\n{currentMapping}\n\nRichiesta Modifica: {prompt}" }
            },
            temperature = 0.1
        };

        request.Content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");

        var response = await _httpClient.SendAsync(request);
        var responseContent = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception($"Errore API IA ({response.StatusCode}): {responseContent}");

        try
        {
            var jObj = JObject.Parse(responseContent);
            var result = jObj["choices"]?[0]?["message"]?["content"]?.ToString() ?? string.Empty;
            return CleanJsonResponse(result);
        }
        catch (Exception ex)
        {
            throw new Exception("Errore nel parsing della risposta dell'IA: " + ex.Message);
        }
    }
}
