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
/// O desenho é o das Configurações do LNotas (seções com ícone, a página num cartão, escolhas em pílulas),
/// com as cores do esquema: a janela no fundo do terminal (o preto) e o cartão no tom da faixa das abas.
/// </summary>
public sealed class JanelaDeConfiguracoes : Window
{
    private static JanelaDeConfiguracoes? _aberta;

    /// <summary>A tela aberta agora, se há uma (é uma só).</summary>
    internal static JanelaDeConfiguracoes? Aberta => _aberta;
    private bool _montando;

    private static readonly (string Nome, string Icone)[] Secoes =
    [
        ("Aparência", Icones.Paleta), ("Comportamento", Icones.Ajustes), ("Perfis", Icones.Terminal),
        ("Atalhos", Icones.Teclado), ("Sobre", Icones.Info),
    ];

    internal ScrollViewer Rolagem { get; }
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
        MinWidth = 640;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _secoes = new ListBox
        {
            ItemsSource = Secoes.Select(x => ItemDaSecao(x.Nome, x.Icone)).ToList(),
            SelectedIndex = 0,
        };
        _secoes.Classes.Add("secoes");
        _secoes.SelectionChanged += (_, _) => Mostrar();

        var titulo = new TextBlock { Text = "Configurações", FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0) };
        titulo.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Texto"));
        // com fundo: sem ele, o clique no vazio da barra não chega nela (só no texto e no botão), e a
        // janela não arrastava
        var barra = new DockPanel { Height = JanelaPrincipal.AlturaDaBarra, Background = Brushes.Transparent };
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
            if (e.Handled || !e.GetCurrentPoint(barra).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            else BeginMoveDrag(e);
            e.Handled = true;
        };

        // a largura presa à da janela: o conteúdo quebra linha em vez de passar da borda (e sumir). A barra
        // sempre inteira, não o fio do Fluent que só aparece com o mouse em cima
        // a folga vai como margem da página, não como Padding da rolagem: o ScrollContentPresenter mede o
        // conteúdo sem descontar o Padding (e só desconta ao arrumar), então o que coubesse na
        // diferença passava da borda em vez de quebrar linha
        _pagina.Margin = new Thickness(26, 22, 26, 26);
        Rolagem = new ScrollViewer
        {
            Content = _pagina,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            AllowAutoHide = false,
        };
        var cartao = new Border { Child = Rolagem };
        cartao.Classes.Add("cartao");
        var fechar = new Button { Content = "Fechar", MinWidth = 84, HorizontalAlignment = HorizontalAlignment.Right, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
        fechar.Classes.Add("primario");
        fechar.Click += (_, _) => Close();
        var grade = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("190,*"),
            RowDefinitions = new RowDefinitions("*,Auto"),
            Margin = new Thickness(10, 4, 12, 12),
            Children = { _secoes, cartao, fechar },
        };
        Grid.SetColumn(cartao, 1);
        Grid.SetRow(fechar, 1);
        Grid.SetColumn(fechar, 1);
        var corpo = new DockPanel();
        corpo.Bind(DockPanel.BackgroundProperty, new DynamicResourceExtension("FundoDoTerminalOpaco"));
        DockPanel.SetDock(barra, Dock.Top);
        corpo.Children.Add(barra);
        corpo.Children.Add(grade);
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
            Rolagem?.ScrollToHome();
            _pagina.Content = _secoes.SelectedIndex switch
            {
                1 => Comportamento(),
                2 => PaginaDePerfis(),
                3 => PaginaDeAtalhos(),
                4 => Sobre(),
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

        p.Children.Add(Campo("Cursor", Opcoes([("barra", "Barra"), ("bloco", "Bloco"), ("sublinhado", "Sublinhado")], c.Cursor, v => Gravar(x => x.Cursor = v)),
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
        p.Children.Add(Campo("Botão direito", Opcoes([("menu", "Abre o menu"), ("copiarColar", "Copia a seleção ou cola")], c.BotaoDireito, v => Gravar(x => x.BotaoDireito = v))));
        p.Children.Add(Marcar("Confirmar antes de fechar um terminal com comando rodando", c.ConfirmarAoFechar, v => Gravar(x => x.ConfirmarAoFechar = v)));
        p.Children.Add(Marcar("Perguntar antes de colar várias linhas", c.AvisarColagemDeVariasLinhas, v => Gravar(x => x.AvisarColagemDeVariasLinhas = v)));
        p.Children.Add(Campo("O painel, quando o processo sai", Opcoes([("semErro", "Fecha, a não ser com erro"), ("sempre", "Fecha sempre"), ("nunca", "Fica aberto")], c.FecharAoSair, v => Gravar(x => x.FecharAoSair = v))));
        p.Children.Add(Campo("Sino", Opcoes([("visual", "Pisca o painel e marca a aba"), ("nenhum", "Nada")], c.Sino, v => Gravar(x => x.Sino = v))));
        p.Children.Add(Campo("Linhas de histórico", Numero(c.Historico, 0, 1_000_000, 1000, v => Gravar(x => x.Historico = (int)v), "0"), "Vale para os terminais abertos daqui em diante."));
        p.Children.Add(Marcar("A janela nova abre no tamanho da última", c.LembrarTamanho, v => Gravar(x => x.LembrarTamanho = v)));
        return p;
    }

    private Control PaginaDePerfis()
    {
        var p = Pagina("Perfis");
        p.Children.Add(Dica("Os shells do /etc/shells entram sozinhos. Mudar um deles (ou criar um perfil) grava em \"perfis\" no configuracoes.json; o comando roda sem shell no meio, separado como no shell (aspas juntam)."));
        var lista = new ListBox { MaxHeight = 330, ItemsSource = Gerenciador.Perfis.Select(x => $"{x.Icone}  {x.Nome}{(x.Oculto ? "  (oculto)" : "")}").ToList(), SelectedIndex = 0 };
        lista.Classes.Add("secoes");
        var editor = new ContentControl { Margin = new Thickness(18, 0, 0, 0) };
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
        var caixa = new Border { Child = lista };
        caixa.Classes.Add("caixa");
        var esquerda = new StackPanel { Spacing = 8, Children = { caixa, novo } };
        var grade = new Grid { ColumnDefinitions = new ColumnDefinitions("160,*"), Children = { esquerda, editor } };
        Grid.SetColumn(editor, 1);
        p.Children.Add(grade);
        Editar();
        return p;
    }

    private Control EditorDePerfil(Perfil perfil)
    {
        var nomeOriginal = perfil.Nome;
        var p = new StackPanel { Spacing = 14 };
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
            var t = new TextBox { Text = v ?? "", Watermark = dica };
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
        var esquema = Escolha(esquemas, esquemas.Select(e => e == "" ? "o da configuração" : e).ToList(), perfil.Esquema ?? "",
            v => Salvar(x => x.Esquema = v == "" ? null : v));
        esquema.Width = double.NaN;
        esquema.HorizontalAlignment = HorizontalAlignment.Stretch;
        p.Children.Add(Campo("Esquema de cores", esquema));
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
        // uma linha por comando: o nome e, embaixo, o id (o que vai no configuracoes.json); as teclas à
        // direita, em selos que quebram para baixo se não couberem. Tudo dentro da largura da janela
        var lista = new StackPanel { Spacing = 2, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var c in Atalhos.Comandos)
        {
            var teclas = Gerenciador.Atalhos.Where(a => a.Comando == c.Id).Select(a => a.Tecla.ToString()).ToList();
            if (teclas.Count == 0 && c.Id.Contains(':')) continue;
            var nome = new TextBlock { Text = c.Nome, TextWrapping = TextWrapping.Wrap };
            nome.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Texto"));
            var id = new TextBlock { Text = c.Id, FontSize = 11 };
            id.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("TextoApagado"));
            var selos = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 260 };
            if (teclas.Count == 0) selos.Children.Add(new TextBlock { Text = "—", Margin = new Thickness(4, 0) });
            foreach (var tecla in teclas) selos.Children.Add(Selo(tecla));
            var linha = new DockPanel { Margin = new Thickness(0, 3) };
            DockPanel.SetDock(selos, Dock.Right);
            linha.Children.Add(selos);
            linha.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 12, 0), Children = { nome, id } });
            lista.Children.Add(linha);
        }
        p.Children.Add(lista);
        return p;
    }

    private static Border Selo(string tecla)
    {
        var b = new Border
        {
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 1),
            Margin = new Thickness(4, 2, 0, 2),
            Child = new TextBlock { Text = tecla, FontSize = 11 },
        };
        b.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("Borda"));
        return b;
    }

    private Control Sobre()
    {
        var p = Pagina("Sobre");
        var versao = Servicos.Atualizador.VersaoEmUso;
        var nome = new TextBlock { Text = "LTerm " + (versao.Length > 0 ? versao : "(build local)"), FontSize = 15, FontWeight = FontWeight.SemiBold };
        nome.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Texto"));
        p.Children.Add(nome);
        p.Children.Add(Dica(versao.Length > 0
            ? "A versão vem das releases do GitHub. Havendo uma nova, aparece uma pílula na barra das abas: o clique baixa e instala sem fechar os terminais, e a versão nova vale quando o LTerm abrir de novo."
            : "Este LTerm foi compilado aqui, sem versão: não se atualiza sozinho. O publicar.sh dentro de um clone com as tags carimba a versão."));

        var situacao = Dica(Atualizacao.Pilula ?? "");
        var procurar = new Button { Content = "Procurar atualização", IsEnabled = versao.Length > 0 };
        procurar.Click += async (_, _) =>
        {
            procurar.IsEnabled = false;
            situacao.Text = "Procurando…";
            situacao.Text = await Atualizacao.Verificar(pedida: true);
            procurar.IsEnabled = true;
            if (Atualizacao.Disponivel is not null && (Owner as JanelaPrincipal ?? Gerenciador.UltimaAtiva) is { } j)
                await Atualizacao.Agir(j);
        };
        var paginaDasVersoes = new Button { Content = "Ver as versões no GitHub" };
        paginaDasVersoes.Click += (_, _) => Atualizacao.AbrirPagina($"https://github.com/{Servicos.Atualizador.Slug}/releases");
        p.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { procurar, paginaDasVersoes } });
        p.Children.Add(situacao);
        p.Children.Add(Marcar("Procurar versão nova uma vez por dia e avisar na barra", Gerenciador.Config.AvisarAtualizacao,
            v => Gravar(x => x.AvisarAtualizacao = v)));
        return p;
    }

    // ------------------------------------------------------------------ peças

    private static StackPanel Pagina(string titulo)
    {
        var t = new TextBlock { Text = titulo, FontSize = 17, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        t.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Texto"));
        return new StackPanel { Spacing = 20, Children = { t } };
    }

    private static TextBlock Dica(string s)
    {
        var t = new TextBlock { Text = s, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left };
        t.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("TextoApagado"));
        return t;
    }

    private static Control Campo(string nome, Control controle, string? dica = null)
    {
        var rotulo = new TextBlock { Text = nome, FontSize = 13, FontWeight = FontWeight.SemiBold };
        rotulo.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Texto"));
        if (!double.IsNaN(controle.Width)) controle.HorizontalAlignment = HorizontalAlignment.Left;
        var p = new StackPanel { Spacing = 8, Children = { rotulo, controle } };
        if (dica is not null) p.Children.Add(Dica(dica));
        return p;
    }

    /// <summary>
    /// Uma caixa de marcar com o texto ao lado, quebrando linha. Não é o conteúdo do CheckBox: o modelo do
    /// Fluent mede o conteúdo com a largura toda, sem tirar a do quadradinho, e a frase longa passava da
    /// borda. Clicar no texto marca também.
    /// </summary>
    private static Control Marcar(string nome, bool valor, Action<bool> mudou)
    {
        var caixa = new CheckBox { IsChecked = valor, MinWidth = 0, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Top };
        caixa.IsCheckedChanged += (_, _) => mudou(caixa.IsChecked == true);
        var texto = new TextBlock { Text = nome, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        texto.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Texto"));
        texto.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(texto).Properties.IsLeftButtonPressed) return;
            caixa.IsChecked = caixa.IsChecked != true;
            e.Handled = true;
        };
        var linha = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Background = Brushes.Transparent };
        Grid.SetColumn(texto, 1);
        linha.Children.Add(caixa);
        linha.Children.Add(texto);
        return linha;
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

    private static Control ItemDaSecao(string nome, string icone)
    {
        var desenho = Icones.Desenho(icone, 15, 1.2);
        desenho.Opacity = 0.65;
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10,
            Children = { desenho, new TextBlock { Text = nome, VerticalAlignment = VerticalAlignment.Center } },
        };
    }

    /// <summary>Poucas opções, em pílulas lado a lado (quebram para baixo se não couberem): a escolhida fica acesa.</summary>
    private static Border Opcoes((string Valor, string Nome)[] opcoes, string atual, Action<string> mudou)
    {
        var fila = new WrapPanel();
        void Acender(int i)
        {
            for (var k = 0; k < fila.Children.Count; k++) fila.Children[k].Classes.Set("ativo", k == i);
        }
        for (var i = 0; i < opcoes.Length; i++)
        {
            var qual = i;
            var b = new Button { Content = opcoes[i].Nome };
            b.Classes.Add("modo");
            b.Click += (_, _) =>
            {
                Acender(qual);
                mudou(opcoes[qual].Valor);
            };
            fila.Children.Add(b);
        }
        Acender(Math.Max(Array.FindIndex(opcoes, o => o.Valor.Equals(atual, StringComparison.OrdinalIgnoreCase)), 0));
        var borda = new Border { Child = fila, HorizontalAlignment = HorizontalAlignment.Left };
        borda.Classes.Add("modos");
        return borda;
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
