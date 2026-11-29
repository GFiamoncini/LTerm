using Avalonia.Input;
using XTerm.Options;
using Motor = XTerm.Terminal;
using XKey = XTerm.Input.Key;
using XMods = XTerm.Input.KeyModifiers;

namespace LTerm.Emulador;

/// <summary>
/// A tecla apertada vira o que o programa espera ler. O texto comum não passa por aqui: chega pelo
/// TextInput, já composto pelo sistema (acento com tecla morta, AltGr do ABNT2). Aqui ficam as teclas
/// especiais e as combinações com Ctrl e Alt.
///
/// Dois jeitos de falar: o clássico (o do xterm, que todo programa entende) e o protocolo de teclado do
/// kitty, quando o programa pede (o Claude Code pede, e por ele o Shift+Enter quebra a linha).
/// </summary>
public static class Teclado
{
    /// <returns>O que mandar, ou null quando a tecla é texto (vem pelo TextInput) ou não é do terminal.</returns>
    public static string? Traduzir(Key key, KeyModifiers mods, string? simbolo, Motor motor)
    {
        var ctrl = mods.HasFlag(KeyModifiers.Control);
        var alt = mods.HasFlag(KeyModifiers.Alt);
        var shift = mods.HasFlag(KeyModifiers.Shift);

        if (motor.KittyKeyboardActive && Kitty(key, ctrl, alt, shift, simbolo) is { } evento)
            return motor.EncodeKey(evento, XTerm.Input.KittyKeyboardEventType.Press);

        var xmods = (shift ? XMods.Shift : 0) | (alt ? XMods.Alt : 0) | (ctrl ? XMods.Control : 0);

        switch (key)
        {
            case Key.Enter:
                return alt ? "\x1b\r" : "\r";
            case Key.Back:
            {
                var bs = ctrl ? "\b" : "\x7f";
                return alt ? "\x1b" + bs : bs;
            }
            case Key.Tab:
                if (ctrl) return null; // Ctrl+Tab é das abas
                return shift ? "\x1b[Z" : alt ? "\x1b\t" : "\t";
            case Key.Escape:
                return alt ? "\x1b\x1b" : "\x1b";
            case Key.Space:
                if (ctrl) return alt ? "\x1b\0" : "\0";
                return alt ? "\x1b " : null;
        }

        if (Especial(key, motor.ApplicationKeypad) is { } x)
            return motor.GenerateKeyInput(x, xmods);

        if (ctrl && Controle(key, simbolo) is { } c)
            return alt ? "\x1b" + c : c.ToString();

        // Alt+tecla: ESC e a tecla (os atalhos do readline, como Alt+B e Alt+F)
        if (alt && !ctrl && !string.IsNullOrEmpty(simbolo) && simbolo.All(ch => ch >= ' ' && ch != '\x7f'))
            return "\x1b" + simbolo;

        return null;
    }

    /// <summary>Ctrl+tecla no jeito clássico: as letras viram 1 a 26, e alguns sinais os outros controles.</summary>
    private static char? Controle(Key key, string? simbolo)
    {
        if (key >= Key.A && key <= Key.Z) return (char)(key - Key.A + 1);
        return key switch
        {
            Key.D2 => '\0',
            Key.OemOpenBrackets or Key.D3 => '\x1b',
            Key.OemPipe or Key.OemBackslash or Key.D4 => '\x1c',
            Key.OemCloseBrackets or Key.D5 => '\x1d',
            Key.D6 => '\x1e',
            Key.OemMinus or Key.OemQuestion or Key.D7 => '\x1f',
            Key.D8 => '\x7f',
            _ => simbolo switch
            {
                "@" => '\0',
                "[" => '\x1b',
                "\\" => '\x1c',
                "]" => '\x1d',
                "^" or "~" => '\x1e',
                "_" or "/" or "-" => '\x1f',
                "?" => '\x7f',
                _ => null,
            },
        };
    }

