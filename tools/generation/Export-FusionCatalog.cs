#:project ../../tracker/src/Tracker/Ironmon.Tracker.Connection/Ironmon.Tracker.Connection.csproj
#:property PublishAot=false

using System.Diagnostics;
using Ironmon.Tracker.Connection.Obtainability;

if (!OperatingSystem.IsWindows())
    throw new PlatformNotSupportedException("The catalogue export uses the Windows edition of Infinite Fusion.");

if (args is not [var gameExecutable])
    throw new ArgumentException("Expected the bundled game executable for the catalogue export.");

using FusionRecipeServer recipes = new($"IronmonCatalog-{Guid.NewGuid():N}");
recipes.Start();
ProcessStartInfo start = new(gameExecutable)
{
    WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(gameExecutable))!,
    UseShellExecute = false,
    WindowStyle = ProcessWindowStyle.Hidden,
    KillOnParentExit = true
};
start.Environment[FusionRecipeServer.PipeEnvironmentVariable] = recipes.PipeName;
return Process.Run(start).ExitCode;
