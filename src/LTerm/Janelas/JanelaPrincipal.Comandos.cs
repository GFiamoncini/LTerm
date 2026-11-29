using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using LTerm.Config;
using LTerm.Emulador;

namespace LTerm.Janelas;

public sealed partial class JanelaPrincipal
{
    // os comandos que, com o foco numa caixa de texto (a busca, a paleta), são dela e não do terminal
    private static bool DeEdicao(string c) =>
        c is "copiar" or "colar" or "selecionarTudo" or "aumentarFonte" or "diminuirFonte" or "restaurarFonte"
        || c.StartsWith("rolar", StringComparison.Ordinal) || c.StartsWith("focar", StringComparison.Ordinal)
        || c.StartsWith("redimensionar", StringComparison.Ordinal);

    /// <summary>
    /// Os atalhos passam aqui antes de o terminal ver a tecla. Os de painel (Alt+setas) só valem com mais
    /// de um painel na aba; com um só, a tecla vai para o programa (o Alt+← do shell continua andando
    /// por palavras).
    /// </summary>
    private void AoTeclar(object? s, KeyEventArgs e)
    {
        if (CamadaModal.Children.Count > 0) return;
        if (_paleta.Aberta)
        {
            if (Gerenciador.Atalhos.Any(a => a.Comando == "paleta" && a.Tecla.Bate(e.Key, e.PhysicalKey, e.KeyModifiers)))
            {
                _paleta.Fechar();
                e.Handled = true;
            }
            return;
        }
        var emCaixa = FocusManager?.GetFocusedElement() is TextBox;
        foreach (var (tecla, comando) in Gerenciador.Atalhos)
        {
            if (!tecla.Bate(e.Key, e.PhysicalKey, e.KeyModifiers)) continue;
            if (emCaixa && DeEdicao(comando)) continue;
            if (!Aplicavel(comando)) continue;
            e.Handled = true;
            Executar(comando);
            return;
        }
    }

    private bool Aplicavel(string comando)
    {
        var varios = _ativa?.Arvore.Quantos > 1;
        return comando switch
        {
            _ when comando.StartsWith("focar", StringComparison.Ordinal) => varios,
            _ when comando.StartsWith("redimensionar", StringComparison.Ordinal) => varios,
            _ => true,
        };
    }

