using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using LTerm.Config;

namespace LTerm.Janelas;

/// <summary>
/// As cores da janela saem do esquema do terminal, como no Windows Terminal: a aba ativa tem o fundo do
/// terminal e emenda nele; a faixa das abas é um tom fora dele; texto, bordas e destaque vêm do texto e
/// das cores do esquema. Trocar o esquema repinta tudo (são recursos dinâmicos).
/// </summary>
public static class Tema
{
    public static void Aplicar(Application app, Esquema e, double opacidade)
    {
        var fundo = e.CorDoFundo;
        var texto = e.CorDoTexto;
        var escuro = Luminancia(fundo) < 0.5;
        // no preto puro (o AMOLED) a faixa clareia um pouco; nos outros, escurece
        var faixa = escuro
            ? (Luminancia(fundo) < 0.03 ? Misturar(fundo, texto, 0.13) : Misturar(fundo, Colors.Black, 0.3))
            : Misturar(fundo, Colors.Black, 0.07);
        var alfa = (byte)Math.Round(255 * Math.Clamp(opacidade, 0.2, 1));
        var destaque = e.CorAnsi(escuro ? 12 : 4);

        var r = app.Resources;
        r["FundoDoTerminal"] = Pincel(Color.FromArgb(alfa, fundo.R, fundo.G, fundo.B));
        r["FundoDaJanela"] = Pincel(Color.FromArgb(alfa, faixa.R, faixa.G, faixa.B));
        r["FundoDaAbaAtiva"] = Pincel(Color.FromArgb(alfa, fundo.R, fundo.G, fundo.B));
        // as Configurações são sempre opacas: a opacidade é dos terminais
        r["FundoDoTerminalOpaco"] = Pincel(fundo);
        r["FundoDaJanelaOpaco"] = Pincel(faixa);
        r["FundoSobOMouse"] = Pincel(Misturar(faixa, texto, 0.08));
        r["FundoDoCartao"] = Pincel(escuro ? Misturar(faixa, texto, 0.05) : Colors.White);
        r["Texto"] = Pincel(texto);
        r["TextoApagado"] = Pincel(Misturar(texto, faixa, 0.45));
        r["Borda"] = Pincel(Misturar(faixa, texto, 0.14));
        r["BordaDaJanela"] = Pincel(Misturar(faixa, texto, escuro ? 0.16 : 0.22));
        r["Destaque"] = Pincel(destaque);
        r["DestaqueSuave"] = Pincel(Color.FromArgb(0x55, destaque.R, destaque.G, destaque.B));
        r["Perigo"] = Pincel(e.CorAnsi(9));
        r["Sombra"] = Pincel(Color.FromArgb(0x99, 0, 0, 0));
        r["CorDestaque"] = destaque;

        // os controles do Fluent (caixas de texto, listas, menus) no mesmo tom
        r["SystemAccentColor"] = destaque;
        r["TextControlBackground"] = Pincel(Misturar(faixa, texto, 0.04));
        r["TextControlBackgroundPointerOver"] = Pincel(Misturar(faixa, texto, 0.07));
        r["TextControlBackgroundFocused"] = Pincel(Misturar(faixa, texto, 0.04));
        r["TextControlBorderBrush"] = Pincel(Misturar(faixa, texto, 0.18));
        r["TextControlBorderBrushPointerOver"] = Pincel(Misturar(faixa, texto, 0.28));
        r["TextControlBorderBrushFocused"] = Pincel(destaque);
        // as caixas de marcar, o deslizante e as listas só existem nas Configurações: em cinza, sem o destaque
        var cinza = Pincel(Misturar(texto, faixa, 0.45));
        foreach (var estado in new[] { "", "PointerOver", "Pressed" })
        {
            r["CheckBoxCheckBackgroundFillChecked" + estado] = cinza;
            r["CheckBoxCheckBackgroundStrokeChecked" + estado] = cinza;
            r["CheckBoxCheckGlyphForegroundChecked" + estado] = Pincel(fundo);
            r["SliderTrackValueFill" + estado] = cinza;
            r["SliderThumbBackground" + estado] = cinza;
            r["ComboBoxItemBackgroundSelected" + estado] = Pincel(Misturar(faixa, texto, 0.14));
            r["ComboBoxItemForegroundSelected" + estado] = Pincel(texto);
        }
        r["MenuFlyoutPresenterBackground"] = Pincel(Misturar(faixa, texto, escuro ? 0.05 : 0));
        r["MenuFlyoutPresenterBorderBrush"] = Pincel(Misturar(faixa, texto, 0.14));

        app.RequestedThemeVariant = escuro ? ThemeVariant.Dark : ThemeVariant.Light;
    }

    private static IBrush Pincel(Color c) => new ImmutableSolidColorBrush(c);

    public static double Luminancia(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;

    public static Color Misturar(Color a, Color b, double t) => Color.FromArgb(
        (byte)Math.Round(a.A + (b.A - a.A) * t),
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    /// <summary>As cores que a aba pode ganhar (as do Windows Terminal, mais nada).</summary>
    public static readonly (string Nome, string Cor)[] CoresDeAba =
    [
        ("Vermelho", "#e74856"), ("Laranja", "#ff8c00"), ("Amarelo", "#f9f1a5"), ("Verde", "#16c60c"),
        ("Ciano", "#61d6d6"), ("Azul", "#3b78ff"), ("Roxo", "#b4009e"), ("Rosa", "#ff79c6"),
    ];
}
