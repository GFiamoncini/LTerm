using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using XTerm.Buffer;
using XTerm.Common;

namespace LTerm.Emulador;

public sealed partial class ControleDoTerminal
{
    private readonly Dictionary<uint, IBrush> _pinceis = [];

    // as cores resolvidas da linha que está sendo desenhada (reaproveitadas de uma linha para a outra)
    private uint[] _frente = [];
    private uint[] _fundo = [];
    private bool[] _fundoPadrao = [];

    /// <summary>Os trechos achados pela busca e o atual (o que Enter/Shift+Enter percorre).</summary>
    internal List<Trecho> Achados { get; set; } = [];
    internal int AchadoAtual { get; set; } = -1;

    private Trecho? _linkSobOMouse;

    private IBrush Pincel(uint argb)
    {
        if (!_pinceis.TryGetValue(argb, out var p))
        {
            p = new ImmutableSolidColorBrush(Color.FromUInt32(argb));
            if (_pinceis.Count > 4096) _pinceis.Clear();
            _pinceis[argb] = p;
        }
        return p;
    }

    private static uint Argb(int rgb) => 0xFF000000u | (uint)(rgb & 0xFFFFFF);

    private static uint Argb(Color c) => c.ToUInt32() | 0xFF000000u;

    private static uint Misturar(uint a, uint b, double t)
    {
        static uint Canal(uint x, int s) => (x >> s) & 0xFF;
        uint M(int s) => (uint)Math.Round(Canal(a, s) * (1 - t) + Canal(b, s) * t);
        return 0xFF000000u | (M(16) << 16) | (M(8) << 8) | M(0);
    }

    private static double Luminancia(uint c) =>
        (0.2126 * ((c >> 16) & 0xFF) + 0.7152 * ((c >> 8) & 0xFF) + 0.0722 * (c & 0xFF)) / 255;

    /// <summary>Quanto o último Render levou (só a montagem do desenho; os testes de desempenho olham).</summary>
    internal static double UltimoRenderMs { get; private set; }

    public override void Render(DrawingContext ctx)
    {
        var cronometro = System.Diagnostics.Stopwatch.StartNew();
        try { Desenhar(ctx); }
        finally { UltimoRenderMs = cronometro.Elapsed.TotalMilliseconds; }
    }

