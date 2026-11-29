using Avalonia.Media;

namespace LTerm.Emulador;

/// <summary>
/// As fontes de um painel e as medidas da célula. A família pedida é uma lista ("FiraCode Nerd Font
/// Mono, monospace"): vale a primeira monoespaçada que existir. Caractere que ela não tem (emoji, ícone,
/// CJK) é procurado, um a um, nas fontes do sistema.
/// </summary>
internal sealed class Fontes
{
    public IGlyphTypeface Normal { get; }
    public IGlyphTypeface Negrito { get; }
    public IGlyphTypeface Italico { get; }
    public IGlyphTypeface NegritoItalico { get; }
    public string Familia { get; }
    public double Tamanho { get; }

    /// <summary>Largura e altura da célula, já no grão dos pixels da tela.</summary>
    public double Largura { get; }
    public double Altura { get; }

    /// <summary>Do alto da célula até a linha de base.</summary>
    public double Base { get; }
    public double PosicaoDoSublinhado { get; }
    public double EspessuraDoSublinhado { get; }
    public double PosicaoDoRiscado { get; }

    private readonly Dictionary<(int, int), (IGlyphTypeface, ushort)?> _reservas = [];

    public Fontes(string familias, double tamanho, double alturaDaLinha, double escala)
    {
        Tamanho = tamanho;
        (Familia, Normal) = Escolher(familias);
        Negrito = Variante(Familia, FontWeight.Bold, FontStyle.Normal) ?? Normal;
        Italico = Variante(Familia, FontWeight.Normal, FontStyle.Italic) ?? Normal;
        NegritoItalico = Variante(Familia, FontWeight.Bold, FontStyle.Italic) ?? Negrito;

        var m = Normal.Metrics;
        var s = tamanho / m.DesignEmHeight;
        var avanco = Normal.TryGetGlyph('M', out var g) ? Normal.GetGlyphAdvance(g) * s : tamanho * 0.6;
        var alto = (-m.Ascent + m.Descent) * s;
        var natural = (-m.Ascent + m.Descent + m.LineGap) * s;

        // no grão dos pixels: largura arredondada (as letras não se afastam nem se acavalam) e altura
        // para cima (nada corta). Com escala fracionária, o grão é o pixel físico
        escala = escala > 0 ? escala : 1;
        Largura = Math.Max(Math.Round(avanco * escala), 1) / escala;
        Altura = Math.Max(Math.Ceiling(natural * alturaDaLinha * escala), 1) / escala;
        Base = Math.Round(((Altura - alto) / 2 + -m.Ascent * s) * escala) / escala;
        EspessuraDoSublinhado = Math.Max(Math.Round(Math.Max(m.UnderlineThickness * s, 1) * escala), 1) / escala;
        PosicaoDoSublinhado = Math.Min(Base + Math.Max(-m.UnderlinePosition * s, EspessuraDoSublinhado), Altura - EspessuraDoSublinhado);
        PosicaoDoRiscado = Base - (m.StrikethroughPosition != 0 ? -m.StrikethroughPosition * s : alto * 0.3);
    }

    public IGlyphTypeface Estilo(bool negrito, bool italico) =>
        negrito ? (italico ? NegritoItalico : Negrito) : (italico ? Italico : Normal);

    /// <summary>A fonte e o glifo do caractere: da própria, se ela tem; senão da que o sistema indicar.</summary>
    /// <param name="largo">O motor deu duas células ao caractere: é emoji (ou CJK), não o símbolo de texto.</param>
    public (IGlyphTypeface Fonte, ushort Glifo)? Glifo(int cp, bool negrito, bool italico, bool largo = false)
    {
        var propria = Estilo(negrito, italico);
        if (propria.TryGetGlyph((uint)cp, out var g) && g != 0) return (propria, g);
        var chave = (cp, (negrito ? 1 : 0) | (italico ? 2 : 0) | (largo ? 4 : 0));
        if (_reservas.TryGetValue(chave, out var guardado)) return guardado;

        (IGlyphTypeface, ushort)? achado = null;
        if (Normal.TryGetGlyph((uint)cp, out g) && g != 0) achado = (Normal, g);
        // emoji vai na fonte de emoji colorida, como o VTE faz: sem pedir, o fontconfig acha o Symbola
        // (preto e branco) antes dela
        else if (EhEmoji(cp, largo) && Emoji is { } emoji && emoji.TryGetGlyph((uint)cp, out g) && g != 0) achado = (emoji, g);
        else
        {
            var estilo = italico ? FontStyle.Italic : FontStyle.Normal;
            var peso = negrito ? FontWeight.Bold : FontWeight.Normal;
            // primeiro pela família monoespaçada (o CJK vem da Noto Sans Mono CJK), depois por qualquer uma
            foreach (var familia in new FontFamily?[] { new("monospace"), null })
            {
                if (FontManager.Current.TryMatchCharacter(cp, estilo, peso, FontStretch.Normal, familia, null, out var tf)
                    && tf.GlyphTypeface.TryGetGlyph((uint)cp, out g) && g != 0)
                {
                    achado = (tf.GlyphTypeface, g);
                    break;
                }
            }
        }
        _reservas[chave] = achado;
        return achado;
    }

