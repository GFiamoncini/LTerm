using System.Text;
using Avalonia.Input;
using LTerm.Emulador;
using Xunit;
using Motor = XTerm.Terminal;

namespace LTerm.Testes;

public class TecladoTests
{
    private static Motor NovoMotor() => new(new XTerm.Options.TerminalOptions { Cols = 80, Rows = 24 });

    private static string? T(Motor m, Key k, KeyModifiers mods = KeyModifiers.None, string? simbolo = null) =>
        Teclado.Traduzir(k, mods, simbolo, m);

    [Fact]
    public void TeclasEspeciaisNoJeitoClassico()
    {
        var m = NovoMotor();
        Assert.Equal("\r", T(m, Key.Enter));
        Assert.Equal("\x1b\r", T(m, Key.Enter, KeyModifiers.Alt));
        Assert.Equal("\x7f", T(m, Key.Back));
        Assert.Equal("\b", T(m, Key.Back, KeyModifiers.Control));
        Assert.Equal("\x1b\x7f", T(m, Key.Back, KeyModifiers.Alt));
        Assert.Equal("\t", T(m, Key.Tab));
        Assert.Equal("\x1b[Z", T(m, Key.Tab, KeyModifiers.Shift));
        Assert.Equal("\x1b[A", T(m, Key.Up));
        Assert.Equal("\x1b[1;5D", T(m, Key.Left, KeyModifiers.Control));
        Assert.Equal("\x1b[3~", T(m, Key.Delete));
        Assert.Equal("\x1bOP", T(m, Key.F1));
        Assert.Equal("\x1b", T(m, Key.Escape));
    }

    [Fact]
    public void CtrlELetraViramOsControles()
    {
        var m = NovoMotor();
        Assert.Equal("\x03", T(m, Key.C, KeyModifiers.Control, "c"));
        Assert.Equal("\x1a", T(m, Key.Z, KeyModifiers.Control, "z"));
        Assert.Equal("\0", T(m, Key.Space, KeyModifiers.Control, " "));
        Assert.Equal("\x1f", T(m, Key.OemMinus, KeyModifiers.Control | KeyModifiers.Shift, "_"));
        Assert.Equal("\x1c", T(m, Key.OemPipe, KeyModifiers.Control, "\\"));
        Assert.Equal("\x1b\x02", T(m, Key.B, KeyModifiers.Control | KeyModifiers.Alt, "b"));
    }

    [Fact]
    public void AltELetraMandaEscEALetra()
    {
        var m = NovoMotor();
        Assert.Equal("\x1b" + "b", T(m, Key.B, KeyModifiers.Alt, "b"));
        Assert.Equal("\x1b" + "B", T(m, Key.B, KeyModifiers.Alt | KeyModifiers.Shift, "B"));
        Assert.Equal("\x1b.", T(m, Key.OemPeriod, KeyModifiers.Alt, "."));
    }

    [Fact]
    public void TextoComumFicaParaOTextInput()
    {
        var m = NovoMotor();
        Assert.Null(T(m, Key.A, KeyModifiers.None, "a"));
        Assert.Null(T(m, Key.A, KeyModifiers.Shift, "A"));
        Assert.Null(T(m, Key.Space, KeyModifiers.None, " "));
        Assert.Null(T(m, Key.NumPad5, KeyModifiers.None, "5"));
    }

    [Fact]
    public void SetasNoModoDeAplicacao()
    {
        var m = NovoMotor();
        m.Write("\x1b[?1h");
        Assert.Equal("\x1bOA", T(m, Key.Up));
    }

    [Fact]
    public void TecladoNumericoETextoMesmoNoModoDeAplicacao()
    {
        var m = NovoMotor();
        m.Write("\x1b[?1h\x1b="); // o smkx, que o oh-my-zsh manda a cada prompt
        Assert.True(m.ApplicationKeypad);
        for (var k = Key.NumPad0; k <= Key.NumPad9; k++) Assert.Null(T(m, k, KeyModifiers.None, (k - Key.NumPad0).ToString()));
        foreach (var (k, s) in new[] { (Key.Decimal, ","), (Key.Divide, "/"), (Key.Multiply, "*"), (Key.Subtract, "-"), (Key.Add, "+") })
            Assert.Null(T(m, k, KeyModifiers.None, s));
    }

