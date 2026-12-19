namespace NOVR.MotionControls;

// Shared by flight controls, UI interactions and the wrist-menu samples.
// These are base amplitudes; the user's strength setting is applied at playback.
internal static class InteractionFeedbackProfile
{
    internal static bool TryGet(InteractionCue cue, out float strength, out float seconds)
    {
        switch (cue)
        {
            case InteractionCue.Click:
                strength = .18f;
                seconds = .025f;
                return true;
            case InteractionCue.Release:
                strength = .12f;
                seconds = .02f;
                return true;
            case InteractionCue.Touch:
                strength = .16f;
                seconds = .025f;
                return true;
            case InteractionCue.Grab:
                strength = .35f;
                seconds = .045f;
                return true;
            case InteractionCue.Switch:
                strength = .52f;
                seconds = .034f;
                return true;
            case InteractionCue.Detent:
                strength = .67f;
                seconds = .092f;
                return true;
            default:
                strength = seconds = 0;
                return false;
        }
    }
}
