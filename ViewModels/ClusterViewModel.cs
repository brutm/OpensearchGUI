using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSearchGUI.Models;
using OpenSearchGUI.Services;

namespace OpenSearchGUI.ViewModels;

public partial class ClusterViewModel : BaseViewModel
{
    private readonly OpenSearchService _service;

    [ObservableProperty] private ClusterHealth? _health;

    public ClusterViewModel(OpenSearchService service)
    {
        _service = service;
    }

    public async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            Health = await _service.GetClusterHealthAsync();
            SetStatus(string.Format(GetStr("StrClusterStatusFormat"), Health.ClusterName, Health.Status));
        }
        catch (Exception ex) { SetStatus(ex.Message, true); }
        finally { IsBusy = false; }
    }

    private string GetStr(string key) => System.Windows.Application.Current.FindResource(key) as string ?? key;

    [RelayCommand]
    private async Task RefreshAsync() => await LoadAsync();
}
