// {v:Tr Key} in the XAML: the text of Key in the language in use (languages/*.ini), updated when the language
// changes (File > Language).
using System;
using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace CapriceForever.Desktop.Views;

public sealed class TrExtension : MarkupExtension
{
    public TrExtension() { }
    public TrExtension(string key) { Key = key; }

    public string Key { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = Lang.Instance, Mode = BindingMode.OneWay };
}
