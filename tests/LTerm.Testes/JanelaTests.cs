using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using LTerm.Janelas;
using Xunit;

namespace LTerm.Testes;

/// <summary>
/// A janela inteira, com bash de verdade nos painéis (sem o .bashrc do usuário). Com LTERM_FOTOS=pasta,
/// grava as fotos das telas, para conferir o visual.
/// </summary>
public class JanelaTests : IDisposable
{
    public void Dispose()
    {
        foreach (var j in Gerenciador.Janelas.ToList()) j.FecharSemPerguntar();
        Esperar.Um(20);
    }

    private static JanelaPrincipal Abrir(Pedido? p = null, Action<LTerm.Config.Configuracao>? ajuste = null)
    {
        Isolamento.Config(ajuste);
        var j = Gerenciador.NovaJanela(p ?? new Pedido { Pasta = "/tmp" });
        Assert.True(Esperar.Ate(() => Texto(j.PainelAtivo!).Contains('$')), "o shell não mostrou o prompt");
        return j;
    }

    internal static string Texto(Painel p)
    {
        var b = p.Sessao.Motor.Buffer;
        return string.Join("\n", Enumerable.Range(0, b.Lines.Length).Select(i => b.GetLine(i)!.TranslateToString(true, 0, b.Cols)));
    }

    private static void Tecla(Window j, Key k, RawInputModifiers m = RawInputModifiers.None, PhysicalKey f = PhysicalKey.None, string? simbolo = null)
    {
        j.KeyPress(k, m, f, simbolo);
        // a tecla pode ter fechado a janela (Enter confirmando o fechar)
        if (j.PlatformImpl is not null) j.KeyRelease(k, m, f, simbolo);
        Esperar.Um(10);
    }

    private static void Digitar(Window j, string texto)
    {
        j.KeyTextInput(texto);
        Esperar.Um(10);
    }

    private static void Enter(Window j) => Tecla(j, Key.Enter, f: PhysicalKey.Enter);

    internal static void Foto(Window j, string nome)
    {
        var pasta = Environment.GetEnvironmentVariable("LTERM_FOTOS");
        if (string.IsNullOrEmpty(pasta)) return;
        Directory.CreateDirectory(pasta);
        Esperar.Um(30);
        j.CaptureRenderedFrame()?.Save(Path.Combine(pasta, nome + ".png"));
    }

    [AvaloniaFact]
    public void AbreNoShellNaPastaPedidaEODigitadoChegaAEle()
    {
        var j = Abrir();
        Digitar(j, "echo oi-$((40+2))");
        Enter(j);
        Assert.True(Esperar.Ate(() => Texto(j.PainelAtivo!).Contains("oi-42")));
        Digitar(j, "pwd");
        Enter(j);
        Assert.True(Esperar.Ate(() => Texto(j.PainelAtivo!).Contains("\n/tmp")), Texto(j.PainelAtivo!));
        Foto(j, "1-uma-aba");
    }

    [AvaloniaFact]
    public void AcentosEEmojiDigitadosVoltamIguais()
    {
        var j = Abrir();
        Digitar(j, "echo ação-çã-😀");
        Enter(j);
        Assert.True(Esperar.Ate(() => Texto(j.PainelAtivo!).Contains("\nação-çã-😀")));
    }

