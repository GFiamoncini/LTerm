using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using LTerm.Config;
using XTerm.Common;

namespace LTerm.Emulador;

/// <summary>
/// O terminal na tela: desenha o buffer do motor célula a célula, numa grade exata, e leva teclado e
/// mouse para o processo. Não é o controle do AvaloniaTerminal (o do GTerm e do GRepos): o motor aqui
/// é o XTerm.NET 3, que já entende o protocolo de teclado do kitty, a colagem protegida e as marcas do
/// shell, e o desenho é por glifo, com fonte de reserva letra a letra (emoji e ícones não viram "�").
/// </summary>
public sealed partial class ControleDoTerminal : Control
{
    private Sessao? _sessao;
    private Fontes? _fontes;
    private string _familia = Configuracao.FontePadrao;
    private double _tamanho = 14;
    private double _alturaDaLinha = 1;
    private double _margem = 6;
    private double _opacidade = 1;
    private Esquema _esquema = Esquemas.Padrao;
    private CursorStyle _cursorPadrao = CursorStyle.Bar;
    private bool _piscaPadrao = true;
    private bool _focado;
    private bool _cursorAceso = true;
    private readonly DispatcherTimer _pisca;
    private DispatcherTimer? _sincronia;
    private DateTime _sinoAte;

    public ControleDoTerminal()
    {
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Ibeam);
        _pisca = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(530) };
        _pisca.Tick += (_, _) =>
        {
            _cursorAceso = !_cursorAceso;
            InvalidateVisual();
        };
        Selecao.Mudou += InvalidateVisual;
    }

    public Selecao Selecao { get; } = new();

    /// <summary>A primeira vez que o tamanho fica conhecido: a hora de subir o processo.</summary>
    public event Action<int, int>? Pronto;

    /// <summary>O histórico rolou ou cresceu (a barra de rolagem acompanha).</summary>
    public event Action? RolagemMudou;

    /// <summary>Clique com o botão direito no modo "menu".</summary>
    public event Action<Point>? MenuPedido;

    /// <summary>Ctrl+roda: mais (1) ou menos (-1) fonte.</summary>
    public event Action<int>? ZoomPedido;

    /// <summary>Texto que o painel deve mandar (para todos, quando a aba digita em todos).</summary>
    public Action<string>? Digitado { get; set; }

    public Configuracao? Config { get; set; }

    public Sessao? Sessao
    {
        get => _sessao;
        set
        {
            if (_sessao is not null) _sessao.Mudou -= AoMudar;
            _sessao = value;
            if (_sessao is not null)
            {
                _sessao.Mudou += AoMudar;
                AplicarCursor();
            }
            Selecao.Limpar();
            InvalidateVisual();
        }
    }

    public int Colunas { get; private set; }
    public int Linhas { get; private set; }
    public double LarguraDaCelula => _fontes?.Largura ?? 8;
    public double AlturaDaCelula => _fontes?.Altura ?? 16;
    internal Fontes? FontesEmUso => _fontes;

    public Esquema Esquema => _esquema;

    /// <summary>A aparência que vem da configuração (e do perfil). Muda a grade se mudou a fonte.</summary>
    public void Aplicar(string familia, double tamanho, double alturaDaLinha, double margem, Esquema esquema,
                        double opacidade, string cursor, bool pisca)
    {
        var refazer = familia != _familia || Math.Abs(tamanho - _tamanho) > 0.01 || Math.Abs(alturaDaLinha - _alturaDaLinha) > 0.001
                      || Math.Abs(margem - _margem) > 0.01 || _fontes is null;
        _familia = familia;
        _tamanho = tamanho;
        _alturaDaLinha = alturaDaLinha;
        _margem = margem;
        _esquema = esquema;
        _opacidade = opacidade;
        _cursorPadrao = cursor switch { "bloco" => CursorStyle.Block, "sublinhado" => CursorStyle.Underline, _ => CursorStyle.Bar };
        _piscaPadrao = pisca;
        _sessao?.AplicarEsquema(esquema);
        AplicarCursor();
        _pinceis.Clear();
        if (refazer)
        {
            _fontes = null;
            Medir();
        }
        InvalidateVisual();
    }

    /// <summary>O tamanho da fonte agora (com o zoom do painel).</summary>
    public double TamanhoDaFonte => _tamanho;

    private void AplicarCursor()
    {
        if (_sessao is null) return;
        _sessao.Motor.Options.CursorStyle = _cursorPadrao;
        _sessao.Motor.Options.CursorBlink = _piscaPadrao;
    }

    private double Escala => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;

    private void GarantirFontes()
    {
        _fontes ??= new Fontes(_familia, _tamanho, _alturaDaLinha, Escala);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // em outra tela a escala pode ser outra: a grade é refeita no grão dela
        _fontes = null;
        Medir();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Medir();
    }

    /// <summary>Quantas colunas e linhas cabem; avisa o processo se mudou.</summary>
    private void Medir()
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        GarantirFontes();
        var colunas = Math.Max((int)((Bounds.Width - 2 * _margem) / _fontes!.Largura), 2);
        var linhas = Math.Max((int)((Bounds.Height - 2 * _margem) / _fontes.Altura), 1);
        var mudou = colunas != Colunas || linhas != Linhas;
        Colunas = colunas;
        Linhas = linhas;
        if (_sessao is null) return;
        if (!_sessao.Iniciada)
        {
            _sessao.Redimensionar(colunas, linhas);
            Pronto?.Invoke(colunas, linhas);
        }
        else if (mudou)
        {
            _sessao.Redimensionar(colunas, linhas);
            Selecao.Limpar();
            RolagemMudou?.Invoke();
        }
        InvalidateVisual();
    }

    private void AoMudar()
    {
        // a saída sincronizada (o programa redesenhando a tela inteira) só aparece pronta; se o fim
        // não vier, aparece assim mesmo depois de um tempo
        if (_sessao is { } s && s.Motor.SynchronizedOutput)
        {
            _sincronia ??= new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Render, (_, _) =>
            {
                _sincronia?.Stop();
                InvalidateVisual();
            });
            if (!_sincronia.IsEnabled) _sincronia.Start();
            return;
        }
        _sincronia?.Stop();
        if (IsEffectivelyVisible)
        {
            _cursorAceso = true;
            InvalidateVisual();
        }
        RolagemMudou?.Invoke();
    }

    /// <summary>O sino visual: o painel pisca por um instante.</summary>
    public void Piscar()
    {
        _sinoAte = DateTime.UtcNow.AddMilliseconds(150);
        InvalidateVisual();
        DispatcherTimer.RunOnce(InvalidateVisual, TimeSpan.FromMilliseconds(160));
    }

    protected override void OnGotFocus(GotFocusEventArgs e)
    {
        base.OnGotFocus(e);
        _focado = true;
        RecomecarPisca();
        if (_sessao is { } s && s.Motor.SendFocusEvents) s.Escrever(s.Motor.GenerateFocusEvent(true));
    }

    protected override void OnLostFocus(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        _focado = false;
        _pisca.Stop();
        _cursorAceso = true;
        InvalidateVisual();
        if (_sessao is { } s && s.Motor.SendFocusEvents) s.Escrever(s.Motor.GenerateFocusEvent(false));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _pisca.Stop();
        _sincronia?.Stop();
    }

    /// <summary>Digitar acende o cursor e recomeça a contagem, como nos editores.</summary>
    private void RecomecarPisca()
    {
        _cursorAceso = true;
        _pisca.Stop();
        if (_focado && (_sessao?.Motor.Options.CursorBlink ?? _piscaPadrao)) _pisca.Start();
        InvalidateVisual();
    }

    // ------------------------------------------------------------------ rolagem

    /// <summary>A primeira linha do buffer que está no alto da tela.</summary>
    public int Topo => _sessao?.Motor.Buffer.YDisp ?? 0;

    /// <summary>O maior topo (o fim do histórico); 0 na tela alternativa.</summary>
    public int MaiorTopo => _sessao is { } s && !s.Motor.IsAlternateBufferActive ? s.Motor.Buffer.YBase : 0;

    public void RolarPara(int topo)
    {
        if (_sessao is null) return;
        var alvo = Math.Clamp(topo, 0, MaiorTopo);
        var delta = alvo - _sessao.Motor.Buffer.YDisp;
        if (delta == 0) return;
        _sessao.Motor.ScrollLines(delta);
        InvalidateVisual();
        RolagemMudou?.Invoke();
    }

    public void Rolar(int linhas) => RolarPara(Topo + linhas);

    public void RolarParaOFim() => RolarPara(MaiorTopo);
}
