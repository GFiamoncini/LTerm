using System.Diagnostics;
using Avalonia.Threading;
using LTerm.Servicos;
using LTerm.Config;

namespace LTerm.Janelas;

/// <summary>
/// A atualização na tela. Uma vez por dia (e quando o usuário pede) consulta a última release; havendo
/// versão nova, aparece a pílula na barra de título. O clique baixa e troca o executável sem reiniciar
/// (os terminais abertos seguem na versão em uso) e a pílula passa a "Reiniciar para a 1.0.0.N", que
/// reabre o LTerm na versão nova depois de confirmar (reiniciar fecha os terminais). Sem reiniciar, a
/// versão nova vale quando o LTerm abrir de novo.
/// </summary>
public static class Atualizacao
{
    private static DispatcherTimer? _relogio;
    private static bool _baixando;

    /// <summary>A release mais nova que a em uso, se há.</summary>
    public static Release? Disponivel { get; private set; }

    /// <summary>A tag já trocada no disco, esperando o LTerm reabrir.</summary>
    public static string? Instalada { get; private set; }

    /// <summary>"Baixando… 40%", enquanto baixa.</summary>
    public static string? Andamento { get; private set; }

    public static event Action? Mudou;

    /// <summary>Os testes trocam a rede por estas.</summary>
    internal static Func<Task<Release?>> Consultar { get; set; } = () => Atualizador.UltimaReleaseAsync();
    internal static Func<ArquivoDaRelease, string, IProgress<double>, Task<string>> Baixar { get; set; } =
        (a, pasta, p) => Atualizador.BaixarAsync(a, pasta, p);
    internal static Func<bool> PodeTrocar { get; set; } = Atualizador.PodeTrocarSozinho;
    internal static Action<string, string?> Reabrir { get; set; } = Atualizador.Abrir;
    internal static Action<string> AbrirPagina { get; set; } = url =>
    {
        try { Process.Start(new ProcessStartInfo("xdg-open", [url]) { UseShellExecute = false })?.Dispose(); }
        catch (Exception) { /* sem navegador, nada a fazer */ }
    };

    /// <summary>O texto da pílula da barra; null a esconde.</summary>
    public static string? Pilula =>
        Andamento ?? (Instalada is { } t ? $"Reiniciar para a {t}" : Disponivel is { } r ? $"Atualização {r.Tag}" : null);

    /// <summary>Na abertura: apaga o executável da troca anterior e começa a consultar (devagar).</summary>
    public static void Iniciar()
    {
        Atualizador.LimparAntigo();
        if (Atualizador.VersaoEmUso.Length == 0) return; // build local: não há com o que comparar
        DispatcherTimer.RunOnce(() => _ = Verificar(false), TimeSpan.FromSeconds(8));
        _relogio = new DispatcherTimer(TimeSpan.FromHours(3), DispatcherPriority.Background, (_, _) => _ = Verificar(false));
        _relogio.Start();
    }

    internal static void Esquecer()
    {
        Disponivel = null;
        Instalada = null;
        Andamento = null;
        Mudou?.Invoke();
    }

    /// <summary>
    /// Consulta a última release (no máximo uma vez por dia, a não ser pedindo) e devolve o que dizer.
    /// Pedida pelo usuário, a falha vira a mensagem; automática, passa calada.
    /// </summary>
    public static async Task<string> Verificar(bool pedida)
    {
        var atual = Atualizador.VersaoEmUso;
        if (atual.Length == 0) return "Este é um build local (sem versão): não se atualiza sozinho.";
        if (!pedida && !Gerenciador.Config.AvisarAtualizacao) return "";
        if (Instalada is { } feita) return $"A {feita} já está instalada; vale quando o LTerm reabrir.";
        try
        {
            var estado = Estado.Ler();
            var recente = DateTime.TryParse(estado.UltimaChecagem, null,
                              System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
                              out var quando)
                          && DateTime.UtcNow - quando < Atualizador.IntervaloDeChecagem;
            var tag = estado.UltimaTagVista ?? "";
            if (pedida || !recente || Disponivel is null && tag.Length > 0 && Atualizador.TemNovidade(atual, tag))
            {
                var release = await Consultar();
                tag = release?.Tag ?? "";
                Disponivel = release is not null && Atualizador.TemNovidade(atual, tag) ? release : null;
                Estado.Alterar(e =>
                {
                    e.UltimaChecagem = DateTime.UtcNow.ToString("o");
                    e.UltimaTagVista = tag;
                });
                Mudou?.Invoke();
            }
            return Disponivel is { } r ? $"A versão {r.Tag} está disponível (em uso: {atual})."
                : tag.Length == 0 ? "Ainda não há versão publicada."
                : $"Você está na versão mais nova ({atual}).";
        }
        catch (Exception e) when (!pedida)
        {
            _ = e; // sem rede ou fora da cota da API: o LTerm segue igual
            return "";
        }
        catch (Exception e)
        {
            return "Não foi possível procurar: " + e.Message;
        }
    }