    /// <summary>Faz o comando (os da tabela de atalhos, da paleta e dos menus).</summary>
    public void Executar(string comando)
    {
        var painel = PainelAtivo;
        var aba = _ativa;
        switch (comando)
        {
            case "novaAba": NovaAba(); break;
            case "novaJanela":
                Gerenciador.NovaJanela(new Pedido { Pasta = Gerenciador.Config.HerdarPasta ? painel?.Pasta : null });
                break;
            case "duplicarAba":
                if (painel is not null) NovaAba(painel.Perfil, painel.Pasta);
                break;
            case "fecharPainel": _ = FecharPainel(); break;
            case "fecharAba":
                if (aba is not null) _ = FecharAba(aba);
                break;
            case "fecharOutrasAbas": _ = FecharVarias(_abas.Where(a => a != aba).ToList()); break;
            case "fecharAbasADireita":
                if (aba is not null) _ = FecharVarias(_abas.Skip(_abas.IndexOf(aba) + 1).ToList());
                break;
            case "fecharJanela": Close(); break;
            case "proximaAba": Trocar(1); break;
            case "abaAnterior": Trocar(-1); break;
            case "irParaUltimaAba":
                if (_abas.Count > 0) Selecionar(_abas[^1]);
                break;
            case "moverAbaParaEsquerda":
                if (aba is not null) MoverAba(aba, _abas.IndexOf(aba) - 1);
                break;
            case "moverAbaParaDireita":
                if (aba is not null) MoverAba(aba, _abas.IndexOf(aba) + 1);
                break;
            case "renomearAba":
                if (aba is not null) _ = Renomear(aba);
                break;
            case "corDaAba":
                if (aba is not null) _ = EscolherCor(aba);
                break;
            case "abaParaNovaJanela":
                if (aba is not null && _abas.Count > 1)
                {
                    Retirar(aba);
                    Gerenciador.NovaJanela(aba: aba);
                }
                break;
            case "dividirParaDireita": Dividir(true); break;
            case "dividirParaBaixo": Dividir(false); break;
            case "dividir": Dividir(null); break;
            case "focarEsquerda": Focar(Direcao.Esquerda); break;
            case "focarDireita": Focar(Direcao.Direita); break;
            case "focarAcima": Focar(Direcao.Acima); break;
            case "focarAbaixo": Focar(Direcao.Abaixo); break;
            case "focarProximoPainel": FocarOutro(1); break;
            case "focarPainelAnterior": FocarOutro(-1); break;
            case "redimensionarEsquerda": Redimensionar(Direcao.Esquerda); break;
            case "redimensionarDireita": Redimensionar(Direcao.Direita); break;
            case "redimensionarAcima": Redimensionar(Direcao.Acima); break;
            case "redimensionarAbaixo": Redimensionar(Direcao.Abaixo); break;
            case "ampliarPainel":
                if (aba is not null) aba.Arvore.Ampliar(aba.Arvore.Ampliado is null ? aba.Ativo : null);
                DevolverFoco();
                break;
            case "trocarDivisao":
                if (aba is not null) aba.Arvore.TrocarDivisao(aba.Ativo);
                break;
            case "painelParaNovaAba": PainelParaNovaAba(); break;
            case "enviarParaTodos":
                aba?.AlternarTodosOsPaineis();
                break;
            case "reiniciarPainel": painel?.Reiniciar(); break;
            case "copiar":
                if (painel is not null) _ = painel.Terminal.Copiar();
                break;
            case "colar":
                if (painel is not null) _ = painel.Terminal.Colar();
                break;
            case "selecionarTudo":
                painel?.Terminal.Selecao.SelecionarTudo(painel.Sessao.Motor.Buffer);
                break;
            case "buscar": painel?.AbrirBusca(); break;
            case "limparHistorico":
                if (painel is not null)
                {
                    painel.Sessao.Motor.Clear();
                    painel.Sessao.Alimentar([]);
                }
                break;
            case "aumentarFonte": painel?.Zoom(1); break;
            case "diminuirFonte": painel?.Zoom(-1); break;
            case "restaurarFonte": painel?.Zoom(0); break;
            case "rolarAcima": painel?.Terminal.Rolar(-1); break;
            case "rolarAbaixo": painel?.Terminal.Rolar(1); break;
            case "rolarPaginaAcima": painel?.Terminal.Rolar(-Math.Max(painel.Terminal.Linhas - 1, 1)); break;
            case "rolarPaginaAbaixo": painel?.Terminal.Rolar(Math.Max(painel.Terminal.Linhas - 1, 1)); break;
            case "rolarInicio": painel?.Terminal.RolarPara(0); break;
            case "rolarFim": painel?.Terminal.RolarParaOFim(); break;
            case "telaCheia":
                WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;
                break;
            case "paleta": _paleta.Abrir(Paleta.Itens(this)); break;
            case "configuracoes": JanelaDeConfiguracoes.Abrir(this); break;
            case "abrirArquivoDeConfiguracoes": AbrirArquivoDeConfiguracoes(); break;
            case "procurarAtualizacao": _ = ProcurarAtualizacao(); break;
            default:
                if (comando.StartsWith("irParaAba:", StringComparison.Ordinal) && int.TryParse(comando[10..], out var n)
                    && n >= 1 && n <= _abas.Count)
                    Selecionar(_abas[n - 1]);
                else if (comando.StartsWith("novaAbaPerfil:", StringComparison.Ordinal))
                {
                    var nome = comando[14..];
                    var visiveis = Gerenciador.Perfis.Where(p => !p.Oculto).ToList();
                    var perfil = int.TryParse(nome, out var k) ? (k >= 1 && k <= visiveis.Count ? visiveis[k - 1] : null)
                        : Config.Perfis.Achar(Gerenciador.Perfis, nome);
                    if (perfil is not null) NovaAba(perfil);
                }
                break;
        }
    }

    private void Trocar(int passo)
    {
        if (_ativa is null || _abas.Count < 2) return;
        Selecionar(_abas[(_abas.IndexOf(_ativa) + passo + _abas.Count) % _abas.Count]);
    }

    private void Redimensionar(Direcao d)
    {
        if (_ativa is { } aba) aba.Arvore.Redimensionar(aba.Ativo, d);
    }

    private async Task FecharVarias(List<Aba> abas)
    {
        foreach (var a in abas)
        {
            if (!_abas.Contains(a)) continue;
            await FecharAba(a);
            if (_abas.Contains(a)) return; // cancelou: para por aqui
        }
    }

    public async Task Renomear(Aba aba)
    {
        var nome = await Dialogos.PedirTexto(this, "Renomear aba", aba.NomeDado ?? aba.Titulo, "Vazio volta ao título do programa");
        if (nome is null) return;
        aba.NomeDado = string.IsNullOrWhiteSpace(nome) ? null : nome.Trim();
        AoMudarAba(aba);
    }

    private async Task EscolherCor(Aba aba)
    {
        var (escolheu, cor) = await Dialogos.EscolherCor(this, aba.Cor);
        if (!escolheu) return;
        aba.Cor = cor;
        Faixa.Atualizar(aba);
    }

    private async Task ProcurarAtualizacao()
    {
        var resposta = await Atualizacao.Verificar(pedida: true);
        if (Atualizacao.Disponivel is not null) await Atualizacao.Agir(this);
        else await Dialogos.Confirmar(this, "Atualização", resposta, "OK", perigo: false);
    }

