using System.Windows.Controls;
using System.Windows.Input;
using OpenSearchGUI.Models;
using OpenSearchGUI.ViewModels;

namespace OpenSearchGUI.Views;

public partial class IndexView : UserControl
{
    public IndexView()
    {
        InitializeComponent();
        DataContextChanged += (s, e) =>
        {
            if (e.NewValue is IndexViewModel vm)
            {
                vm.OnOpenExternalEditorRequested += Vm_OnOpenExternalEditorRequested;
            }
        };
    }

    private void Vm_OnOpenExternalEditorRequested(object? sender, System.EventArgs e)
    {
        if (DataContext is IndexViewModel vm)
        {
            var editor = new Dialogs.ExternalQueryEditor(vm.AdvancedSearchText);
            editor.Owner = System.Windows.Window.GetWindow(this);
            if (editor.ShowDialog() == true)
            {
                vm.AdvancedSearchText = editor.QueryText;
                if (vm.UseAdvancedQuery)
                {
                    vm.SearchText = editor.QueryText;
                }
            }
        }
    }

    private void OnDocumentListItemClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem item && item.DataContext is DocumentResult doc)
        {
            if (DataContext is IndexViewModel vm)
                vm.SelectDocumentCommand.Execute(doc);
        }
    }
}
