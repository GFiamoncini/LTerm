using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace LTerm.Servicos;

/// <summary>Um arquivo anexado à release.</summary>
public sealed record ArquivoDaRelease(string Nome, long Tamanho, string Url);

/// <summary>A release do GitHub: a tag, a página, as notas e os arquivos.</summary>
public sealed record Release(string Tag, string Url, string Notas, IReadOnlyList<ArquivoDaRelease> Arquivos)
{
    /// <summary>O executável deste sistema (pelo fim do nome: "-linux-x64").</summary>
    public ArquivoDaRelease? Executavel => Arquivos.FirstOrDefault(a =>
        a.Nome.EndsWith(Atualizador.SufixoDoExecutavel, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// A atualização do próprio LTerm pela release do GitHub, no esquema do GRepos: a versão vem da tag
/// (1.0.0.N), a consulta é à última release, e a troca é por renomeação (atual → .old, novo → atual).
/// No Linux o processo em execução segue no arquivo renomeado, então trocar não derruba nada: a versão
/// nova vale quando o LTerm abrir de novo. Reiniciar fica a critério do usuário (fecha os terminais).
/// </summary>
public static class Atualizador
{
    public const string Slug = "GFiamoncini/LTerm";

    public const string SufixoAntigo = ".old";

    public static readonly TimeSpan IntervaloDeChecagem = TimeSpan.FromHours(24);

    private static readonly TimeSpan PrazoDaConsulta = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PrazoDoDownload = TimeSpan.FromMinutes(10);

    /// <summary>Como termina, na release, o nome do executável deste sistema: LTerm-1.0.0.N-linux-x64.</summary>
    public static string SufixoDoExecutavel =>
        "-linux-" + RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();

    /// <summary>
    /// O executável em uso, guardado na abertura: depois da troca o /proc/self/exe passa a apontar para
    /// o ".old", e o caminho certo para reabrir é o de antes.
    /// </summary>
    public static string? Executavel { get; set; } = Environment.ProcessPath;

    /// <summary>Os testes fingem uma versão publicada.</summary>
    internal static string? VersaoForcada { get; set; }

    /// <summary>A versão em execução, quando carimbada (1.0.0.N ou 1.0.0.N-dev.M); vazia em build local.</summary>
    public static string VersaoEmUso => VersaoForcada ?? VersaoPublicada(
        typeof(Atualizador).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>A versão carimbada pelo workflow tem quatro números; a do build local ("1.0.0+abc") não.</summary>
    public static string VersaoPublicada(string? informacional)
    {
        if (string.IsNullOrWhiteSpace(informacional)) return "";
        var texto = informacional.Split('+')[0].Trim();
        return texto.Split('-')[0].Split('.').Length == 4 ? texto : "";
    }

    /// <summary>
    /// A release é mais nova que a versão em uso? Só os números contam: um "1.0.0.1-dev.5" foi compilado
    /// depois da 1.0.0.1, então não está atrás dela. Build local nunca tem novidade.
    /// </summary>
    public static bool TemNovidade(string versaoAtual, string tagDaRelease)
    {
        var atual = Numeros(versaoAtual);
        var nova = Numeros(tagDaRelease);
        return atual is not null && nova is not null && nova > atual;
    }

    private static Version? Numeros(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var limpo = texto.Trim().TrimStart('v', 'V').Split('+')[0].Split('-')[0];
        return limpo.Split('.').Length == 4 && Version.TryParse(limpo, out var v) ? v : null;
    }

    /// <summary>
    /// Dá para trocar sozinho: o executável é de arquivo único (o Location do assembly vem vazio; num
    /// build de pasta trocar só o executável desencontraria as DLLs) e a pasta aceita gravação.
    /// </summary>
    public static bool PodeTrocarSozinho(string? exe, string? localDoAssembly)
    {
        if (string.IsNullOrEmpty(exe) || !string.IsNullOrEmpty(localDoAssembly)) return false;
        var pasta = Path.GetDirectoryName(exe);
        return !string.IsNullOrEmpty(pasta) && Gravavel(pasta);
    }

    public static bool PodeTrocarSozinho() => PodeTrocarSozinho(Executavel, Assembly.GetEntryAssembly()?.Location);

    private static bool Gravavel(string pasta)
    {
        try
        {
            var teste = Path.Combine(pasta, ".lterm-" + Path.GetRandomFileName());
            using (File.Create(teste)) { }
            File.Delete(teste);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Apaga o executável antigo deixado pela troca anterior (na abertura; falhar aqui não importa).</summary>
    public static void LimparAntigo(string? exe = null)
    {
        try
        {
            exe ??= Executavel;
            if (string.IsNullOrEmpty(exe)) return;
            var antigo = exe + SufixoAntigo;
            if (File.Exists(antigo)) File.Delete(antigo);
        }
        catch (Exception)
        {
            // fica para a próxima abertura
        }
    }

    private static HttpClient Cliente(TimeSpan prazo)
    {
        var http = new HttpClient { Timeout = prazo };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("LTerm", VersaoEmUso is { Length: > 0 } v ? v : "local"));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return http;
    }

    /// <summary>A última release publicada (o repositório é público: sem token). Null se não há nenhuma.</summary>
    public static async Task<Release?> UltimaReleaseAsync(CancellationToken cancelar = default)
    {
        using var http = Cliente(PrazoDaConsulta);
        using var resp = await http.GetAsync($"https://api.github.com/repos/{Slug}/releases/latest", cancelar);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        resp.EnsureSuccessStatusCode();
        return LerRelease(await resp.Content.ReadAsStringAsync(cancelar));
    }

    /// <summary>Separado da rede para ser testado com uma resposta de verdade da API.</summary>
    public static Release? LerRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var raiz = doc.RootElement;
        if (raiz.ValueKind != JsonValueKind.Object || !raiz.TryGetProperty("tag_name", out _)) return null;
        var arquivos = new List<ArquivoDaRelease>();
        if (raiz.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            foreach (var a in assets.EnumerateArray())
                arquivos.Add(new ArquivoDaRelease(
                    Texto(a, "name"),
                    a.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt64() : 0,
                    Texto(a, "browser_download_url")));
        return new Release(Texto(raiz, "tag_name"), Texto(raiz, "html_url"), Texto(raiz, "body"), arquivos);
    }

    private static string Texto(JsonElement e, string campo) =>
        e.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>
    /// Baixa o executável para um provisório na pasta do atual (a troca é por renomeação, que não cruza
    /// partições). O tamanho anunciado pela API é a conferência: pega download cortado.
    /// </summary>
    public static async Task<string> BaixarAsync(ArquivoDaRelease arquivo, string pasta, IProgress<double>? progresso = null,
                                                 CancellationToken cancelar = default)
    {
        if (!arquivo.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("A release aponta para um endereço que não é HTTPS.");
        var destino = Path.Combine(pasta, "." + arquivo.Nome + ".baixando");
        if (File.Exists(destino)) File.Delete(destino);
        try
        {
            using var http = Cliente(PrazoDoDownload);
            using var resp = await http.GetAsync(arquivo.Url, HttpCompletionOption.ResponseHeadersRead, cancelar);
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength ?? arquivo.Tamanho;
            await using (var origem = await resp.Content.ReadAsStreamAsync(cancelar))
            await using (var saida = File.Create(destino))
            {
                var buffer = new byte[81920];
                long lido = 0;
                int n;
                while ((n = await origem.ReadAsync(buffer, cancelar)) > 0)
                {
                    await saida.WriteAsync(buffer.AsMemory(0, n), cancelar);
                    lido += n;
                    if (total > 0) progresso?.Report((double)lido / total);
                }
            }
            var baixado = new FileInfo(destino).Length;
            if (arquivo.Tamanho > 0 && baixado != arquivo.Tamanho)
                throw new InvalidOperationException($"O download veio incompleto ({baixado:N0} de {arquivo.Tamanho:N0} bytes).");
            return destino;
        }
        catch
        {
            try { File.Delete(destino); } catch (IOException) { }
            throw;
        }
    }

    /// <summary>
    /// Põe o novo no lugar do atual. O atual vira ".old" em vez de sumir: está em execução, e é o caminho
    /// de volta se algo falhar no meio.
    /// </summary>
    public static void Trocar(string exeAtual, string exeNovo)
    {
        var antigo = exeAtual + SufixoAntigo;
        if (File.Exists(antigo)) File.Delete(antigo);
        // o download não traz a permissão de execução
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(exeNovo, File.GetUnixFileMode(exeAtual) | UnixFileMode.UserExecute);
        File.Move(exeAtual, antigo);
        try
        {
            File.Move(exeNovo, exeAtual);
        }
        catch (Exception)
        {
            File.Move(antigo, exeAtual); // melhor a versão antiga que nenhuma
            throw;
        }
    }

    /// <summary>Abre o executável (o novo, depois da troca) numa pasta; quem chamou encerra este processo.</summary>
    public static void Abrir(string exe, string? pasta)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        if (!string.IsNullOrEmpty(pasta) && Directory.Exists(pasta)) psi.WorkingDirectory = pasta;
        Process.Start(psi)?.Dispose();
    }
}
