// {v:Tr Key} in the XAML: the text of Key in the language in use (languages/*.ini), updated when the language
// changes (File > Language). The binding follows Lang.Changed, without reflection (iOS: native code, NativeAOT).
using System;
using Avalonia;
using Avalonia.Markup.Xaml;

namespace CapriceForever.Desktop.Views;

public sealed class TrExtension : MarkupExtension
{
    public TrExtension()
    {
    }
    public TrExtension(string key)
    {
        Key = key;
    }

    public string Key { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) => new TextOf(Key).ToBinding();

    /// <summary>The text of a key: given at once, then at each change of language.</summary>
    sealed class TextOf : IObservable<string>
    {
        readonly string _key;

        public TextOf(string key)
        {
            _key = key;
        }

        public IDisposable Subscribe(IObserver<string> observer)
        {
            Action changed = () => observer.OnNext(Lang.T(_key));
            Lang.Changed += changed;
            observer.OnNext(Lang.T(_key));
            return new Unsubscribe(() => Lang.Changed -= changed);
        }
    }

    sealed class Unsubscribe : IDisposable
    {
        Action _action;
        public Unsubscribe(Action action)
        {
            _action = action;
        }
        public void Dispose()
        {
            _action?.Invoke();
            _action = null;
        }
    }
}
