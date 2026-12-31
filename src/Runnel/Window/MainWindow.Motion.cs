using Runnel.Native;
using System.Diagnostics;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Runnel.Window;

// Dialogs that open and close.
internal sealed unsafe partial class MainWindow
{
    private DialogMotion? _motion;
    // Null until its first frame, which takes the longest.
    private long? _movedSince;
    private volatile bool _isMoving;

    // As the user has set it in Windows.
    public static bool IsAnimatedInWindows
    {
        get
        {
            BOOL isOn = true;
            _ = PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETCLIENTAREAANIMATION, 0, &isOn, 0);
            return isOn;
        }
    }

    private void Move(DialogMotion motion)
    {
        _motion?.Dispose();
        (_motion, _movedSince) = (motion, null);
        if (!_isMoving)
        {
            _isMoving = true;
            _ = Task.Run(FollowScreen);
        }
    }

    // The window goes on with another frame, and this one shrinks over it.
    private void CloseMoving(Dialog dialog)
    {
        if (!_services.IsAnimated || _frame == null || dialog.Box.IsEmpty)
        {
            return;
        }

        DrawEdits(CanvasOn(_frame), dialog);
        // They are part of the frame until it is gone.
        foreach (var field in Fields)
        {
            _ = field.CutOut(new Rectangle(Point.Empty, _frame.Size));
        }

        Move(new DialogMotion(isOpening: false) { Full = _frame, Box = dialog.Box });
        _frame = null;
    }

    private DibSurface DrawMotion(DibSurface frame)
    {
        if (_motion is not { } motion)
        {
            return frame;
        }

        if (_popup is Dialog dialog && motion.IsOpening)
        {
            motion.Box = dialog.Box;
        }

        _movedSince ??= Stopwatch.GetTimestamp();
        var look = DialogMotion.LookAt(motion.IsOpening, Stopwatch.GetElapsedTime(_movedSince.Value).TotalSeconds);
        if (!look.IsDone && (motion.IsOpening || motion.Full!.Size == frame.Size))
        {
            return motion.Draw(frame, look, CanvasOn);
        }

        StopMoving();
        // With the edit boxes at their places again.
        Post(Redraw);
        return frame;
    }

    private void StopMoving()
    {
        _isMoving = false;
        _motion?.Dispose();
        _motion = null;
        _ = _popup?.Edit?.CutOut(Rectangle.Empty);
        foreach (var edit in (_popup as Dialog)?.Edits ?? [])
        {
            _ = edit.CutOut(Rectangle.Empty);
        }
    }

    // Windows would show the edit boxes at once, and where they will be in the end.
    private static void DrawEdits(Canvas canvas, Dialog dialog)
    {
        foreach (var edit in dialog.Edits)
        {
            edit.DrawText(canvas);
            _ = edit.CutOut(new Rectangle(Point.Empty, canvas.Frame.Size));
        }
    }

    private Canvas CanvasOn(DibSurface frame) => new(frame, _dpiScale, _palette, _fonts, null);
}