using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LTerm.Config;

/// <summary>
/// As configurações do LTerm, num JSON em ~/.config/lterm/configuracoes.json (comentários e vírgula
/// sobrando são aceitos). A tela de Configurações grava o mesmo arquivo, e mexer nele à mão vale na
/// hora, em todas as janelas.
/// </summary>
public sealed class Configuracao
{
    public string? PerfilPadrao { get; set; }
    public string Fonte { get; set; } = FontePadrao;
    public double TamanhoDaFonte { get; set; } = 14;
    public double AlturaDaLinha { get; set; } = 1.0;
    public string Esquema { get; set; } = Config.Esquemas.NomePadrao;
    public double Opacidade { get; set; } = 1.0;

    /// <summary>barra, bloco ou sublinhado. O programa pode pedir outro (DECSCUSR), e vale o dele.</summary>
    public string Cursor { get; set; } = "barra";
    public bool CursorPisca { get; set; } = true;
    public int Historico { get; set; } = 10000;
    public double Margem { get; set; } = 6;
    public bool CopiarAoSelecionar { get; set; }

    /// <summary>menu (o menu do painel) ou copiarColar (como no Windows Terminal).</summary>
    public string BotaoDireito { get; set; } = "menu";

    /// <summary>
    /// Ctrl+V cola, como no Windows Terminal. Nos programas de tela cheia (vim, less) e sem texto na área
    /// de transferência (uma imagem, para o Claude Code) o Ctrl+V vai para o programa.
    /// </summary>
    public bool CtrlVCola { get; set; } = true;
    public bool ConfirmarAoFechar { get; set; } = true;
    public bool AvisarColagemDeVariasLinhas { get; set; } = true;

    /// <summary>A aba nova e a divisão nascem na pasta do painel atual.</summary>
    public bool HerdarPasta { get; set; } = true;

    /// <summary>sempre, semErro (fecha se o shell sair com 0) ou nunca.</summary>
    public string FecharAoSair { get; set; } = "semErro";

    /// <summary>visual (pisca o painel e marca a aba) ou nenhum.</summary>
    public string Sino { get; set; } = "visual";

    /// <summary>A janela nova abre no tamanho da última fechada (guardado em estado.json, ao lado).</summary>
    public bool LembrarTamanho { get; set; } = true;

    /// <summary>Procurar versão nova (uma vez por dia) e avisar na barra. Pedir na mão funciona sempre.</summary>
    public bool AvisarAtualizacao { get; set; } = true;

    public List<Perfil> Perfis { get; set; } = [];
    public List<Esquema> Esquemas { get; set; } = [];
    public Dictionary<string, string?> Atalhos { get; set; } = [];

    // a do sistema com ícones (Nerd Font) e as comuns; o desenho cai na primeira que existir e, letra a
    // letra, na que tiver o caractere
    public const string FontePadrao = "FiraCode Nerd Font Mono, JetBrainsMono Nerd Font Mono, JetBrains Mono, Adwaita Mono, monospace";

    public Esquema AcharEsquema(string? nome)
    {
        nome ??= Esquema;
        return Esquemas.FirstOrDefault(e => e.Nome.Equals(nome, StringComparison.OrdinalIgnoreCase))
            ?? Config.Esquemas.Embutidos.FirstOrDefault(e => e.Nome.Equals(nome, StringComparison.OrdinalIgnoreCase))
            ?? Config.Esquemas.Padrao;
    }

    public IEnumerable<Esquema> TodosOsEsquemas() =>
        Esquemas.Concat(Config.Esquemas.Embutidos.Where(e => !Esquemas.Any(u => u.Nome.Equals(e.Nome, StringComparison.OrdinalIgnoreCase))));

    // ------------------------------------------------------------------ arquivo

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    /// <summary>A pasta da configuração: $LTERM_HOME (os testes usam) ou ~/.config/lterm.</summary>
    public static string Pasta
    {
        get
        {
            var home = Environment.GetEnvironmentVariable("LTERM_HOME");
            if (!string.IsNullOrEmpty(home)) return home;
            var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (string.IsNullOrEmpty(xdg)) xdg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            return Path.Combine(xdg, "lterm");
        }
    }

    public static string Arquivo => Path.Combine(Pasta, "configuracoes.json");

    /// <summary>Lê o arquivo. Sem arquivo, o padrão; com erro, o padrão e a mensagem (o arquivo não é tocado).</summary>
    public static (Configuracao Config, string? Erro) Carregar(string? arquivo = null)
    {
        arquivo ??= Arquivo;
        try
        {
            if (!File.Exists(arquivo)) return (new Configuracao(), null);
            var texto = File.ReadAllText(arquivo);
            if (string.IsNullOrWhiteSpace(texto)) return (new Configuracao(), null);
            var c = JsonSerializer.Deserialize<Configuracao>(texto, Json) ?? new Configuracao();
            c.Corrigir();
            return (c, null);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return (new Configuracao(), $"{Path.GetFileName(arquivo)}: {e.Message}");
        }
    }

    /// <summary>Grava com segurança: num provisório ao lado e troca, para não deixar meio arquivo.</summary>
    public void Salvar(string? arquivo = null)
    {
        arquivo ??= Arquivo;
        Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
        var tmp = arquivo + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json) + "\n");
        File.Move(tmp, arquivo, overwrite: true);
    }

    public Configuracao Copia() => JsonSerializer.Deserialize<Configuracao>(JsonSerializer.Serialize(this, Json), Json)!;

    /// <summary>Valores fora da faixa voltam para dentro dela, em vez de quebrar o desenho.</summary>
    public void Corrigir()
    {
        if (string.IsNullOrWhiteSpace(Fonte)) Fonte = FontePadrao;
        TamanhoDaFonte = double.IsFinite(TamanhoDaFonte) ? Math.Clamp(TamanhoDaFonte, 6, 72) : 14;
        AlturaDaLinha = double.IsFinite(AlturaDaLinha) ? Math.Clamp(AlturaDaLinha, 0.8, 2.5) : 1;
        Opacidade = double.IsFinite(Opacidade) ? Math.Clamp(Opacidade, 0.2, 1) : 1;
        Historico = Math.Clamp(Historico, 0, 1_000_000);
        Margem = double.IsFinite(Margem) ? Math.Clamp(Margem, 0, 64) : 6;
        Perfis ??= [];
        Esquemas ??= [];
        Atalhos ??= [];
    }
}