    private void Desenhar(DrawingContext ctx)
    {
        var corDoFundo = _esquema.CorDoFundo;
        var fundoDaJanela = Color.FromArgb((byte)Math.Round(255 * _opacidade), corDoFundo.R, corDoFundo.G, corDoFundo.B);
        ctx.FillRectangle(new ImmutableSolidColorBrush(fundoDaJanela), new Rect(Bounds.Size));
        if (_sessao is null) return;
        GarantirFontes();
        var f = _fontes!;
        var m = _sessao.Motor;
        var b = m.Buffer;
        var escala = Escala;
        var cores = m.Colors.Take();
        var padraoFundo = Argb(cores.Background);
        var padraoFrente = Argb(cores.Foreground);
        var corDoCursor = Argb(cores.Cursor);
        var selecao = Argb(_esquema.CorDaSelecao);
        // seleção clara num fundo escuro (o branco do Campbell) vai em transparência, não chapada
        var selecaoMisturada = Math.Abs(Luminancia(selecao) - Luminancia(padraoFundo)) > 0.6;
        var reverso = m.ReverseVideo;
        if (reverso) (padraoFundo, padraoFrente) = (padraoFrente, padraoFundo);

        var colunas = b.Cols;
        if (_frente.Length < colunas)
        {
            _frente = new uint[colunas];
            _fundo = new uint[colunas];
            _fundoPadrao = new bool[colunas];
        }

        // o cursor: só com o programa deixando, no fim do histórico, e aceso (pisca)
        var linhaDoCursor = b.YBase + b.Y - b.YDisp;
        var colunaDoCursor = Math.Clamp(b.X, 0, colunas - 1);
        var pisca = m.Options.CursorBlink;
        var mostraCursor = m.CursorVisible && linhaDoCursor >= 0 && linhaDoCursor < b.Rows && (!_focado || !pisca || _cursorAceso);
        var estiloDoCursor = m.Options.CursorStyle;
        var blocoCheio = mostraCursor && _focado && estiloDoCursor == CursorStyle.Block;

        // os achados que aparecem na tela
        var primeiraAbs = b.TrimmedLines + b.YDisp;
        var visiveis = new List<(Trecho T, bool Atual)>();
        for (var i = 0; i < Achados.Count; i++)
        {
            var t = Achados[i];
            if (t.Fim.Linha >= primeiraAbs && t.Ini.Linha < primeiraAbs + b.Rows) visiveis.Add((t, i == AchadoAtual));
        }

        var margem = Math.Round(_margem * escala) / escala;
        using var _ = ctx.PushTransform(Matrix.CreateTranslation(margem, margem));

        for (var linha = 0; linha < b.Rows; linha++)
        {
            var indice = b.YDisp + linha;
            if (indice >= b.Lines.Length) break;
            var bl = b.Linha(indice);
            var abs = b.TrimmedLines + indice;
            var y = linha * f.Altura;
            var n = Math.Min(bl.Length, colunas);

            for (var c = 0; c < n; c++)
            {
                var celula = bl[c];
                var a = celula.Attributes;
                var frente = Argb(cores.ResolveForeground(in a, false));
                var fundo = cores.ResolveBackground(in a) is { } bg ? Argb(bg) : padraoFundo;
                var padrao = cores.ResolveBackground(in a) is null;
                if (reverso)
                {
                    if (padrao) fundo = padraoFundo;
                    if (a.GetFgColorKind() == ColorMode.Default) frente = padraoFrente;
                }
                if (a.IsInverse())
                {
                    (frente, fundo) = (fundo, frente);
                    padrao = false;
                }
                if (a.IsDim()) frente = Misturar(frente, fundo, 0.45);
                if (a.IsInvisible()) frente = fundo;

                if (Selecao.Contem(b, abs, c))
                {
                    fundo = selecaoMisturada ? Misturar(fundo, selecao, 0.35) : selecao;
                    padrao = false;
                }
                foreach (var (t, atual) in visiveis)
                {
                    if (new Ponto(abs, c) < t.Ini || new Ponto(abs, c) > t.Fim) continue;
                    fundo = atual ? 0xFFFF9E3Bu : 0xFFE5C07Bu;
                    frente = 0xFF101010u;
                    padrao = false;
                }
                if (blocoCheio && linha == linhaDoCursor && (c == colunaDoCursor || (c == colunaDoCursor + 1 && bl[colunaDoCursor].Width == 2)))
                {
                    fundo = corDoCursor;
                    frente = Luminancia(corDoCursor) > 0.5 ? 0xFF000000u : 0xFFFFFFFFu;
                    padrao = false;
                }
                _frente[c] = frente;
                _fundo[c] = fundo;
                _fundoPadrao[c] = padrao;
            }

            // os fundos, em faixas da mesma cor
            for (var c = 0; c < n;)
            {
                if (_fundoPadrao[c]) { c++; continue; }
                var ini = c;
                var cor = _fundo[c];
                while (c < n && !_fundoPadrao[c] && _fundo[c] == cor) c++;
                ctx.FillRectangle(Pincel(cor), Faixa(ini * f.Largura, y, (c - ini) * f.Largura, f.Altura, escala));
            }

            DesenharTexto(ctx, bl, n, y, f, escala);
            DesenharEnfeites(ctx, bl, n, y, f, escala, cores);
        }

        if (_linkSobOMouse is { } link) DesenharLink(ctx, b, link, f, escala, padraoFrente);

        if (mostraCursor && !blocoCheio)
        {
            var x = colunaDoCursor * f.Largura;
            var y = linhaDoCursor * f.Altura;
            var largura = f.Largura * Math.Max(b.Linha(b.YBase + b.Y) is { } lc && colunaDoCursor < lc.Length ? lc[colunaDoCursor].Width : 1, 1);
            var px = 1 / escala;
            if (!_focado)
                ctx.DrawRectangle(null, new Pen(Pincel(corDoCursor), px), Faixa(x + px / 2, y + px / 2, largura - px, f.Altura - px, escala));
            else if (estiloDoCursor == CursorStyle.Underline)
                ctx.FillRectangle(Pincel(corDoCursor), Faixa(x, y + f.Altura - 2 * px * Math.Max(1, Math.Round(escala)), largura, 2 * px * Math.Max(1, Math.Round(escala)), escala));
            else
                ctx.FillRectangle(Pincel(corDoCursor), Faixa(x, y, Math.Max(Math.Round(f.Largura * 0.12 * escala), Math.Max(1, Math.Round(escala))) / escala, f.Altura, escala));
        }

        if (DateTime.UtcNow < _sinoAte)
            ctx.FillRectangle(new ImmutableSolidColorBrush(Color.FromUInt32(padraoFrente), 0.12), new Rect(-margem, -margem, Bounds.Width, Bounds.Height));
    }

