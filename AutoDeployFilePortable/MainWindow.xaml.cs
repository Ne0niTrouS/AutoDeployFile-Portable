using System.Windows;
using System.Windows.Input;
using AutoDeployFilePortable.ViewModels;
namespace AutoDeployFilePortable;
public partial class MainWindow : Window
{
    readonly MainViewModel _viewModel = new();
    public MainWindow() { InitializeComponent(); DataContext = _viewModel; }
    void DropZone_DragOver(object sender, System.Windows.DragEventArgs e) => e.Effects = e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None;
    async void DropZone_Drop(object sender, System.Windows.DragEventArgs e) => await _viewModel.HandleDropAsync(e.Data);
    void SavedTargets_DropDownOpened(object sender, EventArgs e) => _viewModel.ResetTargetSearch();
}