    // da instância, não estático: a fonte vem do FontManager da aplicação, e guardada além dela (os testes
    // sobem uma aplicação por classe) aponta para memória nativa que já foi liberada
    private IGlyphTypeface? _emoji;
    private bool _emojiProcurado;

    /// <summary>A fonte de emoji colorida do sistema (Noto Color Emoji, ou a que o alias "emoji" indicar).</summary>
    internal IGlyphTypeface? Emoji
    {
        get
        {
            if (_emojiProcurado) return _emoji;
            _emojiProcurado = true;
            foreach (var nome in new[] { "Noto Color Emoji", "Twemoji", "JoyPixels", "emoji" })
                if (FontManager.Current.TryGetGlyphTypeface(new Typeface(nome), out var gt) && gt.TryGetGlyph(0x1F600, out var g) && g != 0)
                    return _emoji = gt;
            return null;
        }
    }

    /// <summary>Os pictogramas: a faixa dos emoji, as bandeiras e os símbolos que o motor deu como largos.</summary>
    internal static bool EhEmoji(int cp, bool largo) =>
        cp is (>= 0x1F000 and <= 0x1FAFF) or (>= 0x1F1E6 and <= 0x1F1FF)
        || (largo && cp is (>= 0x2300 and <= 0x23FF) or (>= 0x2600 and <= 0x27BF) or (>= 0x2B00 and <= 0x2BFF));

    /// <summary>A primeira família da lista que existe e é monoespaçada; sem nenhuma, a monospace do sistema.</summary>
    internal static (string, IGlyphTypeface) Escolher(string familias)
    {
        foreach (var nome in familias.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Append("monospace"))
        {
            if (!FontManager.Current.TryGetGlyphTypeface(new Typeface(nome), out var gt)) continue;
            // o fontconfig devolve outra família quando não acha a pedida; só "monospace" pode mudar de nome
            if (nome != "monospace" && !gt.FamilyName.Equals(nome, StringComparison.OrdinalIgnoreCase)) continue;
            if (Monoespacada(gt)) return (gt.FamilyName, gt);
        }
        var reserva = new Typeface(FontFamily.Default).GlyphTypeface;
        return (reserva.FamilyName, reserva);
    }

    internal static bool Monoespacada(IGlyphTypeface gt)
    {
        if (!gt.TryGetGlyph('i', out var i) || !gt.TryGetGlyph('M', out var m)) return false;
        return Math.Abs(gt.GetGlyphAdvance(i) - gt.GetGlyphAdvance(m)) < 1;
    }

    private static IGlyphTypeface? Variante(string familia, FontWeight peso, FontStyle estilo) =>
        FontManager.Current.TryGetGlyphTypeface(new Typeface(familia, estilo, peso), out var gt) ? gt : null;

    /// <summary>As famílias monoespaçadas instaladas, para a tela de configurações.</summary>
    public static List<string> Monoespacadas()
    {
        var lista = new List<string>();
        foreach (var f in FontManager.Current.SystemFonts)
        {
            try
            {
                if (FontManager.Current.TryGetGlyphTypeface(new Typeface(f), out var gt) && Monoespacada(gt)) lista.Add(f.Name);
            }
            catch (Exception)
            {
                // fonte quebrada no sistema: fica fora da lista
            }
        }
        return lista.Distinct().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
