using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace LTerm.Janelas;

/// <summary>
/// As perguntas da janela (confirmar, renomear, cor), desenhadas dentro dela, por cima dos terminais:
/// sem janela nova, nada de diálogo abrindo atrás ou em outra tela. Esc cancela, Enter confirma.
/// </summary>
public static class Dialogos
{
    public static Task<bool> Confirmar(JanelaPrincipal janela, string titulo, string mensagem, string ok, bool perigo = true)
    {
        var tcs = new TaskCompletionSource<bool>();
        var botaoOk = new Button { Content = ok, IsDefault = true };
        botaoOk.Classes.Add(perigo ? "perigo" : "primario");
        var cancelar = new Button { Content = "Cancelar", IsCancel = true };
        Mostrar(janela, titulo, Texto(mensagem), [cancelar, botaoOk], botaoOk, v => tcs.TrySetResult(v), botaoOk, cancelar);
        return tcs.Task;
    }

    public static Task<string?> PedirTexto(JanelaPrincipal janela, string titulo, string? atual, string? dica = null)
    {
        var tcs = new TaskCompletionSource<string?>();
        var caixa = new TextBox { Text = atual ?? "", Watermark = dica, MinWidth = 320 };
        var ok = new Button { Content = "OK", IsDefault = true };
        ok.Classes.Add("primario");
        var cancelar = new Button { Content = "Cancelar", IsCancel = true };
        caixa.AttachedToVisualTree += (_, _) => caixa.SelectAll();
        Mostrar(janela, titulo, caixa, [cancelar, ok], caixa, v => tcs.TrySetResult(v ? caixa.Text : null), ok, cancelar);
        return tcs.Task;
    }

    /// <summary>A cor da aba: uma das cores, ou nenhuma. Null é cancelar.</summary>
    public static Task<(bool Escolheu, Color? Cor)> EscolherCor(JanelaPrincipal janela, Color? atual)
    {
        var tcs = new TaskCompletionSource<(bool, Color?)>();
        Action<bool>? fechar = null;
        var grade = new WrapPanel { Orientation = Orientation.Horizontal, MaxWidth = 300 };
        void Opcao(string dica, Color? cor)
        {
            var b = new Button
            {
                Width = 32, Height = 32, Margin = new Thickness(4), Padding = new Thickness(0),
                CornerRadius = new CornerRadius(16),
                Background = cor is { } c ? new ImmutableSolidColorBrush(c) : Brushes.Transparent,
                BorderThickness = new Thickness(cor == atual ? 3 : 1),
            };
            b.Bind(Button.BorderBrushProperty, new DynamicResourceExtension(cor == atual ? "Texto" : "Borda"));
            if (cor is null) b.Content = Icones.Desenho(Icones.Fechar, 12);
            ToolTip.SetTip(b, dica);
            b.Click += (_, _) =>
            {
                tcs.TrySetResult((true, cor));
                fechar?.Invoke(true);
            };
            grade.Children.Add(b);
        }
        Opcao("Sem cor", null);
        foreach (var (nome, cor) in Tema.CoresDeAba) Opcao(nome, Color.Parse(cor));
        var cancelar = new Button { Content = "Cancelar", IsCancel = true };
        fechar = Mostrar(janela, "Cor da aba", grade, [cancelar], grade, v => tcs.TrySetResult((false, null)), null, cancelar);
        return tcs.Task;
    }

    private static TextBlock Texto(string s)
    {
        var t = new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, FontSize = 13 };
        t.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("TextoApagado"));
        return t;
    }

    /// <returns>Fecha o diálogo de fora (true = confirmou).</returns>
    private static Action<bool> Mostrar(JanelaPrincipal janela, string titulo, Control corpo, Control[] botoes,
                                        Control foco, Action<bool> resposta, Button? ok, Button cancelar)
    {
        var tituloTb = new TextBlock { Text = titulo, FontSize = 15, FontWeight = FontWeight.SemiBold };
        tituloTb.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Texto"));
        var rodape = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0),
        };
        foreach (var b in botoes) rodape.Children.Add(b);

        var cartao = new Border
        {
            Padding = new Thickness(20, 18),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 340,
            Child = new StackPanel { Spacing = 12, Children = { tituloTb, corpo, rodape } },
        };
        cartao.Classes.Add("cartao");
        cartao.Bind(Border.BackgroundProperty, new DynamicResourceExtension("FundoDoCartao"));
        cartao.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("Borda"));

        var fundo = new Border { Child = cartao };
        fundo.Bind(Border.BackgroundProperty, new DynamicResourceExtension("Sombra"));

        var foiRespondido = false;
        void Fechar(bool v)
        {
            if (foiRespondido) return;
            foiRespondido = true;
            janela.CamadaModal.Children.Remove(fundo);
            resposta(v);
            janela.DevolverFoco();
        }
        if (ok is not null) ok.Click += (_, _) => Fechar(true);
        cancelar.Click += (_, _) => Fechar(false);
        fundo.PointerPressed += (_, e) =>
        {
            // clicar fora do cartão cancela
            if (e.Source == fundo) Fechar(false);
        };
        fundo.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Fechar(false); e.Handled = true; }
            else if (e.Key == Key.Enter && ok is not null) { Fechar(true); e.Handled = true; }
        };
        janela.CamadaModal.Children.Add(fundo);
        foco.AttachedToVisualTree += (_, _) => foco.Focus();
        if (foco.IsAttachedToVisualTree()) foco.Focus();
        return Fechar;
    }

    private static bool IsAttachedToVisualTree(this Control c) => TopLevel.GetTopLevel(c) is not null;
}
