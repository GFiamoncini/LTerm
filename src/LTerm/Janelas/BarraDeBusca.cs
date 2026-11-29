using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Threading;
using LTerm.Emulador;

namespace LTerm.Janelas;

/// <summary>
/// A busca do painel (Ctrl+Shift+F): marca todos os trechos na tela, e Enter sobe para o anterior
/// (Shift+Enter desce), do fim do histórico para o começo, como nos terminais. Sem maiúsculas no que se
/// busca, a caixa não importa.
/// </summary>
public sealed class BarraDeBusca : Border
{
    private readonly Painel _painel;
    private readonly TextBox _texto;
    private readonly TextBlock _contagem;
    private readonly DispatcherTimer _refazer;

    public BarraDeBusca(Painel painel)
    {
        _painel = painel;
        Classes.Add("cartao");
        Padding = new Thickness(6, 4);
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        this.Bind(BackgroundProperty, new DynamicResourceExtension("FundoDoCartao"));
        this.Bind(BorderBrushProperty, new DynamicResourceExtension("Borda"));

        _texto = new TextBox { Width = 220, Watermark = "Buscar", FontSize = 13, MinHeight = 28, Padding = new Thickness(8, 4) };
        _contagem = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, MinWidth = 52, TextAlignment = Avalonia.Media.TextAlignment.Center };
        _contagem.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("TextoApagado"));

        var acima = Icones.Botao(Icones.Acima, "Anterior (Enter)", () => Ir(-1));
        var abaixo = Icones.Botao(Icones.Abaixo, "Próximo (Shift+Enter)", () => Ir(1));
        var fechar = Icones.Botao(Icones.Fechar, "Fechar (Esc)", _painel.FecharBusca);

        Child = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children = { _texto, _contagem, acima, abaixo, fechar },
        };

        _texto.TextChanged += (_, _) => RefazerDepois(80);
        _texto.KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Enter:
                    Ir(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 1 : -1);
                    e.Handled = true;
                    break;
                case Key.Escape:
                    _painel.FecharBusca();
                    e.Handled = true;
                    break;
            }
        };
        _refazer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _refazer.Tick += (_, _) =>
        {
            _refazer.Stop();
            Refazer(manterAtual: true);
        };
    }

    public void Abrir(string? texto)
    {
        IsVisible = true;
        if (!string.IsNullOrEmpty(texto) && !texto.Contains('\n')) _texto.Text = texto;
        // recém-posta na tela, a caixa só aceita o foco depois do layout
        Dispatcher.UIThread.Post(() =>
        {
            _texto.Focus();
            _texto.SelectAll();
        }, DispatcherPriority.Loaded);
        Refazer(manterAtual: false);
    }

    /// <summary>A saída mudou (ou o texto): refaz a busca daqui a pouco, uma vez só.</summary>
    public void RefazerDepois(int ms = 250)
    {
        _refazer.Interval = TimeSpan.FromMilliseconds(ms);
        _refazer.Stop();
        _refazer.Start();
    }

    private void Refazer(bool manterAtual)
    {
        var t = _painel.Terminal;
        var b = _painel.Sessao.Motor.Buffer;
        var anterior = t.AchadoAtual >= 0 && t.AchadoAtual < t.Achados.Count ? t.Achados[t.AchadoAtual] : (Trecho?)null;
        t.Achados = Busca.Achar(b, _texto.Text ?? "");
        if (t.Achados.Count == 0) t.AchadoAtual = -1;
        else if (manterAtual && anterior is { } a && t.Achados.IndexOf(a) is >= 0 and var i) t.AchadoAtual = i;
        else
        {
            // o mais perto do fim da tela: é por onde a leitura começa
            var fimDaTela = new Ponto(b.TrimmedLines + b.YDisp + b.Rows, 0);
            var antes = t.Achados.FindLastIndex(x => x.Ini < fimDaTela);
            t.AchadoAtual = antes >= 0 ? antes : t.Achados.Count - 1;
            Mostrar();
        }
        Contar();
        t.InvalidateVisual();
    }

    private void Ir(int direcao)
    {
        var t = _painel.Terminal;
        if (t.Achados.Count == 0) return;
        t.AchadoAtual = ((t.AchadoAtual < 0 ? t.Achados.Count : t.AchadoAtual) + direcao + t.Achados.Count) % t.Achados.Count;
        Mostrar();
        Contar();
        t.InvalidateVisual();
    }

    /// <summary>Rola até o trecho atual, se ele não está na tela.</summary>
    private void Mostrar()
    {
        var t = _painel.Terminal;
        if (t.AchadoAtual < 0) return;
        var b = _painel.Sessao.Motor.Buffer;
        var linha = (int)(t.Achados[t.AchadoAtual].Ini.Linha - b.TrimmedLines);
        if (linha < b.YDisp || linha >= b.YDisp + b.Rows) t.RolarPara(linha - b.Rows / 2);
    }

    private void Contar()
    {
        var t = _painel.Terminal;
        _contagem.Text = string.IsNullOrEmpty(_texto.Text) ? ""
            : t.Achados.Count == 0 ? "nada"
            : $"{t.AchadoAtual + 1}/{t.Achados.Count}{(t.Achados.Count >= Busca.Limite ? "+" : "")}";
    }
}
