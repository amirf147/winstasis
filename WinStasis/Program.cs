using System;
using System.Collections.Generic;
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
                "delete" => HandleDeleteCommand(args, profileStore, renderer),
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
            Console.WriteLine("  winst save <profile> [--force|-f] [--no-tabs | --all-tabs] [--include-private] [--verbose|-v] [--redact]");
            Console.WriteLine("  winst list [<profile>] [--verbose|-v] [--redact]");
            Console.WriteLine("  winst delete <profile> [--force|-f]");
            Console.WriteLine("  winst delete --all [--force|-f]");
            Console.WriteLine("  winst restore <profile> [--target|-t X] [--dry-run|-n] [--ignore-tokens] [--best-effort] [--verbose|-v] [--redact]");
            Console.WriteLine("  winst --version | --help\n");
            Console.WriteLine("Privacy & Diagnostics:");
            Console.WriteLine("  By default, 'save' excludes private browser windows and captures UIA tabs only");
            Console.WriteLine("  for multi-instance processes. Pass --redact to anonymize titles, tabs, and local");
            Console.WriteLine("  user paths in console output before sharing logs.");
        }

        private static int HandleSaveCommand(string[] args, IProfileStore profileStore, CliRenderer renderer)
        {
            if (args.Length < 2 || args[1].StartsWith('-'))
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
            bool noTabs = false;
            bool allTabs = false;
            bool includePrivate = false;
            bool redact = false;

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
                else if (arg.Equals("--no-tabs", StringComparison.OrdinalIgnoreCase))
                {
                    noTabs = true;
                }
                else if (arg.Equals("--all-tabs", StringComparison.OrdinalIgnoreCase))
                {
                    allTabs = true;
                }
                else if (arg.Equals("--include-private", StringComparison.OrdinalIgnoreCase))
                {
                    includePrivate = true;
                }
                else if (arg.Equals("--redact", StringComparison.OrdinalIgnoreCase))
                {
                    redact = true;
                }
                else
                {
                    Console.WriteLine($"Error: Unknown flag '{arg}' for save command.");
                    return 1;
                }
            }

            if (noTabs && allTabs)
            {
                Console.WriteLine("Error: '--no-tabs' and '--all-tabs' cannot be combined.");
                return 1;
            }

            if (!force && profileStore.Exists(profileName))
            {
                if (!ConfirmAction($"Profile '{profileName}' already exists. Overwrite? (y/n): "))
                {
                    Console.WriteLine("Save aborted.");
                    return 1;
                }
            }

            Console.WriteLine($"Scanning visible windows for profile: {profileName}...");

            TabCaptureMode tabMode = noTabs
                ? TabCaptureMode.None
                : (allTabs ? TabCaptureMode.All : TabCaptureMode.Auto);

            var captureOptions = new CaptureOptions(
                TabMode: tabMode,
                IncludePrivateWindows: includePrivate,
                Verbose: verbose);

            var env = new WindowsEnvironmentAdapter();
            var capturer = new WindowCapturer(env);
            CaptureResult result = capturer.Capture(profileName, captureOptions);

            profileStore.Save(result.Profile);
            OutputRedactor? redactor = redact ? new OutputRedactor() : null;
            renderer.RenderCapture(result, profileStore.GetFilePath(profileName), verbose, redactor);
            return 0;
        }

        private static int HandleListCommand(string[] args, IProfileStore profileStore, CliRenderer renderer)
        {
            string? profileName = null;
            bool verbose = false;
            bool redact = false;

            foreach (string arg in args.Skip(1))
            {
                if (arg.Equals("--verbose", StringComparison.OrdinalIgnoreCase) || arg.Equals("-v", StringComparison.OrdinalIgnoreCase))
                {
                    verbose = true;
                }
                else if (arg.Equals("--redact", StringComparison.OrdinalIgnoreCase))
                {
                    redact = true;
                }
                else if (arg.StartsWith('-'))
                {
                    Console.WriteLine($"Error: Unknown flag '{arg}' for list command.");
                    return 1;
                }
                else if (profileName == null)
                {
                    profileName = arg;
                }
                else
                {
                    Console.WriteLine($"Error: Unexpected argument '{arg}' for list command.");
                    return 1;
                }
            }

            OutputRedactor? redactor = redact ? new OutputRedactor() : null;

            if (profileName == null)
            {
                IReadOnlyList<ProfileSummary> profiles = profileStore.ListProfiles();
                renderer.RenderProfileList(profiles, profileStore.GetStorageLocation(), redactor);
                return 0;
            }

            ProfileLoadResult load = profileStore.Load(profileName);
            if (!load.Success || load.Profile == null)
            {
                Console.WriteLine($"Error: {load.ErrorMessage}");
                return 1;
            }

            var env = new WindowsEnvironmentAdapter();
            renderer.RenderList(load.Profile, env.GetDesktopNumbers(), verbose, redactor);
            return 0;
        }

        private static int HandleDeleteCommand(string[] args, IProfileStore profileStore, CliRenderer renderer)
        {
            string? profileName = null;
            bool deleteAll = false;
            bool force = false;

            foreach (string arg in args.Skip(1))
            {
                if (arg.Equals("--all", StringComparison.OrdinalIgnoreCase))
                {
                    deleteAll = true;
                }
                else if (arg.Equals("--force", StringComparison.OrdinalIgnoreCase) || arg.Equals("-f", StringComparison.OrdinalIgnoreCase))
                {
                    force = true;
                }
                else if (arg.StartsWith('-'))
                {
                    Console.WriteLine($"Error: Unknown flag '{arg}' for delete command.");
                    return 1;
                }
                else if (profileName == null)
                {
                    profileName = arg;
                }
                else
                {
                    Console.WriteLine($"Error: Unexpected argument '{arg}' for delete command.");
                    return 1;
                }
            }

            if (deleteAll && profileName != null)
            {
                Console.WriteLine("Error: Specify either a profile name or '--all', not both.");
                return 1;
            }

            if (!deleteAll && profileName == null)
            {
                Console.WriteLine("Error: Please provide a profile name or '--all'. (e.g., 'winst delete coding')");
                return 1;
            }

            if (deleteAll)
            {
                IReadOnlyList<ProfileSummary> existing = profileStore.ListProfiles();
                if (existing.Count == 0)
                {
                    Console.WriteLine("No saved profiles found to delete.");
                    return 0;
                }

                if (!force && !ConfirmAction($"Delete all {existing.Count} saved profile(s) in {profileStore.GetStorageLocation()}? (y/n): "))
                {
                    Console.WriteLine("Delete aborted.");
                    return 1;
                }

                int deleted = profileStore.DeleteAll();
                renderer.RenderDeleteResult(null, deleted, profileStore.GetStorageLocation());
                return 0;
            }

            if (!profileStore.IsValidProfileName(profileName!, out string? nameError))
            {
                Console.WriteLine($"Error: {nameError}");
                return 1;
            }

            if (!profileStore.Exists(profileName!))
            {
                Console.WriteLine($"Error: Profile '{profileName}' not found.");
                return 1;
            }

            if (!force && !ConfirmAction($"Delete profile '{profileName}'? (y/n): "))
            {
                Console.WriteLine("Delete aborted.");
                return 1;
            }

            profileStore.Delete(profileName!);
            renderer.RenderDeleteResult(profileName, 1, profileStore.GetStorageLocation());
            return 0;
        }

        private static int HandleRestoreCommand(string[] args, IProfileStore profileStore, CliRenderer renderer)
        {
            if (args.Length < 2 || args[1].StartsWith('-'))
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
            bool redact = false;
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
                else if (arg.Equals("--redact", StringComparison.OrdinalIgnoreCase))
                {
                    redact = true;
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
            OutputRedactor? redactor = redact ? new OutputRedactor() : null;

            if (dryRun)
            {
                renderer.RenderDryRunPlan(plan, verbose, redactor);
                return plan.TargetNotFoundError ? 1 : 0;
            }

            var executor = new RestoreExecutor(env);
            RestoreReport report = executor.Execute(plan, options);
            renderer.RenderRestoreReport(report, verbose, redactor);

            return plan.TargetNotFoundError || report.FailedCount > 0 ? 1 : 0;
        }

        private static bool ConfirmAction(string prompt)
        {
            Console.Write(prompt);
            if (Console.IsInputRedirected)
            {
                string? line = Console.ReadLine();
                return !string.IsNullOrEmpty(line) &&
                    (line.Trim().Equals("y", StringComparison.OrdinalIgnoreCase) ||
                     line.Trim().Equals("yes", StringComparison.OrdinalIgnoreCase));
            }

            char key = Console.ReadKey().KeyChar;
            Console.WriteLine();
            return key == 'y' || key == 'Y';
        }
    }
}
