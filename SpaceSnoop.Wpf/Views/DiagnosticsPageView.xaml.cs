using System.Windows.Controls;

namespace SpaceSnoop.Wpf.Views;

public partial class DiagnosticsPageView : UserControl
{
    public DiagnosticsPageView()
    {
        InitializeComponent();
        IsVisibleChanged += OnVisibleChanged;
    }

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (DataContext is DiagnosticsPageViewModel vm)
        {
            vm.SetPageActive(IsVisible);
        }
    }
}
