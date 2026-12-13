// Test adapters exercise production Dock/list/provider behavior without loading a native Command Palette host.
using HardwareMonitorExtension.Services;
namespace HardwareMonitorExtension
{
    public sealed class SensorHub : IDisposable
    {
        public TemperatureSnapshot Snapshot { get; private set; } = TemperatureSnapshot.Empty;
        public event EventHandler? SnapshotUpdated;
        public bool Started { get; private set; }
        internal TemperaturePreferencesStore Preferences { get; } = new();
        public string Status { get; private set; } = "Test collector unavailable";
        public SensorHub() => Preferences.Changed += (_, _) => SnapshotUpdated?.Invoke(Preferences, EventArgs.Empty);
        internal void ConfigurePreferences(string path) { Status = "Test preferences: " + Path.GetFileName(path); }
        public void Start() => Started = true;
        public void Publish(params TemperatureReading[] devices)
        {
            Snapshot = new(devices);
            SnapshotUpdated?.Invoke(this, EventArgs.Empty);
        }
        public void Dispose() { }
        public void PublishSnapshot(TemperatureSnapshot snapshot) { Snapshot = snapshot; SnapshotUpdated?.Invoke(this, EventArgs.Empty); }
    }
}
namespace Microsoft.CommandPalette.Extensions
{
    public interface ICommandItem { }
    public interface IListItem : ICommandItem { }
    public interface ICommandResult { }
    public interface IContent { }
    public interface IDetails { }
    public interface IContextItem { }
    public sealed class IItemsChangedEventArgs : EventArgs;
    public interface IContentPage { }
    public interface INotifyItemsChanged
    {
        event Windows.Foundation.TypedEventHandler<object, IItemsChangedEventArgs> ItemsChanged;
    }
}
namespace Microsoft.CommandPalette.Extensions.Toolkit
{
    using Microsoft.CommandPalette.Extensions;
    public sealed record IconInfo(string Glyph);
    public class CommandItem : ICommandItem
    {
        public CommandItem(object? command = null) { Command = command; }
        public string Title { get; set; } = "";
        public string Subtitle { get; set; } = "";
        public IconInfo? Icon { get; set; }
        public IContextItem[] MoreCommands { get; set; } = [];
        public object? Command { get; }
    }
    public sealed class ListItem(object command) : CommandItem(command), IListItem;
    public class WrappedDockItem(IListItem[] items, string id, string displayTitle) : CommandItem
    {
        public string Id { get; } = id;
        public IListItem[] Items { get; set; } = items;
        public string DisplayTitle { get; } = displayTitle;
    }
    public abstract class ListPage
    {
        public string Title { get; set; } = "";
        public string Name { get; set; } = "";
        public IconInfo? Icon { get; set; }
        public int ItemChanges { get; private set; }
        public void RaiseItemsChanged() => ItemChanges++;
        public abstract IListItem[] GetItems();
    }
    public sealed class NoOpCommand;
    public abstract class CommandProvider : IDisposable
    {
        public string DisplayName { get; set; } = "";
        public IconInfo? Icon { get; set; }
        public Settings? Settings { get; set; }
        public abstract ICommandItem[] TopLevelCommands();
        public abstract ICommandItem[] GetDockBands();
        public virtual void Dispose() => GC.SuppressFinalize(this);
    }
    public abstract class Page
    {
        public string Title { get; set; } = "";
        public string Name { get; set; } = "";
        public IconInfo? Icon { get; set; }
    }
    public abstract class ContentPage : Page, IContentPage
    {
        public IContextItem[] Commands { get; set; } = [];
        public abstract IContent[] GetContent();
        public event Windows.Foundation.TypedEventHandler<object, IItemsChangedEventArgs>? ItemsChanged;
        public void NotifyItemsChanged() => ItemsChanged?.Invoke(this, new());
    }
    public class FormContent : IContent
    {
        public string TemplateJson { get; set; } = "";
        public string DataJson { get; set; } = "";
        public virtual ICommandResult SubmitForm(string inputs, string data) => SubmitForm(inputs);
        public virtual ICommandResult SubmitForm(string inputs) => CommandResult.KeepOpen();
    }
    public sealed class CommandResult : ICommandResult
    {
        public static CommandResult KeepOpen() => new();
    }
    public abstract class InvokableCommand
    {
        public string Name { get; set; } = "";
        public abstract ICommandResult Invoke();
    }
    public sealed class CommandContextItem(object command) : CommandItem(command), IContextItem;
    public abstract class JsonSettingsManager
    {
        public Settings Settings { get; } = new();
    }
    public sealed class Settings
    {
        private readonly List<object> _settings = [];
        public IReadOnlyList<object> Entries => _settings;
        public event EventHandler? SettingsChanged;
        public object SettingsPage { get; } = new();
        public void Add<T>(T setting) where T : notnull => _settings.Add(setting);
        public void Notify() => SettingsChanged?.Invoke(this, EventArgs.Empty);
    }
    public sealed class ToggleSetting(string key, string label, string description, bool value)
    {
        public bool Value { get; set; } = value;
        public string Key { get; } = key;
        public string Label { get; } = label;
        public string Description { get; } = description;
    }
    public sealed class TextSetting(string key, string label, string description, string value)
    {
        public string Value { get; set; } = value;
        public string Key { get; } = key;
        public string Label { get; } = label;
        public string Description { get; } = description;
    }
    public static class Utilities
    {
        public static string BaseSettingsPath(string name) => Path.Combine(Path.GetTempPath(), name);
    }
}
