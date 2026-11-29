using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using LTerm.Janelas;
using Xunit;

namespace LTerm.Testes;

/// <summary>O desenho: cores, estilos, caixas, blocos, emoji e ícones, conferidos pixel a pixel e na foto.</summary>
public class DesenhoTests : IDisposable
{
    public void Dispose()
    {
        foreach (var j in Gerenciador.Janelas.ToList()) j.FecharSemPerguntar();
        Esperar.Um(20);
    }

    private const string Amostra =
        "\x1b[41m    \x1b[0m \x1b[1mLTerm\x1b[0m — amostra do desenho\r\n" +
        "16: " + "\x1b[40m  \x1b[41m  \x1b[42m  \x1b[43m  \x1b[44m  \x1b[45m  \x1b[46m  \x1b[47m  " +
        "\x1b[100m  \x1b[101m  \x1b[102m  \x1b[103m  \x1b[104m  \x1b[105m  \x1b[106m  \x1b[107m  \x1b[0m\r\n" +
        "rgb: {RGB}\x1b[0m\r\n" +
        "\x1b[1mnegrito\x1b[0m \x1b[2mesmaecido\x1b[0m \x1b[3mitálico\x1b[0m \x1b[4msublinhado\x1b[0m " +
        "\x1b[4:2mduplo\x1b[0m \x1b[4:3;58;2;255;85;85mondulado\x1b[0m \x1b[4:4mpontilhado\x1b[0m \x1b[9mriscado\x1b[0m \x1b[7minverso\x1b[0m\r\n" +
        "┌──────┬──────┐ ╔══════╦══════╗ ╭──────╮ ┏━━━━━━┓\r\n" +
        "│ caixa│ ok   │ ║ dupla║ ok   ║ │ curva│ ┃grossa┃\r\n" +
        "├──────┼──────┤ ╠══════╬══════╣ ╰──────╯ ┗━━━━━━┛\r\n" +
        "└──────┴──────┘ ╚══════╩══════╝ █▓▒░ ▀▄▌▐ ▖▗▘▙▚▛▜▝▞▟ ⣿⡇⠿⣀⢸\r\n" +
        "\x1b[38;2;189;147;249m\uE0B6\x1b[48;2;189;147;249m\x1b[38;2;0;0;0m \uF07C ~/Projetos \x1b[38;2;189;147;249m\x1b[48;2;80;250;123m\uE0B0\x1b[38;2;0;0;0m \uE0A0 main \x1b[0m\x1b[38;2;80;250;123m\uE0B0\x1b[0m ❯  \uE0B2\uE0B4\uE0B8\uE0BA\uE0BC\uE0BE\r\n" +
        "emoji: 😀 🚀 👍🏽 👨‍👩‍👧 🇧🇷  cjk: 中文字  ícones: \uF115 \uE718 \uE73C \uF09B \U000F02A2 \uF489  acento: e\u0301 a\u0303 n\u0303\r\n" +
        "\x1b]8;;https://example.com\x07link de verdade\x1b]8;;\x07 e https://exemplo.com.br/caminho\r\n";

    private static string ArquivoDaAmostra()
    {
        var rgb = string.Concat(Enumerable.Range(0, 48).Select(i =>
        {
            var r = (int)(255 * i / 47.0);
            return $"\x1b[48;2;{r};{80};{255 - r}m ";
        }));
        var arquivo = Path.Combine(Isolamento.Pasta, "amostra.txt");
        File.WriteAllText(arquivo, Amostra.Replace("{RGB}", rgb));
        return arquivo;
    }

    private static Color Pixel(WriteableBitmap bmp, Point p)
    {
        using var fb = bmp.Lock();
        var x = (int)Math.Round(p.X);
        var y = (int)Math.Round(p.Y);
        var v = (uint)Marshal.ReadInt32(fb.Address + y * fb.RowBytes + x * 4);
        byte a = (byte)(v >> 24), c2 = (byte)(v >> 16), c1 = (byte)(v >> 8), c0 = (byte)v;
        return fb.Format == PixelFormat.Rgba8888 ? Color.FromArgb(a, c0, c1, c2) : Color.FromArgb(a, c2, c1, c0);
    }

    [AvaloniaFact]
    public void ACorDeFundoDaCelulaSaiExataEAFotoTemTudo()
    {
        Isolamento.Config(c => c.TamanhoDaFonte = 15);
        var arquivo = ArquivoDaAmostra();
        var j = Gerenciador.NovaJanela(new Pedido
        {
            Pasta = "/tmp",
            Comando = ["bash", "--norc", "--noprofile", "-c", $"printf '\\033[H\\033[2J'; cat '{arquivo}'; sleep 600"],
        });
        j.Width = 1180;
        j.Height = 520;
        var p = j.PainelAtivo!;
        Assert.True(Esperar.Ate(() => JanelaTests.Texto(p).Contains("link de verdade")));
        Esperar.Um(50);

        var frame = j.CaptureRenderedFrame();
        Assert.NotNull(frame);
        var t = p.Terminal;
        var centro = t.TranslatePoint(new Point(6 + 1.5 * t.LarguraDaCelula, 6 + 0.5 * t.AlturaDaCelula), j)!.Value;
        var vermelho = Pixel(frame!, centro);
        Assert.Equal(Color.Parse("#ff5555"), Color.FromRgb(vermelho.R, vermelho.G, vermelho.B));

        // a grade é exata: a célula tem a largura de um pixel inteiro
        Assert.Equal(Math.Round(t.LarguraDaCelula), t.LarguraDaCelula, 6);
        JanelaTests.Foto(j, "7-amostra");
    }

    [AvaloniaFact]
    public void OsEsquemasMudamAJanelaJunto()
    {
        Isolamento.Config(c => c.Esquema = "Catppuccin Mocha");
        var j = Gerenciador.NovaJanela(new Pedido { Pasta = "/tmp" });
        Assert.True(Esperar.Ate(() => JanelaTests.Texto(j.PainelAtivo!).Contains('$')));
        j.NovaAba();
        j.Dividir(true);
        Assert.True(Esperar.Ate(() => j.AbaAtiva!.Arvore.Paineis.All(p => JanelaTests.Texto(p).Contains('$'))));
        JanelaTests.Foto(j, "8-catppuccin");
        Gerenciador.Alterar(c => c.Esquema = "One Half Light");
        Esperar.Um(50);
        JanelaTests.Foto(j, "9-claro");
        Assert.Equal(Color.Parse("#fafafa"), ((ISolidColorBrush)Application.Current!.Resources["FundoDaAbaAtiva"]!).Color);
    }
}
