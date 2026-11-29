using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using LTerm.Janelas;

namespace LTerm;

public sealed class App : Application
{
    /// <summary>O que a linha de comando pediu (a primeira janela atende).</summary>
    internal static Pedido PedidoInicial { get; set; } = new();

    /// <summary>Os testes sobem o App sem abrir janela nem ler o arquivo.</summary>
    internal static bool SemJanela { get; set; }

    private static IDisposable? _sinal;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (!SemJanela && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnLastWindowClose;
            Gerenciador.Iniciar();
            Instancia.Servir(Gerenciador.Atender);
            Gerenciador.NovaJanela(PedidoInicial);
            Atualizacao.Iniciar();
            desktop.Exit += (_, _) => Instancia.Parar();
            // o SIGTERM (o logout, um kill) não passa pelo Exit: o socket ficaria para trás
            _sinal = System.Runtime.InteropServices.PosixSignalRegistration.Create(
                System.Runtime.InteropServices.PosixSignal.SIGTERM, _ => Instancia.Parar());
        }
        else
        {
            Tema.Aplicar(this, Gerenciador.Config.AcharEsquema(null), Gerenciador.Config.Opacidade);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
