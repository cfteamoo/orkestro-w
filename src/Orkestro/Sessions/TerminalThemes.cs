using System.Text.Json.Nodes;

namespace Orkestro.Sessions;

/// <summary>
/// Terminal colours like Windows Terminal's: Campbell (dark, the default) and One Half Light.
/// Given to xterm.js as its theme.
/// </summary>
public static class TerminalThemes
{
    public static JsonObject Dark() => new()
    {
        ["background"] = "#0C0C0C",
        ["foreground"] = "#CCCCCC",
        ["cursor"] = "#FFFFFF",
        ["cursorAccent"] = "#0C0C0C",
        ["selectionBackground"] = "#FFFFFF55",
        ["black"] = "#0C0C0C",
        ["red"] = "#C50F1F",
        ["green"] = "#13A10E",
        ["yellow"] = "#C19C00",
        ["blue"] = "#0037DA",
        ["magenta"] = "#881798",
        ["cyan"] = "#3A96DD",
        ["white"] = "#CCCCCC",
        ["brightBlack"] = "#767676",
        ["brightRed"] = "#E74856",
        ["brightGreen"] = "#16C60C",
        ["brightYellow"] = "#F9F1A5",
        ["brightBlue"] = "#3B78FF",
        ["brightMagenta"] = "#B4009E",
        ["brightCyan"] = "#61D6D6",
        ["brightWhite"] = "#F2F2F2",
    };

    public static JsonObject Light() => new()
    {
        ["background"] = "#FAFAFA",
        ["foreground"] = "#383A42",
        ["cursor"] = "#4F525D",
        ["cursorAccent"] = "#FAFAFA",
        ["selectionBackground"] = "#383A4233",
        ["black"] = "#383A42",
        ["red"] = "#E45649",
        ["green"] = "#50A14F",
        ["yellow"] = "#C18301",
        ["blue"] = "#0184BC",
        ["magenta"] = "#A626A4",
        ["cyan"] = "#0997B3",
        ["white"] = "#FAFAFA",
        ["brightBlack"] = "#4F525D",
        ["brightRed"] = "#DF6C75",
        ["brightGreen"] = "#98C379",
        ["brightYellow"] = "#E4C07A",
        ["brightBlue"] = "#61AFEF",
        ["brightMagenta"] = "#C577DD",
        ["brightCyan"] = "#56B5C1",
        ["brightWhite"] = "#FFFFFF",
    };
}
