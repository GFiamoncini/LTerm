using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using LTerm.Janelas;
using LTerm.Servicos;
using Xunit;

namespace LTerm.Testes;

public class AtualizadorTests
{
    [Theory]
    [InlineData("1.0.0.3+abc123", "1.0.0.3")]
    [InlineData("1.0.0.3-dev.5+abc123", "1.0.0.3-dev.5")]
    [InlineData("1.0.0+abc123", "")]       // build local: o padrão do .NET, três números
    [InlineData("", "")]
    [InlineData(null, "")]
    public void SoAVersaoCarimbadaContaComoPublicada(string? informacional, string esperado) =>
        Assert.Equal(esperado, Atualizador.VersaoPublicada(informacional));

    [Theory]
    [InlineData("1.0.0.1", "1.0.0.2", true)]
    [InlineData("1.0.0.2", "1.0.0.2", false)]
    [InlineData("1.0.0.3", "1.0.0.2", false)]
    [InlineData("1.0.0.1-dev.5", "1.0.0.1", false)]   // compilado depois da 1.0.0.1
    [InlineData("1.0.0.1-dev.5", "1.0.0.2", true)]
    [InlineData("0.0.0.0-dev.3", "1.0.0.1", true)]    // antes da primeira tag
    [InlineData("1.0.0.1", "v1.0.0.2", true)]
    [InlineData("", "1.0.0.2", false)]                 // build local nunca
    [InlineData("1.0.0.1", "lixo", false)]
    public void ComparaSoOsNumeros(string atual, string tag, bool novidade) =>
        Assert.Equal(novidade, Atualizador.TemNovidade(atual, tag));

    [Fact]
    public void LeARespostaDaApiEAchaOExecutavelDesteSistema()
    {
        var json = """
            {
              "tag_name": "1.0.0.2", "html_url": "https://github.com/GFiamoncini/LTerm/releases/tag/1.0.0.2",
              "body": "- coisa nova",
              "assets": [
                { "name": "LTerm-1.0.0.2-linux-arm64", "size": 10, "browser_download_url": "https://x/arm" },
                { "name": "LTerm-1.0.0.2-linux-x64", "size": 97609685, "browser_download_url": "https://x/x64" }
              ]
            }
            """;
        var r = Atualizador.LerRelease(json)!;
        Assert.Equal("1.0.0.2", r.Tag);
        Assert.Equal("- coisa nova", r.Notas);
        Assert.Equal(2, r.Arquivos.Count);
        if (System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64)
            Assert.Equal("https://x/x64", r.Executavel?.Url);
        Assert.Null(Atualizador.LerRelease("""{ "message": "Not Found" }"""));
    }

    [Fact]
    public void TrocaOExecutavelGuardandoOAntigoComPermissaoDeExecucao()
    {
        var pasta = Directory.CreateTempSubdirectory("lterm-troca-").FullName;
        try
        {
            var exe = Path.Combine(pasta, "LTerm");
            File.WriteAllText(exe, "antigo");
            File.SetUnixFileMode(exe, (UnixFileMode)0b111_101_101);
            var novo = Path.Combine(pasta, ".LTerm-1.0.0.2-linux-x64.baixando");
            File.WriteAllText(novo, "novo");
            File.SetUnixFileMode(novo, (UnixFileMode)0b110_100_100); // como vem do download: sem execução

            Atualizador.Trocar(exe, novo);
            Assert.Equal("novo", File.ReadAllText(exe));
            Assert.Equal("antigo", File.ReadAllText(exe + ".old"));
            Assert.True(File.GetUnixFileMode(exe).HasFlag(UnixFileMode.UserExecute));
            Assert.False(File.Exists(novo));

            // a próxima abertura apaga o antigo
            Atualizador.LimparAntigo(exe);
            Assert.False(File.Exists(exe + ".old"));

            // sem o arquivo novo, nada muda no lugar
            Assert.ThrowsAny<Exception>(() => Atualizador.Trocar(exe, Path.Combine(pasta, "nao-existe")));
            Assert.Equal("novo", File.ReadAllText(exe));
        }
        finally
        {
            Directory.Delete(pasta, true);
        }
    }

    [Fact]
    public void SoTrocaSozinhoOArquivoUnicoNumaPastaGravavel()
    {
        var pasta = Directory.CreateTempSubdirectory("lterm-pode-").FullName;
        try
        {
            var exe = Path.Combine(pasta, "LTerm");
            Assert.True(Atualizador.PodeTrocarSozinho(exe, ""));
            Assert.False(Atualizador.PodeTrocarSozinho(exe, "/algum/lugar/LTerm.dll")); // build de pasta
            Assert.False(Atualizador.PodeTrocarSozinho(null, ""));
            Assert.False(Atualizador.PodeTrocarSozinho("/proc/1/LTerm", ""));          // sem gravação
        }
        finally
        {
            Directory.Delete(pasta, true);
        }
    }
}

