using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;

namespace LTerm.Janelas;

public enum Direcao { Esquerda, Direita, Acima, Abaixo }

/// <summary>
/// Os painéis de uma aba, numa árvore de divisões: cada divisão parte o espaço em dois, lado a lado ou
/// um em cima do outro, numa proporção que o divisor arrasta. Os painéis ficam sempre filhos deste
/// controle (dividir não tira ninguém do lugar, então nenhum terminal perde o estado); só o arranjo muda.
/// </summary>
public sealed class ArvoreDePaineis : Panel
{
    internal abstract class No
    {
        public Divisao? Pai;
    }

    internal sealed class Folha(Painel painel) : No
    {
        public readonly Painel Painel = painel;
    }

    internal sealed class Divisao(No a, No b, bool ladoALado) : No
    {
        public No A = a, B = b;
        public bool LadoALado = ladoALado;
        public double Proporcao = 0.5;
        public Divisor? Alca;
    }

    // o vão entre dois painéis (o fio) e a área que pega o arraste, um pouco maior
    internal const double Vao = 1;
    private const double Pega = 6;
    private const double Minimo = 60;

    private No _raiz;
    private readonly Dictionary<Painel, Rect> _retangulos = [];

    public ArvoreDePaineis(Painel primeiro)
    {
        _raiz = new Folha(primeiro);
        Children.Add(primeiro);
        this.Bind(BackgroundProperty, new DynamicResourceExtension("Borda"));
    }

    /// <summary>O painel que ocupa a aba inteira (o zoom), ou null.</summary>
    public Painel? Ampliado { get; private set; }

    public IEnumerable<Painel> Paineis => Folhas(_raiz).Select(f => f.Painel);

    public int Quantos => Folhas(_raiz).Count();

    private static IEnumerable<Folha> Folhas(No n) => n switch
    {
        Folha f => [f],
        Divisao d => Folhas(d.A).Concat(Folhas(d.B)),
        _ => [],
    };

    private Folha? AcharFolha(Painel p) => Folhas(_raiz).FirstOrDefault(f => f.Painel == p);

    /// <summary>Divide o espaço do <paramref name="alvo"/> e põe o <paramref name="novo"/> à direita (ou embaixo).</summary>
    public void Dividir(Painel alvo, Painel novo, bool ladoALado, double proporcao = 0.5)
    {
        var folha = AcharFolha(alvo) ?? throw new ArgumentException("O painel não é desta aba", nameof(alvo));
        Ampliado = null;
        var nova = new Folha(novo);
        var d = new Divisao(folha, nova, ladoALado) { Pai = folha.Pai, Proporcao = proporcao };
        Trocar(folha, d);
        folha.Pai = d;
        nova.Pai = d;
        d.Alca = new Divisor(this, d);
        Children.Add(novo);
        Children.Add(d.Alca);
        InvalidateMeasure();
    }

    /// <summary>Tira o painel da árvore; o vizinho fica com o espaço. Devolve quem deve ganhar o foco.</summary>
    public Painel? Remover(Painel p)
    {
        var folha = AcharFolha(p);
        if (folha is null) return null;
        if (Ampliado == p) Ampliado = null;
        Children.Remove(p);
        _retangulos.Remove(p);
        if (folha.Pai is not { } d)
        {
            _raiz = null!;
            return null;
        }
        var irmao = d.A == folha ? d.B : d.A;
        irmao.Pai = d.Pai;
        Trocar(d, irmao);
        if (d.Alca is not null) Children.Remove(d.Alca);
        InvalidateMeasure();
        // o foco vai para o painel do irmão mais perto do que saiu
        return Folhas(irmao).Select(f => f.Painel).FirstOrDefault();
    }

    private void Trocar(No velho, No novo)
    {
        if (velho.Pai is null) _raiz = novo;
        else if (velho.Pai.A == velho) velho.Pai.A = novo;
        else velho.Pai.B = novo;
    }

