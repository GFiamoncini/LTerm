using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using XTerm.Input;
using AKey = Avalonia.Input.Key;
using AMods = Avalonia.Input.KeyModifiers;
using MouseButton = XTerm.Input.MouseButton;
using XMods = XTerm.Input.KeyModifiers;

namespace LTerm.Emulador;

public sealed partial class ControleDoTerminal
{
    // o texto da última seleção feita aqui: o clique do meio cola ele (a "seleção primária" do X, dentro do LTerm)
    internal static string UltimaSelecao { get; private set; } = "";

    // o texto da tecla que o KeyDown já mandou (Alt+B, Ctrl+letra): se o sistema mandar o mesmo texto
    // pelo TextInput, ele não sai de novo. Só o daquela tecla, e só até ela subir: o X11 nem sempre
    // manda o TextInput, e uma marca solta comeria a próxima letra digitada
    private string? _textoDaTecla;
    private bool _selecionando;
    private bool _arrastou;
    private Point _inicioDoArraste;
    private int _botaoDoPrograma = -1;
    private (int Col, int Lin) _ultimaCelulaDoMouse = (-1, -1);
    private double _rodaAcumulada;
    private DispatcherTimer? _rolagemAutomatica;
    private int _direcaoAutomatica;

    /// <summary>Encerrado o processo: Enter fecha o painel, R reinicia.</summary>
    public event Action? FecharPedido;
    public event Action? ReiniciarPedido;

    /// <summary>O processo saiu e o painel ficou aberto (com o aviso na tela).</summary>
    public bool Encerrado { get; set; }

    // ------------------------------------------------------------------ teclado

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        _textoDaTecla = null;
        if (e.Handled || _sessao is null) return;

        if (Encerrado)
        {
            if (e.Key is AKey.Enter or AKey.Escape) FecharPedido?.Invoke();
            else if (e.Key == AKey.R && e.KeyModifiers == AMods.None) ReiniciarPedido?.Invoke();
            e.Handled = true;
            _textoDaTecla = e.KeySymbol;
            return;
        }

        var mods = e.KeyModifiers;
        var ctrl = mods.HasFlag(AMods.Control);
        var shift = mods.HasFlag(AMods.Shift);

        // como no Windows Terminal: com seleção, Ctrl+C copia; sem ela, é o ^C do programa
        if (ctrl && !shift && e.Key == AKey.C && Selecao.Ativa)
        {
            _ = Copiar();
            Selecao.Limpar();
            e.Handled = true;
            _textoDaTecla = e.KeySymbol;
            return;
        }

        if (ctrl && !shift && e.Key == AKey.V && (Config?.CtrlVCola ?? true) && !_sessao.Motor.IsAlternateBufferActive)
        {
            _ = ColarOuCtrlV();
            e.Handled = true;
            _textoDaTecla = e.KeySymbol;
            return;
        }

        var texto = Teclado.Traduzir(e.Key, mods, e.KeySymbol, _sessao.Motor);
        if (texto is not null)
        {
            Enviar(texto);
            e.Handled = true;
            _textoDaTecla = e.KeySymbol;
            return;
        }

