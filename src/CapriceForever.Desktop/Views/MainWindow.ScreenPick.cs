// A point of the CPC screen picked with the target of a window (Gate Array, graphics explorer): the next click on the
// screen is not given to the CPC (nor to its mouse), the cursor is a cross until then; Escape gives up.
using System;
using Avalonia.Input;
using Avalonia.Interactivity;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    Action<ScreenPick> _screenPicked;
    Cursor _cursorBeforePick;
    bool _pickHandlers;

    /// <summary>Waits for a click on the screen; <paramref name="picked"/> gets the point once the CPC measured it.</summary>
    public void BeginScreenPick(Action<ScreenPick> picked)
    {
        if (!_pickHandlers)
        {
            _pickHandlers = true;
            // before the handlers of the mouse of the CPC (tunnel): the click is the one of the target
            Screen.AddHandler(PointerPressedEvent, OnPickPressed, RoutingStrategies.Tunnel);
            Screen.AddHandler(PointerReleasedEvent, OnPickReleased, RoutingStrategies.Tunnel);
            AddHandler(KeyDownEvent, (_, e) =>
            {
                if (_screenPicked != null && e.Key == Key.Escape)
                {
                    EndScreenPick();
                    e.Handled = true;
                }
            }, RoutingStrategies.Tunnel);
        }
        if (_screenPicked == null)
            _cursorBeforePick = Screen.Cursor;
        _screenPicked = picked;
        Screen.Cursor = new Cursor(StandardCursorType.Cross);
        Activate();
    }

    /// <summary>For the tests: picks the point (0 to 1 across and down) as a click there.</summary>
    public void PickScreenForTest(double x, double y) => Pick(x, y);

    void OnPickPressed(object sender, PointerPressedEventArgs e)
    {
        if (_screenPicked == null)
            return;
        e.Handled = true;
        (double x, double y) = ScreenPosition(e);
        Pick(x, y);
    }

    bool _pickRelease;

    void OnPickReleased(object sender, PointerReleasedEventArgs e)
    {
        if (!_pickRelease)
            return;
        _pickRelease = false;
        e.Handled = true;
    }

    void Pick(double x, double y)
    {
        Action<ScreenPick> picked = _screenPicked;
        if (picked == null)
            return;
        EndScreenPick();
        _pickRelease = true;
        // measured during the next frame: asked again until it comes (a paused CPC gives none)
        _ = WaitPick(x, y, picked);
    }

    async System.Threading.Tasks.Task WaitPick(double x, double y, Action<ScreenPick> picked)
    {
        long number = await _runner.InvokeAsync(m => m.PickScreen(x, y));
        for (int i = 0; i < 50; i++)
        {
            ScreenPick pick = await _runner.InvokeAsync(m => m.LastScreenPick);
            if (pick != null && pick.Number == number)
            {
                picked(pick);
                return;
            }
            await System.Threading.Tasks.Task.Delay(20);
        }
        // no frame (CPC paused): the line alone, without the address
        ScreenPick line = await _runner.InvokeAsync(m =>
        {
            int l = Math.Clamp((int)(y * CapriceForever.Core.Native.CPC_VISIBLE_SCR_HEIGHT), 0, CapriceForever.Core.Native.CPC_VISIBLE_SCR_HEIGHT - 1);
            System.Collections.Generic.List<PaletteSpan> spans = m.PaletteSpans();
            return new ScreenPick(number, l, -1, spans.Count > 1 ? spans.FindIndex(s => l >= s.FirstLine && l <= s.LastLine) : -1);
        });
        picked(line);
    }

    void EndScreenPick()
    {
        _screenPicked = null;
        Screen.Cursor = _cursorBeforePick;
    }
}
