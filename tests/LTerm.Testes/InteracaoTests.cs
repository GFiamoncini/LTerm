using System.Diagnostics;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using LTerm.Config;
using LTerm.Janelas;
using Xunit;
using Xunit.Abstractions;

namespace LTerm.Testes;

/// <summary>O mouse nas abas e nos divisores, os menus, as configurações, a instância única e o desempenho.</summary>
public class InteracaoTests(ITestOutputHelper saida) : IDisposable
{
    public void Dispose()
    {
        foreach (var j in Gerenciador.Janelas.ToList()) j.FecharSemPerguntar();
        foreach (var w in (Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Windows.ToList() ?? [])
            w.Close();
        Esperar.Um(20);
    }

    private static JanelaPrincipal Abrir(Action<Configuracao>? ajuste = null)
    {
        Isolamento.Config(ajuste);
        var j = Gerenciador.NovaJanela(new Pedido { Pasta = "/tmp" });
        Assert.True(Esperar.Ate(() => JanelaTests.Texto(j.PainelAtivo!).Contains('$')));
        return j;
    }

    private static Point Centro(Visual v, Visual relativoA) =>
        v.TranslatePoint(new Point(v.Bounds.Width / 2, v.Bounds.Height / 2), relativoA)!.Value;

    [AvaloniaFact]
    public void ArrastarAAbaReordena()
    {
        var j = Abrir();
        j.NovaAba();
        j.NovaAba();
        Esperar.Um(30);
        var primeira = j.Abas[0];
        var botoes = j.Faixa.Children.OfType<Control>().ToList();
        var origem = Centro(botoes.First(b => b.GetType().Name == "Botao" && ((dynamic)b).Aba == primeira), j);
        var destino = Centro(botoes.Last(), j);
        j.MouseDown(origem, MouseButton.Left);
        j.MouseMove(origem + new Point(20, 0));
        j.MouseMove(destino);
        j.MouseUp(destino, MouseButton.Left);
        Esperar.Um(30);
        Assert.Equal(primeira, j.Abas[2]);
        Assert.Single(Gerenciador.Janelas);
    }

    [AvaloniaFact]
    public void ArrastarODivisorMudaAProporcaoEDoisCliquesVoltamAoMeio()
    {
        var j = Abrir();
        j.Dividir(true);
        Esperar.Um(50);
        var arvore = j.AbaAtiva!.Arvore;
        var esquerdo = arvore.Paineis.First();
        var largura = arvore.RetanguloDe(esquerdo)!.Value.Width;
        var divisor = arvore.Children.OfType<Control>().Single(c => c.GetType().Name == "Divisor");
        var p = Centro(divisor, j);
        j.MouseDown(p, MouseButton.Left);
        j.MouseMove(p + new Point(-150, 0));
        j.MouseUp(p + new Point(-150, 0), MouseButton.Left);
        Esperar.Um(30);
        Assert.InRange(arvore.RetanguloDe(esquerdo)!.Value.Width, largura - 160, largura - 140);

        p = Centro(divisor, j);
        j.MouseDown(p, MouseButton.Left);
        j.MouseUp(p, MouseButton.Left);
        j.MouseDown(p, MouseButton.Left);
        j.MouseUp(p, MouseButton.Left);
        Esperar.Um(30);
        Assert.InRange(arvore.RetanguloDe(esquerdo)!.Value.Width, largura - 2, largura + 2);
    }

    [AvaloniaFact]
    public void OBotaoDireitoAbreOMenuDoPainelEOMeioDaAbaFecha()
    {
        var j = Abrir();
        var t = j.PainelAtivo!.Terminal;
        var centro = Centro(t, j);
        j.MouseDown(centro, MouseButton.Right);
        j.MouseUp(centro, MouseButton.Right);
        Esperar.Um(30);
        JanelaTests.Foto(j, "10-menu");
        j.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        j.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Esperar.Um(30);

        j.NovaAba();
        Esperar.Um(30);
        Assert.Equal(2, j.Abas.Count);
        var ultima = j.Faixa.GetVisualChildren().OfType<Control>().Single(b => ((dynamic)b).Aba == j.Abas[1]);
        var ponto = Centro(ultima, j); // o clique do meio fecha já ao descer: a aba some antes de o botão subir
        j.MouseDown(ponto, MouseButton.Middle);
        j.MouseUp(ponto, MouseButton.Middle);
        Esperar.Um(30);
        Assert.Single(j.Abas);
    }

    [AvaloniaFact]
    public void AsConfiguracoesAbremEGravam()
    {
        var j = Abrir();
        j.Executar("configuracoes");
        Esperar.Um(50);
        var tela = JanelaDeConfiguracoes.Aberta;
        Assert.NotNull(tela);
        JanelaTests.Foto(tela!, "11-configuracoes");
        var marcar = tela!.GetVisualDescendants().OfType<CheckBox>().First();
        var antes = Gerenciador.Config.CursorPisca;
        marcar.IsChecked = !marcar.IsChecked;
        Esperar.Um(20);
        Assert.NotEqual(antes, Gerenciador.Config.CursorPisca);
        Assert.Contains("\"cursorPisca\"", File.ReadAllText(Configuracao.Arquivo));

        // as pílulas gravam e acendem a escolhida
        var bloco = tela.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Bloco");
        Assert.DoesNotContain("ativo", bloco.Classes);
        bloco.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("bloco", Gerenciador.Config.Cursor);
        Assert.Equal(["Bloco"], ((Panel)bloco.Parent!).Children.Where(b => b.Classes.Contains("ativo")).Select(b => ((Button)b).Content as string));

        // as outras páginas montam sem erro
        var secoes = tela.GetVisualDescendants().OfType<ListBox>().First();
        for (var i = 1; i < 5; i++)
        {
            secoes.SelectedIndex = i;
            Esperar.Um(20);
            JanelaTests.Foto(tela, $"12-configuracoes-{i}");
        }
        tela.Close();
    }

    [AvaloniaFact]
    public void AsConfiguracoesFicamOpacasComOTerminalTranslucido()
    {
        var j = Abrir(c => { c.Opacidade = 0.6; c.Esquema = "One Half Light"; });
        j.Executar("configuracoes");
        Esperar.Um(80);
        var tela = JanelaDeConfiguracoes.Aberta!;
        JanelaTests.Foto(tela, "13-configuracoes-opacas");
        static byte Alfa(Avalonia.Media.IBrush? b) => ((Avalonia.Media.ISolidColorBrush)b!).Color.A;
        var cartao = tela.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("cartao"));
        var corpo = cartao.GetVisualAncestors().OfType<DockPanel>().First();
        Assert.Equal(255, Alfa(cartao.Background));
        Assert.Equal(255, Alfa(corpo.Background));
        Assert.Equal(153, Alfa((Avalonia.Media.IBrush)Application.Current!.Resources["FundoDoTerminal"]!));
        tela.Close();
    }

