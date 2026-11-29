using Avalonia.Input;
using LTerm.Config;
using LTerm.Janelas;
using Xunit;

namespace LTerm.Testes;

public class ConfigTests
{
    [Theory]
    [InlineData("ctrl+shift+t", KeyModifiers.Control | KeyModifiers.Shift, "t")]
    [InlineData("Alt+Shift+Plus", KeyModifiers.Alt | KeyModifiers.Shift, "plus")]
    [InlineData("ctrl++", KeyModifiers.Control, "plus")]
    [InlineData("ctrl+,", KeyModifiers.Control, "comma")]
    [InlineData("f11", KeyModifiers.None, "f11")]
    [InlineData("ctrl+alt+1", KeyModifiers.Control | KeyModifiers.Alt, "1")]
    public void LeCombinacoes(string texto, KeyModifiers mods, string tecla)
    {
        Assert.True(Combinacao.TryParse(texto, out var c));
        Assert.Equal(mods, c.Modificadores);
        Assert.Equal(tecla, c.Tecla);
    }

    [Theory]
    [InlineData("ctrl+shift")]
    [InlineData("ctrl+a+b")]
    [InlineData("hyper+x")]
    [InlineData("")]
    public void RecusaCombinacoesInvalidas(string texto) => Assert.False(Combinacao.TryParse(texto, out _));

