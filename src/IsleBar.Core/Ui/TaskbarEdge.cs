namespace IsleBar.Core.Ui;

/// <summary>The edge of the screen the taskbar is at. It was always the bottom one until Windows 11 let it be moved (autumn 2026).</summary>
public enum TaskbarEdge
{
    Bottom,
    Top,
    Left,
    Right,
}

/// <summary>Tells the taskbar's edge from its rectangle. All values are screen pixels.</summary>
public static class TaskbarEdges
{
    /// <summary>
    /// Which edge of its monitor the taskbar is at. An auto-hide one that has slid away lies mostly outside the monitor, past its own
    /// edge, so what counts is its shape and the side it is on, not how much of it can be seen.
    ///
    /// <para>The bottom unless it is clearly elsewhere: a taskbar that isn't laid out yet, or still has the place it had on the main
    /// screen before (it follows a moment later, and that place can be anywhere on the new one), is no taskbar at the top.</para>
    /// </summary>
    public static TaskbarEdge Of(ScreenRect taskbar, ScreenRect monitor)
    {
        int width = taskbar.Right - taskbar.Left, height = taskbar.Bottom - taskbar.Top;
        if (width <= 0 || height <= 0)
        {
            return TaskbarEdge.Bottom;
        }

        if (height > width)
        {
            return taskbar.Left + taskbar.Right < monitor.Left + monitor.Right ? TaskbarEdge.Left : TaskbarEdge.Right;
        }

        return taskbar.Top <= monitor.Top && taskbar.Bottom < monitor.Bottom ? TaskbarEdge.Top : TaskbarEdge.Bottom;
    }
}