    [AvaloniaFact]
    public void AListaDeFontesTemALetraDaJanelaEOEscolhidoEmCinza()
    {
        var j = Abrir();
        j.Executar("configuracoes");
        Esperar.Um(80);
        var tela = JanelaDeConfiguracoes.Aberta!;
        var fonte = tela.GetVisualDescendants().OfType<AutoCompleteBox>().First();
        fonte.GetVisualDescendants().OfType<TextBox>().First().Focus();
        fonte.Text = "";
        fonte.IsDropDownOpen = true;
        Esperar.Um(200);
        tela.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        Esperar.Um(200);
        JanelaTests.Foto(tela, "14-lista-de-fontes");
        var itens = TopLevel.GetTopLevel(fonte)!.GetVisualDescendants().OfType<ListBoxItem>()
            .Where(i => i.GetVisualAncestors().OfType<ListBox>().First().Name == "PART_SelectingItemsControl").ToList();
        Assert.NotEmpty(itens);
        Assert.All(itens, i => Assert.Equal((tela.FontFamily, tela.FontSize), (i.FontFamily, i.FontSize)));
        var escolhido = Assert.Single(itens, i => i.IsSelected);
        var fundo = escolhido.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First().Background;
        Assert.Equal(Application.Current!.Resources["Borda"], fundo);
        tela.Close();
    }