    private static Rect Faixa(double x, double y, double w, double h, double escala)
    {
        double G(double v) => Math.Round(v * escala) / escala;
        var x0 = G(x);
        var y0 = G(y);
        return new Rect(x0, y0, Math.Max(G(x + w) - x0, 1 / escala), Math.Max(G(y + h) - y0, 1 / escala));
    }

    /// <summary>
    /// As letras da linha. As da própria fonte vão em trechos (um GlyphRun por cor e estilo, cada glifo
    /// com a largura exata da célula); as de outra fonte, um a um, centradas na célula e encolhidas se
    /// não couberem; as que o terminal desenha (caixas, blocos), à mão.
    /// </summary>
    private void DesenharTexto(DrawingContext ctx, BufferLine bl, int n, double y, Fontes f, double escala)
    {
        var trecho = new Trecho_(f, y);
        var espacos = 0;
        for (var c = 0; c < n; c++)
        {
            var celula = bl[c];
            var largura = celula.Width;
            if (largura == 0) continue;
            largura = Math.Max(largura, 1);
            var a = celula.Attributes;
            var cp = celula.CodePoint;
            if (cp is 0 or ' ' || a.IsInvisible())
            {
                if (trecho.Ativo) espacos++;
                continue;
            }

            var frente = _frente[c];
            var x = c * f.Largura;
            var conteudo = celula.Content;
            var unico = string.IsNullOrEmpty(conteudo) || conteudo.Length == (cp > 0xFFFF ? 2 : 1);

            if (unico && Desenhos.Tem(cp))
            {
                trecho.Despejar(ctx, this);
                espacos = 0;
                Desenhos.Desenhar(ctx, cp, new Rect(x, y, f.Largura * largura, f.Altura), Pincel(frente), Color.FromUInt32(frente), escala);
                continue;
            }

            if (!unico)
            {
                trecho.Despejar(ctx, this);
                espacos = 0;
                DesenharAglomerado(ctx, conteudo!, cp, x, y, largura, frente, a.IsBold(), a.IsItalic(), f);
                continue;
            }

            var negrito = a.IsBold();
            var italico = a.IsItalic();
            if (f.Glifo(cp, negrito, italico, largura == 2) is not { } g)
            {
                trecho.Despejar(ctx, this);
                espacos = 0;
                continue;
            }

            if (ReferenceEquals(g.Fonte, f.Estilo(negrito, italico)) && largura == 1)
            {
                if (!trecho.Continua(g.Fonte, frente, c - espacos))
                {
                    trecho.Despejar(ctx, this);
                    espacos = 0;
                    trecho.Comecar(g.Fonte, frente, c);
                }
                // os espaços do meio entram como glifos vazios: o trecho segue inteiro
                if (espacos > 0 && g.Fonte.TryGetGlyph(' ', out var vazio))
                    for (var i = 0; i < espacos; i++) trecho.Somar(vazio, " ", f.Largura);
                espacos = 0;
                trecho.Somar(g.Glifo, cp > 0xFFFF ? char.ConvertFromUtf32(cp) : ((char)cp).ToString(), f.Largura);
                continue;
            }

            trecho.Despejar(ctx, this);
            espacos = 0;
            DesenharAvulso(ctx, g.Fonte, g.Glifo, cp, x, y, largura, frente, f);
        }
        trecho.Despejar(ctx, this);
    }

