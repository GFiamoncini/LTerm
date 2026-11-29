using Avalonia.Input;

namespace LTerm.Config;

/// <summary>Um comando do LTerm: o que os atalhos, a paleta e os menus disparam.</summary>
public sealed record Comando(string Id, string Nome, string? Grupo = null);

/// <summary>
/// O catálogo dos comandos e os atalhos padrão, os do Windows Terminal onde o Linux deixa (Super é do
/// GNOME). A configuração troca ou desliga cada um pela combinação ("ctrl+shift+t": "novaAba", ou
/// null para soltar a tecla para o programa).
/// </summary>
public static class Atalhos
{
    public static readonly IReadOnlyList<Comando> Comandos = MontarCatalogo();

    private static List<Comando> MontarCatalogo()
    {
        var c = new List<Comando>
        {
            new("novaAba", "Nova aba", "Abas"),
            new("novaJanela", "Nova janela", "Janelas"),
            new("duplicarAba", "Duplicar aba", "Abas"),
            new("fecharPainel", "Fechar painel", "Painéis"),
            new("fecharAba", "Fechar aba", "Abas"),
            new("fecharOutrasAbas", "Fechar as outras abas", "Abas"),
            new("fecharAbasADireita", "Fechar as abas à direita", "Abas"),
            new("fecharJanela", "Fechar janela", "Janelas"),
            new("proximaAba", "Próxima aba", "Abas"),
            new("abaAnterior", "Aba anterior", "Abas"),
            new("irParaUltimaAba", "Ir para a última aba", "Abas"),
            new("moverAbaParaEsquerda", "Mover aba para a esquerda", "Abas"),
            new("moverAbaParaDireita", "Mover aba para a direita", "Abas"),
            new("renomearAba", "Renomear aba…", "Abas"),
            new("corDaAba", "Cor da aba…", "Abas"),
            new("abaParaNovaJanela", "Mover aba para uma nova janela", "Abas"),
            new("dividirParaDireita", "Dividir para a direita", "Painéis"),
            new("dividirParaBaixo", "Dividir para baixo", "Painéis"),
            new("dividir", "Dividir (no lado maior)", "Painéis"),
            new("focarEsquerda", "Ir para o painel da esquerda", "Painéis"),
            new("focarDireita", "Ir para o painel da direita", "Painéis"),
            new("focarAcima", "Ir para o painel de cima", "Painéis"),
            new("focarAbaixo", "Ir para o painel de baixo", "Painéis"),
            new("focarProximoPainel", "Ir para o próximo painel", "Painéis"),
            new("focarPainelAnterior", "Ir para o painel anterior", "Painéis"),
            new("redimensionarEsquerda", "Aumentar painel para a esquerda", "Painéis"),
            new("redimensionarDireita", "Aumentar painel para a direita", "Painéis"),
            new("redimensionarAcima", "Aumentar painel para cima", "Painéis"),
            new("redimensionarAbaixo", "Aumentar painel para baixo", "Painéis"),
            new("ampliarPainel", "Ampliar painel (zoom)", "Painéis"),
            new("trocarDivisao", "Trocar a divisão (lado a lado ↔ empilhado)", "Painéis"),
            new("painelParaNovaAba", "Mover painel para uma nova aba", "Painéis"),
            new("enviarParaTodos", "Digitar em todos os painéis da aba", "Painéis"),
            new("reiniciarPainel", "Reiniciar o terminal do painel", "Painéis"),
            new("copiar", "Copiar", "Edição"),
            new("colar", "Colar", "Edição"),
            new("selecionarTudo", "Selecionar tudo", "Edição"),
            new("buscar", "Buscar…", "Edição"),
            new("limparHistorico", "Limpar o histórico", "Edição"),
            new("aumentarFonte", "Aumentar a fonte", "Exibição"),
            new("diminuirFonte", "Diminuir a fonte", "Exibição"),
            new("restaurarFonte", "Fonte no tamanho normal", "Exibição"),
            new("rolarAcima", "Rolar uma linha para cima", "Exibição"),
            new("rolarAbaixo", "Rolar uma linha para baixo", "Exibição"),
            new("rolarPaginaAcima", "Rolar uma página para cima", "Exibição"),
            new("rolarPaginaAbaixo", "Rolar uma página para baixo", "Exibição"),
            new("rolarInicio", "Ir para o início do histórico", "Exibição"),
            new("rolarFim", "Ir para o fim", "Exibição"),
            new("telaCheia", "Tela cheia", "Janelas"),
            new("paleta", "Paleta de comandos", "LTerm"),
            new("configuracoes", "Configurações", "LTerm"),
            new("abrirArquivoDeConfiguracoes", "Abrir o configuracoes.json", "LTerm"),
            new("procurarAtualizacao", "Procurar atualização", "LTerm"),
        };
        for (var i = 1; i <= 9; i++) c.Add(new($"irParaAba:{i}", $"Ir para a aba {i}", "Abas"));
        for (var i = 1; i <= 9; i++) c.Add(new($"novaAbaPerfil:{i}", $"Nova aba com o perfil {i}", "Abas"));
        return c;
    }