/// <summary>O fluxo na janela, com a rede e a reabertura de mentira.</summary>
public class AtualizacaoNaTelaTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("lterm-atualiza-").FullName;
    private readonly List<(string Exe, string? Pasta)> _reaberturas = [];
    private int _consultas;

    public AtualizacaoNaTelaTests()
    {
        Isolamento.Config();
        File.Delete(LTerm.Config.Estado.Arquivo);
        Atualizacao.Esquecer();
        Atualizador.VersaoForcada = "1.0.0.1";
        Atualizador.Executavel = Path.Combine(_pasta, "LTerm");
        File.WriteAllText(Atualizador.Executavel, "versão 1.0.0.1");
        File.SetUnixFileMode(Atualizador.Executavel, (UnixFileMode)0b111_101_101);
        var release = new Release("1.0.0.2", "https://github.com/GFiamoncini/LTerm/releases/tag/1.0.0.2", "",
            [new ArquivoDaRelease("LTerm-1.0.0.2" + Atualizador.SufixoDoExecutavel, 14, "https://x/LTerm")]);
        Atualizacao.Consultar = () => { _consultas++; return Task.FromResult<Release?>(release); };
        Atualizacao.Baixar = (a, pasta, p) =>
        {
            var destino = Path.Combine(pasta, ".baixando");
            File.WriteAllText(destino, "versão 1.0.0.2");
            p.Report(1);
            return Task.FromResult(destino);
        };
        Atualizacao.PodeTrocar = () => true;
        Atualizacao.Reabrir = (exe, pasta) => _reaberturas.Add((exe, pasta));
    }

    public void Dispose()
    {
        foreach (var j in Gerenciador.Janelas.ToList()) j.FecharSemPerguntar();
        Esperar.Um(20);
        Atualizador.VersaoForcada = null;
        Atualizador.Executavel = Environment.ProcessPath;
        Atualizacao.Consultar = () => Atualizador.UltimaReleaseAsync();
        Atualizacao.Baixar = (a, pasta, p) => Atualizador.BaixarAsync(a, pasta, p);
        Atualizacao.PodeTrocar = Atualizador.PodeTrocarSozinho;
        Atualizacao.Reabrir = Atualizador.Abrir;
        Atualizacao.Esquecer();
        Directory.Delete(_pasta, true);
        Instancia.Parar();
    }

    private static void Enter(JanelaPrincipal j)
    {
        j.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        if (j.PlatformImpl is not null) j.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Esperar.Um(30);
    }

    [AvaloniaFact]
    public void AVersaoNovaApareceInstalaSemFecharNadaEReiniciaSoAPedido()
    {
        var j = Gerenciador.NovaJanela(new Pedido { Pasta = "/tmp" });
        Assert.True(Esperar.Ate(() => JanelaTests.Texto(j.PainelAtivo!).Contains('$')));
        Assert.False(j.Pilula.IsVisible);

        _ = Atualizacao.Verificar(pedida: false);
        Assert.True(Esperar.Ate(() => j.Pilula.IsVisible));
        Assert.Equal("Atualização 1.0.0.2", j.Pilula.Content);
        JanelaTests.Foto(j, "13-atualizacao");

        // instalar: pergunta, baixa, troca o arquivo; os terminais continuam
        var pid = j.PainelAtivo!.Sessao.Pid;
        _ = Atualizacao.Agir(j);
        Esperar.Um(30);
        Assert.Single(j.CamadaModal.Children);
        Enter(j);
        Assert.True(Esperar.Ate(() => Atualizacao.Instalada == "1.0.0.2"));
        Assert.Equal("versão 1.0.0.2", File.ReadAllText(Atualizador.Executavel!));
        Assert.Equal("versão 1.0.0.1", File.ReadAllText(Atualizador.Executavel + ".old"));
        Assert.Equal("Reiniciar para a 1.0.0.2", j.Pilula.Content);
        Assert.Equal(pid, j.PainelAtivo!.Sessao.Pid);
        Assert.Empty(_reaberturas);
        Assert.Contains(j, Gerenciador.Janelas);

        // reiniciar: pergunta, abre o novo (na pasta do painel) e fecha este
        _ = Atualizacao.Agir(j);
        Esperar.Um(30);
        Assert.Single(j.CamadaModal.Children);
        Enter(j);
        Assert.True(Esperar.Ate(() => _reaberturas.Count == 1));
        Assert.Equal(Atualizador.Executavel, _reaberturas[0].Exe);
        Assert.Equal("/tmp", _reaberturas[0].Pasta);
        Assert.True(Esperar.Ate(() => Gerenciador.Janelas.Count == 0));
    }

    [AvaloniaFact]
    public void ConsultaUmaVezPorDiaENaoAvisaDesligado()
    {
        Assert.Contains("1.0.0.2", Atualizacao.Verificar(pedida: false).Result);
        Assert.Equal(1, _consultas);
        _ = Atualizacao.Verificar(pedida: false).Result;
        Assert.Equal(1, _consultas); // já sabe da novidade: não pergunta de novo
        _ = Atualizacao.Verificar(pedida: true).Result;
        Assert.Equal(2, _consultas); // pedida, pergunta sempre

        // sem novidade, a consulta de há pouco vale pelo dia todo (a tag fica no estado)
        Atualizacao.Consultar = () => { _consultas++; return Task.FromResult<Release?>(new Release("1.0.0.1", "", "", [])); };
        Assert.Contains("mais nova", Atualizacao.Verificar(pedida: true).Result);
        Assert.Equal(3, _consultas);
        Atualizacao.Esquecer();
        _ = Atualizacao.Verificar(pedida: false).Result;
        Assert.Equal(3, _consultas);
        Assert.Null(Atualizacao.Disponivel);

        // desligado, só pedindo
        Gerenciador.Alterar(c => c.AvisarAtualizacao = false);
        File.Delete(LTerm.Config.Estado.Arquivo);
        Assert.Equal("", Atualizacao.Verificar(pedida: false).Result);
        Assert.Equal(3, _consultas);
    }

    [AvaloniaFact]
    public void BuildLocalNaoProcura()
    {
        Atualizador.VersaoForcada = "";
        Assert.Contains("build local", Atualizacao.Verificar(pedida: true).Result);
        Assert.Equal(0, _consultas);
    }
}
