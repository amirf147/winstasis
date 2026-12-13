using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using WinStasis.Adapters;
using WinStasis.Cli;
using WinStasis.Interfaces;
using WinStasis.Restore;
using WinStasis.Storage;

namespace WinStasis
{
    internal static class Program
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [STAThread] // Required for Virtual Desktop and UI Automation COM calls.
        private static int Main(string[] args)
        {
            SetProcessDpiAwarenessContext((IntPtr)(-4));

            if (args.Length == 0 ||
                args[0].Equals("--help", StringComparison.OrdinalIgnoreCase) ||
                args[0].Equals("-h", StringComparison.OrdinalIgnoreCase))
            {
                ShowHelp();
                return 0;
            }

            if (args[0].Equals("--version", StringComparison.OrdinalIgnoreCase))
            {
                string version = Assembly.GetExecutingAssembly()
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                    ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString()
                    ?? "unknown";
                Console.WriteLine($"winst {version}");
                return 0;
            }

            IProfileStore profileStore = new FileProfileStore();
            var renderer = new CliRenderer(Console.Out);
            string command = args[0].ToLowerInvariant();

            return command switch
            {
                "save" => HandleSaveCommand(args, profileStore, renderer),
                "list" => HandleListCommand(args, profileStore, renderer),
                "restore" => HandleRestoreCommand(args, profileStore, renderer),
                _ => UnknownCommand(command)
            };
        }

        private static int UnknownCommand(string command)
        {
            Console.WriteLine($"Unknown command: {command}");
            ShowHelp();
            return 1;
        }

        private static void ShowHelp()
        {
            Console.WriteLine("winst - Window State Manager\n");
            Console.WriteLine("Usage:");
            Console.WriteLine("  winst save <profile> [--force|-f] [--verbose|-v]");
            Console.WriteLine("  winst list <profile>");
            Console.WriteLine("  winst restore <profile> [--target|-t X] [--dry-run|-n] [--ignore-tokens] [--best-effort] [--verbose|-v]");
        }

        private static int HandleSaveCommand(string[] args, IProfileStore profileStore, CliRenderer renderer)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Error: Please provide a profile name. (e.g., 'winst save coding')");
                return 1;
            }

            string profileName = args[1];
            if (!profileStore.IsValidProfileName(profileName, out string? nameError))
            {
                Console.WriteLine($"Error: {nameError}");
                return 1;
            }

            bool force = false;
            bool verbose = false;

            foreach (string arg in args.Skip(2))
            {
                if (arg.Equals("--force", StringComparison.OrdinalIgnoreCase) || arg.Equals("-f", StringComparison.OrdinalIgnoreCase))
                {
                    force = true;
                }
                else if (arg.Equals("--verbose", StringComparison.OrdinalIgnoreCase) || arg.Equals("-v", StringComparison.OrdinalIgnoreCase))
                {
                    verbose = true;
                }
                else
                {
                    Console.WriteLine($"Error: Unknown flag '{arg}' for save command.");
                    return 1;
                }
            }

            if (!force && profileStore.Exists(profileName))
            {
                Console.Write($"Profile '{profileName}' already exists. Overwrite? (y/n): ");
                bool confirmed;
                if (Console.IsInputRedirected)
                {
                    string? line = Console.ReadLine();
                    confirmed = !string.IsNullOrEmpty(line) &&
                        (line.Trim().Equals("y", StringComparison.OrdinalIgnoreCase) ||
                         line.Trim().Equals("yes", StringComparison.OrdinalIgnoreCase));
                }
                else
                {
                    char key = Console.ReadKey().KeyChar;
                    Console.WriteLine();
                    confirmed = key == 'y' || key == 'Y';
                }

                if (!confirmed)
                {
                    Console.WriteLine("Save aborted.");
                    return 1;
                }
            }

            Console.WriteLine($"Scanning visible windows for profile: {profileName}...");

            var env = new WindowsEnvironmentAdapter();
            var capturer = new WindowCapturer(env);
            CaptureResult result = capturer.Capture(profileName, verbose);

            profileStore.Save(result.Profile);
            renderer.RenderCapture(result, profileStore.GetFilePath(profileName), verbose);
            return 0;
        }

        private static int HandleListCommand(string[] args, IProfileStore profileStore, CliRenderer renderer)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Error: Please provide a profile name. (e.g., 'winst list coding')");
                return 1;
            }

            string profileName = args[1];
            ProfileLoadResult load = profileStore.Load(profileName);
            if (!load.Success || load.Profile == null)
            {
                Console.WriteLine($"Error: {load.ErrorMessage}");
                return 1;
            }

            var env = new WindowsEnvironmentAdapter();
            renderer.RenderList(load.Profile, env.GetDesktopNumbers());
            return 0;
        }

        private static int HandleRestoreCommand(string[] args, IProfileStore profileStore, CliRenderer renderer)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Error: Please provide a profile name. (e.g., 'winst restore coding')");
                return 1;
            }

            string profileName = args[1];
            ProfileLoadResult load = profileStore.Load(profileName);
            if (!load.Success || load.Profile == null)
            {
                Console.WriteLine($"Error: {load.ErrorMessage}");
                return 1;
            }

            bool verbose = false;
            bool dryRun = false;
            bool ignoreTokens = false;
            bool bestEffort = false;
            int? targetId = null;

            string[] remainingArgs = args.Skip(2).ToArray();
            for (int i = 0; i < remainingArgs.Length; i++)
            {
                string arg = remainingArgs[i];
                if (arg.Equals("--verbose", StringComparison.OrdinalIgnoreCase) || arg.Equals("-v", StringComparison.OrdinalIgnoreCase))
                {
                    verbose = true;
                }
                else if (arg.Equals("--dry-run", StringComparison.OrdinalIgnoreCase) || arg.Equals("-n", StringComparison.OrdinalIgnoreCase))
                {
                    dryRun = true;
                }
                else if (arg.Equals("--ignore-tokens", StringComparison.OrdinalIgnoreCase))
                {
                    ignoreTokens = true;
                }
                else if (arg.Equals("--best-effort", StringComparison.OrdinalIgnoreCase))
                {
                    bestEffort = true;
                }
                else if (arg.Equals("--target", StringComparison.OrdinalIgnoreCase) || arg.Equals("-t", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < remainingArgs.Length && int.TryParse(remainingArgs[i + 1], out int parsedTarget))
                    {
                        targetId = parsedTarget;
                        i++;
                    }
                    else
                    {
                        Console.WriteLine("Error: Invalid target ID. Please provide a valid number.");
                        return 1;
                    }
                }
                else
                {
                    Console.WriteLine($"Error: Unknown flag '{arg}' for restore command.");
                    return 1;
                }
            }

            var options = new RestoreOptions(
                TargetId: targetId,
                DryRun: dryRun,
                IgnoreTokens: ignoreTokens,
                BestEffort: bestEffort,
                Verbose: verbose);

            var env = new WindowsEnvironmentAdapter();
            var restorer = new WindowRestorer(env);
            RestorePlan plan = restorer.Plan(load.Profile, options);

            if (dryRun)
            {
                renderer.RenderDryRunPlan(plan, verbose);
                return plan.TargetNotFoundError ? 1 : 0;
            }

            var executor = new RestoreExecutor(env);
            RestoreReport report = executor.Execute(plan, options);
            renderer.RenderRestoreReport(report, verbose);

            return plan.TargetNotFoundError || report.FailedCount > 0 ? 1 : 0;
        }
    }
}
