using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

internal static class Program
{
    private const string Net10 = "net10.0";
    private const string Net11 = "net11.0";

    private static int Main(string[] args)
    {
        string framework = Environment.GetEnvironmentVariable("GLOSA_FORCE_NET10") == "1"
            ? Net10
            : SupportsNet11() ? Net11 : Net10;

        // A small diagnostic entry point lets CI and users check the selection without
        // starting the GUI. It is intentionally handled only by the launcher.
        if (args.Length == 1 && args[0] == "--print-runtime")
        {
            Console.WriteLine(framework);
            return 0;
        }

        string executableName = OperatingSystem.IsWindows() ? "glosa.exe" : "glosa";
        string executable = Path.Combine(AppContext.BaseDirectory, "runtime", framework, executableName);

        // If a package was only partly copied, retain a usable .NET 10 path where possible.
        if (!File.Exists(executable) && framework == Net11)
        {
            framework = Net10;
            executable = Path.Combine(AppContext.BaseDirectory, "runtime", framework, executableName);
        }

        if (!File.Exists(executable))
        {
            Console.Error.WriteLine($"Glosa's {framework} application was not found: {executable}");
            return 1;
        }

        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            WorkingDirectory = Environment.CurrentDirectory
        };
        foreach (string argument in args)
            start.ArgumentList.Add(argument);

        try
        {
            using Process? child = Process.Start(start);
            if (child is null)
            {
                Console.Error.WriteLine("Glosa could not be started.");
                return 1;
            }

            child.WaitForExit();
            return child.ExitCode;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception
                                       or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Glosa could not start its {framework} application: {ex.Message}");
            return 1;
        }
    }

    /// <summary>
    /// .NET 11's x64 JIT baseline is x86-64-v2. Check the feature bits visible to this
    /// process (including a VM's exposed CPUID) before starting the .NET 11 apphost.
    /// Unknown architectures and incomplete CPUID information deliberately choose .NET 10.
    /// </summary>
    private static bool SupportsNet11()
    {
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            return true;

        if (RuntimeInformation.ProcessArchitecture != Architecture.X64 || !X86Base.IsSupported)
            return false;

        uint maxBasicLeaf = unchecked((uint)X86Base.CpuId(0, 0).Eax);
        if (maxBasicLeaf < 1)
            return false;

        const int requiredLeaf1Ecx =
            (1 << 0)  | // SSE3
            (1 << 9)  | // SSSE3
            (1 << 13) | // CMPXCHG16B (CX16)
            (1 << 19) | // SSE4.1
            (1 << 20) | // SSE4.2
            (1 << 23);  // POPCNT

        uint features = unchecked((uint)X86Base.CpuId(1, 0).Ecx);
        if ((features & requiredLeaf1Ecx) != requiredLeaf1Ecx)
            return false;

        const int extendedFeatureLeaf = unchecked((int)0x80000001);
        uint maxExtendedLeaf = unchecked((uint)X86Base.CpuId(unchecked((int)0x80000000), 0).Eax);
        if (maxExtendedLeaf < 0x80000001)
            return false;

        uint extendedFeatures = unchecked((uint)X86Base.CpuId(extendedFeatureLeaf, 0).Ecx);
        return (extendedFeatures & 1) != 0; // LAHF/SAHF
    }
}
