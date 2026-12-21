using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection.Metadata;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using CringeBootstrap;
using CringeBootstrap.Abstractions;
using CringeBootstrap.CrossGen;
using CringeBootstrap.Transformers;
using CringeBootstrap.Transformers.Impl;
using CringeBootstrap.Utils;
using Microsoft.Extensions.DependencyInjection;
using NLog;
using SharedCringe.Abstractions.Transformers;
using SharedCringe.Loader;
using Velopack;

// #if DEBUG
// while (!Debugger.IsAttached)
//     Thread.Sleep(100);
// #endif

SharedCringe.Utils.NLogLogging.Init();
#if WINDOWS
{
    var runtimeDir = Path.Join(AppContext.BaseDirectory, "runtime");
    if (Directory.Exists(runtimeDir))
    {
        Environment.SetEnvironmentVariable("DOTNET_ROOT", runtimeDir);
        var extraDirs = new[]
        {
            Path.Join(AppContext.BaseDirectory, "bin"),
            runtimeDir,
            Path.Join(runtimeDir, "crossgen2"),
        }.Where(Directory.Exists);
        var extraPath = string.Join(Path.PathSeparator, extraDirs);
        if (!string.IsNullOrEmpty(extraPath))
        {
            var currentPath = Environment.GetEnvironmentVariable("PATH");
            Environment.SetEnvironmentVariable("PATH",
                string.IsNullOrEmpty(currentPath) ? extraPath : $"{extraPath}{Path.PathSeparator}{currentPath}");
        }
    }
}
#endif
{
    var app = VelopackApp.Build();
    var velopackLogger = new VelopackNLogLogger();
    app.SetLogger(velopackLogger);
    if (OperatingSystem.IsLinux())
        app.SetLocator(new LauncherLinuxVelopackLocator(null, velopackLogger));
    app.Run();
}

if (args.Length == 0)
{
#if WINDOWS
    var path = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CringeLauncher",
        "current", "CringeBootstrap.exe");

    Console.Write("Set your Launch Options under ");
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.Write("Space Engineers -> Properties -> Launch Options");
    Console.ResetColor();
    Console.WriteLine(" in steam and launch the game as usual");
    Console.WriteLine();
    Console.WriteLine();
    Console.ForegroundColor = ConsoleColor.Gray;
    Console.WriteLine($"\"{path}\" %command%");
    Console.ResetColor();
    Console.Read();
    return 0;
#else
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("not a command line tool");
    Console.ResetColor();
    return 1;
#endif
}

#if DEBUG
AssemblyLoadContext.Default.Resolving += (loadContext, name) =>
{
    Debug.WriteLine($"resolving {name} in {loadContext}");
    return null;
};
#endif

var logger = LogManager.GetLogger("CringeBootstrap");
logger.Info("Bootstrapping {DotnetVersion} {RuntimeIdentifier} OS {OsDescription}", 
    RuntimeInformation.FrameworkDescription, 
    RuntimeInformation.RuntimeIdentifier, 
    RuntimeInformation.OSDescription);

var dirIndex = Array.FindIndex(args, b => b.EndsWith("SpaceEngineers.exe"));
var dir = Path.GetDirectoryName(args[dirIndex])!;
args = args[dirIndex..];
var gameDir = dir;

string? peMapPath = null;
if (args.IndexOf("--crashpad-alc-map") is var alcMapIdx and > 0) 
    AlcMapper.Initialize(args[alcMapIdx + 1]);

if (args.IndexOf("--crashpad-pe-map") is var peMapIdx and > 0)
    peMapPath = args[peMapIdx + 1];

var customEntrypoint = Environment.GetEnvironmentVariable("DOTNET_BOOTSTRAP_ENTRYPOINT");

var cacheKey = GameCacheKey.FromDirectory(gameDir).Value;

var transformationService = new TransformationService(gameDir);
var cacheDir = Directory.CreateDirectory(Path.Join(
    Environment.GetEnvironmentVariable("DOTNET_USERDEV_RUNDIR") ??
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
    "CringeLauncher", "cache"));

ImmutableArray<ITransformer> transformers =
[
    new ImageSharpTransformer(),
    new DebugSymbolsTransformer(cacheKey),
    new LegacyFpToSmallIntCastTransformer(),
#if !WINDOWS
    new DllImportTransformer(),
    new SharpDxTransformer(),
#endif
]; 

CrossGenResult? result = null;
CrossGenService crossGenService = new CrossGenServiceImpl(gameDir, cacheDir.FullName, cacheKey, transformationService, transformers);
if (!args.Contains("--skip-crossgen", StringComparer.OrdinalIgnoreCase))
{
    result = RunCrossGen(crossGenService);
}
if (result is null or { Failed: true })
{
    if (result is null) logger.Info("Running without crossgen as it has been skipped");
    else if (result.Failed) logger.Info("Running without crossgen as it has failed");
    
    crossGenService = new NoOpCrossGenService(gameDir, cacheDir.FullName, cacheKey, transformationService, transformers);
        
    result = RunCrossGen(crossGenService);
}
dir = result.CacheDirectory;

CrossGenResult RunCrossGen(CrossGenService crossGen)
{
    CrossGenResult crossGenResult;
    try
    {
        var crossGenTask = crossGen.RunCrossGenAsync();
        crossGenResult = crossGenTask.IsCompletedSuccessfully
            ? crossGenTask.Result
            : crossGenTask.AsTask().GetAwaiter().GetResult();
    }
    catch (Exception e)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine("Crossgen encountered a fatal error and will be skipped for this session.");
        Console.ResetColor();
        
        logger.Error(e, "Crossgen has failed");

        crossGenResult = new(gameDir, Failed: true);
    }

    return crossGenResult;
}

var context = new GameDirectoryAssemblyLoadContext(dir, gameDir, customEntrypoint is not null);

if (peMapPath is not null && customEntrypoint is not null)
    PeMapWriter.Write(peMapPath);

// a list of assemblies which are not in the game binaries but reference them
context.AddDependencyOverride("CringeLauncher");
context.AddDependencyOverride("CringePlugins");
context.AddDependencyOverride("EOSSDK");

const string crashPadEntrypoint = "CringeLauncher.CrashPad.CrashPadLauncher, CringeLauncher";

var entrypoint = customEntrypoint ?? crashPadEntrypoint;

var isCrashPad = entrypoint.Equals(crashPadEntrypoint);

if (!TypeName.TryParse(entrypoint, out var entrypointName) || 
    entrypointName.AssemblyName is null)
{
    if (!Console.IsInputRedirected)
    {
        Console.Error.WriteLine($"Invalid entrypoint name: {entrypoint}");
        Console.Error.WriteLine("Bootstrap encountered a fatal error and will shutdown.");
        Console.Read();
    }
    return 1;
}

logger.Info("Selected entrypoint {EntrypointName}", entrypoint);

var launcher = context.LoadFromAssemblyName(entrypointName.AssemblyName.ToAssemblyName());

using var corePlugin = (ICorePlugin) launcher.CreateInstance(entrypointName.FullName)!;

var services = new ServiceCollection();
services.AddSingleton<ICrossGenService>(crossGenService);
services.AddSingleton(corePlugin);
services.AddSingleton<ITransformationService>(transformationService);

do
{
    if (!corePlugin.Initialize(args, services) || !corePlugin.Run())
    {
        if (!Console.IsInputRedirected)
        {
            Console.WriteLine("Press any key to exit...");
            Console.Read();
        }
        return 1;
    }
}
while (isCrashPad && corePlugin.RestartRequested);

return corePlugin.RestartRequested ? -2 : 0;
