using System.Reflection;
using Avalonia;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Services;

/// <summary>
/// XAML-side translation: <c>Text="{i18n:Tr home.facts.title}"</c>. The catalog
/// key is written in the XAML where the text used to be, so a missing translation
/// shows up as the key (Loc.T's fallback) instead of silently dropping the label.
///
/// <para>
/// The extension does not just return a string: it remembers the target object and
/// property (weakly) and re-applies the translation when <see cref="Loc.Changed"/>
/// fires. That is what lets a running window switch 简体 / English / 繁體 without
/// being rebuilt — static XAML text is the one thing a page re-render cannot
/// repaint.
/// </para>
/// <para>
/// The table is weak on purpose. Rows inside a <c>DataTemplate</c> are created and
/// discarded on every refresh, and a plain <c>Loc.Changed +=</c> per row would keep
/// every discarded row alive until the process ends. One static handler walks the
/// live targets instead, and dead ones are pruned as new ones register.
/// </para>
/// </summary>
public sealed class TrExtension : MarkupExtension
{
    private const int PruneThreshold = 256;

    private sealed record Entry(string Key, WeakReference<object> Target, object Property);

    private static readonly List<Entry> Entries = [];
    private static readonly object Gate = new();
    private static bool _hooked;
    private static int _registeredSincePrune;

    public TrExtension()
    {
    }

    public TrExtension(string key) => Key = key;

    /// <summary>Catalog key, e.g. <c>nodes.empty.title</c>.</summary>
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        string value = Loc.T(Key);

        if (serviceProvider.GetService(typeof(IProvideValueTarget)) is not IProvideValueTarget target)
        {
            return value;
        }

        if (target.TargetObject is { } instance && target.TargetProperty is { } property)
        {
            Register(Key, instance, property);
        }

        return value;
    }

    private static void Register(string key, object instance, object property)
    {
        lock (Gate)
        {
            Entries.Add(new Entry(key, new WeakReference<object>(instance), property));
            if (!_hooked)
            {
                Loc.Changed += OnLanguageChanged;
                _hooked = true;
            }
            if (++_registeredSincePrune >= PruneThreshold)
            {
                PruneLocked();
            }
        }
    }

    private static void OnLanguageChanged()
    {
        // SetLanguage runs on the UI thread today, but this is a static event, so
        // do not assume it: read the catalog and set properties on the UI thread.
        Dispatcher.UIThread.Post(() =>
        {
            Entry[] live;
            lock (Gate)
            {
                PruneLocked();
                live = [.. Entries];
            }

            foreach (Entry entry in live)
            {
                if (entry.Target.TryGetTarget(out object? instance))
                {
                    Apply(instance, entry.Property, entry.Key);
                }
            }
        });
    }

    private static void PruneLocked()
    {
        Entries.RemoveAll(entry => !entry.Target.TryGetTarget(out _));
        _registeredSincePrune = 0;
    }

    private static void Apply(object instance, object property, string key)
    {
        string text = Loc.T(key);
        switch (property)
        {
            case AvaloniaProperty avalonia when instance is AvaloniaObject target:
                target.SetValue(avalonia, text);
                break;
            case PropertyInfo reflection:
                try
                {
                    reflection.SetValue(instance, text);
                }
                catch (ArgumentException)
                {
                    // A non-string target property (a numeric tag, an enum) has no
                    // business carrying a translation; leave it as the XAML set it.
                }
                break;
        }
    }
}