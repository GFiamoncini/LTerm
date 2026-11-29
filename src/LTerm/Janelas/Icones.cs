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
