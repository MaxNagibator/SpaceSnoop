using KeepShell.Views.Controls;
using MahApps.Metro.IconPacks;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SpaceSnoop.Wpf.Views;

public static class IconGeometry
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.RegisterAttached(
        "Kind",
        typeof(PackIconLucideKind),
        typeof(IconGeometry),
        new(PackIconLucideKind.None, OnKindChanged));

    public static PackIconLucideKind GetKind(DependencyObject element)
    {
        return (PackIconLucideKind)element.GetValue(KindProperty);
    }

    public static void SetKind(DependencyObject element, PackIconLucideKind value)
    {
        element.SetValue(KindProperty, value);
    }

    public static Geometry Get(PackIconLucideKind kind)
    {
        return IconCatalog.Get(kind);
    }

    private static void OnKindChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Path path && e.NewValue is PackIconLucideKind kind)
        {
            path.Data = Get(kind);
        }
    }
}

[MarkupExtensionReturnType(typeof(Geometry))]
public sealed class IconGeometryExtension : MarkupExtension
{
    public IconGeometryExtension()
    {
    }

    public IconGeometryExtension(PackIconLucideKind kind)
    {
        Kind = kind;
    }

    [ConstructorArgument("kind")]
    public PackIconLucideKind Kind { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        return IconGeometry.Get(Kind);
    }
}