    [AvaloniaFact]
    public void OsAtalhosDoWindowsTerminalDividemNavegamEFecham()
    {
        var j = Abrir();
        var aba = j.AbaAtiva!;
        var primeiro = aba.Ativo;

        Tecla(j, Key.OemPlus, RawInputModifiers.Alt | RawInputModifiers.Shift, PhysicalKey.Equal, "+");
        Assert.Equal(2, aba.Arvore.Quantos);
        var direita = aba.Ativo;
        Assert.NotEqual(primeiro, direita);

        Tecla(j, Key.OemMinus, RawInputModifiers.Alt | RawInputModifiers.Shift, PhysicalKey.Minus, "_");
        Assert.Equal(3, aba.Arvore.Quantos);
        var embaixo = aba.Ativo;
        Esperar.Um(50);
        var rd = aba.Arvore.RetanguloDe(direita)!.Value;
        var re = aba.Arvore.RetanguloDe(embaixo)!.Value;
        var rp = aba.Arvore.RetanguloDe(primeiro)!.Value;
        Assert.True(rp.Right <= rd.Left, "o segundo fica à direita do primeiro");
        Assert.True(rd.Bottom <= re.Top, "o terceiro fica embaixo do segundo");

        // Alt+← vai para o da esquerda, Alt+→ volta para a coluna da direita
        Tecla(j, Key.Left, RawInputModifiers.Alt, PhysicalKey.ArrowLeft);
        Assert.Equal(primeiro, aba.Ativo);
        Tecla(j, Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight);
        Assert.NotEqual(primeiro, aba.Ativo);
        Assert.True(Esperar.Ate(() => aba.Arvore.Paineis.All(p => Texto(p).Contains('$'))), "todos os painéis com shell");
        Foto(j, "2-tres-paineis");

        // Alt+Shift+← move o divisor; Ctrl+Shift+Z amplia
        var antes = aba.Arvore.RetanguloDe(primeiro)!.Value.Width;
        Tecla(j, Key.Left, RawInputModifiers.Alt | RawInputModifiers.Shift, PhysicalKey.ArrowLeft);
        Esperar.Um(30);
        Assert.True(aba.Arvore.RetanguloDe(primeiro)!.Value.Width < antes);
        Tecla(j, Key.Z, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Z, "Z");
        Assert.NotNull(aba.Arvore.Ampliado);
        Tecla(j, Key.Z, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Z, "Z");
        Assert.Null(aba.Arvore.Ampliado);

        // Ctrl+Shift+W fecha o painel ativo (o shell parado não pergunta nada)
        Tecla(j, Key.W, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.W, "W");
        Assert.Equal(2, aba.Arvore.Quantos);
        Assert.Contains(aba.Ativo, aba.Arvore.Paineis);
    }

    [AvaloniaFact]
    public void ComUmPainelSoOAltSetaContinuaDoShell()
    {
        var j = Abrir();
        Digitar(j, "cat -v");
        Enter(j);
        Esperar.Um(100);
        Tecla(j, Key.Left, RawInputModifiers.Alt, PhysicalKey.ArrowLeft);
        Enter(j);
        Assert.True(Esperar.Ate(() => Texto(j.PainelAtivo!).Contains("^[[1;3D")), Texto(j.PainelAtivo!));
        Assert.Equal(1, j.AbaAtiva!.Arvore.Quantos);
    }

    [AvaloniaFact]
    public void AbasNovasTrocamMudamDeLugarEVaoParaOutraJanela()
    {
        var j = Abrir();
        Tecla(j, Key.T, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.T, "T");
        Tecla(j, Key.T, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.T, "T");
        Assert.Equal(3, j.Abas.Count);
        Assert.Equal(j.Abas[2], j.AbaAtiva);
        // a aba nova nasce na pasta do painel de onde saiu
        Assert.True(Esperar.Ate(() => j.Abas.All(a => a.Ativo.Sessao.PastaAtual() == "/tmp")));

        Tecla(j, Key.Tab, RawInputModifiers.Control, PhysicalKey.Tab);
        Assert.Equal(j.Abas[0], j.AbaAtiva);
        Tecla(j, Key.D2, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.Digit2, "2");
        Assert.Equal(j.Abas[1], j.AbaAtiva);

        var segunda = j.AbaAtiva!;
        Tecla(j, Key.PageDown, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.PageDown);
        Assert.Equal(segunda, j.Abas[2]);
        // o divisor só aparece entre as duas apagadas (a ativa é a última)
        var divisores = j.Faixa.Children.Cast<FaixaDeAbas.Botao>().ToDictionary(b => b.Aba, b => ((Panel)b.Child!).Children[1].IsVisible);
        Assert.Equal([true, false, false], j.Abas.Select(a => divisores[a]));
        Foto(j, "3-tres-abas");

        var pid = segunda.Ativo.Sessao.Pid;
        j.Executar("abaParaNovaJanela");
        Assert.Equal(2, Gerenciador.Janelas.Count);
        var outra = Gerenciador.Janelas.Single(x => x != j);
        Assert.Equal(segunda, Assert.Single(outra.Abas));
        Assert.Equal(pid, segunda.Ativo.Sessao.Pid); // o mesmo terminal, vivo
        Assert.Equal(2, j.Abas.Count);

        // e volta, soltando na faixa da primeira janela
        var primeira = j.Abas[0];
        Gerenciador.SoltarAba(primeira, j, outra.Faixa.PointToScreen(new Point(5, 10)));
        Assert.Equal(2, outra.Abas.Count);
        Assert.Contains(primeira, outra.Abas);
        Assert.Single(j.Abas);
    }