    private static void AbrirArquivoDeConfiguracoes()
    {
        try
        {
            if (!File.Exists(Configuracao.Arquivo)) Gerenciador.Config.Salvar();
            Process.Start(new ProcessStartInfo("xdg-open", [Configuracao.Arquivo]) { UseShellExecute = false })?.Dispose();
        }
        catch (Exception)
        {
            // sem editor associado, não há o que abrir
        }
    }

    // ------------------------------------------------------------------ menus

    private MenuItem Item(string nome, string comando, string? teclasDoComando = null)
    {
        var teclas = Config.Atalhos.TeclasDe(Gerenciador.Atalhos, teclasDoComando ?? comando);
        var item = new MenuItem { Header = Cabecalho(nome, teclas) };
        item.Click += (_, _) => Executar(comando);
        return item;
    }

    private static Control Cabecalho(string nome, string? teclas)
    {
        var d = new DockPanel { MinWidth = 220 };
        if (!string.IsNullOrEmpty(teclas))
        {
            var t = new TextBlock { Text = teclas, FontSize = 11, Margin = new Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            t.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("TextoApagado"));
            DockPanel.SetDock(t, Dock.Right);
            d.Children.Add(t);
        }
        d.Children.Add(new TextBlock { Text = nome, VerticalAlignment = VerticalAlignment.Center });
        return d;
    }

    /// <summary>O ⌄ ao lado do +: os perfis (cada um numa aba nova), dividir com um deles, e o resto.</summary>
    private void MenuNovo(Control alvo)
    {
        var menu = new ContextMenu();
        var i = 0;
        foreach (var p in Gerenciador.Perfis.Where(p => !p.Oculto))
        {
            i++;
            var perfil = p;
            var item = new MenuItem { Header = Cabecalho($"{p.Icone}  {p.Nome}".Trim(), Config.Atalhos.TeclasDe(Gerenciador.Atalhos, $"novaAbaPerfil:{i}")) };
            item.Click += (_, _) => NovaAba(perfil);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Nova janela", "novaJanela"));
        menu.Items.Add(Item("Dividir para a direita", "dividirParaDireita"));
        menu.Items.Add(Item("Dividir para baixo", "dividirParaBaixo"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Paleta de comandos", "paleta"));
        menu.Items.Add(Item("Configurações", "configuracoes"));
        menu.Open(alvo);
    }

    public void MenuDaAba(Aba aba, Control alvo)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item("Renomear…", "renomearAba"));
        menu.Items.Add(Item("Cor…", "corDaAba"));
        menu.Items.Add(Item("Duplicar", "duplicarAba"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Dividir para a direita", "dividirParaDireita"));
        menu.Items.Add(Item("Dividir para baixo", "dividirParaBaixo"));
        var difundir = Item(aba.TodosOsPaineis ? "Parar de digitar em todos os painéis" : "Digitar em todos os painéis", "enviarParaTodos");
        difundir.IsEnabled = aba.Arvore.Quantos > 1 || aba.TodosOsPaineis;
        menu.Items.Add(difundir);
        menu.Items.Add(new Separator());
        var mover = Item("Mover para uma nova janela", "abaParaNovaJanela");
        mover.IsEnabled = _abas.Count > 1;
        menu.Items.Add(mover);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Fechar as outras abas", "fecharOutrasAbas"));
        menu.Items.Add(Item("Fechar as abas à direita", "fecharAbasADireita"));
        menu.Items.Add(Item("Fechar", "fecharAba"));
        menu.Open(alvo);
    }

    public void MenuDoPainel(Painel painel, Point onde)
    {
        if (painel.Aba is { } aba) aba.Ativo = painel;
        var menu = new ContextMenu { Placement = PlacementMode.Pointer };
        var copiar = Item("Copiar", "copiar");
        copiar.IsEnabled = painel.Terminal.Selecao.Ativa;
        menu.Items.Add(copiar);
        menu.Items.Add(Item("Colar", "colar"));
        menu.Items.Add(Item("Selecionar tudo", "selecionarTudo"));
        menu.Items.Add(Item("Buscar…", "buscar"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Dividir para a direita", "dividirParaDireita"));
        menu.Items.Add(Item("Dividir para baixo", "dividirParaBaixo"));
        if (painel.Aba?.Arvore.Quantos > 1)
        {
            menu.Items.Add(Item(painel.Aba.Arvore.Ampliado is null ? "Ampliar painel" : "Voltar ao tamanho", "ampliarPainel"));
            menu.Items.Add(Item("Trocar a divisão", "trocarDivisao"));
            menu.Items.Add(Item("Mover para uma nova aba", "painelParaNovaAba"));
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Limpar o histórico", "limparHistorico"));
        menu.Items.Add(Item("Reiniciar o terminal", "reiniciarPainel"));
        menu.Items.Add(Item("Fechar painel", "fecharPainel"));
        menu.Open(painel.Terminal);
    }
}
