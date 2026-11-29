using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using LTerm.Config;
using LTerm.Emulador;

namespace LTerm.Janelas;

/// <summary>
/// Um painel: um terminal com a barra de rolagem e a busca. Sobe o processo quando o tamanho fica
/// conhecido (o shell já nasce com as colunas certas), cuida do fim dele (fecha, ou deixa o aviso com
/// Enter para fechar e R para reiniciar) e dá à aba o título.
/// </summary>
public sealed class Painel : Border
{
    private readonly Grid _grade = new();
    private readonly ScrollBar _rolagem;
    private BarraDeBusca? _busca;
    private bool _ajustandoRolagem;
    private string? _tituloDoPrograma;
    private string? _comandoEmPrimeiroPlano;
    private readonly DispatcherTimer _vigia;
    private readonly IReadOnlyList<string>? _comando;
    private string _pastaInicial;

    public ControleDoTerminal Terminal { get; } = new();
    public Sessao Sessao { get; private set; }
    public Perfil Perfil { get; }
    public Aba? Aba { get; set; }

    /// <summary>O zoom deste painel, em pontos, por cima do tamanho da configuração.</summary>
    public double AjusteDaFonte { get; private set; }

    // o painel avisa a aba dele (e só ela): mover o painel para outra aba é trocar esta referência
    private void Mudou() => Aba?.PainelMudou(this);
    private void FecharPedido() => Aba?.Fechar(this);

    /// <param name="comando">Um comando no lugar do do perfil (o -e da linha de comando).</param>
    public Painel(Perfil perfil, string? pasta, IReadOnlyList<string>? comando = null)
    {
        Perfil = perfil;
        _comando = comando is { Count: > 0 } ? comando : null;
        _pastaInicial = PastaInicial(perfil, pasta);
        ClipToBounds = true;
        this.Bind(BackgroundProperty, new DynamicResourceExtension("FundoDoTerminal"));
        BorderThickness = new Thickness(0);

        _rolagem = new ScrollBar
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Right,
            AllowAutoHide = true,
            Visibility = ScrollBarVisibility.Auto,
            SmallChange = 1,
            Minimum = 0,
            Focusable = false,
        };
        _rolagem.ValueChanged += (_, e) =>
        {
            if (!_ajustandoRolagem) Terminal.RolarPara((int)Math.Round(e.NewValue));
        };

        _grade.Children.Add(Terminal);
        _grade.Children.Add(_rolagem);
        Child = _grade;

        Sessao = NovaSessao();
        Terminal.Sessao = Sessao;
        Terminal.Pronto += (_, _) => Iniciar();
        Terminal.RolagemMudou += AtualizarRolagem;
        Terminal.GotFocus += (_, _) => Aba?.PainelFocado(this);
        Terminal.FecharPedido += FecharPedido;
        Terminal.ReiniciarPedido += Reiniciar;
        Terminal.ZoomPedido += d => Zoom(d);
        Terminal.MenuPedido += p => (TopLevel.GetTopLevel(this) as JanelaPrincipal)?.MenuDoPainel(this, p);
        Terminal.Colagem = Colar;