    /// <summary>Um glifo de outra fonte (emoji, ícone, CJK), centrado na célula e encolhido se não couber.</summary>
    private void DesenharAvulso(DrawingContext ctx, IGlyphTypeface fonte, ushort glifo, int cp, double x, double y,
                                int largura, uint frente, Fontes f)
    {
        var m = fonte.Metrics;
        var s = f.Tamanho / m.DesignEmHeight;
        var avanco = fonte.GetGlyphAdvance(glifo) * s;
        var cabe = f.Largura * largura;
        var alto = (-m.Ascent + m.Descent) * s;
        var k = Math.Min(avanco > cabe * 1.02 ? cabe / avanco : 1, alto > f.Altura * 1.02 ? f.Altura / alto : 1);
        var tamanho = f.Tamanho * k;
        var baseY = y + (f.Altura - alto * k) / 2 + -m.Ascent * s * k;
        var x0 = x + (cabe - avanco * k) / 2;
        var texto = char.ConvertFromUtf32(cp);
        var run = new GlyphRun(fonte, tamanho, texto.AsMemory(), [new GlyphInfo(glifo, 0, avanco * k)], new Point(x0, baseY));
        ctx.DrawGlyphRun(Pincel(frente), run);
    }

    /// <summary>Um aglomerado (emoji com ZWJ, letra com acento combinado): precisa do shaping de verdade.</summary>
    private void DesenharAglomerado(DrawingContext ctx, string texto, int cp, double x, double y, int largura, uint frente,
                                    bool negrito, bool italico, Fontes f)
    {
        // família com ZWJ, tom de pele e bandeira: a fonte de emoji na frente, senão o shaping acha outra
        var familia = Fontes.EhEmoji(cp, largura == 2) && f.Emoji is { } emoji ? emoji.FamilyName + ", " + f.Familia : f.Familia;
        var tipo = new Typeface(familia, italico ? FontStyle.Italic : FontStyle.Normal, negrito ? FontWeight.Bold : FontWeight.Normal);
        var ft = new FormattedText(texto, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tipo, f.Tamanho, Pincel(frente));
        var cabe = f.Largura * largura;
        if (ft.Width > cabe * 1.05 && ft.Width > 0)
            ft = new FormattedText(texto, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tipo, f.Tamanho * cabe / ft.Width, Pincel(frente));
        ctx.DrawText(ft, new Point(x + (cabe - ft.Width) / 2, y + (f.Altura - ft.Height) / 2));
    }

    /// <summary>Sublinhado (os cinco estilos, na cor pedida), riscado e sobrelinha.</summary>
    private void DesenharEnfeites(DrawingContext ctx, BufferLine bl, int n, double y, Fontes f, double escala, ColorSnapshot cores)
    {
        var e = f.EspessuraDoSublinhado;
        for (var c = 0; c < n; c++)
        {
            var celula = bl[c];
            if (celula.Width == 0) continue;
            var a = celula.Attributes;
            var sublinhado = a.IsUnderline();
            var riscado = a.IsStrikethrough();
            var sobre = a.IsOverline();
            if (!sublinhado && !riscado && !sobre) continue;
            var x = c * f.Largura;
            var w = f.Largura * Math.Max(celula.Width, 1);
            var frente = _frente[c];
            if (sublinhado)
            {
                var cor = cores.ResolveUnderline(in a) is { } u ? Argb(u) : frente;
                var p = Pincel(cor);
                var yy = y + f.PosicaoDoSublinhado;
                switch (a.GetUnderlineStyle())
                {
                    case UnderlineStyle.Double:
                        ctx.FillRectangle(p, Faixa(x, yy - e, w, e, escala));
                        ctx.FillRectangle(p, Faixa(x, Math.Min(yy + e, y + f.Altura - e), w, e, escala));
                        break;
                    case UnderlineStyle.Curly:
                        Onda(ctx, p, x, w, Math.Min(yy, y + f.Altura - 2.5 * e), e);
                        break;
                    case UnderlineStyle.Dotted:
                        for (var px = x; px < x + w; px += 2 * e) ctx.FillRectangle(p, Faixa(px, yy, e, e, escala));
                        break;
                    case UnderlineStyle.Dashed:
                        ctx.FillRectangle(p, Faixa(x + w * 0.1, yy, w * 0.6, e, escala));
                        break;
                    default:
                        ctx.FillRectangle(p, Faixa(x, yy, w, e, escala));
                        break;
                }
            }
            if (riscado) ctx.FillRectangle(Pincel(frente), Faixa(x, y + f.PosicaoDoRiscado, w, e, escala));
            if (sobre) ctx.FillRectangle(Pincel(frente), Faixa(x, y, w, e, escala));
        }
    }