    private static (PixelRect Area, double Escala) AreaUtil(Window j)
    {
        var tela = j.Screens.Primary;
        Assert.NotNull(tela);
        return (tela.WorkingArea, tela.Scaling);
    }

    private static PixelRect Lugar(Window j, double escala) =>
        new(j.Position, PixelSize.FromSize(new Size(j.Width, j.Height), escala));

    [AvaloniaFact]
    public void PrimeiraJanelaCentraNoPrimarioECabeNaAreaUtil()
    {
        // a nova não pode ser a "última ativa" dela mesma: ia para (0,0) + o degrau, no monitor da esquerda. E o
        // tamanho lembrado (o encaixe do mosaico noutro monitor) é cortado na área útil: maior, o GNOME a tirava do LG
        LTerm.Config.Estado.Alterar(e => { e.Largura = 4000; e.Altura = 3000; });
        var primeira = Abrir();
        Assert.Equal(WindowStartupLocation.CenterScreen, primeira.WindowStartupLocation);
        var (area, escala) = AreaUtil(primeira);
        Assert.True(area.Width / escala < 4000 && area.Height / escala < 3000, $"a tela do teste ({area}) já cabe 4000x3000");
        Assert.True(area.Contains(Lugar(primeira, escala)), $"{Lugar(primeira, escala)} não cabe em {area}");
    }

    [AvaloniaFact]
    public void ProximaJanelaDesceUmDegrauDoMesmoTamanho()
    {
        LTerm.Config.Estado.Alterar(e => { e.Largura = 600; e.Altura = 400; });
        var primeira = Abrir();
        var segunda = Gerenciador.NovaJanela(new Pedido { Pasta = "/tmp" });
        Assert.Equal(WindowStartupLocation.Manual, segunda.WindowStartupLocation);
        Assert.Equal(primeira.Position + new PixelPoint(36, 36), segunda.Position);
        Assert.Equal((600.0, 400.0), (segunda.Width, segunda.Height));
    }

    [AvaloniaFact]
    public void CascataQueNaoCabeVoltaAoComecoDaAreaSemEncolher()
    {
        // o corte contava do degrau até a borda: cada janela nova saía 36 px mais baixa e, no mínimo da altura, passava
        // do rodapé da área útil (o GNOME a levava para o outro monitor)
        var primeira = Abrir();
        var (area, escala) = AreaUtil(primeira);
        // mais alta que a área útil e um pouco mais estreita: o degrau só cabe para o lado, e dá a volta
        LTerm.Config.Estado.Alterar(e => { e.Largura = (area.Width - 100) / escala; e.Altura = 3000; });
        var janelas = Enumerable.Range(0, 4).Select(_ => Gerenciador.NovaJanela(new Pedido { Pasta = "/tmp" })).ToList();
        var anterior = primeira;
        foreach (var j in janelas)
        {
            Assert.Equal((janelas[0].Width, janelas[0].Height), (j.Width, j.Height));
            Assert.True(area.Contains(Lugar(j, escala)), $"{Lugar(j, escala)} passa de {area}");
            Assert.NotEqual(anterior.Position, j.Position);
            anterior = j;
        }
        Assert.Equal(area.Height / escala, janelas[0].Height, 3);
        Assert.Contains(janelas, j => j.Position.X == area.X);
    }

    [AvaloniaFact]
    public void AnteriorForaDaTelaTrazANovaParaDentro()
    {
        // o degrau fora de todos os monitores não dava tela para cortar: a nova abria fora, com o tamanho lembrado inteiro
        LTerm.Config.Estado.Alterar(e => { e.Largura = 4000; e.Altura = 3000; });
        var primeira = Abrir();
        var (area, escala) = AreaUtil(primeira);
        primeira.Position = new PixelPoint(area.X - 6000, area.Y + 50);
        Esperar.Um(20);
        var segunda = Gerenciador.NovaJanela(new Pedido { Pasta = "/tmp" });
        Assert.True(area.Contains(Lugar(segunda, escala)), $"{Lugar(segunda, escala)} fora de {area}");
    }

