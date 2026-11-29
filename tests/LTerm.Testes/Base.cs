using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using LTerm.Config;
using LTerm.Janelas;

[assembly: AvaloniaTestApplication(typeof(LTerm.Testes.AppDeTeste))]
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]
// os testes são do Linux (pty, /proc, modo dos arquivos)
[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]

namespace LTerm.Testes;

/// <summary>
/// O LTerm sem tela de verdade: o Avalonia headless desenhando com o Skia (as fotos saem como na tela,
/// com as fontes do sistema), sem janela aberta no desktop do usuário.
/// </summary>
public static class AppDeTeste
{
    public static AppBuilder BuildAvaloniaApp()
    {
        App.SemJanela = true;
        return AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }
}

/// <summary>
/// Isola os testes: a configuração, o estado e o socket ficam numa pasta temporária (nunca o
/// ~/.config/lterm de verdade), e a área de transferência e o xdg-open são de mentira.
/// </summary>
internal static class Isolamento
{
    public static readonly string Pasta = Path.Combine(Path.GetTempPath(), "lterm-testes-" + Environment.ProcessId);

    public static readonly List<string> Abertos = [];
    public static string AreaDeTransferencia = "";

    [ModuleInitializer]
    public static void Iniciar()
    {
        Directory.CreateDirectory(Pasta);
        Environment.SetEnvironmentVariable("LTERM_HOME", Pasta);
        BotoesDoGnome.LerLayout = () => "appmenu:minimize,maximize,close";
        Emulador.ControleDoTerminal.GravarNaArea = t => { AreaDeTransferencia = t; return Task.CompletedTask; };
        Emulador.ControleDoTerminal.LerDaArea = () => Task.FromResult<string?>(AreaDeTransferencia);
        Emulador.ControleDoTerminal.AbrirLink = Abertos.Add;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(Pasta, true); } catch (IOException) { }
        };
    }

    /// <summary>A configuração dos testes: um bash limpo (sem o .bashrc do usuário), prompt fixo.</summary>
    public static Configuracao Config(Action<Configuracao>? ajuste = null)
    {
        var c = new Configuracao
        {
            Fonte = Configuracao.FontePadrao,
            TamanhoDaFonte = 14,
            ConfirmarAoFechar = true,
            Perfis =
            [
                new Perfil { Nome = "bash", Comando = "bash --norc --noprofile", Icone = "$" },
                new Perfil { Nome = "sh", Comando = "sh", Icone = "#" },
            ],
            PerfilPadrao = "bash",
        };
        ajuste?.Invoke(c);
        Gerenciador.Usar(c);
        return c;
    }
}

internal static class Esperar
{
    /// <summary>
    /// Roda o laço da tela até a condição valer (ou estourar o prazo). O laço, não só a fila: os
    /// DispatcherTimer (a busca, o pisca) só disparam com ele girando.
    /// </summary>
    public static bool Ate(Func<bool> condicao, int ms = 5000)
    {
        var fim = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < fim)
        {
            Girar(10);
            if (condicao()) return true;
        }
        return condicao();
    }

    public static void Um(int ms = 50) => Girar(ms);

    private static void Girar(int ms)
    {
        using var cts = new CancellationTokenSource(ms);
        Dispatcher.UIThread.MainLoop(cts.Token);
        Dispatcher.UIThread.RunJobs();
    }
}