        // o Tab é do shell: nunca troca o foco
        if (e.Key == AKey.Tab) e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        _textoDaTecla = null;
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || _sessao is null || string.IsNullOrEmpty(e.Text)) return;
        // a tecla já saiu pelo KeyDown (Alt+B, Ctrl+letra): o sistema às vezes manda o texto também
        var daTecla = _textoDaTecla;
        _textoDaTecla = null;
        if (daTecla is not null && e.Text == daTecla)
        {
            e.Handled = true;
            return;
        }
        if (Encerrado) return;
        var texto = new string(e.Text.Where(c => c >= ' ' && c != '\x7f').ToArray());
        if (texto.Length == 0) return;
        Enviar(texto);
        e.Handled = true;
    }

    /// <summary>O que o usuário digitou vai para o processo: some a seleção e a tela volta para o fim.</summary>
    internal void Enviar(string texto)
    {
        if (_sessao is null) return;
        Selecao.Limpar();
        RolarParaOFim();
        RecomecarPisca();
        if (Digitado is not null) Digitado(texto);
        else _sessao.Escrever(texto);
    }

    // ------------------------------------------------------------------ área de transferência

    private IClipboard? AreaDeTransferencia => TopLevel.GetTopLevel(this)?.Clipboard;

    /// <summary>Os testes trocam a área de transferência do sistema por esta.</summary>
    internal static Func<string, Task>? GravarNaArea { get; set; }
    internal static Func<Task<string?>>? LerDaArea { get; set; }

    public async Task Copiar()
    {
        if (_sessao is null || !Selecao.Ativa) return;
        var texto = Selecao.Texto(_sessao.Motor.Buffer);
        if (texto.Length == 0) return;
        await GravarTexto(texto);
    }

    internal async Task GravarTexto(string texto)
    {
        UltimaSelecao = texto;
        if (GravarNaArea is not null) { await GravarNaArea(texto); return; }
        if (AreaDeTransferencia is { } area) await area.SetTextAsync(texto);
    }

    internal async Task<string?> LerTexto()
    {
        if (LerDaArea is not null) return await LerDaArea();
        if (AreaDeTransferencia is not { } area) return null;
#pragma warning disable CS0618 // o TryGetTextAsync é do 11.3 em diante e faz o mesmo
        return await area.GetTextAsync();
#pragma warning restore CS0618
    }

    /// <summary>Quem decide como colar (aviso de várias linhas, todos os painéis): o painel.</summary>
    public Func<string, Task>? Colagem { get; set; }

    public async Task Colar()
    {
        var texto = await LerTexto();
        if (!string.IsNullOrEmpty(texto)) await ColarTexto(texto);
    }

    internal async Task ColarTexto(string texto)
    {
        if (_sessao is null) return;
        Selecao.Limpar();
        RolarParaOFim();
        if (Colagem is not null) await Colagem(texto);
        else _sessao.Colar(texto);
    }

    /// <summary>O Ctrl+V: cola o texto; sem texto (uma imagem, para o Claude Code ler) vai o ^V para o programa.</summary>
    private async Task ColarOuCtrlV()
    {
        var texto = await LerTexto();
        if (!string.IsNullOrEmpty(texto)) await ColarTexto(texto);
        else Enviar("\x16");
    }

    // ------------------------------------------------------------------ mouse

    private (int Col, int Lin) Celula(Point p, bool dentro = true)
    {
        var f = _fontes;
        if (f is null) return (0, 0);
        var col = (int)Math.Floor((p.X - _margem) / f.Largura);
        var lin = (int)Math.Floor((p.Y - _margem) / f.Altura);
        if (dentro)
        {
            col = Math.Clamp(col, 0, Math.Max(Colunas - 1, 0));
            lin = Math.Clamp(lin, 0, Math.Max(Linhas - 1, 0));
        }
        return (col, lin);
    }

    private Ponto PontoDoTexto(Point p)
    {
        var (col, lin) = Celula(p);
        var b = _sessao!.Motor.Buffer;
        return new Ponto(b.TrimmedLines + b.YDisp + Math.Min(lin, b.Rows - 1), Math.Min(col, b.Cols - 1));
    }

    /// <summary>O programa quer o mouse (vim, htop, tmux), e o Shift não está segurado (com ele, seleciona).</summary>
    private bool MouseDoPrograma(AMods mods) =>
        _sessao is { } s && s.Motor.MouseTrackingMode != MouseTrackingMode.None && !mods.HasFlag(AMods.Shift);

    private static XMods ModsDoMotor(AMods m) =>
        (m.HasFlag(AMods.Shift) ? XMods.Shift : 0) | (m.HasFlag(AMods.Alt) ? XMods.Alt : 0) | (m.HasFlag(AMods.Control) ? XMods.Control : 0);

    private void MandarMouse(MouseButton botao, Point p, MouseEventType tipo, AMods mods)
    {
        var (col, lin) = Celula(p);
        var seq = _sessao!.Motor.GenerateMouseEvent(botao, col, lin, tipo, ModsDoMotor(mods));
        if (!string.IsNullOrEmpty(seq)) _sessao.Escrever(seq);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus(NavigationMethod.Pointer);
        if (_sessao is null) return;
        var ponto = e.GetCurrentPoint(this);
        var p = ponto.Position;
        var mods = e.KeyModifiers;
        var props = ponto.Properties;

        if (MouseDoPrograma(mods))
        {
            var botao = props.IsLeftButtonPressed ? MouseButton.Left : props.IsMiddleButtonPressed ? MouseButton.Middle
                : props.IsRightButtonPressed ? MouseButton.Right : MouseButton.None;
            if (botao != MouseButton.None)
            {
                _botaoDoPrograma = (int)botao;
                _ultimaCelulaDoMouse = Celula(p);
                MandarMouse(botao, p, MouseEventType.Down, mods);
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }
        }

        if (props.IsMiddleButtonPressed)
        {
            if (UltimaSelecao.Length > 0) _ = ColarTexto(UltimaSelecao);
            e.Handled = true;
            return;
        }

        if (props.IsRightButtonPressed)
        {
            if ((Config?.BotaoDireito ?? "menu") == "copiarColar")
            {
                if (Selecao.Ativa) { _ = Copiar(); Selecao.Limpar(); }
                else _ = Colar();
            }
            else MenuPedido?.Invoke(p);
            e.Handled = true;
            return;
        }

        if (!props.IsLeftButtonPressed) return;

        // Ctrl+clique abre o endereço
        if (mods.HasFlag(AMods.Control) && LinkEm(p) is { } link)
        {
            Abrir(link.Url);
            e.Handled = true;
            return;
        }

        var b = _sessao.Motor.Buffer;
        var alvo = PontoDoTexto(p);
        if (mods.HasFlag(AMods.Shift) && Selecao.Ativa) Selecao.Estender(b, alvo);
        else
        {
            var modo = e.ClickCount switch
            {
                2 => ModoDeSelecao.Palavra,
                >= 3 => ModoDeSelecao.Linha,
                _ => mods.HasFlag(AMods.Alt) ? ModoDeSelecao.Bloco : ModoDeSelecao.Normal,
            };
            Selecao.Iniciar(b, alvo, modo);
        }
        _selecionando = true;
        _arrastou = e.ClickCount > 1;
        _inicioDoArraste = p;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_sessao is null) return;
        var p = e.GetPosition(this);
        var mods = e.KeyModifiers;

        if (_selecionando)
        {
            // um tremido no clique não vira seleção
            if (!_arrastou && Math.Abs(p.X - _inicioDoArraste.X) < 3 && Math.Abs(p.Y - _inicioDoArraste.Y) < 3) return;
            _arrastou = true;
            Selecao.Estender(_sessao.Motor.Buffer, PontoDoTexto(p));
            var dir = p.Y < 0 ? -1 : p.Y > Bounds.Height ? 1 : 0;
            RolagemAutomatica(dir);
            return;
        }

        var modo = _sessao.Motor.MouseTrackingMode;
        if (modo is MouseTrackingMode.ButtonEvent or MouseTrackingMode.AnyEvent && !mods.HasFlag(AMods.Shift))
        {
            var celula = Celula(p);
            if (celula == _ultimaCelulaDoMouse) return;
            _ultimaCelulaDoMouse = celula;
            if (_botaoDoPrograma >= 0) MandarMouse((MouseButton)_botaoDoPrograma, p, MouseEventType.Drag, mods);
            else if (modo == MouseTrackingMode.AnyEvent) MandarMouse(MouseButton.None, p, MouseEventType.Move, mods);
            return;
        }

        // com Ctrl, o endereço sob o mouse ganha sublinhado e a mãozinha
        var link = mods.HasFlag(AMods.Control) ? LinkEm(p)?.Trecho : null;
        if (link != _linkSobOMouse)
        {
            _linkSobOMouse = link;
            Cursor = new Cursor(link is null ? StandardCursorType.Ibeam : StandardCursorType.Hand);
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_sessao is null) return;
        if (_botaoDoPrograma >= 0)
        {
            MandarMouse((MouseButton)_botaoDoPrograma, e.GetPosition(this), MouseEventType.Up, e.KeyModifiers);
            _botaoDoPrograma = -1;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }
        if (!_selecionando) return;
        _selecionando = false;
        RolagemAutomatica(0);
        e.Pointer.Capture(null);
        if (!_arrastou) Selecao.Limpar();
        else if (Selecao.Ativa)
        {
            UltimaSelecao = Selecao.Texto(_sessao.Motor.Buffer);
            if (Config?.CopiarAoSelecionar == true) _ = Copiar();
        }
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _selecionando = false;
        _botaoDoPrograma = -1;
        RolagemAutomatica(0);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_linkSobOMouse is null) return;
        _linkSobOMouse = null;
        Cursor = new Cursor(StandardCursorType.Ibeam);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_sessao is null) return;
        e.Handled = true;
        if (e.KeyModifiers.HasFlag(AMods.Control))
        {
            if (e.Delta.Y != 0) ZoomPedido?.Invoke(e.Delta.Y > 0 ? 1 : -1);
            return;
        }

        // touchpad manda frações: junta até dar uma linha
        _rodaAcumulada += e.Delta.Y;
        var passos = (int)_rodaAcumulada;
        if (passos == 0) return;
        _rodaAcumulada -= passos;

        var m = _sessao.Motor;
        if (MouseDoPrograma(e.KeyModifiers))
        {
            var p = e.GetPosition(this);
            for (var i = 0; i < Math.Abs(passos); i++)
                MandarMouse(passos > 0 ? MouseButton.WheelUp : MouseButton.WheelDown, p,
                    passos > 0 ? MouseEventType.WheelUp : MouseEventType.WheelDown, e.KeyModifiers);
            return;
        }
        // na tela alternativa (less, man) sem mouse, a roda vira as setas, como no xterm
        if (m.IsAlternateBufferActive)
        {
            var seta = m.GenerateKeyInput(passos > 0 ? XTerm.Input.Key.UpArrow : XTerm.Input.Key.DownArrow, 0);
            _sessao.Escrever(string.Concat(Enumerable.Repeat(seta, Math.Abs(passos) * 3)));
            return;
        }
        Rolar(-passos * 3);
    }

    private void RolagemAutomatica(int direcao)
    {
        _direcaoAutomatica = direcao;
        if (direcao == 0) { _rolagemAutomatica?.Stop(); return; }
        _rolagemAutomatica ??= new DispatcherTimer(TimeSpan.FromMilliseconds(60), DispatcherPriority.Input, (_, _) =>
        {
            if (_sessao is null || !_selecionando) { _rolagemAutomatica?.Stop(); return; }
            Rolar(_direcaoAutomatica);
            var b = _sessao.Motor.Buffer;
            var lin = _direcaoAutomatica < 0 ? 0 : b.Rows - 1;
            Selecao.Estender(b, new Ponto(b.TrimmedLines + b.YDisp + lin, _direcaoAutomatica < 0 ? 0 : b.Cols - 1));
        });
        if (!_rolagemAutomatica.IsEnabled) _rolagemAutomatica.Start();
    }

    private (string Url, Trecho Trecho)? LinkEm(Point p)
    {
        if (_sessao is null) return null;
        var (col, lin) = Celula(p, dentro: false);
        if (col < 0 || lin < 0 || col >= Colunas || lin >= Linhas) return null;
        var b = _sessao.Motor.Buffer;
        return Links.Em(b, b.YDisp + lin, col);
    }

    /// <summary>Os testes guardam o que seria aberto em vez de abrir.</summary>
    internal static Action<string>? AbrirLink { get; set; }

    internal static void Abrir(string url)
    {
        if (!Links.PodeAbrir(url)) return;
        if (AbrirLink is not null) { AbrirLink(url); return; }
        try
        {
            Process.Start(new ProcessStartInfo("xdg-open", [url]) { UseShellExecute = false })?.Dispose();
        }
        catch (Exception)
        {
            // sem xdg-open não há o que fazer
        }
    }
}
