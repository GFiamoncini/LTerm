using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using LTerm.Config;
using LTerm.Emulador;

namespace LTerm.Janelas;

/// <summary>
/// As configurações (Ctrl+,). Cada mudança vale na hora, em todas as janelas, e vai para o mesmo
/// configuracoes.json que dá para editar à mão (o que esta tela não mostra, como os atalhos, fica lá).
/// </summary>
public sealed class JanelaDeConfiguracoes : Window
{
    private static JanelaDeConfiguracoes? _aberta;

    /// <summary>A tela aberta agora, se há uma (é uma só).</summary>
    internal static JanelaDeConfiguracoes? Aberta => _aberta;
    private bool _montando;
    private readonly ContentControl _pagina = new();
    private readonly ListBox _secoes;

    public static void Abrir(Window dona)
    {
        if (_aberta is { } j)
        {
            j.Activate();
            return;
        }
        _aberta = new JanelaDeConfiguracoes();
        _aberta.Closed += (_, _) => _aberta = null;
        _aberta.Show(dona);
    }

    public JanelaDeConfiguracoes()
    {
        Title = "Configurações do LTerm";
        Width = 780;
        Height = 600;
        MinWidth = 560;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _secoes = new ListBox
        {
            ItemsSource = new[] { "Aparência", "Comportamento", "Perfis", "Atalhos" },
            SelectedIndex = 0,
            Width = 170,
            Background = Brushes.Transparent,
            Margin = new Thickness(8, 4, 0, 8),
        };
        _secoes.Classes.Add("secoes");
        _secoes.SelectionChanged += (_, _) => Mostrar();

        var titulo = new TextBlock { Text = "Configurações", FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0) };
        titulo.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Texto"));
        var barra = new DockPanel { Height = JanelaPrincipal.AlturaDaBarra };
        var (esq, dir) = BotoesDoGnome.Layout();
        var botoes = esq.Concat(dir).Where(b => b == "close").ToList();
        if (botoes.Count > 0)
        {
            var b = new BotoesDoGnome(this, botoes) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0) };
            DockPanel.SetDock(b, esq.Contains("close") ? Dock.Left : Dock.Right);
            barra.Children.Add(b);
        }
        barra.Children.Add(titulo);
        barra.PointerPressed += (_, e) =>
        {
            if (!e.Handled && e.GetCurrentPoint(barra).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };

        var rolagem = new ScrollViewer { Content = _pagina, Padding = new Thickness(20, 8, 24, 20) };
        var corpo = new DockPanel();
        DockPanel.SetDock(barra, Dock.Top);
        DockPanel.SetDock(_secoes, Dock.Left);
        corpo.Children.Add(barra);
        corpo.Children.Add(_secoes);
        corpo.Children.Add(rolagem);
        Content = new Moldura(this, corpo);

        Gerenciador.ConfigMudou += AoMudar;
        Closed += (_, _) => Gerenciador.ConfigMudou -= AoMudar;
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape) Close();
        };
        Mostrar();
    }

    private void AoMudar()
    {
        // o arquivo mudou por fora: a página mostra o que vale agora (a não ser que a mudança seja daqui)
        if (!_montando) Mostrar();
    }

    private void Mostrar()
    {
        _montando = true;
        try
        {
            _pagina.Content = _secoes.SelectedIndex switch
            {
                1 => Comportamento(),
                2 => PaginaDePerfis(),
                3 => PaginaDeAtalhos(),
                _ => Aparencia(),
            };
        }
        finally
        {
            _montando = false;
        }
    }

    private static void Mudar(Action<Configuracao> m) => Gerenciador.Alterar(m);

    private void Gravar(Action<Configuracao> m)
    {
        if (_montando) return;
        _montando = true;
        try { Mudar(m); }
        finally { _montando = false; }
    }

    // ------------------------------------------------------------------ páginas

    private Control Aparencia()
    {
        var c = Gerenciador.Config;
        var p = Pagina("Aparência");

        var fonte = new AutoCompleteBox
        {
            Text = c.Fonte,
            ItemsSource = Fontes.Monoespacadas(),
            FilterMode = AutoCompleteFilterMode.ContainsOrdinal,
            MinimumPrefixLength = 0,
            Width = 360,
        };
        fonte.LostFocus += (_, _) => Gravar(x => x.Fonte = string.IsNullOrWhiteSpace(fonte.Text) ? Configuracao.FontePadrao : fonte.Text!);
        fonte.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter) Gravar(x => x.Fonte = string.IsNullOrWhiteSpace(fonte.Text) ? Configuracao.FontePadrao : fonte.Text!);
        };
        p.Children.Add(Campo("Fonte", fonte, "Pode ser uma lista (\"FiraCode Nerd Font Mono, monospace\"): vale a primeira que existir. Ícones e emoji que faltarem vêm de outras fontes."));
        p.Children.Add(Campo("Tamanho", Numero(c.TamanhoDaFonte, 6, 72, 0.5, v => Gravar(x => x.TamanhoDaFonte = v))));
        p.Children.Add(Campo("Altura da linha", Numero(c.AlturaDaLinha, 0.8, 2.5, 0.05, v => Gravar(x => x.AlturaDaLinha = v), "0.00")));

        var esquemas = new ComboBox { ItemsSource = c.TodosOsEsquemas().ToList(), Width = 360, ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<Esquema>((e, _) => AmostraDoEsquema(e)) };
        esquemas.SelectedItem = c.AcharEsquema(null);
        esquemas.SelectionChanged += (_, _) =>
        {
            if (esquemas.SelectedItem is Esquema e) Gravar(x => x.Esquema = e.Nome);
        };
        p.Children.Add(Campo("Esquema de cores", esquemas, "A janela pega as cores do esquema. Esquemas novos vão em \"esquemas\" no configuracoes.json."));

        var opacidade = new Slider { Minimum = 0.3, Maximum = 1, Value = c.Opacidade, Width = 360, TickFrequency = 0.05, IsSnapToTickEnabled = true };
        opacidade.ValueChanged += (_, e) => Gravar(x => x.Opacidade = e.NewValue);
        p.Children.Add(Campo("Opacidade do fundo", opacidade));

        p.Children.Add(Campo("Cursor", Escolha(["barra", "bloco", "sublinhado"], ["Barra", "Bloco", "Sublinhado"], c.Cursor, v => Gravar(x => x.Cursor = v)),
            "O programa pode pedir outro (o vim no modo de inserção, por exemplo); vale o dele."));
        p.Children.Add(Marcar("O cursor pisca", c.CursorPisca, v => Gravar(x => x.CursorPisca = v)));
        p.Children.Add(Campo("Margem interna", Numero(c.Margem, 0, 64, 1, v => Gravar(x => x.Margem = v))));
        return p;
    }

    private Control Comportamento()
    {
        var c = Gerenciador.Config;
        var p = Pagina("Comportamento");
        var nomes = Gerenciador.Perfis.Select(x => x.Nome).ToList();
        p.Children.Add(Campo("Perfil padrão", Escolha(nomes, nomes, Gerenciador.PerfilPadrao.Nome, v => Gravar(x => x.PerfilPadrao = v)),
            "O da aba nova (Ctrl+Shift+T) e da janela nova."));
        p.Children.Add(Marcar("Aba nova e divisão abrem na pasta do painel atual", c.HerdarPasta, v => Gravar(x => x.HerdarPasta = v)));
        p.Children.Add(Marcar("Copiar ao selecionar", c.CopiarAoSelecionar, v => Gravar(x => x.CopiarAoSelecionar = v)));
        p.Children.Add(Marcar("Ctrl+V cola (nos programas de tela cheia, como o vim, ele continua sendo do programa)", c.CtrlVCola, v => Gravar(x => x.CtrlVCola = v)));
        p.Children.Add(Campo("Botão direito", Escolha(["menu", "copiarColar"], ["Abre o menu", "Copia a seleção ou cola"], c.BotaoDireito, v => Gravar(x => x.BotaoDireito = v))));
        p.Children.Add(Marcar("Confirmar antes de fechar um terminal com comando rodando", c.ConfirmarAoFechar, v => Gravar(x => x.ConfirmarAoFechar = v)));
        p.Children.Add(Marcar("Perguntar antes de colar várias linhas", c.AvisarColagemDeVariasLinhas, v => Gravar(x => x.AvisarColagemDeVariasLinhas = v)));
        p.Children.Add(Campo("Quando o processo sai", Escolha(["semErro", "sempre", "nunca"], ["Fecha o painel, a não ser com erro", "Fecha o painel sempre", "Deixa o painel aberto"], c.FecharAoSair, v => Gravar(x => x.FecharAoSair = v))));
        p.Children.Add(Campo("Sino", Escolha(["visual", "nenhum"], ["Pisca o painel e marca a aba", "Nada"], c.Sino, v => Gravar(x => x.Sino = v))));
        p.Children.Add(Campo("Linhas de histórico", Numero(c.Historico, 0, 1_000_000, 1000, v => Gravar(x => x.Historico = (int)v), "0"), "Vale para os terminais abertos daqui em diante."));
        p.Children.Add(Marcar("A janela nova abre no tamanho da última", c.LembrarTamanho, v => Gravar(x => x.LembrarTamanho = v)));
        return p;
    }

    private Control PaginaDePerfis()
    {
        var p = Pagina("Perfis");
        p.Children.Add(Dica("Os shells do /etc/shells entram sozinhos. Mudar um deles (ou criar um perfil) grava em \"perfis\" no configuracoes.json; o comando roda sem shell no meio, separado como no shell (aspas juntam)."));
        var lista = new ListBox { Height = 150, ItemsSource = Gerenciador.Perfis.Select(x => $"{x.Icone}  {x.Nome}{(x.Oculto ? "  (oculto)" : "")}").ToList(), SelectedIndex = 0 };
        var editor = new ContentControl();
        void Editar()
        {
            var i = lista.SelectedIndex;
            editor.Content = i >= 0 && i < Gerenciador.Perfis.Count ? EditorDePerfil(Gerenciador.Perfis[i]) : null;
        }
        lista.SelectionChanged += (_, _) => Editar();
        var novo = new Button { Content = "Novo perfil" };
        novo.Click += (_, _) =>
        {
            var nome = "Perfil " + (Gerenciador.Perfis.Count + 1);
            Gravar(x => x.Perfis.Add(new Perfil { Nome = nome, Comando = Gerenciador.PerfilPadrao.Comando, Icone = "❯" }));
            Mostrar();
        };
        p.Children.Add(lista);
        p.Children.Add(novo);
        p.Children.Add(editor);
        Editar();
        return p;
    }

    private Control EditorDePerfil(Perfil perfil)
    {
        var nomeOriginal = perfil.Nome;
        var p = new StackPanel { Spacing = 10, Margin = new Thickness(0, 12, 0, 0) };
        void Salvar(Action<Perfil> m)
        {
            Gravar(c =>
            {
                var meu = c.Perfis.FirstOrDefault(x => x.Nome.Equals(nomeOriginal, StringComparison.OrdinalIgnoreCase));
                if (meu is null)
                {
                    meu = perfil.Copia();
                    c.Perfis.Add(meu);
                }
                m(meu);
                nomeOriginal = meu.Nome;
            });
        }
        TextBox Texto(string? v, Action<string> gravar, string? dica = null)
        {
            var t = new TextBox { Text = v ?? "", Width = 360, Watermark = dica };
            t.LostFocus += (_, _) =>
            {
                if ((t.Text ?? "") != (v ?? "")) { gravar(t.Text ?? ""); v = t.Text; }
            };
            return t;
        }
        p.Children.Add(Campo("Nome", Texto(perfil.Nome, v => { if (!string.IsNullOrWhiteSpace(v)) Salvar(x => x.Nome = v.Trim()); })));
        p.Children.Add(Campo("Comando", Texto(perfil.Comando, v => Salvar(x => x.Comando = v), "zsh, tmux new -A -s main, ssh servidor")));
        p.Children.Add(Campo("Pasta inicial", Texto(perfil.Pasta, v => Salvar(x => x.Pasta = string.IsNullOrWhiteSpace(v) ? null : v), "vazio: a do painel atual (ou ~)")));
        p.Children.Add(Campo("Ícone", Texto(perfil.Icone, v => Salvar(x => x.Icone = string.IsNullOrWhiteSpace(v) ? null : v), "um caractere ou emoji")));
        var esquemas = new List<string> { "" };
        esquemas.AddRange(Gerenciador.Config.TodosOsEsquemas().Select(e => e.Nome));
        p.Children.Add(Campo("Esquema de cores", Escolha(esquemas, esquemas.Select(e => e == "" ? "o da configuração" : e).ToList(), perfil.Esquema ?? "",
            v => Salvar(x => x.Esquema = v == "" ? null : v))));
        p.Children.Add(Campo("Cor da aba", Texto(perfil.CorDaAba, v => Salvar(x => x.CorDaAba = string.IsNullOrWhiteSpace(v) ? null : v), "#3b78ff")));
        p.Children.Add(Marcar("Oculto (fora do menu e dos atalhos)", perfil.Oculto, v => Salvar(x => x.Oculto = v)));
        var apagar = new Button { Content = "Apagar o perfil" };
        apagar.Classes.Add("perigo");
        apagar.IsEnabled = Gerenciador.Config.Perfis.Any(x => x.Nome.Equals(perfil.Nome, StringComparison.OrdinalIgnoreCase));
        apagar.Click += (_, _) =>
        {
            Gravar(c => c.Perfis.RemoveAll(x => x.Nome.Equals(nomeOriginal, StringComparison.OrdinalIgnoreCase)));
            Mostrar();
        };
        p.Children.Add(apagar);
        return p;
    }

    private Control PaginaDeAtalhos()
    {
        var p = Pagina("Atalhos");
        p.Children.Add(Dica("Para trocar um atalho, ponha em \"atalhos\" no configuracoes.json a tecla e o comando (\"ctrl+shift+t\": \"novaAba\"), ou null para devolver a tecla ao programa."));
        var abrir = new Button { Content = "Abrir o configuracoes.json" };
        abrir.Click += (_, _) => (Owner as JanelaPrincipal ?? Gerenciador.UltimaAtiva)?.Executar("abrirArquivoDeConfiguracoes");
        p.Children.Add(abrir);
        var grade = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(0, 8, 0, 0) };
        var linha = 0;
        foreach (var c in Atalhos.Comandos)
        {
            var teclas = Gerenciador.Atalhos.Where(a => a.Comando == c.Id).Select(a => a.Tecla.ToString()).ToList();
            if (teclas.Count == 0 && c.Id.Contains(':')) continue;
            grade.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var nome = new TextBlock { Text = c.Nome, Margin = new Thickness(0, 4) };
            var id = new TextBlock { Text = c.Id, FontSize = 11, Margin = new Thickness(16, 4), VerticalAlignment = VerticalAlignment.Center };
            id.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("TextoApagado"));
            var t = new TextBlock { Text = teclas.Count > 0 ? string.Join("   ", teclas) : "—", Margin = new Thickness(0, 4), HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetRow(nome, linha); Grid.SetRow(id, linha); Grid.SetRow(t, linha);
            Grid.SetColumn(id, 1); Grid.SetColumn(t, 2);
            grade.Children.Add(nome); grade.Children.Add(id); grade.Children.Add(t);
            linha++;
        }
        p.Children.Add(grade);
        return p;
    }

    // ------------------------------------------------------------------ peças

    private static StackPanel Pagina(string titulo)
    {
        var t = new TextBlock { Text = titulo, FontSize = 20, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4, 0, 8) };
        t.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Texto"));
        return new StackPanel { Spacing = 14, Children = { t } };
    }

    private static TextBlock Dica(string s)
    {
        var t = new TextBlock { Text = s, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left };
        t.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("TextoApagado"));
        return t;
    }

    private static Control Campo(string nome, Control controle, string? dica = null)
    {
        var rotulo = new TextBlock { Text = nome, FontSize = 13, Margin = new Thickness(0, 0, 0, 4) };
        rotulo.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Texto"));
        controle.HorizontalAlignment = HorizontalAlignment.Left;
        var p = new StackPanel { Children = { rotulo, controle } };
        if (dica is not null)
        {
            var d = Dica(dica);
            d.Margin = new Thickness(0, 4, 0, 0);
            p.Children.Add(d);
        }
        return p;
    }

    private static CheckBox Marcar(string nome, bool valor, Action<bool> mudou)
    {
        var c = new CheckBox { Content = nome, IsChecked = valor };
        c.IsCheckedChanged += (_, _) => mudou(c.IsChecked == true);
        return c;
    }

    private static NumericUpDown Numero(double valor, double min, double max, double passo, Action<double> mudou, string formato = "0.#")
    {
        var n = new NumericUpDown
        {
            Value = (decimal)valor, Minimum = (decimal)min, Maximum = (decimal)max, Increment = (decimal)passo,
            FormatString = formato, Width = 160,
        };
        n.ValueChanged += (_, e) =>
        {
            if (e.NewValue is { } v) mudou((double)v);
        };
        return n;
    }

    private static ComboBox Escolha(IReadOnlyList<string> valores, IReadOnlyList<string> nomes, string atual, Action<string> mudou)
    {
        var c = new ComboBox { ItemsSource = nomes, Width = 360 };
        var i = valores.ToList().FindIndex(v => v.Equals(atual, StringComparison.OrdinalIgnoreCase));
        c.SelectedIndex = Math.Max(i, 0);
        c.SelectionChanged += (_, _) =>
        {
            if (c.SelectedIndex >= 0 && c.SelectedIndex < valores.Count) mudou(valores[c.SelectedIndex]);
        };
        return c;
    }

    /// <summary>O nome do esquema com as oito cores dele, num quadrinho do fundo.</summary>
    private static Control AmostraDoEsquema(Esquema? e)
    {
        if (e is null) return new TextBlock();
        var cores = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 1; i <= 6; i++)
            cores.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(2), Background = new ImmutableSolidColorBrush(e.CorAnsi(i)) });
        var quadro = new Border
        {
            Background = new ImmutableSolidColorBrush(e.CorDoFundo),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 3),
            Margin = new Thickness(0, 0, 10, 0),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { new TextBlock { Text = "Aa", Foreground = new ImmutableSolidColorBrush(e.CorDoTexto), FontSize = 12 }, cores },
            },
        };
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { quadro, new TextBlock { Text = e.Nome, VerticalAlignment = VerticalAlignment.Center } } };
    }
}
