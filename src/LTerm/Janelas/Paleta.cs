using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.VisualTree;
using LTerm.Config;

namespace LTerm.Janelas;

/// <summary>Uma linha da paleta: o que aparece, o grupo, as teclas e o que faz.</summary>
public sealed record ItemDaPaleta(string Nome, string? Grupo, string? Teclas, Action Acao);

/// <summary>
/// A paleta de comandos (Ctrl+Shift+P): todos os comandos, os perfis, as abas abertas e os esquemas de
/// cor, filtrados pelo que se digita (as letras na ordem, não precisam estar juntas; acento não conta).
/// </summary>
public sealed class Paleta : Border
{
    private readonly JanelaPrincipal _janela;
    private readonly TextBox _busca;
    private readonly ListBox _lista;
    private List<ItemDaPaleta> _todos = [];

    public Paleta(JanelaPrincipal janela)
    {
        _janela = janela;
        IsVisible = false;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(0, 10, 0, 0);
        Width = 560;
        MaxHeight = 440;
        CornerRadius = new CornerRadius(12);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(8);
        Classes.Add("cartao");
        this.Bind(BackgroundProperty, new DynamicResourceExtension("FundoDoCartao"));
        this.Bind(BorderBrushProperty, new DynamicResourceExtension("Borda"));

        _busca = new TextBox { Watermark = "Digite um comando, um perfil ou uma aba…", FontSize = 14, Padding = new Thickness(10, 7) };
        _lista = new ListBox
        {
            Margin = new Thickness(0, 8, 0, 0),
            MaxHeight = 360,
            Background = Brushes.Transparent,
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<ItemDaPaleta>((item, _) => Linha(item)),
        };
        _lista.Classes.Add("paleta");
        var corpo = new DockPanel();
        DockPanel.SetDock(_busca, Dock.Top);
        corpo.Children.Add(_busca);
        corpo.Children.Add(_lista);
        Child = corpo;

        _busca.TextChanged += (_, _) => Filtrar();
        _busca.KeyDown += Teclar;
        _lista.KeyDown += Teclar;
        _lista.DoubleTapped += (_, _) => Executar();
        _lista.Tapped += (_, e) =>
        {
            if (e.Source is Visual v && v.FindAncestorOfType<ListBoxItem>() is not null) Executar();
        };
    }

    private static Control Linha(ItemDaPaleta? item)
    {
        if (item is null) return new TextBlock();
        var nome = new TextBlock { Text = item.Nome, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var grupo = new TextBlock { Text = item.Grupo ?? "", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0) };
        grupo.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("TextoApagado"));
        var teclas = new Border
        {
            IsVisible = !string.IsNullOrEmpty(item.Teclas),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = item.Teclas ?? "", FontSize = 11 },
        };
        teclas.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("Borda"));
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        Grid.SetColumn(grupo, 1);
        Grid.SetColumn(teclas, 2);
        g.Children.Add(nome);
        g.Children.Add(grupo);
        g.Children.Add(teclas);
        return g;
    }

    public bool Aberta => IsVisible;

    public void Abrir(IEnumerable<ItemDaPaleta> itens)
    {
        _todos = itens.ToList();
        IsVisible = true;
        _busca.Text = "";
        Filtrar();
        _busca.Focus();
    }

    public void Fechar(bool devolverFoco = true)
    {
        if (!IsVisible) return;
        IsVisible = false;
        if (devolverFoco) _janela.DevolverFoco();
    }

    private void Filtrar()
    {
        var q = Normalizar(_busca.Text ?? "");
        var itens = q.Length == 0
            ? _todos
            : _todos.Select(i => (i, Nota(q, Normalizar(i.Nome + " " + i.Grupo)))).Where(x => x.Item2 > 0)
                .OrderByDescending(x => x.Item2).Select(x => x.i).ToList();
        _lista.ItemsSource = itens;
        if (itens.Count > 0) _lista.SelectedIndex = 0;
    }

    private void Teclar(object? s, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Fechar();
                e.Handled = true;
                break;
            case Key.Enter:
                Executar();
                e.Handled = true;
                break;
            case Key.Down or Key.Up when s == _busca:
                var n = _lista.ItemCount;
                if (n == 0) break;
                _lista.SelectedIndex = (Math.Max(_lista.SelectedIndex, 0) + (e.Key == Key.Down ? 1 : -1) + n) % n;
                _lista.ScrollIntoView(_lista.SelectedIndex);
                e.Handled = true;
                break;
        }
    }

    private void Executar()
    {
        if (_lista.SelectedItem is not ItemDaPaleta item) return;
        Fechar();
        item.Acao();
    }

    /// <summary>
    /// A nota de quanto o texto bate com a busca: 0 se faltam letras; mais quando as letras vêm juntas e
    /// no começo das palavras.
    /// </summary>
    internal static int Nota(string busca, string texto)
    {
        if (busca.Length == 0) return 1;
        if (texto.Contains(busca, StringComparison.Ordinal)) return 1000 - texto.IndexOf(busca, StringComparison.Ordinal);
        var nota = 0;
        var j = 0;
        var seguidas = 0;
        for (var i = 0; i < texto.Length && j < busca.Length; i++)
        {
            if (texto[i] != busca[j]) { seguidas = 0; continue; }
            nota += 1 + seguidas * 2 + (i == 0 || texto[i - 1] == ' ' ? 5 : 0);
            seguidas++;
            j++;
        }
        return j == busca.Length ? nota : 0;
    }

    internal static string Normalizar(string s)
    {
        var d = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    /// <summary>Tudo o que a paleta oferece, nesta janela.</summary>
    public static IEnumerable<ItemDaPaleta> Itens(JanelaPrincipal j)
    {
        var atalhos = Gerenciador.Atalhos;
        foreach (var c in Atalhos.Comandos)
        {
            if (c.Id.StartsWith("novaAbaPerfil:", StringComparison.Ordinal) || c.Id == "paleta") continue;
            var id = c.Id;
            yield return new ItemDaPaleta(c.Nome, c.Grupo, Config.Atalhos.TeclasDe(atalhos, id), () => j.Executar(id));
        }
        var i = 0;
        foreach (var p in Gerenciador.Perfis.Where(p => !p.Oculto))
        {
            i++;
            var perfil = p;
            yield return new ItemDaPaleta($"Nova aba: {p.Nome}", "Perfil", Config.Atalhos.TeclasDe(atalhos, $"novaAbaPerfil:{i}"),
                () => j.NovaAba(perfil));
            yield return new ItemDaPaleta($"Dividir com: {p.Nome}", "Perfil", null, () => j.Dividir(null, perfil));
        }
        foreach (var aba in j.Abas)
        {
            var alvo = aba;
            yield return new ItemDaPaleta($"Ir para: {aba.Titulo}", "Aba aberta", null, () => j.Selecionar(alvo));
        }
        foreach (var e in Gerenciador.Config.TodosOsEsquemas())
        {
            var nome = e.Nome;
            yield return new ItemDaPaleta($"Esquema de cores: {e.Nome}", "Exibição", null, () => Gerenciador.Alterar(c => c.Esquema = nome));
        }
    }
}
