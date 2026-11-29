using System.Text;
using XTerm.Buffer;

namespace LTerm.Emulador;

/// <summary>
/// Um ponto do texto: a linha contada desde o começo da sessão (as que já saíram do histórico também
/// contam, então o ponto não anda quando o histórico enche) e a coluna.
/// </summary>
public readonly record struct Ponto(long Linha, int Coluna) : IComparable<Ponto>
{
    public int CompareTo(Ponto outro) => Linha != outro.Linha ? Linha.CompareTo(outro.Linha) : Coluna.CompareTo(outro.Coluna);
    public static bool operator <(Ponto a, Ponto b) => a.CompareTo(b) < 0;
    public static bool operator >(Ponto a, Ponto b) => a.CompareTo(b) > 0;
    public static bool operator <=(Ponto a, Ponto b) => a.CompareTo(b) <= 0;
    public static bool operator >=(Ponto a, Ponto b) => a.CompareTo(b) >= 0;
}

public enum ModoDeSelecao { Normal, Palavra, Linha, Bloco }

/// <summary>
/// A seleção do painel: arrastar marca de célula a célula, dois cliques a palavra (caminhos e endereços
/// inteiros, como no GNOME), três a linha, e Alt+arrastar um retângulo. O texto copiado sai sem os
/// espaços do fim de cada linha, e a linha que o terminal quebrou por falta de largura volta inteira.
/// </summary>
public sealed class Selecao
{
    // o que separa palavras no duplo clique; ponto, barra, dois-pontos e hífen ficam na palavra
    internal const string Separadores = " \t\"'`()[]{}<>|,;│┃";

    private Ponto _ancoraIni, _ancoraFim, _ponta;
    private ModoDeSelecao _modo;

    public bool Ativa { get; private set; }

    public ModoDeSelecao Modo => _modo;

    public event Action? Mudou;

    public static long Absoluta(TerminalBuffer b, int indice) => b.TrimmedLines + indice;

    public static int Indice(TerminalBuffer b, long absoluta) => (int)(absoluta - b.TrimmedLines);

    public void Iniciar(TerminalBuffer b, Ponto p, ModoDeSelecao modo)
    {
        _modo = modo;
        (_ancoraIni, _ancoraFim) = Expandir(b, p, modo);
        _ponta = p;
        Ativa = modo is ModoDeSelecao.Palavra or ModoDeSelecao.Linha;
        Mudou?.Invoke();
    }

    public void Estender(TerminalBuffer b, Ponto p)
    {
        if (p == _ponta && Ativa) return;
        _ponta = p;
        Ativa = true;
        Mudou?.Invoke();
    }

    public void Limpar()
    {
        if (!Ativa) return;
        Ativa = false;
        Mudou?.Invoke();
    }

    public void SelecionarTudo(TerminalBuffer b)
    {
        _modo = ModoDeSelecao.Normal;
        _ancoraIni = _ancoraFim = new Ponto(Absoluta(b, 0), 0);
        _ponta = new Ponto(Absoluta(b, b.Lines.Length - 1), b.Cols - 1);
        Ativa = true;
        Mudou?.Invoke();
    }

    /// <summary>Seleciona um trecho exato (a busca usa).</summary>
    public void Marcar(Ponto ini, Ponto fim)
    {
        _modo = ModoDeSelecao.Normal;
        _ancoraIni = _ancoraFim = ini;
        _ponta = fim;
        Ativa = true;
        Mudou?.Invoke();
    }

    /// <summary>O começo e o fim (inclusive) da seleção, em ordem.</summary>
    public (Ponto Ini, Ponto Fim) Intervalo(TerminalBuffer b)
    {
        if (_modo == ModoDeSelecao.Bloco)
        {
            var (l0, l1) = (Math.Min(_ancoraIni.Linha, _ponta.Linha), Math.Max(_ancoraIni.Linha, _ponta.Linha));
            var (c0, c1) = (Math.Min(_ancoraIni.Coluna, _ponta.Coluna), Math.Max(_ancoraIni.Coluna, _ponta.Coluna));
            return (new Ponto(l0, c0), new Ponto(l1, c1));
        }
        var (pIni, pFim) = Expandir(b, _ponta, _modo);
        var ini = pIni < _ancoraIni ? pIni : _ancoraIni;
        var fim = pFim > _ancoraFim ? pFim : _ancoraFim;
        return (ini, fim);
    }

    public bool Contem(TerminalBuffer b, long linha, int coluna)
    {
        if (!Ativa) return false;
        var (ini, fim) = Intervalo(b);
        if (linha < ini.Linha || linha > fim.Linha) return false;
        if (_modo == ModoDeSelecao.Bloco) return coluna >= ini.Coluna && coluna <= fim.Coluna;
        var p = new Ponto(linha, coluna);
        return p >= ini && p <= fim;
    }