    public static Comando? Achar(string id) => Comandos.FirstOrDefault(c => c.Id == id)
        ?? (id.StartsWith("novaAbaPerfil:", StringComparison.Ordinal) ? new Comando(id, "Nova aba: " + id[14..], "Abas") : null);

    public static readonly IReadOnlyDictionary<string, string> Padrao = MontarPadrao();

    private static Dictionary<string, string> MontarPadrao()
    {
        var a = new Dictionary<string, string>
        {
            ["ctrl+shift+t"] = "novaAba",
            ["ctrl+shift+n"] = "novaJanela",
            ["ctrl+shift+d"] = "duplicarAba",
            ["ctrl+shift+w"] = "fecharPainel",
            ["ctrl+tab"] = "proximaAba",
            ["ctrl+shift+tab"] = "abaAnterior",
            ["ctrl+pagedown"] = "proximaAba",
            ["ctrl+pageup"] = "abaAnterior",
            ["ctrl+shift+pageup"] = "moverAbaParaEsquerda",
            ["ctrl+shift+pagedown"] = "moverAbaParaDireita",
            ["ctrl+alt+9"] = "irParaUltimaAba",
            ["alt+shift+plus"] = "dividirParaDireita",
            ["alt+shift+minus"] = "dividirParaBaixo",
            ["alt+shift+d"] = "dividir",
            ["alt+left"] = "focarEsquerda",
            ["alt+right"] = "focarDireita",
            ["alt+up"] = "focarAcima",
            ["alt+down"] = "focarAbaixo",
            ["alt+shift+left"] = "redimensionarEsquerda",
            ["alt+shift+right"] = "redimensionarDireita",
            ["alt+shift+up"] = "redimensionarAcima",
            ["alt+shift+down"] = "redimensionarAbaixo",
            ["ctrl+shift+z"] = "ampliarPainel",
            ["ctrl+shift+c"] = "copiar",
            ["ctrl+shift+v"] = "colar",
            ["ctrl+insert"] = "copiar",
            ["shift+insert"] = "colar",
            ["ctrl+shift+a"] = "selecionarTudo",
            ["ctrl+shift+f"] = "buscar",
            ["ctrl+plus"] = "aumentarFonte",
            ["ctrl+equal"] = "aumentarFonte",
            ["ctrl+minus"] = "diminuirFonte",
            ["ctrl+0"] = "restaurarFonte",
            ["ctrl+shift+up"] = "rolarAcima",
            ["ctrl+shift+down"] = "rolarAbaixo",
            ["shift+pageup"] = "rolarPaginaAcima",
            ["shift+pagedown"] = "rolarPaginaAbaixo",
            ["ctrl+shift+home"] = "rolarInicio",
            ["ctrl+shift+end"] = "rolarFim",
            ["f11"] = "telaCheia",
            ["ctrl+shift+p"] = "paleta",
            ["ctrl+comma"] = "configuracoes",
            ["ctrl+shift+comma"] = "abrirArquivoDeConfiguracoes",
        };
        for (var i = 1; i <= 8; i++) a[$"ctrl+alt+{i}"] = $"irParaAba:{i}";
        for (var i = 1; i <= 9; i++) a[$"ctrl+shift+{i}"] = $"novaAbaPerfil:{i}";
        return a;
    }

