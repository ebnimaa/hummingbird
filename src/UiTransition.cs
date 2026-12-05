using System.Diagnostics;

namespace LinkTunnel;

internal sealed class UiTransition
{
    private static readonly HashSet<UiTransition> active = [];
    private static readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    private readonly Control owner;
    private float position;
    private float target;
    private long updated;

    static UiTransition()
    {
        timer.Tick += (_, _) =>
        {
            var now = Stopwatch.GetTimestamp();
            foreach (var transition in active.ToArray())
                transition.Advance(now);
            if (active.Count == 0)
                timer.Stop();
        };
    }

    public UiTransition(Control owner)
    {
        this.owner = owner;
        owner.Disposed += (_, _) =>
        {
            active.Remove(this);
            if (active.Count == 0)
                timer.Stop();
        };
    }

    public float Value => position * position * (3 - 2 * position);

    public void SetTarget(float value)
    {
        target = Math.Clamp(value, 0, 1);
        if (!owner.IsHandleCreated || !owner.Visible || !SystemInformation.IsMenuAnimationEnabled)
        {
            position = target;
            active.Remove(this);
            owner.Invalidate();
            return;
        }
        if (position == target)
            return;
        updated = Stopwatch.GetTimestamp();
        active.Add(this);
        timer.Start();
    }

    private void Advance(long now)
    {
        if (owner.IsDisposed || !owner.Visible)
        {
            position = target;
            active.Remove(this);
            return;
        }
        var step = (float)Stopwatch.GetElapsedTime(updated, now).TotalMilliseconds / 140;
        updated = now;
        position = target > position ? Math.Min(target, position + step) : Math.Max(target, position - step);
        owner.Invalidate();
        if (position == target)
            active.Remove(this);
    }
}
