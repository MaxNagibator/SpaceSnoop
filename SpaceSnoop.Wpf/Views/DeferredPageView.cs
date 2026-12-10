using System.Windows.Data;

namespace SpaceSnoop.Wpf.Views;

public sealed class DeferredPageView : Decorator, IView<DeferredPage>
{
    public DeferredPageView()
    {
        var screen = new KeepShell.Views.Controls.ScreenPresenter { Name = nameof(DeferredPageView) };
        screen.SetBinding(ContentPresenter.ContentProperty, new Binding("DataContext.Content") { Source = this, Mode = BindingMode.OneWay });
        Child = screen;
    }
}
