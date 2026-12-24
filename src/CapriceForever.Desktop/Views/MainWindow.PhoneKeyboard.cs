// Android, iOS: the button "Clavier du téléphone" under the visual keyboard. It hides the visual keyboard (the screen
// of the CPC gets its place back) and shows the keyboard of the phone, the one of the messages, by giving the focus
// to an invisible text box (PhoneKeyboardInput). What is typed there goes to the CPC by the auto-type (one character
// after the other, none lost, in the language of the CPC: TextForKeyboard). The box always holds a few spaces
// (Sentinel): a character typed is added after them, the delete key takes one away (Android often deletes text
// instead of sending a key) and is DEL for the CPC; the box gets its spaces back after each change. When the keyboard
// of the phone is closed, the visual keyboard stays hidden (Entrées > Afficher le clavier visuel du CPC brings it back).
using System;
using System.Text;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    const string PhoneSentinel = "        ";
    bool _phoneResetting;
    string _phoneTyped = "";

    void InitPhoneKeyboard()
    {
        PhoneKeyboardButton.IsVisible = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        // the text as it is typed: no suggestion, no correction, no capital letter added by the phone
        TextInputOptions.SetShowSuggestions(PhoneKeyboardInput, false);
        TextInputOptions.SetAutoCapitalization(PhoneKeyboardInput, false);
        TextInputOptions.SetMultiline(PhoneKeyboardInput, true);
        TextInputOptions.SetContentType(PhoneKeyboardInput, TextInputContentType.Normal);
        PhoneKeyboardInput.Text = PhoneSentinel;
        PhoneKeyboardInput.TextChanged += (_, _) => OnPhoneText();
    }

    void OnPhoneKeyboard(object sender, RoutedEventArgs e)
    {
        ShowVirtualKeyboard(false);
        ResetPhoneText();
        // the focus taken again: the keyboard of the phone opens even after it was closed
        FocusManager?.ClearFocus();
        Dispatcher.UIThread.Post(() =>
        {
            PhoneKeyboardInput.Focus(NavigationMethod.Pointer);
            ResetPhoneText();
        }, DispatcherPriority.Input);
    }

    /// <summary>The text of the box changed: what was added is typed on the CPC, each space taken away is DEL.</summary>
    void OnPhoneText()
    {
        if (_phoneResetting)
            return;
        string text = PhoneKeyboardInput.Text ?? "";
        int common = 0;
        while (common < text.Length && common < PhoneSentinel.Length && text[common] == PhoneSentinel[common])
            common++;
        StringBuilder typed = new();
        typed.Append(CpcMachine.AutoTypeDel, PhoneSentinel.Length - common);
        typed.Append(text[common..].Replace("\r\n", "\n").Replace('\r', '\n'));
        if (typed.Length > 0)
        {
            string keys = typed.ToString();
            _phoneTyped += keys;
            _runner.Post(m => m.TypeMore(PhoneKeys(m, keys)));
        }
        // (TextChanged comes after the change: the text read here is the one of now, no character is typed twice)
        ResetPhoneText();
    }

    /// <summary>The keys for this CPC: the text in its language (TextForKeyboard), the DEL as they are.</summary>
    static string PhoneKeys(CpcMachine m, string keys)
    {
        string[] parts = keys.Split(CpcMachine.AutoTypeDel);
        StringBuilder sb = new();
        for (int i = 0; i < parts.Length; i++)
        {
            if (i > 0)
                sb.Append(CpcMachine.AutoTypeDel);
            sb.Append(m.TextForKeyboard(parts[i], out _));
        }
        return sb.ToString();
    }

    void ResetPhoneText()
    {
        if (PhoneKeyboardInput.Text == PhoneSentinel && PhoneKeyboardInput.CaretIndex == PhoneSentinel.Length)
            return;
        _phoneResetting = true;
        PhoneKeyboardInput.Text = PhoneSentinel;
        PhoneKeyboardInput.CaretIndex = PhoneSentinel.Length;
        _phoneResetting = false;
    }

    // ------------------------------------------------------------------ tests
    public bool PhoneKeyboardButtonShownForTest => PhoneKeyboardButton.IsVisible;

    /// <summary>For the tests: the button pressed.</summary>
    public void PhoneKeyboardForTest()
    {
        _phoneTyped = "";
        OnPhoneKeyboard(null, null);
    }

    /// <summary>For the tests: the text of the box as the phone leaves it.</summary>
    public void PhoneTextForTest(string text) => PhoneKeyboardInput.Text = text;

    /// <summary>For the tests: what went to the CPC.</summary>
    public string PhoneTypedForTest => _phoneTyped.Replace(CpcMachine.AutoTypeDel.ToString(), "<DEL>").Replace("\n", "<RETURN>");

    public bool PhoneInputFocusedForTest => PhoneKeyboardInput.IsFocused;
}
