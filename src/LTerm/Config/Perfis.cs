using System.Text;

namespace LTerm.Config;

/// <summary>
/// Um perfil: o que roda numa aba nova (o shell, o tmux, um ssh) e como ela se apresenta. Os shells do
/// /etc/shells viram perfis sozinhos; os da configuração passam na frente deles, pelo nome.
/// </summary>
public sealed class Perfil
{
    public string Nome { get; set; } = "";

    /// <summary>A linha de comando, separada como no shell (aspas juntam, \ escapa). Sem shell no meio.</summary>
    public string Comando { get; set; } = "";

    /// <summary>A pasta inicial; vazio é a do painel de onde a aba saiu (ou a pasta pessoal). Aceita ~.</summary>
    public string? Pasta { get; set; }

    /// <summary>Um caractere ou emoji que aparece na aba.</summary>
    public string? Icone { get; set; }

    /// <summary>Outro esquema de cores só para este perfil.</summary>
    public string? Esquema { get; set; }

    /// <summary>A cor da aba (#rrggbb).</summary>
    public string? CorDaAba { get; set; }

    /// <summary>Some do menu (um shell detectado que não interessa).</summary>
    public bool Oculto { get; set; }

    public Perfil Copia() => (Perfil)MemberwiseClone();

    public List<string> Argumentos() => LinhaDeComando.Separar(Comando);
}

public static class Perfis
{
    /// <summary>
    /// Os perfis do menu: os do usuário primeiro, na ordem dele; depois os shells do sistema que ele
    /// não redefiniu. O shell de login ($SHELL) vem primeiro entre os do sistema.
    /// </summary>
    public static List<Perfil> Montar(IEnumerable<Perfil> doUsuario, IEnumerable<string>? shells = null,
                                      string? shellDeLogin = null)
    {
        var lista = doUsuario.Where(p => !string.IsNullOrWhiteSpace(p.Nome)).Select(p => p.Copia()).ToList();
        foreach (var detectado in Detectar(shells ?? LerEtcShells(), shellDeLogin ?? Environment.GetEnvironmentVariable("SHELL")))
        {
            var igual = lista.FindIndex(p => p.Nome.Equals(detectado.Nome, StringComparison.OrdinalIgnoreCase));
            if (igual < 0) lista.Add(detectado);
            else if (string.IsNullOrWhiteSpace(lista[igual].Comando)) lista[igual].Comando = detectado.Comando;
        }
        return lista;
    }

    public static Perfil? Achar(IReadOnlyList<Perfil> perfis, string? nome) =>
        perfis.FirstOrDefault(p => p.Nome.Equals(nome, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Um perfil por programa: o /etc/shells repete cada shell em /bin e /usr/bin, e o sh é o bash com
    /// outro nome. O que não existe mais no disco fica de fora.
    /// </summary>
    internal static List<Perfil> Detectar(IEnumerable<string> shells, string? shellDeLogin)
    {
        var vistos = new HashSet<string>();
        var lista = new List<Perfil>();
        var login = string.IsNullOrEmpty(shellDeLogin) ? null : Path.GetFileName(shellDeLogin);
        foreach (var caminho in shells)
        {
            var nome = Path.GetFileName(caminho);
            if (nome is "" or "sh" or "nologin" or "false" or "git-shell" || !vistos.Add(nome)) continue;
            if (!File.Exists(caminho)) continue;
            lista.Add(new Perfil { Nome = nome, Comando = nome, Icone = Icone(nome) });
        }
        if (login is not null && !vistos.Contains(login) && shellDeLogin is not null && File.Exists(shellDeLogin))
            lista.Add(new Perfil { Nome = login, Comando = shellDeLogin, Icone = Icone(login) });

        // o de login na frente
        var i = lista.FindIndex(p => p.Nome == login);
        if (i > 0)
        {
            var p = lista[i];
            lista.RemoveAt(i);
            lista.Insert(0, p);
        }
        if (lista.Count == 0) lista.Add(new Perfil { Nome = "sh", Comando = "/bin/sh", Icone = "$" });
        return lista;
    }

    private static string Icone(string shell) => shell switch
    {
        "tmux" or "screen" => "▦",
        "bash" or "sh" or "dash" => "$",
        "fish" => "⋊",
        _ => "❯",
    };

    private static IEnumerable<string> LerEtcShells()
    {
        try
        {
            return File.ReadAllLines("/etc/shells")
                .Select(l => l.Trim())
                .Where(l => l.StartsWith('/'))
                .ToList();
        }
        catch (IOException)
        {
            return ["/bin/bash"];
        }
    }
}

/// <summary>
/// Separa uma linha de comando nos argumentos, como o shell faria sem expandir nada: espaço separa,
/// aspas (simples ou duplas) juntam, \ tira o efeito do caractere seguinte fora das aspas simples.
/// </summary>
public static class LinhaDeComando
{
    public static List<string> Separar(string? linha)
    {
        var args = new List<string>();
        if (string.IsNullOrWhiteSpace(linha)) return args;
        var atual = new StringBuilder();
        var tem = false;
        char? aspas = null;
        for (var i = 0; i < linha.Length; i++)
        {
            var c = linha[i];
            if (aspas == '\'')
            {
                if (c == '\'') aspas = null;
                else atual.Append(c);
            }
            else if (c == '\\' && i + 1 < linha.Length)
            {
                atual.Append(linha[++i]);
                tem = true;
            }
            else if (aspas == '"')
            {
                if (c == '"') aspas = null;
                else atual.Append(c);
            }
            else if (c is '"' or '\'')
            {
                aspas = c;
                tem = true;
            }
            else if (char.IsWhiteSpace(c))
            {
                if (tem) args.Add(atual.ToString());
                atual.Clear();
                tem = false;
            }
            else
            {
                atual.Append(c);
                tem = true;
            }
        }
        if (tem) args.Add(atual.ToString());
        return args;
    }

    /// <summary>O contrário: junta os argumentos, com aspas simples onde precisa.</summary>
    public static string Juntar(IEnumerable<string> argumentos) => string.Join(' ', argumentos.Select(a =>
        a.Length > 0 && a.All(c => char.IsLetterOrDigit(c) || "-_./=:,+@%".Contains(c))
            ? a
            : "'" + a.Replace("'", "'\\''") + "'"));
}