    public string Texto(TerminalBuffer b)
    {
        if (!Ativa) return "";
        var (ini, fim) = Intervalo(b);
        var primeira = Math.Max(Indice(b, ini.Linha), 0);
        var ultima = Math.Min(Indice(b, fim.Linha), b.Lines.Length - 1);
        var texto = new StringBuilder();
        for (var i = primeira; i <= ultima; i++)
        {
            var linha = b.Linha(i);
            var c0 = _modo == ModoDeSelecao.Bloco || i == Indice(b, ini.Linha) ? ini.Coluna : 0;
            var c1 = _modo == ModoDeSelecao.Bloco || i == Indice(b, fim.Linha) ? fim.Coluna : b.Cols - 1;
            var trecho = TextoDaLinha(linha, c0, c1);
            var continua = _modo != ModoDeSelecao.Bloco && i < ultima && i + 1 < b.Lines.Length && b.Linha(i + 1).IsWrapped
                           && c1 >= linha.Length - 1;
            texto.Append(continua ? trecho : trecho.TrimEnd(' '));
            if (i < ultima && !continua) texto.Append('\n');
        }
        return texto.ToString();
    }

    /// <summary>O texto das células, de c0 a c1 (inclusive); a metade de trás de um caractere largo não conta.</summary>
    internal static string TextoDaLinha(BufferLine linha, int c0, int c1)
    {
        var s = new StringBuilder();
        c1 = Math.Min(c1, linha.Length - 1);
        for (var c = Math.Max(c0, 0); c <= c1; c++)
        {
            var celula = linha[c];
            if (celula.Width == 0)
            {
                // a coluna pedida caiu na metade de trás: o caractere vem da célula anterior
                if (c == c0 && c > 0 && linha[c - 1].Width == 2) s.Append(Conteudo(linha[c - 1]));
                continue;
            }
            s.Append(Conteudo(celula));
        }
        return s.ToString();
    }

    internal static string Conteudo(BufferCell c) =>
        !string.IsNullOrEmpty(c.Content) ? c.Content : c.CodePoint > 0 ? char.ConvertFromUtf32(c.CodePoint) : " ";

    /// <summary>A palavra ou a linha (lógica: com as continuações) em volta do ponto.</summary>
    private static (Ponto, Ponto) Expandir(TerminalBuffer b, Ponto p, ModoDeSelecao modo)
    {
        switch (modo)
        {
            case ModoDeSelecao.Linha:
            {
                var i = Math.Clamp(Indice(b, p.Linha), 0, Math.Max(b.Lines.Length - 1, 0));
                var ini = i;
                while (ini > 0 && b.Linha(ini).IsWrapped) ini--;
                var fim = i;
                while (fim + 1 < b.Lines.Length && b.Linha(fim + 1).IsWrapped) fim++;
                return (new Ponto(Absoluta(b, ini), 0), new Ponto(Absoluta(b, fim), b.Cols - 1));
            }
            case ModoDeSelecao.Palavra:
            {
                if (EhSeparador(b, p)) return (p, p);
                var ini = p;
                while (Anterior(b, ini) is { } a && !EhSeparador(b, a)) ini = a;
                var fim = p;
                while (Proxima(b, fim) is { } d && !EhSeparador(b, d)) fim = d;
                return (ini, fim);
            }
            default:
                return (p, p);
        }
    }

    private static bool EhSeparador(TerminalBuffer b, Ponto p)
    {
        var i = Indice(b, p.Linha);
        if (i < 0 || i >= b.Lines.Length) return true;
        var linha = b.Linha(i);
        if (p.Coluna < 0 || p.Coluna >= linha.Length) return true;
        var celula = linha[p.Coluna];
        if (celula.Width == 0) return p.Coluna == 0 || EhSeparador(b, p with { Coluna = p.Coluna - 1 });
        var s = Conteudo(celula);
        return s.Length == 1 && Separadores.Contains(s[0]);
    }

    // a célula de antes e a de depois, passando para a linha de cima/baixo quando ela é continuação
    private static Ponto? Anterior(TerminalBuffer b, Ponto p)
    {
        if (p.Coluna > 0) return p with { Coluna = p.Coluna - 1 };
        var i = Indice(b, p.Linha);
        return i > 0 && b.Linha(i).IsWrapped ? new Ponto(p.Linha - 1, b.Cols - 1) : null;
    }

    private static Ponto? Proxima(TerminalBuffer b, Ponto p)
    {
        if (p.Coluna < b.Cols - 1) return p with { Coluna = p.Coluna + 1 };
        var i = Indice(b, p.Linha);
        return i + 1 < b.Lines.Length && b.Linha(i + 1).IsWrapped ? new Ponto(p.Linha + 1, 0) : null;
    }
}

internal static class ExtensoesDoBuffer
{
    /// <summary>A linha i do buffer; quem chama garante que existe.</summary>
    public static BufferLine Linha(this TerminalBuffer b, int i) =>
        b.GetLine(i) ?? throw new ArgumentOutOfRangeException(nameof(i), i, "linha fora do buffer");
}
