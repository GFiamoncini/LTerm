using System.Text;
using System.Text.RegularExpressions;
using XTerm.Buffer;

namespace LTerm.Emulador;

/// <summary>Um trecho achado no texto: do começo ao fim, inclusive.</summary>
public readonly record struct Trecho(Ponto Ini, Ponto Fim);

/// <summary>
/// Uma linha lógica: as linhas do buffer que o terminal quebrou por falta de largura, juntas, com cada
/// caractere do texto apontando para a célula de onde veio.
/// </summary>
internal sealed class LinhaLogica
{
    public readonly StringBuilder Texto = new();
    public readonly List<Ponto> Celulas = [];

    public static LinhaLogica Montar(TerminalBuffer b, int primeira, out int ultima)
    {
        var l = new LinhaLogica();
        ultima = primeira;
        for (var i = primeira; i < b.Lines.Length; i++)
        {
            if (i > primeira && !b.Linha(i).IsWrapped) break;
            ultima = i;
            var linha = b.Linha(i);
            var abs = Selecao.Absoluta(b, i);
            for (var c = 0; c < linha.Length; c++)
            {
                var celula = linha[c];
                if (celula.Width == 0) continue;
                var s = Selecao.Conteudo(celula);
                foreach (var ch in s)
                {
                    l.Texto.Append(ch);
                    l.Celulas.Add(new Ponto(abs, c));
                }
                // o caractere largo ocupa duas células: o fim do trecho aponta para a segunda
                if (celula.Width == 2 && s.Length > 0) l.Celulas[^1] = new Ponto(abs, c + 1);
            }
        }
        return l;
    }

    /// <summary>A primeira linha do buffer da linha lógica que contém a linha i.</summary>
    public static int Comeco(TerminalBuffer b, int i)
    {
        while (i > 0 && b.Linha(i).IsWrapped) i--;
        return i;
    }

    public Trecho TrechoDe(int ini, int comprimento)
    {
        var a = Celulas[ini];
        var f = Celulas[ini + comprimento - 1];
        return new Trecho(new Ponto(a.Linha, PrimeiraCelula(ini)), f);
    }

    // o começo de um caractere largo é a célula da esquerda
    private int PrimeiraCelula(int indice) => Celulas[indice].Coluna;
}

public static class Busca
{
    public const int Limite = 5000;

    /// <summary>
    /// Todos os trechos com o texto, do começo do histórico ao fim. Sem maiúsculas no que se busca, a
    /// caixa não importa (como no "smartcase" do vim).
    /// </summary>
    public static List<Trecho> Achar(TerminalBuffer b, string busca)
    {
        var achados = new List<Trecho>();
        if (string.IsNullOrEmpty(busca)) return achados;
        var comparacao = busca.Any(char.IsUpper) ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        for (var i = 0; i < b.Lines.Length && achados.Count < Limite;)
        {
            var l = LinhaLogica.Montar(b, i, out var ultima);
            var texto = l.Texto.ToString();
            var pos = 0;
            while ((pos = texto.IndexOf(busca, pos, comparacao)) >= 0 && achados.Count < Limite)
            {
                achados.Add(l.TrechoDe(pos, busca.Length));
                pos += Math.Max(busca.Length, 1);
            }
            i = ultima + 1;
        }
        return achados;
    }
}

/// <summary>Os endereços no texto que o Ctrl+clique abre.</summary>
public static partial class Links
{
    [GeneratedRegex(@"(?:https?|ftp|file)://[^\s""'<>`│]+|mailto:[^\s""'<>`]+|www\.[^\s""'<>`│]+", RegexOptions.IgnoreCase)]
    private static partial Regex Endereco();

    /// <summary>O endereço que passa pela célula (linha do buffer, coluna), se há um.</summary>
    public static (string Url, Trecho Trecho)? Em(TerminalBuffer b, int indice, int coluna)
    {
        if (indice < 0 || indice >= b.Lines.Length) return null;

        // o link de verdade (OSC 8), que o programa marcou
        var linha = b.Linha(indice);
        if (linha.HasLinks && linha.TryGetLinkAt(coluna, out var marcado) && !string.IsNullOrEmpty(marcado.Url))
        {
            var abs = Selecao.Absoluta(b, indice);
            return (marcado.Url, new Trecho(new Ponto(abs, marcado.Column), new Ponto(abs, Math.Max(marcado.EndColumn - 1, marcado.Column))));
        }

        var comeco = LinhaLogica.Comeco(b, indice);
        var l = LinhaLogica.Montar(b, comeco, out _);
        var alvo = new Ponto(Selecao.Absoluta(b, indice), coluna);
        foreach (Match m in Endereco().Matches(l.Texto.ToString()))
        {
            var url = m.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', ']', '}', '\'', '"');
            // o parêntese de fechar só sai se ele não fecha um aberto no próprio endereço (Wikipedia)
            if (m.Value.Length > url.Length && m.Value[url.Length] == ')' && url.Contains('(')) url += ")";
            if (url.Length == 0) continue;
            var t = l.TrechoDe(m.Index, url.Length);
            if (alvo >= t.Ini && alvo <= t.Fim)
                return (url.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + url : url, t);
        }
        return null;
    }

    /// <summary>Só abre o que é seguro abrir com um clique: web, e-mail e arquivo.</summary>
    public static bool PodeAbrir(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "ftp" or "mailto" or "file";
}
