using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSearchGUI.Services;

namespace OpenSearchGUI.ViewModels;

public partial class QueryViewModel : BaseViewModel
{
    private readonly OpenSearchService _service;

    [ObservableProperty] private string _indexName = string.Empty;
    [ObservableProperty] private string _queryJson = "{\n  \"query\": {\n    \"match_all\": {}\n  }\n}";
    [ObservableProperty] private string _resultJson = string.Empty;

    public QueryViewModel(OpenSearchService service)
    {
        _service = service;
    }

    [RelayCommand]
    private async Task ExecuteQueryAsync()
    {
        if (string.IsNullOrWhiteSpace(IndexName))
        {
            SetStatus("Seleziona prima un indice dalla barra laterale", true);
            return;
        }
        IsBusy = true;
        ResultJson = string.Empty;
        try
        {
            ResultJson = await _service.ExecuteRawQueryAsync(IndexName, QueryJson);
            SetStatus("Query eseguita con successo");
        }
        catch (Exception ex)
        {
            ResultJson = ex.Message;
            SetStatus(ex.Message, true);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void FormatQuery()
    {
        try
        {
            var jObj = Newtonsoft.Json.Linq.JToken.Parse(QueryJson);
            QueryJson = jObj.ToString(Newtonsoft.Json.Formatting.Indented);
        }
        catch { /* lascia invariato */ }
    }

    [RelayCommand]
    private void ClearQuery()
    {
        QueryJson = "{\n  \"query\": {\n    \"match_all\": {}\n  }\n}";
        ResultJson = string.Empty;
    }
}