    private static XKey? Especial(Key key, bool tecladoNumerico) => key switch
    {
        Key.Up => XKey.UpArrow,
        Key.Down => XKey.DownArrow,
        Key.Left => XKey.LeftArrow,
        Key.Right => XKey.RightArrow,
        Key.Home => XKey.Home,
        Key.End => XKey.End,
        Key.PageUp => XKey.PageUp,
        Key.PageDown => XKey.PageDown,
        Key.Insert => XKey.Insert,
        Key.Delete => XKey.Delete,
        >= Key.F1 and <= Key.F20 => XKey.F1 + (key - Key.F1),
        // o teclado numérico só fala diferente no modo de aplicação; fora dele é texto
        >= Key.NumPad0 and <= Key.NumPad9 when tecladoNumerico => XKey.Keypad0 + (key - Key.NumPad0),
        Key.Decimal when tecladoNumerico => XKey.KeypadDecimal,
        Key.Divide when tecladoNumerico => XKey.KeypadDivide,
        Key.Multiply when tecladoNumerico => XKey.KeypadMultiply,
        Key.Subtract when tecladoNumerico => XKey.KeypadSubtract,
        Key.Add when tecladoNumerico => XKey.KeypadAdd,
        _ => null,
    };

    /// <summary>
    /// A tecla no formato do protocolo do kitty (os nomes do DOM). Texto puro, sem Ctrl nem Alt, continua
    /// pelo TextInput: o protocolo, no modo que os programas pedem, manda texto como texto.
    /// </summary>
    private static KeyEvent? Kitty(Key key, bool ctrl, bool alt, bool shift, string? simbolo)
    {
        (string Nome, string Codigo, int Numero)? especial = key switch
        {
            Key.Enter => ("Enter", "Enter", 13),
            Key.Tab when !ctrl => ("Tab", "Tab", 9),
            Key.Back => ("Backspace", "Backspace", 8),
            Key.Escape => ("Escape", "Escape", 27),
            Key.Space when ctrl || alt => (" ", "Space", 32),
            Key.Up => ("ArrowUp", "ArrowUp", 38),
            Key.Down => ("ArrowDown", "ArrowDown", 40),
            Key.Left => ("ArrowLeft", "ArrowLeft", 37),
            Key.Right => ("ArrowRight", "ArrowRight", 39),
            Key.Home => ("Home", "Home", 36),
            Key.End => ("End", "End", 35),
            Key.PageUp => ("PageUp", "PageUp", 33),
            Key.PageDown => ("PageDown", "PageDown", 34),
            Key.Insert => ("Insert", "Insert", 45),
            Key.Delete => ("Delete", "Delete", 46),
            >= Key.F1 and <= Key.F12 => ($"F{key - Key.F1 + 1}", $"F{key - Key.F1 + 1}", 112 + (key - Key.F1)),
            _ => null,
        };
        if (especial is { } e)
            return new KeyEvent { Key = e.Nome, Code = e.Codigo, KeyCode = e.Numero, CtrlKey = ctrl, AltKey = alt, ShiftKey = shift };

        if (!ctrl && !alt) return null;
        if (key >= Key.A && key <= Key.Z)
        {
            var letra = (char)('a' + (key - Key.A));
            return new KeyEvent
            {
                Key = shift ? char.ToUpperInvariant(letra).ToString() : letra.ToString(),
                Code = "Key" + char.ToUpperInvariant(letra),
                KeyCode = char.ToUpperInvariant(letra),
                CtrlKey = ctrl, AltKey = alt, ShiftKey = shift,
            };
        }
        if (key >= Key.D0 && key <= Key.D9)
        {
            var d = (char)('0' + (key - Key.D0));
            return new KeyEvent { Key = d.ToString(), Code = "Digit" + d, KeyCode = d, CtrlKey = ctrl, AltKey = alt, ShiftKey = shift };
        }
        if (!string.IsNullOrEmpty(simbolo) && simbolo.Length == 1 && simbolo[0] > ' ')
            return new KeyEvent { Key = simbolo, Code = "", KeyCode = simbolo[0], CtrlKey = ctrl, AltKey = alt, ShiftKey = shift };
        return null;
    }
}