    [Fact]
    public void NoProtocoloDoKittyOShiftEnterQuebraALinha()
    {
        var m = NovoMotor();
        m.Write("\x1b[>1u"); // o que o Claude Code pede
        Assert.True(m.KittyKeyboardActive);
        Assert.Equal("\x1b[13;2u", T(m, Key.Enter, KeyModifiers.Shift));
        Assert.Equal("\r", T(m, Key.Enter));
        Assert.Equal("\x1b[99;5u", T(m, Key.C, KeyModifiers.Control, "c"));
        Assert.Equal("\x1b[27u", T(m, Key.Escape));
        Assert.Null(T(m, Key.A, KeyModifiers.None, "a"));
        m.Write("\x1b[<u");
        Assert.False(m.KittyKeyboardActive);
        Assert.Equal("\r", T(m, Key.Enter, KeyModifiers.Shift));
    }
}

public class SelecaoEBuscaTests
{
    private static Motor Motor(int cols = 40, int rows = 5, int historico = 100) =>
        new(new XTerm.Options.TerminalOptions { Cols = cols, Rows = rows, Scrollback = historico });

    [Fact]
    public void DoisCliquesPegamOCaminhoInteiro()
    {
        var m = Motor(60);
        m.Write("ls -la /home/gf/Projetos/x.txt agora");
        var s = new Selecao();
        s.Iniciar(m.Buffer, new Ponto(0, 20), ModoDeSelecao.Palavra);
        Assert.Equal("/home/gf/Projetos/x.txt", s.Texto(m.Buffer));
    }

    [Fact]
    public void AURLQueQuebrouDeLinhaVemInteiraNaPalavra()
    {
        var m = Motor(20);
        m.Write("ver https://exemplo.com/um/caminho/longo fim");
        var s = new Selecao();
        s.Iniciar(m.Buffer, new Ponto(1, 3), ModoDeSelecao.Palavra);
        Assert.Equal("https://exemplo.com/um/caminho/longo", s.Texto(m.Buffer));
    }

    [Fact]
    public void OTextoCopiadoSaiSemOsEspacosDoFimEComALinhaQuebradaInteira()
    {
        var m = Motor(20);
        m.Write("curta\r\n" + new string('a', 25) + "\r\nfim");
        var s = new Selecao();
        s.Iniciar(m.Buffer, new Ponto(0, 0), ModoDeSelecao.Normal);
        s.Estender(m.Buffer, new Ponto(3, 2));
        Assert.Equal("curta\n" + new string('a', 25) + "\nfim", s.Texto(m.Buffer));
    }

    [Fact]
    public void TresCliquesPegamALinhaLogica()
    {
        var m = Motor(10);
        m.Write("0123456789abcde\r\noutra");
        var s = new Selecao();
        s.Iniciar(m.Buffer, new Ponto(1, 2), ModoDeSelecao.Linha);
        Assert.Equal("0123456789abcde", s.Texto(m.Buffer));
    }

    [Fact]
    public void OBlocoPegaASMesmasColunasEmCadaLinha()
    {
        var m = Motor(20);
        m.Write("abcdef\r\nghijkl\r\nmnopqr");
        var s = new Selecao();
        s.Iniciar(m.Buffer, new Ponto(0, 1), ModoDeSelecao.Bloco);
        s.Estender(m.Buffer, new Ponto(2, 3));
        Assert.Equal("bcd\nhij\nnop", s.Texto(m.Buffer));
    }

    [Fact]
    public void CaractereLargoEEmojiSaemInteiros()
    {
        var m = Motor(20);
        m.Write("a中b😀c");
        var s = new Selecao();
        s.Iniciar(m.Buffer, new Ponto(0, 0), ModoDeSelecao.Normal);
        s.Estender(m.Buffer, new Ponto(0, 6));
        Assert.Equal("a中b😀c", s.Texto(m.Buffer));
    }

