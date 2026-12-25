using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace LTerm.Janelas;

/// <summary>
/// As abas, na barra de título. Todas da mesma largura (até 220), encolhendo quando são muitas. Arrastar
/// reordena; arrastar para fora da faixa leva a aba para outra janela (soltando na faixa dela) ou para
/// uma janela nova. Clique do meio fecha, dois cliques renomeiam, botão direito abre o menu da aba.
/// </summary>
public sealed class FaixaDeAbas : Panel
{
    public const double Maxima = 220;
    public const double Minima = 72;
    public const double Altura = 32;

    private readonly JanelaPrincipal _janela;

    // o arraste em andamento
    private Botao? _arrastada;
    private Point _inicio;
    private bool _arrastando;
    private bool _fora;

    public FaixaDeAbas(JanelaPrincipal janela)
    {
        _janela = janela;
        Height = Altura;
        VerticalAlignment = VerticalAlignment.Bottom;
        ClipToBounds = true;
    }

    /// <summary>O quanto a faixa deixa livre na barra (os botões + e ⌄ e um pedaço para arrastar a janela).</summary>
    public double Reserva { get; set; } = 120;

    // a ordem na tela; os filhos ficam na ordem em que entraram, porque tirar e repor um filho
    // soltaria o ponteiro dele no meio do arraste
    private readonly List<Botao> _ordem = [];

    public void Montar(IReadOnlyList<Aba> abas, Aba? ativa)
    {
        var atuais = Children.OfType<Botao>().ToDictionary(b => b.Aba);
        foreach (var (aba, b) in atuais)
            if (!abas.Contains(aba)) Children.Remove(b);
        _ordem.Clear();
        foreach (var aba in abas)
        {
            if (!atuais.TryGetValue(aba, out var b))
            {
                b = new Botao(this, aba);
                Children.Add(b);
            }
            b.Ativa = aba == ativa;
            b.Atualizar();
            _ordem.Add(b);
        }
        // o divisor só entre duas abas apagadas: a ativa já se separa pelo contorno
        for (var i = 0; i < _ordem.Count; i++)
            _ordem[i].Divisor = i + 1 < _ordem.Count && !_ordem[i].Ativa && !_ordem[i + 1].Ativa;
        InvalidateMeasure();
        InvalidateArrange();
    }

    public void Atualizar(Aba aba)
    {
        foreach (var b in Children.OfType<Botao>())
            if (b.Aba == aba) b.Atualizar();
    }

    private double LarguraDeCada(double disponivel)
    {
        var n = Math.Max(Children.Count, 1);
        if (double.IsInfinity(disponivel)) return Maxima;
        return Math.Clamp((disponivel - Reserva) / n, Minima, Maxima);
    }

    protected override Size MeasureOverride(Size disponivel)
    {
        var w = LarguraDeCada(disponivel.Width);
        foreach (var c in Children) c.Measure(new Size(w, Altura));
        var total = w * Children.Count;
        if (!double.IsInfinity(disponivel.Width)) total = Math.Min(total, Math.Max(disponivel.Width - Reserva, 0));
        return new Size(total, Altura);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var w = Children.Count == 0 ? 0 : Math.Min(LarguraDeCada(final.Width + Reserva), final.Width / Children.Count);
        for (var i = 0; i < _ordem.Count; i++) _ordem[i].Arrange(new Rect(i * w, 0, w, Altura));
        return final;
    }

    // ------------------------------------------------------------------ arraste

    private void Pressionou(Botao b, PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint(b).Properties;
        if (props.IsMiddleButtonPressed)
        {
            _ = _janela.FecharAba(b.Aba);
            e.Handled = true;
            return;
        }
        if (props.IsRightButtonPressed)
        {
            _janela.Selecionar(b.Aba);
            _janela.MenuDaAba(b.Aba, b);
            e.Handled = true;
            return;
        }
        if (!props.IsLeftButtonPressed) return;
        _janela.Selecionar(b.Aba);
        if (e.ClickCount == 2)
        {
            _ = _janela.Renomear(b.Aba);
            e.Handled = true;
            return;
        }
        _arrastada = b;
        _inicio = e.GetPosition(this);
        _arrastando = false;
        _fora = false;
        e.Pointer.Capture(b);
        e.Handled = true;
    }

    private void Moveu(PointerEventArgs e)
    {
        if (_arrastada is null) return;
        var p = e.GetPosition(this);
        if (!_arrastando && Math.Abs(p.X - _inicio.X) < 6 && Math.Abs(p.Y - _inicio.Y) < 6) return;
        _arrastando = true;

        // longe da faixa, a aba sai da janela
        var fora = p.Y < -24 || p.Y > Bounds.Height + 24 || p.X < -40 || p.X > Bounds.Width + 60;
        if (fora != _fora)
        {
            _fora = fora;
            _arrastada.Opacity = fora ? 0.5 : 1;
            _arrastada.Cursor = new Cursor(fora ? StandardCursorType.DragMove : StandardCursorType.Arrow);
        }
        if (fora || Children.Count < 2) return;

        // dentro dela, reordena: a aba vai para a vaga sob o ponteiro
        var w = Bounds.Width / Children.Count;
        var alvo = Math.Clamp((int)(p.X / Math.Max(w, 1)), 0, Children.Count - 1);
        var atual = _ordem.IndexOf(_arrastada);
        if (alvo != atual) _janela.MoverAba(_arrastada.Aba, alvo);
    }

