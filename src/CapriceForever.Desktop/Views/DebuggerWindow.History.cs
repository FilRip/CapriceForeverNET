// Z80 debugger: the button "Historique d'exécution", to the right of the stack. While the debugger is open the engine
// keeps the last instructions executed (CpcMachine.History.cs); the button shows them in a window
// (ExecutionHistoryWindow), from the oldest to the stop.
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    ExecutionHistoryWindow _historyWindow;

    /// <summary>The button; the history kept while the window is open.</summary>
    Button BuildHistoryButton()
    {
        _ = _runner.InvokeAsync(m => m.HistoryEnabled = true);
        Closed += (_, _) =>
        {
            _historyWindow?.Close();
            _ = _runner.InvokeAsync(m => m.HistoryEnabled = false);
        };
        Button history = new() { Content = Lang.T("Debugger.History"), VerticalAlignment = VerticalAlignment.Top, Margin = new Avalonia.Thickness(8, 0, 0, 0) };
        ToolTip.SetTip(history, Lang.F("Debugger.HistoryTip", CpcMachine.HistorySize));
        history.Click += async (_, _) => await ShowHistory();
        return history;
    }

    /// <summary>The window of the history (shown again with the history of now when it is open).</summary>
    async Task ShowHistory()
    {
        if (_historyWindow != null)
        {
            await _historyWindow.Fill();
            _historyWindow.Activate();
            return;
        }
        _historyWindow = new ExecutionHistoryWindow(HistoryText) { Icon = Icon };
        _historyWindow.Closed += (_, _) => _historyWindow = null;
        _historyWindow.Show(this);
    }

    /// <summary>The text of the history: the instructions kept, the names of the addresses (labels, firmware).</summary>
    async Task<string> HistoryText()
    {
        (List<ExecutionRecord> records, Z80State regs) = await _runner.InvokeAsync(m => (m.GetHistory(), m.GetZ80State()));
        DebugSymbols symbols = _symbols;
        return ExecutionHistoryText.Format(records ?? [], regs.PC, regs.IFF1, symbols == null ? null : symbols.NameAt);
    }

    public Window HistoryWindowForTest => _historyWindow;

    public async Task<string> HistoryForTest(bool keepOpen = false)
    {
        await ShowHistory();
        for (int i = 0; i < 100 && string.IsNullOrEmpty(_historyWindow?.TextForTest); i++)
            await Task.Delay(50);
        string text = _historyWindow?.TextForTest;
        if (!keepOpen)
            _historyWindow?.Close();
        return text;
    }
}