    [Fact]
    public void ACombinacaoBatePelaTeclaEPelaPosicao()
    {
        Combinacao.TryParse("alt+shift+plus", out var mais);
        Assert.True(mais.Bate(Key.OemPlus, PhysicalKey.Equal, KeyModifiers.Alt | KeyModifiers.Shift));
        Assert.False(mais.Bate(Key.OemPlus, PhysicalKey.Equal, KeyModifiers.Alt));

        // com Shift o X11 pode mandar o símbolo de cima: vale a posição da tecla
        Combinacao.TryParse("ctrl+shift+1", out var um);
        Assert.True(um.Bate(Key.None, PhysicalKey.Digit1, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.True(um.Bate(Key.D1, PhysicalKey.None, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.False(um.Bate(Key.D2, PhysicalKey.Digit2, KeyModifiers.Control | KeyModifiers.Shift));
    }

    [Fact]
    public void OsAtalhosDoUsuarioTrocamEDesligamOsPadrao()
    {
        var atalhos = Atalhos.Montar(new Dictionary<string, string?>
        {
            ["ctrl+shift+t"] = null,               // devolve a tecla ao programa
            ["CTRL+SHIFT+Y"] = "novaAba",          // caixa não importa
            ["alt+shift+plus"] = "dividirParaBaixo",
        });
        Assert.DoesNotContain(atalhos, a => a.Tecla.Texto == "ctrl+shift+t");
        Assert.Contains(atalhos, a => a.Tecla.Texto == "ctrl+shift+y" && a.Comando == "novaAba");
        Assert.Contains(atalhos, a => a.Tecla.Texto == "alt+shift+plus" && a.Comando == "dividirParaBaixo");
        Assert.Contains(atalhos, a => a.Tecla.Texto == "ctrl+shift+w" && a.Comando == "fecharPainel");
    }

    [Fact]
    public void OMenuMostraAPrimeiraTeclaDaTabela()
    {
        var atalhos = Atalhos.Montar(null);
        Assert.Equal("Ctrl+Shift+C", Atalhos.TeclasDe(atalhos, "copiar"));
        Assert.Equal("Ctrl+Shift+V", Atalhos.TeclasDe(atalhos, "colar"));
        Assert.Equal("Ctrl+Tab", Atalhos.TeclasDe(atalhos, "proximaAba"));
    }

    [Fact]
    public void TodoAtalhoPadraoApontaParaUmComandoQueExiste()
    {
        foreach (var (tecla, comando) in Atalhos.Padrao)
        {
            Assert.True(Combinacao.TryParse(tecla, out _), tecla);
            Assert.NotNull(Atalhos.Achar(comando));
        }
    }

    [Theory]
    [InlineData("zsh", new[] { "zsh" })]
    [InlineData("tmux new -A -s main", new[] { "tmux", "new", "-A", "-s", "main" })]
    [InlineData("ssh 'meu servidor' -p 22", new[] { "ssh", "meu servidor", "-p", "22" })]
    [InlineData("bash -c \"echo \\\"oi\\\"\"", new[] { "bash", "-c", "echo \"oi\"" })]
    [InlineData("a\\ b c", new[] { "a b", "c" })]
    [InlineData("  ", new string[0])]
    public void SeparaALinhaDeComandoComoOShell(string linha, string[] esperado) =>
        Assert.Equal(esperado, LinhaDeComando.Separar(linha));

    [Fact]
    public void JuntarESepararSaoInversos()
    {
        string[] args = ["ssh", "meu servidor", "it's", "-p", "22", ""];
        Assert.Equal(args, LinhaDeComando.Separar(LinhaDeComando.Juntar(args)));
    }

    [Fact]
    public void OsShellsDoSistemaViramUmPerfilCadaComOdeLoginNaFrente()
    {
        var shells = new[] { "/bin/sh", "/bin/bash", "/usr/bin/bash", "/usr/bin/tmux", "/bin/tmux", "/usr/bin/zsh", "/bin/zsh", "/sbin/nologin" }
            .Where(File.Exists).ToList();
        var perfis = Perfis.Detectar(shells, "/usr/bin/zsh");
        var nomes = perfis.Select(p => p.Nome).ToList();
        Assert.Equal(nomes.Distinct().Count(), nomes.Count);
        Assert.DoesNotContain("sh", nomes);
        Assert.DoesNotContain("nologin", nomes);
        if (File.Exists("/usr/bin/zsh")) Assert.Equal("zsh", nomes[0]);
    }

    [Fact]
    public void OPerfilDoUsuarioPassaNaFrenteDoDetectadoComOMesmoNome()
    {
        var meu = new Perfil { Nome = "BASH", Comando = "bash -l", Icone = "B" };
        var lista = Perfis.Montar([meu], ["/bin/bash"], "/bin/bash");
        var bash = Assert.Single(lista, p => p.Nome.Equals("bash", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("bash -l", bash.Comando);
    }

    [Fact]
    public void LeOArquivoComComentariosEVirgulaSobrando()
    {
        var arquivo = Path.Combine(Isolamento.Pasta, "com-comentarios.json");
        File.WriteAllText(arquivo, """
            {
              // o tamanho que eu gosto
              "tamanhoDaFonte": 16,
              "esquema": "Catppuccin Mocha",
              "opacidade": 7, /* fora da faixa: volta para 1 */
              "atalhos": { "ctrl+shift+t": null, },
            }
            """);
        var (c, erro) = Configuracao.Carregar(arquivo);
        Assert.Null(erro);
        Assert.Equal(16, c.TamanhoDaFonte);
        Assert.Equal("Catppuccin Mocha", c.AcharEsquema(null).Nome);
        Assert.Equal(1, c.Opacidade);
        Assert.True(c.Atalhos.ContainsKey("ctrl+shift+t"));
    }

    [Fact]
    public void ArquivoComErroNaoQuebraEDizOnde()
    {
        var arquivo = Path.Combine(Isolamento.Pasta, "quebrado.json");
        File.WriteAllText(arquivo, "{ \"tamanhoDaFonte\": ");
        var (c, erro) = Configuracao.Carregar(arquivo);
        Assert.NotNull(erro);
        Assert.Contains("quebrado.json", erro);
        Assert.Equal(14, c.TamanhoDaFonte);
    }

    [Fact]
    public void SalvarECarregarDevolveOMesmo()
    {
        var arquivo = Path.Combine(Isolamento.Pasta, "ida-e-volta.json");
        var c = new Configuracao { Fonte = "JetBrains Mono", Cursor = "bloco", Perfis = [new Perfil { Nome = "tmux", Comando = "tmux new -A" }] };
        c.Salvar(arquivo);
        var (lido, erro) = Configuracao.Carregar(arquivo);
        Assert.Null(erro);
        Assert.Equal("JetBrains Mono", lido.Fonte);
        Assert.Equal("bloco", lido.Cursor);
        Assert.Equal("tmux new -A", Assert.Single(lido.Perfis).Comando);
        Assert.False(File.Exists(arquivo + ".tmp"));
    }

    [Fact]
    public void EsquemaDesconhecidoCaiNoPadraoEODoUsuarioPassaNaFrente()
    {
        var c = new Configuracao { Esquemas = [new Esquema { Nome = "Dracula", Fundo = "#123456" }] };
        Assert.Equal(Esquemas.NomePadrao, c.AcharEsquema("não existe").Nome);
        Assert.Equal("#123456", c.AcharEsquema("dracula").Fundo);
        Assert.Single(c.TodosOsEsquemas(), e => e.Nome == "Dracula");
    }

    [Fact]
    public void TodoEsquemaEmbutidoTemAs16CoresValidas()
    {
        foreach (var e in Esquemas.Embutidos)
        {
            Assert.Equal(16, e.Cores.Length);
            foreach (var cor in e.Cores.Append(e.Fundo).Append(e.Texto).Append(e.Cursor).Append(e.Selecao))
                Assert.True(Avalonia.Media.Color.TryParse(cor, out _), $"{e.Nome}: {cor}");
        }
    }

    [Theory]
    [InlineData("dpd", "Dividir para a direita", true)]
    [InlineData("nova aba", "Nova aba", true)]
    [InlineData("configuracoes", "Configurações", true)]
    [InlineData("xyz", "Nova aba", false)]
    public void APaletaAchaPelasLetrasNaOrdemSemAcento(string busca, string texto, bool acha) =>
        Assert.Equal(acha, Paleta.Nota(Paleta.Normalizar(busca), Paleta.Normalizar(texto)) > 0);

    [Fact]
    public void APaletaPoeNaFrenteOQueComecaIgual()
    {
        var q = Paleta.Normalizar("nova");
        Assert.True(Paleta.Nota(q, Paleta.Normalizar("Nova aba")) > Paleta.Nota(q, Paleta.Normalizar("Mover aba para uma nova janela")));
    }

    [Theory]
    [InlineData(new[] { "-d", "/tmp" }, "/tmp", false)]
    [InlineData(new[] { "--working-directory=/tmp", "--aba" }, "/tmp", true)]
    [InlineData(new[] { "--tab" }, null, true)]
    public void LeALinhaDeComando(string[] args, string? pasta, bool aba)
    {
        var casa = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var (p, _, sair) = Program.Ler(args, casa);
        Assert.Null(sair);
        Assert.Equal(pasta, p.Pasta);
        Assert.Equal(aba, p.NovaAba);
    }

    [Fact]
    public void OComandoDepoisDoTracoVaiInteiro()
    {
        var (p, _, _) = Program.Ler(["-p", "bash", "-e", "htop", "-d", "10"], "/");
        Assert.Equal("bash", p.Perfil);
        Assert.Equal(["htop", "-d", "10"], p.Comando);
    }

    [Fact]
    public void ChamadoDeOutraPastaAbreNelaEDaPessoalNao()
    {
        var casa = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.Equal("/tmp", Program.Ler([], "/tmp").Pedido.Pasta);
        Assert.Null(Program.Ler([], casa).Pedido.Pasta);
        Assert.Equal("/tmp/x", Program.Ler(["-d", "x"], "/tmp").Pedido.Pasta);
    }

    [Fact]
    public void OLayoutDosBotoesSeparaOsLadosEIgnoraOQueNaoEBotao()
    {
        var (e, d) = BotoesDoGnome.Separar("'appmenu:minimize,maximize,close'");
        Assert.Empty(e);
        Assert.Equal(["minimize", "maximize", "close"], d);
        (e, d) = BotoesDoGnome.Separar("close,minimize:icon");
        Assert.Equal(["close", "minimize"], e);
        Assert.Empty(d);
    }
}