    private static void Onda(DrawingContext ctx, IBrush p, double x, double w, double y, double e)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x, y), false);
            var passos = Math.Max((int)(w / 2), 2);
            for (var i = 1; i <= passos; i++)
            {
                var t = (double)i / passos;
                c.LineTo(new Point(x + w * t, y + Math.Sin(t * Math.PI * 2) * e * 1.2));
            }
            c.EndFigure(false);
        }
        ctx.DrawGeometry(null, new Pen(p, e), g);
    }

    private void DesenharLink(DrawingContext ctx, TerminalBuffer b, Trecho t, Fontes f, double escala, uint cor)
    {
        var p = Pincel(cor);
        for (var abs = t.Ini.Linha; abs <= t.Fim.Linha; abs++)
        {
            var linha = (int)(abs - b.TrimmedLines - b.YDisp);
            if (linha < 0 || linha >= b.Rows) continue;
            var c0 = abs == t.Ini.Linha ? t.Ini.Coluna : 0;
            var c1 = abs == t.Fim.Linha ? t.Fim.Coluna : b.Cols - 1;
            ctx.FillRectangle(p, Faixa(c0 * f.Largura, linha * f.Altura + f.PosicaoDoSublinhado, (c1 - c0 + 1) * f.Largura, f.EspessuraDoSublinhado, escala));
        }
    }

    /// <summary>Um GlyphRun em montagem: os glifos seguidos da mesma fonte e cor.</summary>
    private struct Trecho_(Fontes f, double y)
    {
        private IGlyphTypeface? _fonte;
        private uint _cor;
        private int _inicio;
        private int _fim;
        private List<GlyphInfo>? _glifos;
        private StringBuilder? _letras;

        public readonly bool Ativo => _fonte is not null && _glifos is { Count: > 0 };

        public readonly bool Continua(IGlyphTypeface fonte, uint cor, int coluna) =>
            Ativo && ReferenceEquals(_fonte, fonte) && _cor == cor && _fim == coluna;

        public void Comecar(IGlyphTypeface fonte, uint cor, int coluna)
        {
            _fonte = fonte;
            _cor = cor;
            _inicio = coluna;
            _fim = coluna;
            _glifos ??= [];
            _letras ??= new StringBuilder();
            _glifos.Clear();
            _letras.Clear();
        }

        public void Somar(ushort glifo, string letra, double avanco)
        {
            _glifos!.Add(new GlyphInfo(glifo, _letras!.Length, avanco));
            _letras.Append(letra);
            _fim++;
        }

        public void Despejar(DrawingContext ctx, ControleDoTerminal dono)
        {
            if (!Ativo) { _fonte = null; return; }
            var run = new GlyphRun(_fonte!, f.Tamanho, _letras!.ToString().AsMemory(), _glifos!.ToArray(),
                new Point(_inicio * f.Largura, y + f.Base));
            ctx.DrawGlyphRun(dono.Pincel(_cor), run);
            _fonte = null;
            _glifos!.Clear();
            _letras.Clear();
        }
    }
}
