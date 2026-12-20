using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using LTerm.Config;

namespace LTerm.Janelas;

/// <summary>
/// O que todas as janelas dividem: a configuração (recarregada quando o arquivo muda), os perfis, os
/// atalhos e a lista das janelas. É um processo só para todas, como no Windows Terminal: a aba pode
/// passar de uma janela para a outra com o terminal vivo, e abrir o LTerm de novo abre uma janela aqui.
/// </summary>
public static class Gerenciador
{
    private static readonly List<JanelaPrincipal> _janelas = [];
    private static FileSystemWatcher? _vigia;
    private static DispatcherTimer? _recarga;

    public static Configuracao Config { get; private set; } = new();
    public static List<Perfil> Perfis { get; private set; } = [];
    public static List<(Combinacao Tecla, string Comando)> Atalhos { get; private set; } = [];

    /// <summary>O erro da última leitura do arquivo, se houve (a janela mostra).</summary>
    public static string? ErroDaConfig { get; private set; }

    public static event Action? ConfigMudou;

    public static IReadOnlyList<JanelaPrincipal> Janelas => _janelas;

    public static JanelaPrincipal? UltimaAtiva => _janelas.OrderByDescending(j => j.AtivadaEm).FirstOrDefault();

    /// <summary>Lê a configuração e passa a vigiar o arquivo.</summary>
    public static void Iniciar(bool vigiar = true)
    {
        Recarregar();
        if (!vigiar) return;
        try
        {
            Directory.CreateDirectory(Configuracao.Pasta);
            if (!File.Exists(Configuracao.Arquivo)) Config.Salvar();
            _vigia = new FileSystemWatcher(Configuracao.Pasta, "configuracoes.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                EnableRaisingEvents = true,
            };
            _vigia.Changed += (_, _) => RecarregarDepois();
            _vigia.Created += (_, _) => RecarregarDepois();
            _vigia.Renamed += (_, _) => RecarregarDepois();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErroDaConfig = e.Message;
        }
    }

    /// <summary>Usa esta configuração (os testes, sem arquivo).</summary>
    internal static void Usar(Configuracao c)
    {
        c.Corrigir();
        Config = c;
        Montar();
    }