    [Fact]
    public void ASelecaoNaoAndaQuandoOHistoricoEnche()
    {
        var m = Motor(20, 3, 5);
        for (var i = 0; i < 6; i++) m.Write($"linha {i}\r\n");
        var b = m.Buffer;
        var indice = Enumerable.Range(0, b.Lines.Length).First(i => b.GetLine(i)!.TranslateToString(true, 0, 20) == "linha 3");
        var s = new Selecao();
        s.Iniciar(b, new Ponto(Selecao.Absoluta(b, indice), 0), ModoDeSelecao.Linha);
        Assert.Equal("linha 3", s.Texto(b));
        m.Write("linha 6\r\nlinha 7\r\n");
        Assert.True(b.TrimmedLines > 0);
        Assert.Equal("linha 3", s.Texto(m.Buffer));
    }

    [Fact]
    public void ABuscaAchaAtravesDaQuebraEIgnoraCaixaSemMaiuscula()
    {
        var m = Motor(10);
        m.Write("procure ERRO aqui\r\noutro erro\r\nErro final");
        var achados = Busca.Achar(m.Buffer, "erro");
        Assert.Equal(3, achados.Count);
        Assert.Equal(new Ponto(0, 8), achados[0].Ini); // "ERRO" começa na coluna 8 e quebra para a linha 1
        Assert.Equal(new Ponto(1, 1), achados[0].Fim);
        Assert.Single(Busca.Achar(m.Buffer, "Erro"));
    }

    [Fact]
    public void AchaOEnderecoSobOMouseSemAPontuacaoDoFim()
    {
        var m = Motor(80);
        m.Write("veja (https://pt.wikipedia.org/wiki/Teste_(software)), e www.exemplo.com.");
        var link = Links.Em(m.Buffer, 0, 20);
        Assert.Equal("https://pt.wikipedia.org/wiki/Teste_(software)", link?.Url);
        Assert.Equal("https://www.exemplo.com", Links.Em(m.Buffer, 0, 62)?.Url);
        Assert.Null(Links.Em(m.Buffer, 0, 1));
    }

    [Fact]
    public void OLinkMarcadoPeloProgramaVale()
    {
        var m = Motor(40);
        m.Write("ab\x1b]8;;https://x.y/z\x07link\x1b]8;;\x07cd");
        var link = Links.Em(m.Buffer, 0, 3);
        Assert.Equal("https://x.y/z", link?.Url);
        Assert.Equal(new Trecho(new Ponto(0, 2), new Ponto(0, 5)), link?.Trecho);
    }

    [Theory]
    [InlineData("https://a.b", true)]
    [InlineData("file:///tmp/x", true)]
    [InlineData("mailto:a@b.c", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("ssh://host", false)]
    public void SoAbreOQueESeguro(string url, bool pode) => Assert.Equal(pode, Links.PodeAbrir(url));
}

public class SessaoTests
{
    [Fact]
    public void QuemRolouParaCimaNaoVeOTextoAndarQuandoOHistoricoEnche()
    {
        using var s = new Sessao(20, 3, 5);
        for (var i = 0; i < 10; i++) s.Alimentar(Encoding.UTF8.GetBytes($"linha {i}\r\n"));
        var m = s.Motor;
        m.ScrollLines(-2);
        var antes = m.Buffer.GetLine(m.Buffer.YDisp)!.TranslateToString(true, 0, 20);
        s.Alimentar("mais\r\noutra\r\n"u8.ToArray());
        Assert.Equal(antes, m.Buffer.GetLine(m.Buffer.YDisp)!.TranslateToString(true, 0, 20));
    }

    [Fact]
    public void AsRespostasDoMotorVoltamParaOProcessoEAColagemProtegida()
    {
        using var s = new Sessao(20, 5, 10);
        var m = s.Motor;
        var enviado = new StringBuilder();
        m.DataReceived += (_, e) => enviado.Append(e.Data);
        m.Write("\x1b[?2004h");
        s.Colar("a\r\nb");
        Assert.Equal("\x1b[200~a\rb\x1b[201~", enviado.ToString());
    }

    [Fact]
    public void AcentoCortadoEntreDuasLeiturasChegaInteiro()
    {
        using var s = new Sessao(20, 3, 10);
        var e = Encoding.UTF8.GetBytes("ação");
        s.Alimentar(e.AsSpan(0, 2));
        s.Alimentar(e.AsSpan(2));
        Assert.Equal("ação", s.Motor.Buffer.GetLine(0)!.TranslateToString(true, 0, 20));
    }
}
