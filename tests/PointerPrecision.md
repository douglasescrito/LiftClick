# Pointer speed and release-to-click in LiftClick 1.2.1

The selected MyTools feature combines a speed curve, detection of deceleration and a fine adjustment near small controls. High speed reaches the selected multiplier. Slowing down brings it towards 1.0×. Movement towards a small button or a correction inside it can bring the multiplier down to 0.8×. There is no attraction to the button centre.

## Automated checks

Run `dotnet test tests/LiftClick.Tests/LiftClick.Tests.csproj -c Release` on Windows. Set `LIFTCLICK_TEST_SCREENSHOT` to an absolute PNG output path to render a sample panel at 150% without opening a window or starting a touchpad monitor.

The 55 tests in the 1.2.1 build passed on 28 December 2026 with .NET SDK 8.0.417. They cover synthetic travel at 2.2×, changes in direction, slow corrections, mixed display scales, fractional motion, unavailable controls, pointer jumps, a failed move, multiple fingers, physical clicks, loss of speed ownership, and changes to the panel. The suite also covers release, hold, drag, rest-to-cancel and frame assembly.

## Release position regression

A synthetic glide paused near (200, 200) and ended at (208, 206). Before the fix, LiftClick selected (200, 200). A separate test lifted at (329, 186) shortly after tapping (320, 180). The second tap returned to the first position. The revised tests failed on both previous behaviors and now confirm the actual release points. A hold followed by a double click also keeps the current position.

The input thread handles queued touch reports before updating pointer speed. A lift clears unapplied movement and fractional gain. Adaptive motion uses an 8 ms target interval during travel, discards stale motion after 60 ms of inactivity and ignores external jumps over 240 pixels per axis. The timer has a standard Windows fallback. Hold checks use a separate 16 ms deadline on the same thread.

An isolated message-only test window received all ten synthetic messages. Across 120 waits requested at 8 ms, the measured median was 8.42 ms and the 95th percentile was 9.19 ms on the development PC. This measures the timer while waiting for work. An incoming release wakes the input thread independently.

The single click and both parts of a double click send button transitions without moving the pointer. A new contact, a changed target, a physical button, a pause or a delayed dispatch can cancel the second part. A drag alone can use its original anchor. Pressing Esc during a drag consumes the remaining lift.

The Windows tap setting is left intact. MyTools has an additional native tap suppression hook. LiftClick keeps its hook-free input design. Turn off single-finger tap-to-click in Windows if it produces duplicate clicks.

## Comparison with MyTools 1.12.0

An isolated harness compared the two compiled motion curves with the same synthetic button rectangles, hand movements and sample times. Across five display scales from 100% to 200% and six speed settings from 1.5× to 2.8×, all 30,000 multipliers matched exactly. The run included 6,398 steps below 1.0×. The comparison used identical target data. The apps find targets independently in normal use.

All 1,000 short simulated glides produced an immediate click on lift in both engines. The MyTools reference used Lightning with native echo suppression available. The LiftClick decisions also matched the final coordinates. These tests do not establish physical latency or identical behavior across every driver.

The standalone Release executable has SHA-256 `1B843AD419903119B966495F51BC1B2C4366404CFE24CD4667350A5A96F83F67`. The local unsigned MSIX has SHA-256 `1FE04E338817A56F7B21464D2BF78E02FDCCF9244A5ECEF09F2BED0FE909872F`. No submission was made.

## Accessibility check

Use a small WPF button with a text label as a test control. Place a synthetic sample 16 logical pixels to its left, with a rightward direction. The point directly ahead intersects the label. Windows UI Automation may return the label first. The sampler must use the enclosing button and discard the sample after a reset. Only the bounds of a matching control reach the motion calculation.

At 175% Windows scaling, a 22 × 22 logical button produced a 39 × 39 pixel rectangle. A synthetic one-pixel movement gave a multiplier of 0.835 on approach and 0.800 over the button. This check used the local Windows accessibility provider and a test window, with no injected clicks or pointer movements.

## Manual checks on a Precision Touchpad

1. Use **2.2×** and turn on **Adaptive precision**. Cross a row of controls quickly, then slow down while approaching a small button. Move away again. Compare with the option off.
2. Lift after a glide for a single click. Aim at two neighbouring buttons in rapid succession and check the second click stays on the second button. Hold still between 320 and 950 ms and lift for a double click. Hold past 950 ms and lift to cancel. Pause and pull to start a drag, then release or press Esc. Check that resuming movement introduces no jump.
3. Test on displays with different scaling. Verify that scrolling with two fingers does not generate a click. Test a window whose controls are unavailable to accessibility clients.
4. Enable pointer boost in MyTools 1.12.0 in the same session. LiftClick should show the notice, keep its own preset and suspend its multiplier. Turn off the MyTools boost and verify that LiftClick resumes without a jump. Keep release-to-click enabled in only one application.

The automated results do not measure touchpad feel or certify a Store submission.
