using WinStasis.Interfaces;
using WinStasis.Models;
using WinStasis.Restore;

namespace WinStasis
{
    /// <summary>
    /// Coordinates desktop snapshot capture, restore planning, and execution.
    /// </summary>
    public sealed class WindowRestorer
    {
        private readonly IWindowingEnvironment _env;

        public WindowRestorer(IWindowingEnvironment env)
        {
            _env = env;
        }

        public RestorePlan Plan(SessionProfile profile, RestoreOptions? options = null)
        {
            options ??= new RestoreOptions();
            // Lazy Stage 2 tab queries happen only for unallocated multi-instance cohorts.
            DesktopSnapshot snapshot = _env.CaptureDesktop(new CaptureSnapshotOptions(
                IncludeTabs: false,
                IncludeDiagnostics: options.Verbose));

            var planner = new RestorePlanner(_env);
            return planner.Plan(profile, snapshot, options);
        }

        public RestoreReport Restore(SessionProfile profile, RestoreOptions? options = null)
        {
            options ??= new RestoreOptions();
            RestorePlan plan = Plan(profile, options);
            var executor = new RestoreExecutor(_env);
            return executor.Execute(plan, options);
        }
    }
}
