using System.Collections.Generic;

namespace OpenSearchGUI.Models;

public class AppSettings
{
    public string GitHubToken { get; set; } = string.Empty;
    public string AiModel { get; set; } = "gpt-4o-mini";

    public static List<string> AvailableModels { get; } = new()
    {
        "gpt-4o-mini",
        "gpt-4o",
        "o1-mini",
        "o1-preview"
    };
}
