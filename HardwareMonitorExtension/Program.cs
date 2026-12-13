// Copyright (c) HardwareMonitor. MIT license.
// COM host entry point, following the official TemplateCmdPalExtension.

using Microsoft.CommandPalette.Extensions;
using Shmuelie.WinRTServer;
using Shmuelie.WinRTServer.CsWinRT;
using System.Runtime.InteropServices;
using HardwareMonitorExtension.Services;

namespace HardwareMonitorExtension;

public class Program
{
    [MTAThread]
    public static void Main(string[] args)
    {
        // The SYSTEM scheduled task uses -TempHelper to sample CPU temperatures and serve the named pipe.
        if (args.Length > 0 && args[0] == "-TempHelper")
        {
            TempHelperServer.Run();
            return;
        }

        if (args.Length == 0 || args[0] != "-RegisterProcessAsComServer")
        {
            Console.WriteLine("Not being launched as a Extension... exiting.");
            return;
        }

        global::Shmuelie.WinRTServer.ComServer server = new();
        ManualResetEvent extensionDisposedEvent = new(false);

        // Return the same extension instance for each IExtension request to share one SensorHub.
        HardwareMonitorExtension extensionInstance = new(extensionDisposedEvent);
        server.RegisterClass<HardwareMonitorExtension, IExtension>(() => extensionInstance);
        server.Start();

        extensionDisposedEvent.WaitOne();
        server.Stop();
        server.UnsafeDispose();
    }
}
