// Test adapters exercise production Dock/list/provider behavior without loading a native Command Palette host.
using HardwareMonitorExtension.Services;
namespace HardwareMonitorExtension
{
    public sealed class SensorHub : IDisposable
    {
        public TemperatureSnapshot Snapshot { get; private set; } = TemperatureSnapshot.Empty;
        public event EventHandler? SnapshotUpdated;
        public bool Started { get; private set; }
        public void Start() => Started = true;
        public void Publish(params TemperatureReading[] devices)
        {
            Snapshot = new(devices);
            SnapshotUpdated?.Invoke(this, EventArgs.Empty);
        }
        public void Dispose() { }
    }
}
namespace Microsoft.CommandPalette.Extensions
{
    public interface ICommandItem { }
    public interface IListItem : ICommandItem { }
}
namespace Microsoft.CommandPalette.Extensions.Toolkit
{
    using Microsoft.CommandPalette.Extensions;
    public sealed record IconInfo(string Glyph);
    public class CommandItem : ICommandItem
    {
        public CommandItem(object? command = null) { }
        public string Title { get; set; } = "";
        public string Subtitle { get; set; } = "";
        public IconInfo? Icon { get; set; }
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
        public abstract ICommandItem[] TopLevelCommands();
        public abstract ICommandItem[] GetDockBands();
        public virtual void Dispose() => GC.SuppressFinalize(this);
    }
}
