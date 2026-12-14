// Copyright (c) HardwareMonitor. MIT license.

using Microsoft.CommandPalette.Extensions;
using System.Runtime.InteropServices;

namespace HardwareMonitorExtension;

/// <summary>
/// Extension entry point. Its CLSID must match all three ClassId/CreateInstance registrations in Package.appxmanifest.
/// </summary>
[Guid("86D4A201-7E97-4D41-A4F5-60DBAC8E82C3")]
public sealed partial class HardwareMonitorExtension : IExtension, IDisposable
{
    private readonly ManualResetEvent _extensionDisposedEvent;
    private readonly HardwareMonitorCommandsProvider _provider = new();

    public HardwareMonitorExtension(ManualResetEvent extensionDisposedEvent)
    {
        _extensionDisposedEvent = extensionDisposedEvent;
    }

    public object? GetProvider(ProviderType providerType) => providerType switch
    {
        ProviderType.Commands => _provider,
        _ => null,
    };

    public void Dispose()
    {
        try { _provider.Dispose(); }
        finally { _extensionDisposedEvent.Set(); }
    }
}
