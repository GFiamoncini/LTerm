using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using LTerm.Config;

namespace LTerm.Janelas;

/// <summary>
/// Uma janela do LTerm: as abas na barra de título (como no Windows Terminal), o "+" e o menu dos
/// perfis ao lado delas, e o resto da barra para arrastar a janela. Embaixo, a aba ativa; as outras
/// continuam vivas, só escondidas.
/// </summary>
public sealed partial class JanelaPrincipal : Window
{
    public const double AlturaDaBarra = 38;

    private readonly List<Aba> _abas = [];
    private readonly Dictionary<Aba, (Action Mudou, Action<Aba> Vazia, Action<Aba> Tocou)> _ligacoes = [];
    private readonly Panel _conteudo = new();
    private readonly Paleta _paleta;
    private readonly Border _aviso;
    private Button _pilula = null!;
    private Aba? _ativa;
    private bool _podeFechar;

    public FaixaDeAbas Faixa { get; }
    public Panel CamadaModal { get; } = new();
    public IReadOnlyList<Aba> Abas => _abas;
    public Aba? AbaAtiva => _ativa;
    public Painel? PainelAtivo => _ativa?.Ativo;
    public DateTime AtivadaEm { get; private set; } = DateTime.UtcNow;

    /// <summary>O tamanho pedido e o que coube no monitor, se a janela nasceu cortada (o <see cref="Gerenciador"/> grava o pedido).</summary>
    internal (Size Pedido, Size Cortado)? Corte { get; set; }

    public JanelaPrincipal()
    {
        Title = "LTerm";
        Width = 1000;
        Height = 640;
        MinWidth = 420;
        MinHeight = 240;
        try
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://LTerm/Assets/lterm.png")));
        }
        catch (Exception)
        {
            // sem o ícone a janela funciona igual
        }

        Faixa = new FaixaDeAbas(this);
        _paleta = new Paleta(this);
        _aviso = new Border { IsVisible = false, Padding = new Thickness(12, 6) };
        _aviso.Bind(Border.BackgroundProperty, new DynamicResourceExtension("DestaqueSuave"));

        var corpo = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        var barra = MontarBarra();
        Grid.SetRow(_aviso, 1);
        var area = new Panel { Children = { _conteudo, _paleta, CamadaModal } };
        Grid.SetRow(area, 2);
        corpo.Children.Add(barra);
        corpo.Children.Add(_aviso);
        corpo.Children.Add(area);
        Content = new Moldura(this, corpo);

