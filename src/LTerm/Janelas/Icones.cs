using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;

namespace LTerm.Janelas;

/// <summary>Os ícones da janela, desenhados (num quadro de 16), e o botão chato que os leva.</summary>
public static class Icones
{
    public const string Fechar = "M4.3 4.3 11.7 11.7M11.7 4.3 4.3 11.7";
    public const string Mais = "M8 3v10M3 8h10";
    public const string Seta = "M4 6l4 4 4-4";
    public const string Acima = "M4 10l4-4 4 4";
    public const string Abaixo = "M4 6l4 4 4-4";

    // as seções das Configurações (um traço de comprimento quase zero vira um ponto, pela ponta redonda)
    public const string Paleta = "M8 2a6 6 0 1 0 0 12c1 0 1.5-.7 1.5-1.4 0-1.2-.6-1.1-.6-1.9 0-.7.6-1.2 1.3-1.2H12a2 2 0 0 0 2-2C14 4.4 11.3 2 8 2zM5 7v.01M7 4.8v.01M10.2 5.2v.01";
    public const string Ajustes = "M2 5h6.2M11.8 5H14M10 3.2a1.8 1.8 0 1 0 0 3.6a1.8 1.8 0 1 0 0-3.6M2 11h2.2M7.8 11H14M6 9.2a1.8 1.8 0 1 0 0 3.6a1.8 1.8 0 1 0 0-3.6";
    public const string Terminal = "M2 3h12v10H2zM4.8 6l2 2-2 2M8.5 10h2.7";
    public const string Teclado = "M1.5 4h13v8h-13zM4 6.7v.01M6.7 6.7v.01M9.3 6.7v.01M12 6.7v.01M5 9.5h6";
    public const string Info = "M8 2a6 6 0 1 0 0 12a6 6 0 1 0 0-12M8 7.4V11M8 5v.01";

    /// <summary>O desenho do ícone, em traço, na cor do texto.</summary>
    public static Control Desenho(string dados, double tamanho = 14, double traco = 1.5)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(dados),
            StrokeThickness = traco,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Stretch = Stretch.None,
        };
        path.Bind(Shape.StrokeProperty, new DynamicResourceExtension("Texto"));
        return new Viewbox
        {
            Width = tamanho,
            Height = tamanho,
            Child = new Canvas { Width = 16, Height = 16, Children = { path } },
        };
    }

    public static Button Botao(string dados, string dica, Action acao, double lado = 26)
    {
        var b = new Button
        {
            Content = Desenho(dados),
            Width = lado,
            Height = lado,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Focusable = false,
        };
        b.Classes.Add("icone");
        ToolTip.SetTip(b, dica);
        b.Click += (_, _) => acao();
        return b;
    }
}
