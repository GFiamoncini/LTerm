using Avalonia;
using LTerm.Janelas;

namespace LTerm;

internal static class Program
{
    private const string Ajuda = """
        LTerm — terminal com abas, divisões e várias janelas

        Uso: lterm [opções] [-- comando…]

          -d, --pasta, --working-directory PASTA   abre nesta pasta
          -p, --perfil NOME                        com este perfil
          -t, --titulo TEXTO                       nome da aba
              --aba                                numa aba nova da última janela, não numa janela nova
          -e, -x, --  COMANDO…                     roda o comando no lugar do shell do perfil
              --separado                           um processo à parte, sem juntar com o LTerm aberto
          -h, --help                               esta ajuda
              --version                            a versão

        Configurações: ~/.config/lterm/configuracoes.json (ou Ctrl+, na janela).
        """;

    [STAThread]
    public static int Main(string[] args)
    {
        // guardado já: depois de uma atualização o /proc/self/exe aponta para o ".old"
        Servicos.Atualizador.Executavel = Environment.ProcessPath;
        var (pedido, separado, sair) = Ler(args, Environment.CurrentDirectory);
        if (sair is not null)
        {
            Console.WriteLine(sair);
            return 0;
        }
        // já há um LTerm aberto: ele abre a janela (ou a aba), e este sai
        if (!separado && Instancia.Enviar(pedido)) return 0;

        App.PedidoInicial = pedido;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    /// <param name="atual">A pasta de onde o lterm foi chamado.</param>
    internal static (Pedido Pedido, bool Separado, string? Sair) Ler(string[] args, string? atual)
    {
        string? pasta = null, perfil = null, titulo = null;
        List<string>? comando = null;
        bool aba = false, separado = false;
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            string? Proximo() => i + 1 < args.Length ? args[++i] : null;
            switch (a)
            {
                case "-h" or "--help": return (new Pedido(), false, Ajuda);
                case "--version": return (new Pedido(), false, "LTerm " + (Servicos.Atualizador.VersaoEmUso is { Length: > 0 } v ? v : "(build local)"));
                case "-d" or "--pasta" or "--working-directory": pasta = Proximo(); break;
                case "-p" or "--perfil": perfil = Proximo(); break;
                case "-t" or "--titulo" or "--title": titulo = Proximo(); break;
                case "--aba" or "--tab": aba = true; break;
                case "--separado": separado = true; break;
                case "-e" or "-x" or "--":
                    comando = args[(i + 1)..].ToList();
                    i = args.Length;
                    break;
                default:
                    if (a.StartsWith("--working-directory=", StringComparison.Ordinal)) pasta = a[20..];
                    else if (a.StartsWith("--pasta=", StringComparison.Ordinal)) pasta = a[8..];
                    break;
            }
        }
        // a pasta relativa é a de onde o lterm foi chamado, não a do processo que vai atender. Chamado
        // de uma pasta (outro terminal, o Nautilus), abre nela; pelo menu (na pasta pessoal), vale a regra
        // da aba nova
        var casa = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (pasta is not null) pasta = Path.GetFullPath(pasta, atual ?? casa);
        else if (atual is not null && atual != "/" && atual != casa && Directory.Exists(atual)) pasta = atual;
        return (new Pedido { Pasta = pasta, Perfil = perfil, Titulo = titulo, Comando = comando, NovaAba = aba }, separado, null);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .With(new X11PlatformOptions { WmClass = "LTerm" })
        .WithInterFont()
        .LogToTrace();
}