    [AvaloniaFact]
    public void OCorteNaoEncolheOTamanhoLembrado()
    {
        // gravado, o tamanho cortado encolhia a cada sessão (e o do outro monitor se perdia)
        LTerm.Config.Estado.Alterar(e => { e.Largura = 4000; e.Altura = 3000; });
        var j = Abrir();
        Assert.True(j.Height < 3000);
        j.FecharSemPerguntar();
        Esperar.Um(20);
        var estado = LTerm.Config.Estado.Ler();
        Assert.Equal((4000.0, 3000.0), (estado.Largura, estado.Altura));

        // mudada depois do corte, fica o tamanho novo
        j = Abrir();
        j.Width = 700;
        j.Height = 450;
        Assert.True(Esperar.Ate(() => j.Bounds.Size == new Size(700, 450)), $"a janela ficou em {j.Bounds.Size}");
        j.FecharSemPerguntar();
        Esperar.Um(20);
        estado = LTerm.Config.Estado.Ler();
        Assert.Equal((700.0, 450.0), (estado.Largura, estado.Altura));
    }

    [AvaloniaFact]
    public void FecharComComandoRodandoPerguntaAntes()
    {
        var j = Abrir();
        Digitar(j, "sleep 30");
        Enter(j);
        Assert.True(Esperar.Ate(() => j.PainelAtivo!.Sessao.Ocupada()));
        Assert.Equal("sleep", j.PainelAtivo!.Sessao.ComandoEmPrimeiroPlano());

        j.Executar("fecharAba");
        Esperar.Um(30);
        Assert.Single(j.CamadaModal.Children);
        Foto(j, "4-confirmar");
        Tecla(j, Key.Escape, f: PhysicalKey.Escape);
        Assert.Empty(j.CamadaModal.Children);
        Assert.Single(j.Abas);

        // fechar a janela também pergunta
        j.Close();
        Esperar.Um(30);
        Assert.Single(j.CamadaModal.Children);
        Assert.Contains(j, Gerenciador.Janelas);
        Enter(j);
        Esperar.Um(30);
        Assert.DoesNotContain(j, Gerenciador.Janelas);
    }

    [AvaloniaFact]
    public void OShellQueSaiComErroDeixaOAvisoEEnterFecha()
    {
        var j = Abrir();
        Tecla(j, Key.T, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.T, "T");
        Assert.True(Esperar.Ate(() => Texto(j.PainelAtivo!).Contains('$')));
        Digitar(j, "exit 3");
        Enter(j);
        Assert.True(Esperar.Ate(() => Texto(j.PainelAtivo!).Contains("código 3")));
        Assert.Equal(2, j.Abas.Count);
        Enter(j);
        Assert.True(Esperar.Ate(() => j.Abas.Count == 1));

        // saindo com 0, o painel fecha sozinho
        Digitar(j, "exit");
        Enter(j);
        Assert.True(Esperar.Ate(() => !Gerenciador.Janelas.Contains(j)));
    }

    [AvaloniaFact]
    public void APaletaAchaEFazOComando()
    {
        var j = Abrir();
        Tecla(j, Key.P, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.P, "P");
        Digitar(j, "dividir baixo");
        Foto(j, "5-paleta");
        Enter(j);
        Esperar.Um(30);
        Assert.Equal(2, j.AbaAtiva!.Arvore.Quantos);
        var r = j.AbaAtiva.Arvore.Paineis.Select(p => j.AbaAtiva.Arvore.RetanguloDe(p)!.Value).ToList();
        Assert.True(r[0].Bottom <= r[1].Top);
    }

    [AvaloniaFact]
    public void ABuscaMarcaOsTrechos()
    {
        var j = Abrir();
        Digitar(j, "for i in 1 2 3; do echo achei-$i; done");
        Enter(j);
        Assert.True(Esperar.Ate(() => Texto(j.PainelAtivo!).Contains("achei-3")));
        Tecla(j, Key.F, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.F, "F");
        Digitar(j, "achei");
        Assert.True(Esperar.Ate(() => j.PainelAtivo!.Terminal.Achados.Count == 4), $"{j.PainelAtivo!.Terminal.Achados.Count} achados; foco em {j.FocusManager?.GetFocusedElement()}"); // os 3 e o comando
        Foto(j, "6-busca");
        Tecla(j, Key.Escape, f: PhysicalKey.Escape);
        Assert.Empty(j.PainelAtivo!.Terminal.Achados);
        Assert.True(j.PainelAtivo.Terminal.IsFocused);
    }

