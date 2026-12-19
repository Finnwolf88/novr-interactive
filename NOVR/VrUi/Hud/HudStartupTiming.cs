using System;

namespace NOVR.VrUi.SpecialBehavior;

// Time is scaled game time. The two TryStartHUD calls (script marker, then
// completion) describe one sequence, even if the map hides the canvas.
internal sealed class HudStartupTiming
{
    private readonly float _ladder, _tape, _index, _screen, _apps, _step, _hold;
    private float? _start;

    internal HudStartupTiming(float delay = .5f, float ladder = .3f, float tape = .2f,
        float index = .1f, float screen = .2f, float step = .1f, float hold = .25f)
    {
        _ladder = delay;
        _tape = _ladder + ladder;
        _index = _tape + tape;
        _screen = _index + index;
        _apps = _screen + screen;
        _step = Math.Max(.001f, step);
        _hold = hold;
    }

    internal void Start(float now) => _start ??= now;
    internal bool Waiting => !_start.HasValue;
    internal float Elapsed(float now) => _start.HasValue ? Math.Max(0f, now - _start.Value) : -1f;
    internal float Ladder(float t) => Reveal(t, _ladder, _tape);
    internal float Tape(float t) => Reveal(t, _tape, _index);
    internal float Index(float t) => Reveal(t, _index, _screen);
    internal float Screen(float t) => Reveal(t, _screen, _apps);
    internal float App(float t, int slot) => Reveal(t, _apps + slot * _step, _apps + (slot + 1) * _step);
    internal float Progress(float t, int count) => count == 0 ? 1f : Clamp((t - _apps) / (count * _step));
    internal bool Done(float t, int count) => t >= _apps + count * _step + _hold;

    private static float Clamp(float x) => Math.Max(0f, Math.Min(1f, x));
    private static float Reveal(float t, float start, float end)
    {
        if (t < start) return 0f;
        if (t >= end) return 1f;
        var left = (end - t) / (end - start);
        return 1f - left * left * left;
    }
}