    public void Ampliar(Painel? p)
    {
        Ampliado = p is not null && Quantos > 1 ? p : null;
        InvalidateMeasure();
    }

    /// <summary>O painel vizinho na direção: o que encosta daquele lado e mais se sobrepõe a este.</summary>
    public Painel? Vizinho(Painel p, Direcao d)
    {
        if (!_retangulos.TryGetValue(p, out var r)) return null;
        Painel? melhor = null;
        var melhorNota = double.MinValue;
        foreach (var (outro, o) in _retangulos)
        {
            if (outro == p) continue;
            double distancia, sobreposicao;
            switch (d)
            {
                case Direcao.Esquerda when o.Right <= r.Left + 1:
                    distancia = r.Left - o.Right; sobreposicao = Sobrepor(r.Top, r.Bottom, o.Top, o.Bottom); break;
                case Direcao.Direita when o.Left >= r.Right - 1:
                    distancia = o.Left - r.Right; sobreposicao = Sobrepor(r.Top, r.Bottom, o.Top, o.Bottom); break;
                case Direcao.Acima when o.Bottom <= r.Top + 1:
                    distancia = r.Top - o.Bottom; sobreposicao = Sobrepor(r.Left, r.Right, o.Left, o.Right); break;
                case Direcao.Abaixo when o.Top >= r.Bottom - 1:
                    distancia = o.Top - r.Bottom; sobreposicao = Sobrepor(r.Left, r.Right, o.Left, o.Right); break;
                default: continue;
            }
            if (sobreposicao <= 0) continue;
            var nota = sobreposicao - distancia * 10;
            if (nota > melhorNota) { melhorNota = nota; melhor = outro; }
        }
        return melhor;
    }

    private static double Sobrepor(double a0, double a1, double b0, double b1) => Math.Min(a1, b1) - Math.Max(a0, b0);

    /// <summary>Move o divisor mais próximo do painel naquele sentido (Alt+Shift+seta).</summary>
    public bool Redimensionar(Painel p, Direcao d, double passo = 0.05)
    {
        var folha = AcharFolha(p);
        No? n = folha;
        var ladoALado = d is Direcao.Esquerda or Direcao.Direita;
        while (n?.Pai is { } pai)
        {
            if (pai.LadoALado == ladoALado)
            {
                var sinal = d is Direcao.Esquerda or Direcao.Acima ? -1 : 1;
                pai.Proporcao = Math.Clamp(pai.Proporcao + sinal * passo, 0.1, 0.9);
                InvalidateMeasure();
                return true;
            }
            n = pai;
        }
        return false;
    }

    /// <summary>A divisão do painel passa de lado a lado para empilhada, e vice-versa.</summary>
    public void TrocarDivisao(Painel p)
    {
        if (AcharFolha(p)?.Pai is not { } d) return;
        d.LadoALado = !d.LadoALado;
        if (d.Alca is not null) d.Alca.Cursor = new Cursor(d.LadoALado ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth);
        InvalidateMeasure();
    }

    /// <summary>O lado maior do painel: é para lá que o "dividir" divide.</summary>
    public bool LadoMaior(Painel p) =>
        !_retangulos.TryGetValue(p, out var r) || r.Width / 2 >= r.Height;

    internal Rect? RetanguloDe(Painel p) => _retangulos.TryGetValue(p, out var r) ? r : null;

    // ------------------------------------------------------------------ arranjo

    protected override Size MeasureOverride(Size disponivel)
    {
        var tamanho = new Size(double.IsInfinity(disponivel.Width) ? 800 : disponivel.Width,
                               double.IsInfinity(disponivel.Height) ? 600 : disponivel.Height);
        _retangulos.Clear();
        if (_raiz is not null) Calcular(_raiz, new Rect(tamanho));
        foreach (var c in Children)
        {
            if (c is Painel p && _retangulos.TryGetValue(p, out var r)) p.Measure(r.Size);
            else c.Measure(tamanho);
        }
        return tamanho;
    }