    [AvaloniaFact]
    public void AsConfiguracoesArrastamRolamECabemNaLargura()
    {
        var j = Abrir();
        j.Executar("configuracoes");
        Esperar.Um(80);
        var tela = JanelaDeConfiguracoes.Aberta!;

        // o meio da barra de título é dela (e arrasta a janela), não da moldura de trás
        var noMeio = tela.InputHitTest(new Point(tela.Bounds.Width / 2, 18)) as Visual;
        Assert.NotNull(noMeio);
        Assert.Contains(noMeio!.GetSelfAndVisualAncestors(), v => v is DockPanel d && d.Height == JanelaPrincipal.AlturaDaBarra);

        // sem rolagem para os lados: cada página cabe na largura, quebrando linha, e rola até o fim
        Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, tela.Rolagem.HorizontalScrollBarVisibility);
        Assert.False(tela.Rolagem.AllowAutoHide);
        var secoes = tela.GetVisualDescendants().OfType<ListBox>().First();
        // na largura de abertura e na menor
        for (var n = 0; n < 10; n++)
        {
            var i = n % 5;
            if (n == 5) tela.Width = tela.MinWidth;
            secoes.SelectedIndex = i;
            Esperar.Um(30);
            var pagina = (Control)((ContentControl)tela.Rolagem.Content!).Content!;
            // o interior de uma caixa de texto rola dentro dela (a lista de fontes é comprida): não conta
            foreach (var c in pagina.GetVisualDescendants().OfType<Control>()
                         .Where(c => c.IsEffectivelyVisible && !c.GetVisualAncestors().TakeWhile(a => a != pagina).Any(a => a is TextBox)))
            {
                var direita = c.TranslatePoint(new Point(c.Bounds.Width, 0), pagina)!.Value.X;
                Assert.True(direita <= pagina.Bounds.Width + 0.5, $"página {i}: {c.GetType().Name} {(c as TextBlock)?.Text} passa da borda ({direita:F0} > {pagina.Bounds.Width:F0}); dentro de {string.Join(" < ", c.GetVisualAncestors().TakeWhile(a => a != pagina).Select(a => a.GetType().Name))}");
            }
            if (i < 4) Assert.True(tela.Rolagem.Extent.Height > tela.Rolagem.Viewport.Height, $"página {i} cabe sem rolar? então o teste não pega nada");
        }