    /// <summary>O clique na pílula: instala o que está disponível, ou reinicia no que já foi instalado.</summary>
    public static async Task Agir(JanelaPrincipal janela)
    {
        if (Andamento is not null) return;
        if (Instalada is not null) await Reiniciar(janela);
        else if (Disponivel is not null) await Instalar(janela);
    }

    private static async Task Instalar(JanelaPrincipal janela)
    {
        var release = Disponivel!;
        var arquivo = release.Executavel;
        var exe = Atualizador.Executavel;
        if (arquivo is null || exe is null || !PodeTrocar())
        {
            // build de pasta, pasta sem gravação ou sistema sem executável na release: a página resolve
            AbrirPagina(release.Url.Length > 0 ? release.Url : $"https://github.com/{Atualizador.Slug}/releases/latest");
            return;
        }
        var tamanho = arquivo.Tamanho > 0 ? $" ({arquivo.Tamanho / 1024d / 1024d:N0} MB)" : "";
        if (!await Dialogos.Confirmar(janela, $"Instalar o LTerm {release.Tag}?",
                $"Baixa o executável{tamanho} e troca o atual. Os terminais abertos continuam como estão; a versão nova vale quando o LTerm abrir de novo (ou ao reiniciar pela barra).",
                "Instalar", perigo: false))
            return;

        try
        {
            _baixando = true;
            Andamento = "Baixando…";
            Mudou?.Invoke();
            // o Progress entrega pela fila da tela, e o último aviso pode chegar depois do fim do download:
            // sem a marca, a pílula ficava em "Baixando… 100%"
            var progresso = new Progress<double>(p =>
            {
                if (!_baixando) return;
                Andamento = $"Baixando… {p:P0}";
                Mudou?.Invoke();
            });
            var baixado = await Baixar(arquivo, Path.GetDirectoryName(exe)!, progresso);
            Atualizador.Trocar(exe, baixado);
            Instalada = release.Tag;
            Disponivel = null;
        }
        catch (Exception e)
        {
            await Dialogos.Confirmar(janela, "A atualização não foi instalada", e.Message, "OK", perigo: false);
        }
        finally
        {
            _baixando = false;
            Andamento = null;
            Mudou?.Invoke();
        }
    }

    private static async Task Reiniciar(JanelaPrincipal janela)
    {
        var ocupados = Gerenciador.Janelas.SelectMany(j => j.Abas).SelectMany(a => a.Ocupados()).Select(o => o.Comando).Distinct().ToList();
        var abas = Gerenciador.Janelas.Sum(j => j.Abas.Count);
        var aviso = ocupados.Count > 0
            ? $"Os terminais abertos ({abas} {(abas == 1 ? "aba" : "abas")}) serão fechados, e ainda há comandos rodando: {string.Join(", ", ocupados)}."
            : $"Os terminais abertos ({abas} {(abas == 1 ? "aba" : "abas")}) serão fechados.";
        if (!await Dialogos.Confirmar(janela, $"Reiniciar na versão {Instalada}?", aviso, "Reiniciar")) return;

        var pasta = janela.PainelAtivo?.Pasta;
        // o socket sai antes: o LTerm novo, sem ninguém atendendo, vira o servidor (senão ele entregaria o
        // pedido a este, que está fechando)
        Instancia.Parar();
        try
        {
            Reabrir(Atualizador.Executavel!, pasta);
        }
        catch (Exception e)
        {
            Instancia.Servir(Gerenciador.Atender);
            await Dialogos.Confirmar(janela, "Não foi possível reabrir", e.Message, "OK", perigo: false);
            return;
        }
        foreach (var j in Gerenciador.Janelas.ToList()) j.FecharSemPerguntar();
    }
}