    [AvaloniaFact]
    public void ArrastarSelecionaECtrlCCopiaSemMandarOInterrompe()
    {
        var j = Abrir();
        Digitar(j, "echo palavra-unica");
        Enter(j);
        Assert.True(Esperar.Ate(() => Texto(j.PainelAtivo!).Contains("\npalavra-unica")));
        var t = j.PainelAtivo!.Terminal;
        var b = j.PainelAtivo.Sessao.Motor.Buffer;
        var linha = Enumerable.Range(0, b.Rows).First(r => b.GetLine(b.YDisp + r)!.TranslateToString(true, 0, b.Cols) == "palavra-unica");
        Point Celula(int col) => t.TranslatePoint(new Point(6 + (col + 0.5) * t.LarguraDaCelula, 6 + (linha + 0.5) * t.AlturaDaCelula), j)!.Value;

        // dois cliques na palavra
        j.MouseDown(Celula(3), MouseButton.Left);
        j.MouseUp(Celula(3), MouseButton.Left);
        j.MouseDown(Celula(3), MouseButton.Left);
        j.MouseUp(Celula(3), MouseButton.Left);
        Esperar.Um(20);
        Assert.Equal("palavra-unica", t.Selecao.Texto(b));
        Tecla(j, Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
        Assert.Equal("palavra-unica", Isolamento.AreaDeTransferencia);
        Assert.False(t.Selecao.Ativa);

        // Ctrl+V cola
        Isolamento.AreaDeTransferencia = "echo colado-$((1+1))";
        Tecla(j, Key.V, RawInputModifiers.Control, PhysicalKey.V, "v");
        Enter(j);
        Assert.True(Esperar.Ate(() => Texto(j.PainelAtivo!).Contains("\ncolado-2")));
    }

    [AvaloniaFact]
    public void AConfiguracaoMudaAoVivoEZoomEDoPainel()
    {
        var j = Abrir();
        var t = j.PainelAtivo!.Terminal;
        var colunas = t.Colunas;
        Gerenciador.Alterar(c => c.TamanhoDaFonte = 20);
        Esperar.Um(30);
        Assert.True(t.Colunas < colunas, "fonte maior, menos colunas");
        Assert.Equal(t.Colunas, j.PainelAtivo.Sessao.Motor.Cols);

        // o zoom é do painel; um passo pode cair na mesma largura de célula (ela é arredondada no
        // pixel), três não
        var antes = t.Colunas;
        for (var i = 0; i < 3; i++) Tecla(j, Key.OemMinus, RawInputModifiers.Control, PhysicalKey.Minus, "-");
        Esperar.Um(30);
        Assert.Equal(17, t.TamanhoDaFonte);
        Assert.True(t.Colunas > antes, $"{t.Colunas} > {antes}?");
        Assert.Equal(t.Colunas, j.PainelAtivo.Sessao.Motor.Cols);
        Tecla(j, Key.D0, RawInputModifiers.Control, PhysicalKey.Digit0, "0");
        Esperar.Um(30);
        Assert.Equal(antes, t.Colunas);
    }

    [AvaloniaFact]
    public void OProgramaDeTelaCheiaRecebeOMouseEARodaVolta()
    {
        var j = Abrir();
        var p = j.PainelAtivo!;
        // o modo de mouse do programa: o clique vira sequência, a roda também
        Digitar(j, "printf '\\e[?1000h\\e[?1006h'; cat -v");
        Enter(j);
        Assert.True(Esperar.Ate(() => p.Sessao.Motor.MouseTrackingMode != XTerm.Input.MouseTrackingMode.None));
        var centro = p.Terminal.TranslatePoint(new Point(6 + 2.5 * p.Terminal.LarguraDaCelula, 6 + 1.5 * p.Terminal.AlturaDaCelula), j)!.Value;
        j.MouseDown(centro, MouseButton.Left);
        j.MouseUp(centro, MouseButton.Left);
        Assert.True(Esperar.Ate(() => Texto(p).Contains("^[[<0;3;2M")), Texto(p));
        Assert.False(p.Terminal.Selecao.Ativa);
    }
}
