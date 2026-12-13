// Copyright (c) HardwareMonitor. MIT license.
// Uses the native FormContent and SVG chart pattern from PowerToys v0.102 Performance Monitor (MIT).
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using Windows.Foundation;

namespace HardwareMonitorExtension.Pages;

internal sealed partial class TemperatureGraphPage : OnLoadContentPage, IDisposable
{
    private readonly SensorHub _hub;
    private readonly TemperatureGraphSession _session = new();
    private readonly TemperatureForm _form;
    private readonly Lock _gate = new();
    private string? _focusedId;
    internal TemperatureGraphPage(SensorHub hub, SensorsListPage modes, SensorsListPage custom, SensorsListPage hidden)
    {
        _hub = hub;
        Title = "Temperatures"; Name = "Open temperatures"; Icon = TemperatureIcons.CPU;
        _form = new TemperatureForm(HandleAction);
        Update(false);
        _form.TemplateJson = Template;
        Commands =
        [
            new CommandContextItem(new TemperatureAction("Previous sensor", () => Move(-1))) { Icon = new IconInfo("\uE72B") },
            new CommandContextItem(new TemperatureAction("Next sensor", () => Move(1))) { Icon = new IconInfo("\uE72A") },
            new CommandContextItem(modes), new CommandContextItem(custom), new CommandContextItem(hidden),
            new CommandContextItem(new TemperatureAction("Open Task Manager", () => Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }))),
        ];
        _hub.SnapshotUpdated += OnSnapshot;
    }
    public override IContent[] GetContent() => [_form];
    protected override void Loaded()
    {
        lock (_gate) { _session.Open(); _form.TemplateJson = Template; Update(true); }
    }
    protected override void Unloaded()
    {
        lock (_gate) { _session.Close(); Update(false); }
    }
    private void OnSnapshot(object? sender, EventArgs args)
    {
        lock (_gate) if (_session.Active) Update(ReferenceEquals(sender, _hub));
    }
    private void Move(int offset)
    {
        lock (_gate)
        {
            var sensors = TemperatureSelection.Visible(_hub.Snapshot, _hub.Preferences.Value);
            if (sensors.Count == 0) return;
            var index = sensors.ToList().FindIndex(s => s.Id == _focusedId);
            _focusedId = sensors[(Math.Max(index, 0) + offset + sensors.Count) % sensors.Count].Id;
            if (_session.Active) Update(false);
        }
    }
    private CommandResult HandleAction(string inputs, string data)
    {
        try
        {
            var action = JsonNode.Parse(data);
            var values = JsonNode.Parse(string.IsNullOrEmpty(inputs) ? "{}" : inputs);
            var kind = action?["action"]?.GetValue<string>();
            var catalog = TemperatureSelection.Catalog(_hub.Snapshot);
            var id = action?["id"]?.GetValue<string>();
            var sensor = TemperatureSelection.Restorable(_hub.Snapshot).FirstOrDefault(s => s.Id == id);
            switch (kind)
            {
                case "hide" when sensor is not null: _hub.Preferences.SetHidden(sensor, true, catalog); break;
                case "show" when sensor is not null: _hub.Preferences.SetHidden(sensor, false, catalog); break;
                case "restore": _hub.Preferences.Update(_hub.Preferences.Value with { HiddenSensorIds = [] }); break;
                case "defaults": _hub.Preferences.RestoreDefaults(); break;
                case "previous": Move(-1); break;
                case "next": Move(1); break;
                case "mode":
                    var mode = values?["mode"]?.GetValue<string>();
                    if (mode is not null && TemperatureSelection.AvailableModes(_hub.Snapshot).Contains(mode)) _hub.Preferences.Update(_hub.Preferences.Value with { Mode = mode });
                    break;
            }
        }
        catch (JsonException) { }
        return CommandResult.KeepOpen();
    }
    private void Update(bool sample)
    {
        var preferences = _hub.Preferences.Value;
        var snapshot = _hub.Snapshot;
        var catalog = TemperatureSelection.Catalog(snapshot);
        var sensors = TemperatureSelection.Visible(snapshot, preferences);
        if (sample) _session.Sample(sensors);
        var focused = sensors.FirstOrDefault(s => s.Id == _focusedId) ?? (sensors.Count > 0 ? sensors[0] : null);
        _focusedId = focused?.Id;
        var modes = TemperatureSelection.AvailableModes(snapshot);
        var hidden = TemperatureSelection.Restorable(snapshot)
            .Where(s => TemperatureSelection.Matches(s.Id, catalog, preferences.HiddenSensorIds, preferences.SensorLabels)).ToArray();
        _form.DataJson = JsonSerializer.Serialize(new
        {
            hasModes = modes.Length > 0,
            modes = modes.Select(mode => new { title = TemperatureSelection.ModeLabel(mode), value = mode }).ToArray(),
            mode = modes.Contains(preferences.Mode) ? preferences.Mode : modes.FirstOrDefault() ?? "",
            showGraph = focused is not null,
            focusedLabel = focused?.Label ?? "",
            focusedValue = focused is null ? "" : TemperatureSelection.Format(focused.Celsius, preferences),
            focusedColor = focused is null ? "Default" : TemperatureSelection.Color(focused.Celsius, preferences),
            graphUrl = focused is null ? "" : TemperatureChart.CreateImageUrl(_session.Values(focused.Id)),
            graphCaption = $"While this card is open · up to 60 samples · {(preferences.Fahrenheit ? "32–302°F" : "0–150°C")}",
            status = catalog.Count == 0 ? _hub.Status : "All sensors hidden — Restore",
            fallback = catalog.Count > 0 && TemperatureSelection.Candidates(snapshot, preferences).Count == 0,
            sensors = sensors.Select(sensor => new { id = sensor.Id, label = sensor.Label, value = TemperatureSelection.Format(sensor.Celsius, preferences), color = TemperatureSelection.Color(sensor.Celsius, preferences) }).ToArray(),
            hiddenCount = hidden.Length,
            hidden = hidden.Select(sensor => new { id = sensor.Id, label = "+ " + sensor.Label }).ToArray(),
        });
    }
    public void Dispose() { _hub.SnapshotUpdated -= OnSnapshot; lock (_gate) _session.Close(); }

    private const string Template = """
        {
          "type": "AdaptiveCard", "version": "1.5", "body": [
            { "type": "Input.ChoiceSet", "$when": "${hasModes}", "id": "mode", "label": "Temperature source", "value": "${mode}", "choices": "${modes}" },
            { "type": "ActionSet", "$when": "${hasModes}", "actions": [{ "type": "Action.Submit", "title": "Apply source", "data": { "action": "mode" } }] },
            { "type": "TextBlock", "$when": "${fallback}", "text": "Selected source unavailable; showing a fallback. Your saved selection is retained.", "wrap": true, "isSubtle": true },
            { "type": "Container", "$when": "${showGraph}", "items": [
              { "type": "TextBlock", "text": "${focusedLabel}", "size": "Large", "weight": "Bolder", "wrap": true },
              { "type": "TextBlock", "text": "${focusedValue}", "size": "ExtraLarge", "color": "${focusedColor}" },
              { "type": "Image", "url": "${graphUrl}", "height": "150px", "width": "468px", "horizontalAlignment": "Center", "altText": "Live temperature graph" },
              { "type": "TextBlock", "text": "${graphCaption}", "isSubtle": true, "wrap": true },
              { "type": "ActionSet", "actions": [
                { "type": "Action.Submit", "title": "← Previous sensor", "associatedInputs": "none", "data": { "action": "previous" } },
                { "type": "Action.Submit", "title": "Next sensor →", "associatedInputs": "none", "data": { "action": "next" } }
              ] }
            ] },
            { "type": "TextBlock", "$when": "${!showGraph}", "text": "${status}", "wrap": true },
            { "type": "ColumnSet", "$data": "${sensors}", "columns": [
              { "type": "Column", "width": "stretch", "items": [{ "type": "TextBlock", "text": "${label}  ${value}", "wrap": true, "color": "${color}" }] },
              { "type": "Column", "width": "auto", "items": [{ "type": "ActionSet", "actions": [{ "type": "Action.Submit", "title": "Hide", "associatedInputs": "none", "data": { "action": "hide", "id": "${id}" } }] }] }
            ] },
            { "type": "TextBlock", "$when": "${hiddenCount > 0}", "text": "Hidden (${hiddenCount}) — click a sensor to show it", "wrap": true },
            { "type": "ActionSet", "$data": "${hidden}", "actions": [{ "type": "Action.Submit", "title": "${label}", "associatedInputs": "none", "data": { "action": "show", "id": "${id}" } }] },
            { "type": "ActionSet", "$when": "${hiddenCount > 0 || !showGraph}", "actions": [{ "type": "Action.Submit", "title": "Restore hidden sensors", "associatedInputs": "none", "data": { "action": "restore" } }] },
            { "type": "ActionSet", "actions": [{ "type": "Action.Submit", "title": "Restore defaults", "associatedInputs": "none", "data": { "action": "defaults" } }] }
          ]
        }
        """;
}

internal sealed partial class TemperatureForm(Func<string, string, ICommandResult> submit) : FormContent
{
    public override ICommandResult SubmitForm(string inputs, string data) => submit(inputs, data);
    public override ICommandResult SubmitForm(string inputs) => submit(inputs, inputs);
}

/// <summary>PowerToys' native page activation pattern: the host subscribes only while displaying the card.</summary>
internal abstract partial class OnLoadContentPage : ContentPage, INotifyItemsChanged
{
    private readonly Lock _loadGate = new();
    private TypedEventHandler<object, IItemsChangedEventArgs>? _handlers;
    protected abstract void Loaded();
    protected abstract void Unloaded();
    public new event TypedEventHandler<object, IItemsChangedEventArgs> ItemsChanged
    {
        add
        {
            lock (_loadGate)
            {
                var wasLoaded = _handlers is not null;
                _handlers += value;
                if (!wasLoaded) Loaded();
            }
        }
        remove
        {
            lock (_loadGate)
            {
                _handlers -= value;
                if (_handlers is null) Unloaded();
            }
        }
    }
}
