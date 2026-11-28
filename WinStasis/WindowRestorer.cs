using System;
using System.Collections.Generic;
using System.Linq;
using WinStasis.Interfaces;
using WinStasis.Matching;
using WinStasis.Models;

namespace WinStasis
{
    /// <summary>
    /// Handles the entire restore pipeline using the provided OS environment port.
    /// </summary>
    public class WindowRestorer
    {
        private readonly IWindowingEnvironment _env;

        public WindowRestorer(IWindowingEnvironment env)
        {
            _env = env;
        }

        public void Restore(SessionProfile profile, int? targetId = null, bool verbose = false)
        {
            var windowsToRestore = targetId.HasValue 
                ? profile.Windows.Where(w => w.TargetId == targetId.Value).ToList() 
                : profile.Windows.ToList();

            if (windowsToRestore.Count == 0)
            {
                Console.WriteLine($"Error: No window found with Target ID {targetId}.");
                return;
            }

            Console.WriteLine($"Restoring {(targetId.HasValue ? "target " + targetId : "all windows")} from profile '{profile.ProfileName}'...\n");

            var matcher = new WindowMatcher(_env);
            WindowMatchResult matchResult = matcher.Match(windowsToRestore);
            var windowAssignments = matchResult.Assignments;
            var matchReasons = matchResult.MatchReasons;

            // =====================================================================
            // EXECUTE WINDOW PLACEMENT & WORKSPACE ASSIGNMENT
            // =====================================================================
            int successCount = 0;
            int notFoundCount = 0;

            foreach (var win in windowsToRestore)
            {
                if (!windowAssignments.TryGetValue(win.TargetId, out long hWnd) || hWnd == 0)
                {
                    Console.WriteLine($"[Not Found] [{win.TargetId:D2}] {win.ProcessName}.exe - \"{win.WindowTitle}\"");
                    Console.WriteLine($"            -> Application is closed or no available window found.");
                    notFoundCount++;
                    continue;
                }

                WindowDiagnostics? preDiag = verbose ? _env.GetWindowDiagnostics(hWnd) : null;

                // Workspace Assignment
                bool desktopMoveFailed = false;
                if (win.IsPinned)
                {
                    _env.PinWindow(hWnd);
                }
                else
                {
                    if (_env.IsWindowPinned(hWnd))
                    {
                        _env.UnpinWindow(hWnd);
                    }

                    if (win.DesktopId != Guid.Empty)
                    {
                        desktopMoveFailed = !_env.MoveWindowToDesktop(hWnd, win.DesktopId);
                    }
                }

                // Boundary Clamping
                WindowRect rawTargetRect = new WindowRect(
                    win.X, 
                    win.Y, 
                    win.X + win.Width, 
                    win.Y + win.Height
                );
                WindowRect targetRect = ClampToNearestMonitor(rawTargetRect);

                // Placement & Contextual Override
                WindowPlacement placement = _env.GetWindowPlacement(hWnd);

                // Detect corrupted minimized coordinates from pre-fix profiles (e.g. -32000, -32000 or placeholder icon box)
                bool isCorruptedMinimizedRect = win.X <= -10000 || win.Y <= -10000 || 
                    (win.ShowCmd == 2 && (win.Width < 200 || win.Height < 100));

                if (!isCorruptedMinimizedRect)
                {
                    placement.NormalPosition = targetRect;
                }
                else
                {
                    // Preserve existing live NormalPosition if valid, otherwise clamp
                    if (placement.NormalPosition.Width < 200 || placement.NormalPosition.Height < 100)
                    {
                        placement.NormalPosition = targetRect;
                    }
                }

                placement.ShowCmd = win.ShowCmd;

                // ADR-0004: Contextual State Override
                if (targetId.HasValue && placement.ShowCmd == 2)
                {
                    placement.ShowCmd = 1;
                }

                // Step 1: SetWindowPlacement
                bool placementResult = _env.SetWindowPlacement(hWnd, placement);
                int placementError = placementResult ? 0 : _env.GetLastOsError();

                if (placementResult && win.InstanceToken != 0)
                {
                    _env.SetWindowInstanceToken(hWnd, win.InstanceToken);
                }

                WindowFrameMargins margins = default;
                WindowRect compensatedWin32Rect = default;

                // Steps 2 & 3: DWM Frame Margin Expansion & SetWindowPosition (use post-override placement.ShowCmd)
                bool needsDwmCompensation = placement.ShowCmd == 1 && !isCorruptedMinimizedRect;
                bool positionResult = true;
                int positionError = 0;

                if (placementResult && needsDwmCompensation)
                {
                    margins = _env.GetFrameMargins(hWnd);
                    compensatedWin32Rect = new WindowRect(
                        targetRect.Left - margins.Left,
                        targetRect.Top - margins.Top,
                        targetRect.Right + margins.Right,
                        targetRect.Bottom + margins.Bottom
                    );
                    positionResult = _env.SetWindowPosition(hWnd, compensatedWin32Rect);
                    if (!positionResult)
                    {
                        positionError = _env.GetLastOsError();
                    }
                }

                bool result = placementResult && (!needsDwmCompensation || positionResult);

                if (result)
                {
                    Console.WriteLine($"[Restored]  [{win.TargetId:D2}] {win.ProcessName}.exe");
                    successCount++;
                }
                else
                {
                    Console.WriteLine($"[Failed]    [{win.TargetId:D2}] {win.ProcessName}.exe");
                }

                if (verbose && preDiag != null)
                {
                    WindowDiagnostics postDiag = _env.GetWindowDiagnostics(hWnd);
                    string matchReason = matchReasons.TryGetValue(win.TargetId, out var reason) ? reason : "Unknown";
                    Console.WriteLine($"    Match: {matchReason} -> HWND 0x{hWnd:X} (Class: \"{preDiag.ClassName}\", Title: \"{_env.GetWindowTitle(hWnd)}\")");
                    Console.WriteLine($"    Styles: Style=0x{preDiag.Style:X8}, ExStyle=0x{preDiag.ExStyle:X8}");
                    Console.WriteLine($"    Pre-Restore Bounds: Win32=({preDiag.RawWin32Rect.Left},{preDiag.RawWin32Rect.Top} {preDiag.RawWin32Rect.Width}x{preDiag.RawWin32Rect.Height}) | DWM=({preDiag.VisibleDwmRect.Left},{preDiag.VisibleDwmRect.Top} {preDiag.VisibleDwmRect.Width}x{preDiag.VisibleDwmRect.Height})");
                    Console.WriteLine($"    Target Clamping: Saved=({rawTargetRect.Left},{rawTargetRect.Top} {rawTargetRect.Width}x{rawTargetRect.Height}) -> Clamped=({targetRect.Left},{targetRect.Top} {targetRect.Width}x{targetRect.Height})");

                    if (needsDwmCompensation)
                    {
                        Console.WriteLine($"    DWM Compensation: Margins(L={margins.Left}, T={margins.Top}, R={margins.Right}, B={margins.Bottom}) -> Applied Win32=({compensatedWin32Rect.Left},{compensatedWin32Rect.Top} {compensatedWin32Rect.Width}x{compensatedWin32Rect.Height})");
                    }

                    Console.WriteLine($"    Post-Restore Bounds: Win32=({postDiag.RawWin32Rect.Left},{postDiag.RawWin32Rect.Top} {postDiag.RawWin32Rect.Width}x{postDiag.RawWin32Rect.Height}) | DWM=({postDiag.VisibleDwmRect.Left},{postDiag.VisibleDwmRect.Top} {postDiag.VisibleDwmRect.Width}x{postDiag.VisibleDwmRect.Height})");

                    if (desktopMoveFailed)
                    {
                        Console.WriteLine($"    Workspace Fallback: Could not move window to desktop {win.DesktopId}; restored on active desktop.");
                    }

                    if (!placementResult)
                    {
                        Console.WriteLine($"    Error: SetWindowPlacement failed (Win32Error={placementError}).");
                    }
                    else if (needsDwmCompensation && !positionResult)
                    {
                        Console.WriteLine($"    Error: SetWindowPosition failed (Win32Error={positionError}).");
                    }
                }
            }

            Console.WriteLine($"\nRestore complete: {successCount} restored, {notFoundCount} missing.");
        }

        // =====================================================================
        // BOUNDARY CLAMPING (ADR-0003)
        // =====================================================================
        private WindowRect ClampToNearestMonitor(WindowRect targetRect)
        {
            WindowRect workArea = _env.GetWorkAreaForRect(targetRect);

            if (workArea.Width <= 0 || workArea.Height <= 0)
                return targetRect;

            if (targetRect.Left < workArea.Left || targetRect.Right > workArea.Right ||
                targetRect.Top < workArea.Top || targetRect.Bottom > workArea.Bottom)
            {
                int width = Math.Min(targetRect.Width, workArea.Width);
                int height = Math.Min(targetRect.Height, workArea.Height);
                int newLeft = Math.Clamp(targetRect.Left, workArea.Left, workArea.Right - width);
                int newTop = Math.Clamp(targetRect.Top, workArea.Top, workArea.Bottom - height);
                return new WindowRect(newLeft, newTop, newLeft + width, newTop + height);
            }

            return targetRect;
        }
    }
}
