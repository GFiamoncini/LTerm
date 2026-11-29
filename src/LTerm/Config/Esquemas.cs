using Avalonia.Media;
using XTerm.Options;

namespace LTerm.Config;

/// <summary>
/// Um esquema de cores: o fundo, o texto, o cursor, a seleção e as 16 cores do ANSI (as 8 normais e
/// as 8 claras, na ordem preto, vermelho, verde, amarelo, azul, magenta, ciano e branco).
/// </summary>
public sealed class Esquema
{
    public string Nome { get; set; } = "";
    public string Fundo { get; set; } = "#000000";
    public string Texto { get; set; } = "#ffffff";
    public string Cursor { get; set; } = "#ffffff";
    public string Selecao { get; set; } = "#ffffff";
    public string[] Cores { get; set; } = [];

    public ThemeOptions ParaOMotor() => new()
    {
        Foreground = Texto,
        Background = Fundo,
        Cursor = Cursor,
        Selection = Selecao,
        Black = Cor(0), Red = Cor(1), Green = Cor(2), Yellow = Cor(3),
        Blue = Cor(4), Magenta = Cor(5), Cyan = Cor(6), White = Cor(7),
        BrightBlack = Cor(8), BrightRed = Cor(9), BrightGreen = Cor(10), BrightYellow = Cor(11),
        BrightBlue = Cor(12), BrightMagenta = Cor(13), BrightCyan = Cor(14), BrightWhite = Cor(15),
    };

    private string Cor(int i) => i < Cores.Length ? Cores[i] : Esquemas.Padrao.Cores[i];

    public Color CorDoFundo => Ler(Fundo, Colors.Black);
    public Color CorDoTexto => Ler(Texto, Colors.White);
    public Color CorDoCursor => Ler(Cursor, CorDoTexto);
    public Color CorDaSelecao => Ler(Selecao, CorDoTexto);
    public Color CorAnsi(int i) => Ler(Cor(i), Colors.Gray);

    public static Color Ler(string? texto, Color reserva) =>
        texto is not null && Color.TryParse(texto, out var c) ? c : reserva;
}

public static class Esquemas
{
    public const string NomePadrao = "Dracula AMOLED";

    /// <summary>Os que vêm com o LTerm. Os do usuário (na configuração) passam na frente, pelo nome.</summary>
    public static readonly IReadOnlyList<Esquema> Embutidos =
    [
        // o do tema do GNOME do usuário (Dracula-AMOLED): o Dracula com o fundo preto
        Novo("Dracula AMOLED", "#000000", "#f8f8f2", "#f8f8f2", "#44475a",
            "#21222c", "#ff5555", "#50fa7b", "#f1fa8c", "#bd93f9", "#ff79c6", "#8be9fd", "#f8f8f2",
            "#6272a4", "#ff6e6e", "#69ff94", "#ffffa5", "#d6acff", "#ff92df", "#a4ffff", "#ffffff"),
        Novo("Dracula", "#282a36", "#f8f8f2", "#f8f8f2", "#44475a",
            "#21222c", "#ff5555", "#50fa7b", "#f1fa8c", "#bd93f9", "#ff79c6", "#8be9fd", "#f8f8f2",
            "#6272a4", "#ff6e6e", "#69ff94", "#ffffa5", "#d6acff", "#ff92df", "#a4ffff", "#ffffff"),
        Novo("Catppuccin Mocha", "#1e1e2e", "#cdd6f4", "#f5e0dc", "#585b70",
            "#45475a", "#f38ba8", "#a6e3a1", "#f9e2af", "#89b4fa", "#f5c2e7", "#94e2d5", "#bac2de",
            "#585b70", "#f38ba8", "#a6e3a1", "#f9e2af", "#89b4fa", "#f5c2e7", "#94e2d5", "#a6adc8"),
        // o padrão do Windows Terminal
        Novo("Campbell", "#0c0c0c", "#cccccc", "#ffffff", "#ffffff",
            "#0c0c0c", "#c50f1f", "#13a10e", "#c19c00", "#0037da", "#881798", "#3a96dd", "#cccccc",
            "#767676", "#e74856", "#16c60c", "#f9f1a5", "#3b78ff", "#b4009e", "#61d6d6", "#f2f2f2"),
        Novo("One Half Dark", "#282c34", "#dcdfe4", "#ffffff", "#ffffff",
            "#282c34", "#e06c75", "#98c379", "#e5c07b", "#61afef", "#c678dd", "#56b6c2", "#dcdfe4",
            "#5a6374", "#e06c75", "#98c379", "#e5c07b", "#61afef", "#c678dd", "#56b6c2", "#dcdfe4"),
        Novo("Tokyo Night", "#1a1b26", "#c0caf5", "#c0caf5", "#33467c",
            "#15161e", "#f7768e", "#9ece6a", "#e0af68", "#7aa2f7", "#bb9af7", "#7dcfff", "#a9b1d6",
            "#414868", "#f7768e", "#9ece6a", "#e0af68", "#7aa2f7", "#bb9af7", "#7dcfff", "#c0caf5"),
        Novo("Gruvbox Dark", "#282828", "#ebdbb2", "#ebdbb2", "#665c54",
            "#282828", "#cc241d", "#98971a", "#d79921", "#458588", "#b16286", "#689d6a", "#a89984",
            "#928374", "#fb4934", "#b8bb26", "#fabd2f", "#83a598", "#d3869b", "#8ec07c", "#ebdbb2"),
        Novo("Nord", "#2e3440", "#d8dee9", "#d8dee9", "#4c566a",
            "#3b4252", "#bf616a", "#a3be8c", "#ebcb8b", "#81a1c1", "#b48ead", "#88c0d0", "#e5e9f0",
            "#4c566a", "#bf616a", "#a3be8c", "#ebcb8b", "#81a1c1", "#b48ead", "#8fbcbb", "#eceff4"),
        Novo("Solarized Dark", "#002b36", "#839496", "#93a1a1", "#073642",
            "#073642", "#dc322f", "#859900", "#b58900", "#268bd2", "#d33682", "#2aa198", "#eee8d5",
            "#002b36", "#cb4b16", "#586e75", "#657b83", "#839496", "#6c71c4", "#93a1a1", "#fdf6e3"),
        Novo("One Half Light", "#fafafa", "#383a42", "#4f525d", "#bfceff",
            "#383a42", "#e45649", "#50a14f", "#c18301", "#0184bc", "#a626a4", "#0997b3", "#fafafa",
            "#4f525d", "#df6c75", "#98c379", "#e4c07a", "#61afef", "#c577dd", "#56b5c1", "#ffffff"),
    ];

    public static Esquema Padrao => Embutidos[0];

    private static Esquema Novo(string nome, string fundo, string texto, string cursor, string selecao,
                                params string[] cores) =>
        new() { Nome = nome, Fundo = fundo, Texto = texto, Cursor = cursor, Selecao = selecao, Cores = cores };
}