        // a roda em cima de um campo de número rola a página, não muda o valor
        secoes.SelectedIndex = 0;
        Esperar.Um(30);
        var numero = tela.GetVisualDescendants().OfType<NumericUpDown>().First();
        var valor = numero.Value;
        tela.MouseWheel(numero.TranslatePoint(new Point(20, numero.Bounds.Height / 2), tela)!.Value, new Vector(0, -1));
        Esperar.Um(30);
        Assert.Equal(valor, numero.Value);
        Assert.True(tela.Rolagem.Offset.Y > 0);
        tela.Close();
    }

    [AvaloniaFact]
    public void MudarOArquivoAMaoValeNaHora()
    {
        Isolamento.Config();
        Gerenciador.Iniciar();
        var j = Gerenciador.NovaJanela(new Pedido { Pasta = "/tmp" });
        Assert.True(Esperar.Ate(() => JanelaTests.Texto(j.PainelAtivo!).Contains('$')));
        var c = Gerenciador.Config.Copia();
        c.TamanhoDaFonte = 22;
        c.Salvar();
        Assert.True(Esperar.Ate(() => j.PainelAtivo!.Terminal.TamanhoDaFonte == 22, 3000),
            $"config {Gerenciador.Config.TamanhoDaFonte}, terminal {j.PainelAtivo!.Terminal.TamanhoDaFonte}, erro {Gerenciador.ErroDaConfig}, arquivo {Configuracao.Arquivo}");

        // com erro no arquivo, fica o que valia e a janela avisa
        File.WriteAllText(Configuracao.Arquivo, "{ \"tamanhoDaFonte\": ");
        Assert.True(Esperar.Ate(() => Gerenciador.ErroDaConfig is not null, 3000));
        Assert.Equal(22, j.PainelAtivo!.Terminal.TamanhoDaFonte);
        File.Delete(Configuracao.Arquivo);
    }

    [AvaloniaFact]
    public void OSegundoLtermEntregaOPedidoAoPrimeiro()
    {
        Isolamento.Config();
        var recebidos = new List<Pedido>();
        Instancia.Servir(recebidos.Add);
        try
        {
            Assert.True(Instancia.Enviar(new Pedido { Pasta = "/var", NovaAba = true, Comando = ["htop"] }));
            Assert.True(Esperar.Ate(() => recebidos.Count == 1));
            Assert.Equal("/var", recebidos[0].Pasta);
            Assert.True(recebidos[0].NovaAba);
            Assert.Equal(["htop"], recebidos[0].Comando);
        }
        finally
        {
            Instancia.Parar();
        }
        Assert.False(Instancia.Enviar(new Pedido()));
    }

    [AvaloniaFact]
    public void DesenharATelaCheiaERecebarMuitaSaidaECabeNoTempo()
    {
        var j = Abrir();
        j.Width = 1600;
        j.Height = 1000;
        Esperar.Um(50);
        var p = j.PainelAtivo!;
        var s = p.Sessao;
        // a tela cheia de texto colorido, como num ls --color ou no htop
        var linha = new StringBuilder();
        for (var i = 0; i < 200; i++) linha.Append($"\x1b[3{i % 8}m{(char)('a' + i % 26)}");
        var tela = string.Concat(Enumerable.Repeat(linha + "\x1b[0m\r\n", s.Motor.Rows));
        s.Alimentar(Encoding.UTF8.GetBytes(tela));

        double Medir(string nome)
        {
            var cron = Stopwatch.StartNew();
            var render = 0.0;
            const int quadros = 20;
            for (var i = 0; i < quadros; i++)
            {
                p.Terminal.InvalidateVisual();
                j.CaptureRenderedFrame();
                render += Emulador.ControleDoTerminal.UltimoRenderMs;
            }
            saida.WriteLine($"{nome} {s.Motor.Cols}x{s.Motor.Rows}: Render {render / quadros:F1} ms; com o raster do headless {cron.Elapsed.TotalMilliseconds / quadros:F1} ms");
            return render / quadros;
        }
        var pior = Medir("uma cor por letra");

        // o comum: trechos de uma cor (ls --color, o prompt, um diff)
        linha.Clear();
        for (var i = 0; i < 20; i++) linha.Append($"\x1b[3{i % 8}mpalavra{i:00} ");
        s.Alimentar(Encoding.UTF8.GetBytes("\x1b[H" + string.Concat(Enumerable.Repeat(linha + "\x1b[0m\r\n", s.Motor.Rows))));
        var porQuadro = Medir("trechos de uma cor");
        var cron = Stopwatch.StartNew();

        cron.Restart();
        var muito = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, 50_000).Select(i => $"\x1b[32mlinha {i}\x1b[0m {new string('x', 80)}\r\n")));
        for (var i = 0; i < muito.Length; i += Emulador.Sessao.Fatia)
            s.Alimentar(muito.AsSpan(i, Math.Min(Emulador.Sessao.Fatia, muito.Length - i)));
        saida.WriteLine($"{muito.Length / 1e6:F1} MB no motor em {cron.ElapsedMilliseconds} ms");
        // na esteira do GitHub a máquina é outra (e dividida): lá só registra
        if (Environment.GetEnvironmentVariable("CI") == "true") return;
        Assert.True(porQuadro < 16, $"{porQuadro:F1} ms por quadro");
        Assert.True(pior < 50, $"{pior:F1} ms por quadro no pior caso");
    }
}