        AddHandler(KeyDownEvent, AoTeclar, RoutingStrategies.Tunnel);
        Activated += (_, _) =>
        {
            AtivadaEm = DateTime.UtcNow;
            DevolverFoco();
        };
        MostrarAviso();
        Atualizacao.Mudou += MostrarPilula;
        Closed += (_, _) => Atualizacao.Mudou -= MostrarPilula;
        MostrarPilula();
    }

    internal Button Pilula => _pilula;

    private void MostrarPilula()
    {
        var texto = Atualizacao.Pilula;
        _pilula.IsVisible = texto is not null;
        _pilula.Content = texto;
        ToolTip.SetTip(_pilula, Atualizacao.Instalada is not null
            ? "A versão nova já está instalada: vale quando o LTerm abrir de novo. Clique para reiniciar agora."
            : "Clique para baixar e instalar (os terminais abertos continuam).");
    }

    private Control MontarBarra()
    {
        var (esquerda, direita) = BotoesDoGnome.Layout();
        esquerda = esquerda.Where(b => b != "maximize" || CanResize).ToList();
        direita = direita.Where(b => b != "maximize" || CanResize).ToList();

        var barra = new DockPanel { Height = AlturaDaBarra, LastChildFill = true };
        barra.Bind(DockPanel.BackgroundProperty, new DynamicResourceExtension("FundoDaJanela"));
        if (esquerda.Count > 0)
        {
            var b = new BotoesDoGnome(this, esquerda) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
            DockPanel.SetDock(b, Dock.Left);
            barra.Children.Add(b);
        }
        if (direita.Count > 0)
        {
            var b = new BotoesDoGnome(this, direita) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
            DockPanel.SetDock(b, Dock.Right);
            barra.Children.Add(b);
        }

        Faixa.Margin = new Thickness(esquerda.Count > 0 ? 0 : 8, 0, 0, 0);
        DockPanel.SetDock(Faixa, Dock.Left);
        barra.Children.Add(Faixa);

        var mais = Icones.Botao(Icones.Mais, "Nova aba (Ctrl+Shift+T)", () => NovaAba(), 28);
        mais.Margin = new Thickness(4, 0, 0, 0);
        var seta = Icones.Botao(Icones.Seta, "Perfis e mais", () => { }, 28);
        seta.Click += (_, _) => MenuNovo(seta);
        foreach (var b in new[] { mais, seta })
        {
            // no meio das abas, que ficam encostadas embaixo, e não no da barra
            b.VerticalAlignment = VerticalAlignment.Bottom;
            b.Margin = new Thickness(b.Margin.Left, 0, 0, (FaixaDeAbas.Altura - b.Height) / 2);
            DockPanel.SetDock(b, Dock.Left);
            barra.Children.Add(b);
        }

        // a pílula da atualização: aparece só com versão nova (ou instalada, esperando reiniciar)
        _pilula = new Button { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Focusable = false, IsVisible = false };
        _pilula.Classes.Add("pilula");
        _pilula.Click += (_, _) => _ = Atualizacao.Agir(this);
        DockPanel.SetDock(_pilula, Dock.Left);
        barra.Children.Add(_pilula);

        // o resto da barra arrasta a janela; dois cliques maximizam
        var vazio = new Border { Background = Brushes.Transparent };
        barra.Children.Add(vazio);
        barra.PointerPressed += (_, e) =>
        {
            if (e.Handled || !e.GetCurrentPoint(barra).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) AlternarMaximizar();
            else BeginMoveDrag(e);
            e.Handled = true;
        };
        return barra;
    }

    private void AlternarMaximizar() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    // ------------------------------------------------------------------ abas

    public void Atender(Pedido p)
    {
        var perfil = Config.Perfis.Achar(Gerenciador.Perfis, p.Perfil) ?? Gerenciador.PerfilPadrao;
        NovaAba(perfil, p.Pasta, p.Comando, p.Titulo);
    }

    public Aba NovaAba(Perfil? perfil = null, string? pasta = null, IReadOnlyList<string>? comando = null, string? titulo = null)
    {
        perfil ??= Gerenciador.PerfilPadrao;
        if (pasta is null && Gerenciador.Config.HerdarPasta) pasta = PainelAtivo?.Pasta;
        var aba = new Aba(new Painel(perfil, pasta, comando)) { NomeDado = titulo };
        if (perfil.CorDaAba is { } cor && Color.TryParse(cor, out var c)) aba.Cor = c;
        Adicionar(aba);
        return aba;
    }

    /// <summary>Põe a aba nesta janela (nova, ou vinda de outra) e a seleciona.</summary>
    public void Adicionar(Aba aba, int? indice = null)
    {
        Action mudou = () => AoMudarAba(aba);
        Action<Aba> vazia = a => Retirar(a);
        Action<Aba> tocou = a =>
        {
            if (a == _ativa && IsActive) return;
            a.Atencao = true;
            Faixa.Atualizar(a);
        };
        aba.Mudou += mudou;
        aba.Vazia += vazia;
        aba.Tocou += tocou;
        _ligacoes[aba] = (mudou, vazia, tocou);
        _abas.Insert(Math.Clamp(indice ?? _abas.Count, 0, _abas.Count), aba);
        aba.Arvore.IsVisible = false;
        _conteudo.Children.Add(aba.Arvore);
        foreach (var p in aba.Arvore.Paineis) p.AplicarConfig(Gerenciador.Config);
        Selecionar(aba);
    }

    /// <summary>Tira a aba desta janela sem fechar os terminais dela. Sem abas, a janela fecha.</summary>
    public void Retirar(Aba aba)
    {
        if (_ligacoes.Remove(aba, out var l))
        {
            aba.Mudou -= l.Mudou;
            aba.Vazia -= l.Vazia;
            aba.Tocou -= l.Tocou;
        }
        var i = _abas.IndexOf(aba);
        if (i < 0) return;
        _abas.RemoveAt(i);
        _conteudo.Children.Remove(aba.Arvore);
        if (_abas.Count == 0)
        {
            _ativa = null;
            _podeFechar = true;
            Close();
            return;
        }
        if (_ativa == aba) Selecionar(_abas[Math.Min(i, _abas.Count - 1)]);
        else Faixa.Montar(_abas, _ativa);
    }

    public void Selecionar(Aba aba)
    {
        _ativa = aba;
        aba.Atencao = false;
        foreach (var a in _abas) a.Arvore.IsVisible = a == aba;
        Faixa.Montar(_abas, aba);
        Title = aba.Titulo;
        DevolverFoco();
    }

    private void AoMudarAba(Aba aba)
    {
        Faixa.Atualizar(aba);
        if (aba == _ativa)
        {
            Title = aba.Titulo;
            DevolverFoco();
        }
    }

    /// <summary>O teclado volta para o painel ativo (depois do layout, quando ele já está na tela).</summary>
    public void DevolverFoco()
    {
        if (CamadaModal.Children.Count > 0 || _paleta.Aberta) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (CamadaModal.Children.Count > 0 || _paleta.Aberta) return;
            if (PainelAtivo?.Terminal is { IsEffectivelyVisible: true } t && !t.IsFocused && FocusManager?.GetFocusedElement() is not TextBox)
                t.Focus();
        }, DispatcherPriority.Loaded);
    }

    public void MoverAba(Aba aba, int indice)
    {
        var i = _abas.IndexOf(aba);
        if (i < 0) return;
        indice = Math.Clamp(indice, 0, _abas.Count - 1);
        if (i == indice) return;
        _abas.RemoveAt(i);
        _abas.Insert(indice, aba);
        Faixa.Montar(_abas, _ativa);
    }

    public async Task FecharAba(Aba aba)
    {
        var ocupados = aba.Ocupados().ToList();
        if (ocupados.Count > 0 && Gerenciador.Config.ConfirmarAoFechar)
        {
            Selecionar(aba);
            if (!await Dialogos.Confirmar(this, "Fechar a aba?", Descrever(ocupados), "Fechar")) return;
        }
        foreach (var p in aba.Arvore.Paineis.ToList()) p.Fechar();
        Retirar(aba);
    }

    public async Task FecharPainel(Painel? p = null)
    {
        p ??= PainelAtivo;
        if (p?.Aba is not { } aba) return;
        if (p.Sessao.Ocupada() && Gerenciador.Config.ConfirmarAoFechar)
        {
            var comando = p.Sessao.ComandoEmPrimeiroPlano() ?? p.Sessao.Programa ?? p.Perfil.Nome;
            if (!await Dialogos.Confirmar(this, "Fechar o painel?", $"O {comando} ainda está rodando nele e será encerrado.", "Fechar")) return;
        }
        aba.Fechar(p);
    }

    private static string Descrever(List<(Painel Painel, string Comando)> ocupados)
    {
        var nomes = ocupados.Select(o => o.Comando).Distinct().ToList();
        var lista = nomes.Count == 1 ? nomes[0] : string.Join(", ", nomes.Take(nomes.Count - 1)) + " e " + nomes[^1];
        return ocupados.Count == 1
            ? $"O {lista} ainda está rodando e será encerrado."
            : $"Ainda há comandos rodando ({lista}), e eles serão encerrados.";
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_podeFechar || e.Cancel) return;
        var ocupados = _abas.SelectMany(a => a.Ocupados()).ToList();
        if (ocupados.Count == 0 || !Gerenciador.Config.ConfirmarAoFechar) return;
        e.Cancel = true;
        _ = ConfirmarEFechar(ocupados);
    }

    /// <summary>Fecha sem confirmar nada (os testes, ao terminar).</summary>
    internal void FecharSemPerguntar()
    {
        _podeFechar = true;
        Close();
    }

    private async Task ConfirmarEFechar(List<(Painel Painel, string Comando)> ocupados)
    {
        var abas = _abas.Count;
        var titulo = abas > 1 ? $"Fechar a janela e as {abas} abas?" : "Fechar a janela?";
        if (!await Dialogos.Confirmar(this, titulo, Descrever(ocupados), "Fechar")) return;
        _podeFechar = true;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        foreach (var aba in _abas.ToList())
            foreach (var p in aba.Arvore.Paineis.ToList())
                p.Fechar();
        _abas.Clear();
    }

    // ------------------------------------------------------------------ painéis

    /// <summary>Divide o painel ativo. Sem lado, o do lado maior; sem perfil, o do próprio painel.</summary>
    public void Dividir(bool? ladoALado, Perfil? perfil = null)
    {
        if (_ativa is not { } aba) return;
        var alvo = aba.Ativo;
        var lado = ladoALado ?? aba.Arvore.LadoMaior(alvo);
        var pasta = Gerenciador.Config.HerdarPasta ? alvo.Pasta : null;
        var novo = new Painel(perfil ?? alvo.Perfil, pasta);
        aba.Dividir(novo, lado);
        DevolverFoco();
    }

    private void Focar(Direcao d)
    {
        if (_ativa is not { } aba) return;
        if (aba.Arvore.Vizinho(aba.Ativo, d) is { } v)
        {
            aba.Ativo = v;
            v.Terminal.Focus();
        }
    }

    private void FocarOutro(int passo)
    {
        if (_ativa is not { } aba) return;
        var lista = aba.Arvore.Paineis.ToList();
        if (lista.Count < 2) return;
        var i = (lista.IndexOf(aba.Ativo) + passo + lista.Count) % lista.Count;
        aba.Ativo = lista[i];
        lista[i].Terminal.Focus();
    }

    private void PainelParaNovaAba()
    {
        if (_ativa is not { } aba || aba.Soltar(aba.Ativo) is not { } p) return;
        var nova = new Aba(p);
        Adicionar(nova, _abas.IndexOf(aba) + 1);
    }

    public void AplicarConfig()
    {
        foreach (var aba in _abas)
            foreach (var p in aba.Arvore.Paineis)
                p.AplicarConfig(Gerenciador.Config);
        MostrarAviso();
    }

    private void MostrarAviso()
    {
        var erro = Gerenciador.ErroDaConfig;
        _aviso.IsVisible = erro is not null;
        if (erro is null) return;
        var t = new TextBlock
        {
            Text = $"A configuração tem um erro e não foi aplicada — {erro}",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        };
        t.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Texto"));
        _aviso.Child = t;
    }
}