        // sem título do programa, a aba mostra o comando que roda; o kernel não avisa, então olha de tempo em tempo
        _vigia = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => VigiarComando());
        AplicarConfig(Gerenciador.Config);
    }

    public string Titulo =>
        !string.IsNullOrWhiteSpace(_tituloDoPrograma) ? _tituloDoPrograma!
        : _comandoEmPrimeiroPlano ?? Perfil.Nome;

    public bool Encerrado => Terminal.Encerrado;

    public bool Destacado
    {
        set => this.Bind(BorderBrushProperty, new DynamicResourceExtension(value ? "Destaque" : "Borda"));
    }

    /// <summary>A pasta de onde abrir a aba nova ou a divisão: a do processo agora, se ainda dá para saber.</summary>
    public string Pasta => Sessao.PastaAtual() ?? _pastaInicial;

    private static string PastaInicial(Perfil perfil, string? pasta)
    {
        var casa = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var escolhida = !string.IsNullOrWhiteSpace(perfil.Pasta) ? perfil.Pasta! : pasta;
        if (string.IsNullOrWhiteSpace(escolhida)) return casa;
        if (escolhida == "~") return casa;
        if (escolhida.StartsWith("~/", StringComparison.Ordinal)) escolhida = Path.Combine(casa, escolhida[2..]);
        return Directory.Exists(escolhida) ? escolhida : casa;
    }

    private Sessao NovaSessao()
    {
        var c = Gerenciador.Config;
        var s = new Sessao(Math.Max(Terminal.Colunas, 80), Math.Max(Terminal.Linhas, 24), c.Historico,
            c.AcharEsquema(Perfil.Esquema));
        s.TituloMudou += t =>
        {
            _tituloDoPrograma = t;
            Mudou();
        };
        s.Sino += () =>
        {
            if (Gerenciador.Config.Sino == "nenhum") return;
            Terminal.Piscar();
            Aba?.PainelTocou(this);
        };
        s.CopiaPedida += t => _ = Terminal.GravarTexto(t);
        s.Encerrou += AoEncerrar;
        s.Mudou += () =>
        {
            if (_busca is { IsVisible: true }) _busca.RefazerDepois();
        };
        return s;
    }

    private void Iniciar()
    {
        if (Sessao.Iniciada) return;
        var argv = _comando?.ToList() ?? Perfil.Argumentos();
        if (argv.Count == 0) argv = [Environment.GetEnvironmentVariable("SHELL") is { Length: > 0 } sh ? sh : "/bin/bash"];
        try
        {
            Sessao.Iniciar(argv, _pastaInicial);
            _vigia.Start();
        }
        catch (Exception e)
        {
            Sessao.Motor.Write($"\x1b[31mNão foi possível iniciar {LinhaDeComando.Juntar(argv)}:\x1b[0m {e.Message}\r\n");
            MostrarFim("o processo não subiu");
        }
    }

    private void AoEncerrar(int codigo)
    {
        _vigia.Stop();
        _comandoEmPrimeiroPlano = null;
        var modo = Gerenciador.Config.FecharAoSair;
        if (modo == "sempre" || (modo != "nunca" && codigo == 0))
        {
            FecharPedido();
            return;
        }
        MostrarFim($"o processo saiu com o código {codigo}");
    }

    private void MostrarFim(string motivo)
    {
        Terminal.Encerrado = true;
        Sessao.Motor.Write($"\r\n\x1b[0m\x1b[2m[{motivo} — Enter fecha o painel, R reinicia]\x1b[0m");
        Sessao.Alimentar([]);
        Mudou();
    }

    /// <summary>Um terminal novo no lugar deste, na pasta em que o anterior estava.</summary>
    public void Reiniciar()
    {
        _pastaInicial = Pasta;
        var velha = Sessao;
        Sessao = NovaSessao();
        Terminal.Encerrado = false;
        Terminal.Sessao = Sessao;
        velha.Dispose();
        _tituloDoPrograma = null;
        AplicarConfig(Gerenciador.Config);
        Sessao.Redimensionar(Terminal.Colunas, Terminal.Linhas);
        Iniciar();
        Mudou();
    }

    private void VigiarComando()
    {
        var agora = Sessao.ComandoEmPrimeiroPlano();
        if (agora == _comandoEmPrimeiroPlano) return;
        _comandoEmPrimeiroPlano = agora;
        if (string.IsNullOrWhiteSpace(_tituloDoPrograma)) Mudou();
    }

    public void AplicarConfig(Configuracao c)
    {
        var esquema = c.AcharEsquema(Perfil.Esquema);
        Terminal.Config = c;
        Terminal.Aplicar(c.Fonte, Math.Clamp(c.TamanhoDaFonte + AjusteDaFonte, 6, 72), c.AlturaDaLinha, c.Margem,
            esquema, c.Opacidade, c.Cursor, c.CursorPisca);
    }

    public void Zoom(int direcao)
    {
        AjusteDaFonte = direcao == 0 ? 0 : AjusteDaFonte + direcao;
        AplicarConfig(Gerenciador.Config);
    }

    private void AtualizarRolagem()
    {
        _ajustandoRolagem = true;
        try
        {
            var maior = Terminal.MaiorTopo;
            _rolagem.IsVisible = maior > 0;
            _rolagem.Maximum = maior;
            _rolagem.ViewportSize = Math.Max(Terminal.Linhas, 1);
            _rolagem.LargeChange = Math.Max(Terminal.Linhas - 1, 1);
            _rolagem.Value = Terminal.Topo;
        }
        finally
        {
            _ajustandoRolagem = false;
        }
    }

    /// <summary>
    /// Colar: texto de várias linhas num programa sem colagem protegida rodaria linha a linha, então
    /// pergunta antes (como o Windows Terminal). Digitando em todos os painéis, vai para todos.
    /// </summary>
    private async Task Colar(string texto)
    {
        var c = Gerenciador.Config;
        var linhas = texto.TrimEnd('\n', '\r').Contains('\n');
        if (linhas && c.AvisarColagemDeVariasLinhas && !Sessao.Motor.BracketedPasteMode
            && TopLevel.GetTopLevel(this) is JanelaPrincipal janela)
        {
            var n = texto.TrimEnd('\n', '\r').Split('\n').Length;
            if (!await Dialogos.Confirmar(janela, "Colar várias linhas?",
                    $"São {n} linhas, e o programa deste painel não protege a colagem: cada linha pode rodar como um comando.",
                    "Colar")) return;
            Terminal.Focus();
        }
        if (Aba is { TodosOsPaineis: true } aba)
            foreach (var p in aba.Arvore.Paineis) p.Sessao.Colar(texto);
        else Sessao.Colar(texto);
    }

    // ------------------------------------------------------------------ busca

    public void AbrirBusca()
    {
        if (_busca is null)
        {
            _busca = new BarraDeBusca(this)
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 6, 18, 0),
            };
            _grade.Children.Add(_busca);
        }
        _busca.Abrir(Terminal.Selecao.Ativa ? Terminal.Selecao.Texto(Sessao.Motor.Buffer) : null);
    }

    internal void FecharBusca()
    {
        if (_busca is null) return;
        _busca.IsVisible = false;
        Terminal.Achados = [];
        Terminal.AchadoAtual = -1;
        Terminal.InvalidateVisual();
        Terminal.Focus();
    }

    public void Fechar()
    {
        _vigia.Stop();
        Terminal.Sessao = null;
        Sessao.Dispose();
    }
}
