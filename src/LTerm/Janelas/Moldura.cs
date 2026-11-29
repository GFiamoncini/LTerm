using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;

namespace LTerm.Janelas;

/// <summary>
/// A moldura das janelas do LTerm: sem a barra do sistema (a do Mutter nas janelas X11 não segue o tema
/// nem os botões do gtk.css do usuário), com os cantos de 15 do libadwaita, um fio em volta no lugar da
/// sombra e as beiradas que redimensionam. Maximizada, canto reto e sem beirada, como os apps GNOME.
/// Mesma ideia da JanelaDoLinux do GRepos.
/// </summary>
public sealed class Moldura : Panel
{
    private const double Beirada = 5;
    private readonly Window _janela;
    private readonly Border _corpo;
    private readonly Border _contorno;
    private readonly Panel _beiradas;

    public Moldura(Window janela, Control conteudo)
    {
        _janela = janela;
        janela.SystemDecorations = SystemDecorations.None;
        janela.TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        janela.Background = Brushes.Transparent;

        _corpo = new Border { ClipToBounds = true, Child = conteudo };
        _corpo.Bind(Border.BackgroundProperty, new DynamicResourceExtension("FundoDaJanela"));
        _contorno = new Border { BorderThickness = new Thickness(1), IsHitTestVisible = false };
        _contorno.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BordaDaJanela"));
        _beiradas = Beiradas(janela);
        Children.Add(_corpo);
        Children.Add(_contorno);
        Children.Add(_beiradas);

        janela.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty || e.Property == TopLevel.ActualTransparencyLevelProperty
                || e.Property == Window.CanResizeProperty)
                Ajustar();
        };
        Ajustar();
    }

    /// <summary>O raio dos cantos: 15, e reto maximizada, em tela cheia ou sem transparência (o canto sairia preto).</summary>
    internal static double Raio(WindowState estado, bool transparente) =>
        transparente && estado is not (WindowState.Maximized or WindowState.FullScreen) ? 15 : 0;

    private void Ajustar()
    {
        var normal = _janela.WindowState == WindowState.Normal;
        _beiradas.IsVisible = normal && _janela.CanResize;
        _contorno.IsVisible = normal;
        var raio = new CornerRadius(Raio(_janela.WindowState, _janela.ActualTransparencyLevel == WindowTransparencyLevel.Transparent));
        _corpo.CornerRadius = _contorno.CornerRadius = raio;
    }

    private static Panel Beiradas(Window janela)
    {
        var beiradas = new Panel();
        foreach (var (borda, h, v, largura, altura, cursor) in new (WindowEdge, HorizontalAlignment, VerticalAlignment, double, double, StandardCursorType)[]
                 {
                     (WindowEdge.West, HorizontalAlignment.Left, VerticalAlignment.Stretch, Beirada, double.NaN, StandardCursorType.LeftSide),
                     (WindowEdge.East, HorizontalAlignment.Right, VerticalAlignment.Stretch, Beirada, double.NaN, StandardCursorType.RightSide),
                     (WindowEdge.North, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, Beirada, StandardCursorType.TopSide),
                     (WindowEdge.South, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, Beirada, StandardCursorType.BottomSide),
                     (WindowEdge.NorthWest, HorizontalAlignment.Left, VerticalAlignment.Top, Beirada * 2, Beirada * 2, StandardCursorType.TopLeftCorner),
                     (WindowEdge.NorthEast, HorizontalAlignment.Right, VerticalAlignment.Top, Beirada * 2, Beirada * 2, StandardCursorType.TopRightCorner),
                     (WindowEdge.SouthWest, HorizontalAlignment.Left, VerticalAlignment.Bottom, Beirada * 2, Beirada * 2, StandardCursorType.BottomLeftCorner),
                     (WindowEdge.SouthEast, HorizontalAlignment.Right, VerticalAlignment.Bottom, Beirada * 2, Beirada * 2, StandardCursorType.BottomRightCorner),
                 })
        {
            var area = new Border
            {
                Background = Brushes.Transparent,
                HorizontalAlignment = h,
                VerticalAlignment = v,
                Width = largura,
                Height = altura,
                Cursor = new Cursor(cursor),
            };
            area.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(area).Properties.IsLeftButtonPressed) return;
                janela.BeginResizeDrag(borda, e);
                e.Handled = true;
            };
            beiradas.Children.Add(area);
        }
        return beiradas;
    }
}