    /// <summary>Os atalhos em vigor: os padrão com os da configuração por cima (null/"" desliga).</summary>
    public static List<(Combinacao Tecla, string Comando)> Montar(IReadOnlyDictionary<string, string?>? doUsuario)
    {
        var mapa = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in Padrao) mapa[Normalizar(k)] = v;
        if (doUsuario is not null)
            foreach (var (k, v) in doUsuario) mapa[Normalizar(k)] = v;
        var lista = new List<(Combinacao, string)>();
        foreach (var (k, v) in mapa)
            if (!string.IsNullOrWhiteSpace(v) && Combinacao.TryParse(k, out var c)) lista.Add((c, v!));
        return lista;
    }

    /// <summary>
    /// As teclas de cada comando, para mostrar na paleta e nos menus: a primeira da tabela (Ctrl+Shift+C,
    /// não o Ctrl+Insert que também copia).
    /// </summary>
    public static string? TeclasDe(IEnumerable<(Combinacao Tecla, string Comando)> atalhos, string comando) =>
        atalhos.Where(a => a.Comando == comando).Select(a => a.Tecla.ToString()).FirstOrDefault();

    private static string Normalizar(string k) => Combinacao.TryParse(k, out var c) ? c.Texto : k.Trim().ToLowerInvariant();
}