    private static void RecarregarDepois()
    {
        // o editor grava em vários passos: espera assentar
        Dispatcher.UIThread.Post(() =>
        {
            _recarga ??= new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) =>
            {
                _recarga!.Stop();
                Recarregar();
            });
            _recarga.Stop();
            _recarga.Start();
        });
    }

    public static void Recarregar()
    {
        var (c, erro) = Configuracao.Carregar();
        ErroDaConfig = erro;
        // com erro no arquivo, fica a configuração que estava valendo
        if (erro is null || _janelas.Count == 0) Config = c;
        Montar();
    }

    private static void Montar()
    {
        Perfis = LTerm.Config.Perfis.Montar(Config.Perfis);
        Atalhos = LTerm.Config.Atalhos.Montar(Config.Atalhos);
        if (Application.Current is { } app) Tema.Aplicar(app, Config.AcharEsquema(null), Config.Opacidade);
        foreach (var j in _janelas) j.AplicarConfig();
        ConfigMudou?.Invoke();
    }

    /// <summary>Muda a configuração e grava o arquivo (a recarga espalha para as janelas).</summary>
    public static void Alterar(Action<Configuracao> mudanca)
    {
        var c = Config.Copia();
        mudanca(c);
        c.Corrigir();
        Config = c;
        Montar();
        try
        {
            if (_vigia is not null) _vigia.EnableRaisingEvents = false;
            c.Salvar();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErroDaConfig = e.Message;
        }
        finally
        {
            if (_vigia is not null) _vigia.EnableRaisingEvents = true;
        }
    }

    public static Perfil PerfilPadrao =>
        LTerm.Config.Perfis.Achar(Perfis, Config.PerfilPadrao) ?? Perfis.FirstOrDefault(p => !p.Oculto) ?? Perfis.FirstOrDefault()
        ?? new Perfil { Nome = "shell", Comando = Environment.GetEnvironmentVariable("SHELL") ?? "/bin/bash", Icone = "❯" };

    // ------------------------------------------------------------------ janelas

    public static JanelaPrincipal NovaJanela(Pedido? pedido = null, Aba? aba = null, PixelPoint? onde = null)
    {
        // a anterior antes de pôr a nova na lista: a nova nasce com AtivadaEm = agora e seria a "última ativa" dela
        // mesma; toda janela ia para a própria posição (0,0) + o degrau, no monitor da esquerda
        var anterior = UltimaAtiva;
        var j = new JanelaPrincipal();
        _janelas.Add(j);
        j.Closed += (_, _) =>
        {
            _janelas.Remove(j);
            SalvarEstado(j);
        };
        var estado = Estado.Ler();
        if (estado is { Largura: > 200, Altura: > 120 } && Config.LembrarTamanho)
        {
            j.Width = estado.Largura;
            j.Height = estado.Altura;
        }
        if (onde is { } p)
        {
            j.WindowStartupLocation = WindowStartupLocation.Manual;
            j.Position = new PixelPoint(Math.Max(p.X - 120, 0), Math.Max(p.Y - 18, 0));
        }
        else if (anterior is { } outra && outra.WindowState == WindowState.Normal)
        {
            // um degrau para o lado da anterior, no monitor dela, como os gerenciadores de janela fazem. Com a anterior
            // fora de todos os monitores (arrastada para fora, monitor desligado), o primário: sem monitor a janela não
            // era cortada e abria fora da tela
            var degrau = outra.Position + new PixelPoint(36, 36);
            j.WindowStartupLocation = WindowStartupLocation.Manual;
            j.Position = degrau;
            if ((j.Screens.ScreenFromWindow(outra) ?? j.Screens.ScreenFromPoint(degrau) ?? j.Screens.Primary) is { } tela)
            {
                Caber(j, tela);
                j.Position = NaCascata(j, tela, degrau);
            }
        }
        else
        {
            // O CenterScreen do Avalonia centra no monitor que contém a posição da janela, e antes de abrir ela está
            // em (0,0): com o primário à direita, abria no monitor da esquerda. Posta no primário, centra nele.
            if (j.Screens.Primary is { } principal)
            {
                Caber(j, principal);
                j.Position = principal.WorkingArea.Position;
            }
            j.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        if (aba is not null) j.Adicionar(aba);
        else j.Atender(pedido ?? new Pedido());
        j.Show();
        j.Activate();
        return j;
    }

    /// <summary>
    /// O tamanho lembrado pode ser de outro monitor (o encaixe do mosaico no notebook, 1912x1072). Mais alta que a área
    /// útil do LG (1014, com o painel e a dock), a janela centrada nascia com o topo fora da tela e o GNOME a mandava
    /// para o outro monitor. Cabe na área útil inteira, sem passar do mínimo da janela: cortada do degrau da cascata até
    /// a borda, cada janela nova saía 36 px menor que a anterior. O tamanho de antes fica na janela, para o estado.json.
    /// </summary>
    private static void Caber(JanelaPrincipal j, Screen tela)
    {
        var area = tela.WorkingArea;
        var pedido = new Size(j.Width, j.Height);
        j.Width = Math.Max(j.MinWidth, Math.Min(j.Width, area.Width / tela.Scaling));
        j.Height = Math.Max(j.MinHeight, Math.Min(j.Height, area.Height / tela.Scaling));
        if (j.Width != pedido.Width || j.Height != pedido.Height) j.Corte = (pedido, new Size(j.Width, j.Height));
    }

    /// <summary>
    /// O degrau, se a janela cabe nele. O eixo em que ela passaria da área útil (ou começaria antes dela) volta ao
    /// começo da área, como a cascata dos gerenciadores de janela: a mais alta que a área segue o degrau só para o
    /// lado, e a que veio de uma anterior fora da tela entra nela.
    /// </summary>
    private static PixelPoint NaCascata(Window j, Screen tela, PixelPoint degrau)
    {
        var area = tela.WorkingArea;
        return new PixelPoint(
            Eixo(degrau.X, (int)Math.Round(j.Width * tela.Scaling), area.X, area.Right),
            Eixo(degrau.Y, (int)Math.Round(j.Height * tela.Scaling), area.Y, area.Bottom));

        static int Eixo(int de, int tamanho, int inicio, int fim) => de < inicio || de + tamanho > fim ? inicio : de;
    }

    /// <summary>
    /// A aba foi solta fora da faixa: na faixa de outra janela, vai para lá; no vazio, vira uma janela
    /// nova onde foi solta. A única aba de uma janela solta no vazio só leva a janela junto.
    /// </summary>
    public static void SoltarAba(Aba aba, JanelaPrincipal origem, PixelPoint tela)
    {
        foreach (var destino in _janelas.Where(j => j != origem).OrderByDescending(j => j.AtivadaEm))
        {
            var vaga = destino.Faixa.VagaEm(tela);
            if (vaga < 0) continue;
            origem.Retirar(aba);
            destino.Adicionar(aba, vaga);
            destino.Activate();
            return;
        }
        if (origem.Abas.Count == 1)
        {
            origem.Position = new PixelPoint(Math.Max(tela.X - 120, 0), Math.Max(tela.Y - 18, 0));
            return;
        }
        origem.Retirar(aba);
        NovaJanela(aba: aba, onde: tela);
    }

    /// <summary>Um pedido de fora (outra execução do lterm): nova aba na última janela ou nova janela.</summary>
    public static void Atender(Pedido pedido)
    {
        if (pedido.NovaAba && UltimaAtiva is { } j)
        {
            j.Atender(pedido);
            j.Activate();
            return;
        }
        NovaJanela(pedido);
    }

    // ------------------------------------------------------------------ estado (o tamanho da janela)

    private static void SalvarEstado(JanelaPrincipal j)
    {
        // maximizada ou em tela cheia o tamanho não diz nada sobre a próxima janela
        if (j.WindowState != WindowState.Normal) return;
        // cortada para caber no monitor e fechada sem mudar de tamanho: fica o que foi pedido. Gravado, o corte
        // encolhia o tamanho lembrado a cada sessão (e o do outro monitor se perdia)
        var tamanho = j.Bounds.Size;
        if (j.Corte is { } corte && Math.Abs(tamanho.Width - corte.Cortado.Width) < 1 && Math.Abs(tamanho.Height - corte.Cortado.Height) < 1)
            tamanho = corte.Pedido;
        Estado.Alterar(e =>
        {
            e.Largura = tamanho.Width;
            e.Altura = tamanho.Height;
        });
    }
}

/// <summary>O que abrir: de onde, com que perfil ou comando, e se numa aba da janela que já existe.</summary>
public sealed record Pedido
{
    public string? Pasta { get; init; }
    public string? Perfil { get; init; }
    public List<string>? Comando { get; init; }
    public string? Titulo { get; init; }
    public bool NovaAba { get; init; }
}
