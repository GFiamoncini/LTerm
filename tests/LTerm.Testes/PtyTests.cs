using System.Text;
using LTerm.Pty;
using Xunit;

namespace LTerm.Testes;

/// <summary>O pseudoterminal de verdade, com processos de verdade.</summary>
public class PtyTests
{
    private static string LerTudo(Pty.Pty pty, Func<string, bool>? parar = null, int ms = 5000)
    {
        var texto = new StringBuilder();
        var buffer = new byte[4096];
        var leitura = Task.Run(() =>
        {
            int n;
            while ((n = pty.Ler(buffer)) > 0)
            {
                lock (texto) texto.Append(Encoding.UTF8.GetString(buffer, 0, n));
                if (parar is not null && parar(texto.ToString())) return;
            }
        });
        leitura.Wait(ms);
        lock (texto) return texto.ToString();
    }

    [Fact]
    public async Task RodaOComandoNoTamanhoPedidoEDevolveOCodigo()
    {
        using var pty = Pty.Pty.Iniciar(["bash", "-c", "stty size; tty; echo \"TERM=$TERM\"; exit 3"], "/tmp", 100, 30);
        var saiu = new TaskCompletionSource<int>();
        pty.Encerrou += c => saiu.TrySetResult(c);
        var texto = LerTudo(pty);
        Assert.Contains("30 100", texto);
        Assert.Contains("/dev/pts/", texto);
        Assert.Contains("TERM=xterm-256color", texto);
        Assert.Equal(3, await saiu.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void AjustaOTamanhoEAPastaInicial()
    {
        using var pty = Pty.Pty.Iniciar(["bash", "--norc", "--noprofile", "-i"], "/tmp", 80, 24);
        pty.Redimensionar(120, 40);
        pty.Escrever("stty size; pwd; exit\r"u8);
        var texto = LerTudo(pty);
        Assert.Contains("40 120", texto);
        Assert.Contains("/tmp", texto);
    }

    [Fact]
    public void SabeQuandoHaComandoRodandoESeuNome()
    {
        using var pty = Pty.Pty.Iniciar(["bash", "--norc", "--noprofile", "-i"], "/tmp", 80, 24);
        var saida = new StringBuilder();
        var leitor = Task.Run(() =>
        {
            var b = new byte[4096];
            int n;
            while ((n = pty.Ler(b)) > 0) lock (saida) saida.Append(Encoding.UTF8.GetString(b, 0, n));
        });
        Assert.True(SpinWait.SpinUntil(() => { lock (saida) return saida.ToString().Contains('$'); }, 5000), "o shell não abriu");
        Assert.Equal(pty.Pid, pty.GrupoEmPrimeiroPlano());

        pty.Escrever("sleep 30\r"u8);
        Assert.True(SpinWait.SpinUntil(() => pty.GrupoEmPrimeiroPlano() != pty.Pid, 5000));
        Assert.Equal("sleep", Processos.Nome(pty.GrupoEmPrimeiroPlano()));

        pty.Escrever("\x03"u8); // Ctrl+C chega ao grupo do comando
        Assert.True(SpinWait.SpinUntil(() => pty.GrupoEmPrimeiroPlano() == pty.Pid, 5000));
        Assert.Equal("/tmp", Processos.Pasta(pty.Pid));
    }

    [Fact]
    public async Task DescartarDerrubaOShellEOQueRodaNele()
    {
        var pty = Pty.Pty.Iniciar(["bash", "--norc", "--noprofile", "-c", "sleep 60"], "/tmp", 80, 24);
        var saiu = new TaskCompletionSource<int>();
        pty.Encerrou += c => saiu.TrySetResult(c);
        await Task.Delay(200);
        pty.Dispose();
        Assert.True(await saiu.Task.WaitAsync(TimeSpan.FromSeconds(5)) >= 128); // morto por sinal
    }

    [Fact]
    public void YesComHeadTermina()
    {
        // o .NET ignora o SIGPIPE, e o filho não pode herdar isso
        using var pty = Pty.Pty.Iniciar(["bash", "-c", "yes | head -3; echo FIM"], "/tmp", 80, 24);
        var texto = LerTudo(pty, t => t.Contains("FIM"));
        Assert.Contains("FIM", texto);
    }

    [Fact]
    public void ComandoQueNaoExisteDaErroClaro()
    {
        var e = Assert.ThrowsAny<Exception>(() => Pty.Pty.Iniciar(["nao-existe-este-programa-lterm"], "/tmp", 80, 24));
        Assert.Contains("nao-existe-este-programa-lterm", e.Message);
    }

    [Fact]
    public void OAmbienteDizQuemEOTerminalETiraODosOutros()
    {
        Environment.SetEnvironmentVariable("VTE_VERSION", "7000");
        try
        {
            var amb = Pty.Pty.MontarAmbiente(new Dictionary<string, string?> { ["EXTRA"] = "1", ["HOME"] = null });
            Assert.Contains("TERM=xterm-256color", amb);
            Assert.Contains("COLORTERM=truecolor", amb);
            Assert.Contains("TERM_PROGRAM=LTerm", amb);
            Assert.Contains("EXTRA=1", amb);
            Assert.DoesNotContain(amb, v => v.StartsWith("VTE_VERSION=", StringComparison.Ordinal));
            Assert.DoesNotContain(amb, v => v.StartsWith("HOME=", StringComparison.Ordinal));
        }
        finally
        {
            Environment.SetEnvironmentVariable("VTE_VERSION", null);
        }
    }
}
