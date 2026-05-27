using System.Collections.Generic;

namespace OpenSearchGUI.Models;

public class AppSettings
{
    public string GitHubToken { get; set; } = string.Empty;
    public string AiModel { get; set; } = "gpt-4o-mini";
    public string Language { get; set; } = "en";
    public List<FavoriteQuery> GlobalFavoriteQueries { get; set; } = new();

    public static List<string> AvailableModels { get; } = new()
    {
        "gpt-4o-mini",
        "gpt-4o",
        "o1-mini",
        "o1-preview"
    };
}