/// <summary>Uma combinação de teclas ("ctrl+shift+t", "alt+shift+plus", "f11").</summary>
public readonly record struct Combinacao(KeyModifiers Modificadores, string Tecla)
{
    public string Texto => string.Join('+', Partes());

    private IEnumerable<string> Partes()
    {
        if (Modificadores.HasFlag(KeyModifiers.Control)) yield return "ctrl";
        if (Modificadores.HasFlag(KeyModifiers.Alt)) yield return "alt";
        if (Modificadores.HasFlag(KeyModifiers.Shift)) yield return "shift";
        if (Modificadores.HasFlag(KeyModifiers.Meta)) yield return "super";
        yield return Tecla;
    }

    /// <summary>Como aparece nos menus: "Ctrl+Shift+T".</summary>
    public override string ToString() => string.Join('+', Partes().Select(p => p switch
    {
        "ctrl" => "Ctrl", "alt" => "Alt", "shift" => "Shift", "super" => "Super",
        "plus" => "+", "minus" => "-", "equal" => "=", "comma" => ",", "period" => ".",
        "pageup" => "PgUp", "pagedown" => "PgDn", "left" => "←", "right" => "→", "up" => "↑", "down" => "↓",
        _ => p.Length == 1 ? p.ToUpperInvariant() : char.ToUpperInvariant(p[0]) + p[1..],
    }));

    public static bool TryParse(string texto, out Combinacao combinacao)
    {
        combinacao = default;
        var partes = texto.Trim().ToLowerInvariant().Split('+');
        // "ctrl++" é ctrl+plus
        if (texto.EndsWith("++", StringComparison.Ordinal)) partes = [.. partes.Where(p => p != ""), "plus"];
        var mods = KeyModifiers.None;
        string? tecla = null;
        foreach (var p in partes.Select(p => p.Trim()))
        {
            switch (p)
            {
                case "ctrl" or "control": mods |= KeyModifiers.Control; break;
                case "alt": mods |= KeyModifiers.Alt; break;
                case "shift": mods |= KeyModifiers.Shift; break;
                case "super" or "meta" or "win": mods |= KeyModifiers.Meta; break;
                case "": return false;
                default:
                    if (tecla is not null) return false;
                    tecla = Sinonimo(p);
                    break;
            }
        }
        if (tecla is null || !TeclaValida(tecla)) return false;
        combinacao = new Combinacao(mods, tecla);
        return true;
    }

    private static string Sinonimo(string p) => p switch
    {
        "=" => "equal", "-" => "minus", "," => "comma", "." => "period",
        "pgup" => "pageup", "pgdn" => "pagedown", "esc" => "escape", "del" => "delete", "ins" => "insert",
        "return" => "enter", "arrowleft" => "left", "arrowright" => "right", "arrowup" => "up", "arrowdown" => "down",
        _ => p,
    };

    private static bool TeclaValida(string t) =>
        (t.Length == 1 && char.IsAsciiLetterOrDigit(t[0]))
        || (t.Length is 2 or 3 && t[0] == 'f' && int.TryParse(t[1..], out var n) && n is >= 1 and <= 24)
        || t is "plus" or "minus" or "equal" or "comma" or "period" or "tab" or "enter" or "space" or "escape"
            or "backspace" or "delete" or "insert" or "home" or "end" or "pageup" or "pagedown"
            or "left" or "right" or "up" or "down" or "slash" or "backslash" or "semicolon" or "quote"
            or "bracketleft" or "bracketright" or "backtick";

    /// <summary>
    /// Se a tecla apertada é esta. Os dígitos e os sinais valem pela posição também (PhysicalKey): com
    /// Shift o X11 pode mandar o símbolo de cima ("!" no lugar do 1).
    /// </summary>
    public bool Bate(Key key, PhysicalKey fisica, KeyModifiers mods)
    {
        if ((mods & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift | KeyModifiers.Meta)) != Modificadores)
            return false;
        return Tecla switch
        {
            "plus" => key is Key.OemPlus or Key.Add || fisica is PhysicalKey.Equal or PhysicalKey.NumPadAdd,
            "equal" => key is Key.OemPlus || fisica is PhysicalKey.Equal,
            "minus" => key is Key.OemMinus or Key.Subtract || fisica is PhysicalKey.Minus or PhysicalKey.NumPadSubtract,
            "comma" => key is Key.OemComma || fisica is PhysicalKey.Comma,
            "period" => key is Key.OemPeriod || fisica is PhysicalKey.Period,
            "slash" => key is Key.OemQuestion || fisica is PhysicalKey.Slash,
            "backslash" => key is Key.OemPipe or Key.OemBackslash || fisica is PhysicalKey.Backslash,
            "semicolon" => key is Key.OemSemicolon || fisica is PhysicalKey.Semicolon,
            "quote" => key is Key.OemQuotes || fisica is PhysicalKey.Quote,
            "bracketleft" => key is Key.OemOpenBrackets || fisica is PhysicalKey.BracketLeft,
            "bracketright" => key is Key.OemCloseBrackets || fisica is PhysicalKey.BracketRight,
            "backtick" => key is Key.OemTilde || fisica is PhysicalKey.Backquote,
            "tab" => key is Key.Tab,
            "enter" => key is Key.Enter,
            "space" => key is Key.Space,
            "escape" => key is Key.Escape,
            "backspace" => key is Key.Back,
            "delete" => key is Key.Delete,
            "insert" => key is Key.Insert,
            "home" => key is Key.Home,
            "end" => key is Key.End,
            "pageup" => key is Key.PageUp,
            "pagedown" => key is Key.PageDown,
            "left" => key is Key.Left,
            "right" => key is Key.Right,
            "up" => key is Key.Up,
            "down" => key is Key.Down,
            _ when Tecla.Length == 1 && char.IsAsciiDigit(Tecla[0]) =>
                key == Key.D0 + (Tecla[0] - '0') || key == Key.NumPad0 + (Tecla[0] - '0')
                || fisica == PhysicalKey.Digit0 + (Tecla[0] - '0'),
            _ when Tecla.Length == 1 => key == Key.A + (Tecla[0] - 'a'),
            _ when Tecla[0] == 'f' => key == Key.F1 + (int.Parse(Tecla[1..]) - 1),
            _ => false,
        };
    }
}