    private void Soltou(PointerReleasedEventArgs e)
    {
        if (_arrastada is not { } b) return;
        e.Pointer.Capture(null);
        var fora = _fora;
        _arrastada = null;
        b.Opacity = 1;
        b.Cursor = new Cursor(StandardCursorType.Arrow);
        if (_arrastando && fora)
        {
            var tela = _janela.PointToScreen(e.GetPosition(_janela));
            Gerenciador.SoltarAba(b.Aba, _janela, tela);
        }
        _arrastando = false;
        _fora = false;
        e.Handled = true;
    }

    /// <summary>A vaga da faixa sob o ponto (em coordenadas da tela), ou -1 se ele não está nela.</summary>
    public int VagaEm(PixelPoint tela)
    {
        if (!IsEffectivelyVisible) return -1;
        var p = this.PointToClient(tela);
        if (p.Y < -12 || p.Y > Bounds.Height + 12 || p.X < -12 || p.X > Bounds.Width + Reserva) return -1;
        if (Children.Count == 0) return 0;
        var w = Bounds.Width / Children.Count;
        return Math.Clamp((int)Math.Round(p.X / Math.Max(w, 1)), 0, Children.Count);
    }

    /// <summary>
    /// A aba na faixa: ícone, título, o ponto do aviso e o fechar. O contorno é o do Windows Terminal: redondo em
    /// cima e com os pés abrindo para os lados, emendando no terminal.
    /// </summary>
    internal sealed class Botao : Border
    {
        private const double Pe = 6;
        private const double Raio = 8;

        private readonly FaixaDeAbas _faixa;
        private readonly Avalonia.Controls.Shapes.Path _forma = new();
        private readonly Border _divisor = new() { Width = 1, Height = 16, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _icone = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        private readonly Border _placa = new() { Height = 18, MinWidth = 18, CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        private readonly TextBlock _titulo = new()
        {
            FontSize = 12.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        private readonly Border _ponto = new() { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Margin = new Thickness(6, 0, 0, 0), IsVisible = false };
        private readonly Border _faixaDaCor = new() { Height = 2, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(2), Margin = new Thickness(Pe + Raio, 0) };
        private readonly Button _fechar;
        private bool _ativa;

        public Aba Aba { get; }

        // os estilos "Border.aba" do App valem para ela: sem isto, o seletor de tipo só pega o Border exato
        protected override Type StyleKeyOverride => typeof(Border);

        public Botao(FaixaDeAbas faixa, Aba aba)
        {
            _faixa = faixa;
            Aba = aba;
            Classes.Add("aba");
            _forma.Classes.Add("forma");
            _divisor.Bind(BackgroundProperty, new DynamicResourceExtension("Borda"));
            _placa.Child = _icone;
            Cursor = new Cursor(StandardCursorType.Arrow);
            _ponto.Bind(BackgroundProperty, new DynamicResourceExtension("Destaque"));

            _fechar = Icones.Botao(Icones.Fechar, "Fechar aba (Ctrl+Shift+W)", () => _ = faixa._janela.FecharAba(Aba), 22);
            _fechar.Classes.Add("fecharAba");

            var linha = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Margin = new Thickness(Pe + 8, 0, Pe + 4, 0) };
            Grid.SetColumn(_titulo, 1);
            Grid.SetColumn(_ponto, 2);
            Grid.SetColumn(_fechar, 3);
            linha.Children.Add(_placa);
            linha.Children.Add(_titulo);
            linha.Children.Add(_ponto);
            linha.Children.Add(_fechar);
            Child = new Panel { Children = { _forma, _divisor, linha, _faixaDaCor } };
        }

        public bool Divisor { set => _divisor.IsVisible = value; }

        protected override void OnSizeChanged(SizeChangedEventArgs e)
        {
            base.OnSizeChanged(e);
            var (w, h) = (e.NewSize.Width, e.NewSize.Height);
            _forma.Data = Geometry.Parse(FormattableString.Invariant(
                $"M0,{h} A{Pe},{Pe} 0 0 0 {Pe},{h - Pe} V{Raio} A{Raio},{Raio} 0 0 1 {Pe + Raio},0 H{w - Pe - Raio} A{Raio},{Raio} 0 0 1 {w - Pe},{Raio} V{h - Pe} A{Pe},{Pe} 0 0 0 {w},{h} Z"));
        }

        public bool Ativa
        {
            get => _ativa;
            set
            {
                _ativa = value;
                Classes.Set("ativa", value);
                if (value) Aba.Atencao = false;
            }
        }

        public void Atualizar()
        {
            _titulo.Text = Aba.Titulo;
            _icone.Text = Aba.Icone ?? "";
            _placa.IsVisible = !string.IsNullOrEmpty(Aba.Icone);
            // um símbolo vai na placa colorida; o emoji já tem cor e fica sem ela
            var simbolo = Aba.Icone?.Length == 1;
            _placa.Classes.Set("simbolo", simbolo);
            _icone.FontSize = simbolo ? 12 : 14;
            _ponto.IsVisible = Aba.Atencao && !_ativa;
            ToolTip.SetTip(this, Aba.TodosOsPaineis ? Aba.Titulo + "  (digitando em todos os painéis)" : Aba.Titulo);
            if (Aba.Cor is { } cor)
            {
                _faixaDaCor.Background = new ImmutableSolidColorBrush(cor);
                _faixaDaCor.IsVisible = true;
            }
            else _faixaDaCor.IsVisible = false;
            _titulo.FontStyle = Aba.TodosOsPaineis ? FontStyle.Italic : FontStyle.Normal;
            Classes.Set("difusao", Aba.TodosOsPaineis);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.Handled) _faixa.Pressionou(this, e);
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            _faixa.Moveu(e);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            _faixa.Soltou(e);
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            if (_faixa._arrastada != this) return;
            _faixa._arrastada = null;
            Opacity = 1;
        }
    }
}
