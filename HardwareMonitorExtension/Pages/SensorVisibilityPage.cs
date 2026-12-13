using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension.Pages;

internal sealed partial class SensorVisibilityPage : ListPage
{
    private readonly SensorVisibilityStore _store;
    private readonly SensorView? _view;
    private readonly SensorVisibilityPage[] _views;

    public SensorVisibilityPage(SensorVisibilityStore store, SensorView? view = null)
    {
        _store = store;
        _view = view;
        _views = view is null ? Enum.GetValues<SensorView>().Select(v => new SensorVisibilityPage(store, v)).ToArray() : [];
        Title = view is null ? "Sensor visibility" : $"Sensor visibility: {ViewName(view.Value)}";
        Name = "Configure sensor visibility";
        Icon = new IconInfo("☑");
        PlaceholderText = "Find visibility settings";
        store.CatalogChanged += OnChanged;
        store.Changed += OnChanged;
    }

    private void OnChanged(object? sender, EventArgs args) => RaiseItemsChanged();
    public static string ViewName(SensorView view) => view switch
    {
        SensorView.CommandPalette => "Command Palette",
        SensorView.Dock => "Dock widgets",
        _ => "Web dashboard",
    };
    public static string TypeName(VisibilitySensorType type) => type switch
    {
        VisibilitySensorType.ClockSpeed => "Clock Speed",
        VisibilitySensorType.FanSpeed => "Fan Speed",
        VisibilitySensorType.DataTransferRate => "Data Transfer Rate",
        _ => type.ToString(),
    };

    public override IListItem[] GetItems()
    {
        if (_view is null)
            return _views.Select(page => (IListItem)new ListItem(page)
            { Title = ViewName(page._view!.Value), Subtitle = "Hardware categories, sensor types, individual sensors and bulk actions" }).ToArray();

        var view = _view.Value;
        var items = new List<IListItem>
        {
            new ListItem(new VisibilityActionCommand("Select All", () => _store.SelectAll(view))),
            new ListItem(new VisibilityActionCommand("Deselect All", () => _store.DeselectAll(view))),
            new ListItem(new VisibilityActionCommand("Restore Defaults", () => _store.RestoreDefaults(view))),
        };
        if (_store.LoadError is { } error)
            items.Add(new ListItem(new NoOpCommand()) { Title = "Visibility preferences need attention", Subtitle = error });
        var rules = Enum.GetValues<HardwareCategory>().Select(c => (SensorVisibilityStore.CategoryKey(c), c.ToString(), "Hardware category"))
            .Concat(Enum.GetValues<VisibilitySensorType>().Select(t => (SensorVisibilityStore.TypeKey(t), TypeName(t), "Sensor type")));
        items.Add(new ListItem(BuildSettings(_store, view, rules).SettingsPage)
        { Title = "Hardware categories and sensor types", Subtitle = "A sensor is shown when its category, type and individual toggle are all enabled." });

        foreach (var category in _store.Catalog.GroupBy(s => s.Category).OrderBy(g => g.Key))
        {
            foreach (var device in category.GroupBy(s => s.HardwareId).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var sensors = device.OrderBy(s => s.Name, StringComparer.Ordinal).Select(s =>
                    (SensorVisibilityStore.SensorKey(s.Id), s.Name, $"{TypeName(s.Type)} · {s.Id}"));
                items.Add(new ListItem(BuildSettings(_store, view, sensors).SettingsPage)
                {
                    Title = $"{category.Key} · {device.First().HardwareName}",
                    Subtitle = $"{device.Key} · Individual sensors (including remembered hardware)",
                });
            }
        }
        return items.ToArray();
    }

    internal static Settings BuildSettings(SensorVisibilityStore store, SensorView view,
        IEnumerable<(string Key, string Label, string Description)> rules)
    {
        var settings = new Settings();
        var toggles = rules.Select(rule => (rule.Key, Toggle: new ToggleSetting(rule.Key,
            rule.Label, rule.Description, store.Enabled(view, rule.Key)))).ToArray();
        foreach (var (_, toggle) in toggles) settings.Add(toggle);
        var previous = toggles.ToDictionary(t => t.Key, t => t.Toggle.Value, StringComparer.Ordinal);
        settings.SettingsChanged += (_, _) =>
        {
            var changes = toggles.Where(t => previous[t.Key] != t.Toggle.Value)
                .Select(t => (t.Key, t.Toggle.Value)).ToArray();
            store.Set(view, changes);
            foreach (var (key, enabled) in changes) previous[key] = enabled;
        };
        return settings;
    }
}

internal sealed partial class VisibilityActionCommand : InvokableCommand
{
    private readonly Action _action;
    public VisibilityActionCommand(string name, Action action) { Name = name; _action = action; }
    public override CommandResult Invoke()
    {
        _action();
        return CommandResult.KeepOpen();
    }
}