    protected override Size ArrangeOverride(Size final)
    {
        _retangulos.Clear();
        if (_raiz is not null) Calcular(_raiz, new Rect(final));
        foreach (var c in Children)
        {
            switch (c)
            {
                case Painel p:
                    var visivel = Ampliado is null || Ampliado == p;
                    p.IsVisible = visivel;
                    if (Ampliado == p) p.Arrange(new Rect(final));
                    else if (_retangulos.TryGetValue(p, out var r)) p.Arrange(r);
                    break;
                case Divisor d:
                    d.IsVisible = Ampliado is null;
                    d.Arrange(d.Area);
                    break;
            }
        }
        if (Ampliado is not null) _retangulos[Ampliado] = new Rect(final);
        var varios = Quantos > 1 && Ampliado is null;
        foreach (var p in Paineis) p.BorderThickness = new Thickness(varios ? 1 : 0);
        return final;
    }

    private void Calcular(No n, Rect r)
    {
        switch (n)
        {
            case Folha f:
                _retangulos[f.Painel] = r;
                break;
            case Divisao d:
                Rect a, b;
                if (d.LadoALado)
                {
                    var w = Limitar(r.Width, d.Proporcao);
                    a = new Rect(r.X, r.Y, w, r.Height);
                    b = new Rect(r.X + w + Vao, r.Y, Math.Max(r.Width - w - Vao, 0), r.Height);
                    if (d.Alca is not null) d.Alca.Area = new Rect(r.X + w + Vao / 2 - Pega / 2, r.Y, Pega, r.Height);
                }
                else
                {
                    var h = Limitar(r.Height, d.Proporcao);
                    a = new Rect(r.X, r.Y, r.Width, h);
                    b = new Rect(r.X, r.Y + h + Vao, r.Width, Math.Max(r.Height - h - Vao, 0));
                    if (d.Alca is not null) d.Alca.Area = new Rect(r.X, r.Y + h + Vao / 2 - Pega / 2, r.Width, Pega);
                }
                if (d.Alca is not null) d.Alca.Limites = r;
                Calcular(d.A, a);
                Calcular(d.B, b);
                break;
        }
    }

    // a parte do primeiro, sem deixar nenhum dos dois abaixo do mínimo (se couber)
    private static double Limitar(double total, double proporcao)
    {
        var util = Math.Max(total - Vao, 0);
        var x = Math.Round(util * proporcao);
        if (util >= 2 * Minimo) x = Math.Clamp(x, Minimo, util - Minimo);
        return x;
    }

    /// <summary>O divisor: arrastar muda a proporção da divisão; dois cliques volta ao meio.</summary>
    internal sealed class Divisor : Border
    {
        private readonly ArvoreDePaineis _arvore;
        private readonly Divisao _divisao;
        private bool _arrastando;

        public Rect Area { get; set; }
        public Rect Limites { get; set; }

        public Divisor(ArvoreDePaineis arvore, Divisao divisao)
        {
            _arvore = arvore;
            _divisao = divisao;
            Background = Brushes.Transparent;
            ZIndex = 10;
            Cursor = new Cursor(divisao.LadoALado ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2)
            {
                _divisao.Proporcao = 0.5;
                _arvore.InvalidateMeasure();
            }
            else
            {
                _arrastando = true;
                e.Pointer.Capture(this);
            }
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!_arrastando) return;
            var p = e.GetPosition(_arvore);
            var l = Limites;
            var t = _divisao.LadoALado ? (p.X - l.X) / Math.Max(l.Width, 1) : (p.Y - l.Y) / Math.Max(l.Height, 1);
            _divisao.Proporcao = Math.Clamp(t, 0.05, 0.95);
            _arvore.InvalidateMeasure();
            e.Handled = true;
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (!_arrastando) return;
            _arrastando = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }
}
