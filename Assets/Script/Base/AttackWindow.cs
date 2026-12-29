using System;

/// <summary>
/// One attack hit window: active from start to end seconds after the attack begins.
/// Use multiple windows for multi-hit attack animations.
/// </summary>
[Serializable]
public struct AttackWindow
{
    public float start;
    public float end;

    public AttackWindow(float start, float end)
    {
        this.start = start;
        this.end = end;
    }
}