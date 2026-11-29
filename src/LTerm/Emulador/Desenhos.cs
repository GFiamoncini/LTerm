using Avalonia;
using Avalonia.Media;

namespace LTerm.Emulador;

/// <summary>
/// Os caracteres que o terminal desenha à mão em vez de pedir à fonte: linhas de caixa (─│┌┼═╬…),
/// blocos (█▀▄▌░…), braille (os gráficos do btop) e os separadores do Powerline. Pela fonte eles saem
/// com frestas entre uma linha e a outra, porque a célula é mais alta que o desenho da letra; aqui
/// cada um ocupa a célula inteira e emenda com o vizinho.
/// </summary>
internal static class Desenhos
{
    public static bool Tem(int cp) =>
        cp is (>= 0x2500 and <= 0x259F) or (>= 0x2800 and <= 0x28FF) or (>= 0xE0B0 and <= 0xE0BF and not 0xE0B9 and not 0xE0BB and not 0xE0BD and not 0xE0BF);

    // braços de cada caractere de 2500 a 257F: esquerda, direita, cima, baixo (0 nada, 1 fino, 2 grosso,
    // 3 duplo). Letras marcam os especiais: t/T tracejado triplo fino/grosso, q/Q quádruplo, w/W duplo,
    // a curva (arco) e x as diagonais
    private static readonly string[] Bracos =
    [
        "1100", "2200", "0011", "0022", "t1100", "T2200", "t0011", "T0022", "q1100", "Q2200", "q0011", "Q0022",
        "0101", "0201", "0102", "0202", "1001", "2001", "1002", "2002", "0110", "0210", "0120", "0220",
        "1010", "2010", "1020", "2020", "0111", "0211", "0121", "0112", "0122", "0221", "0212", "0222",
        "1011", "2011", "1021", "1012", "1022", "2021", "2012", "2022", "1101", "2101", "1201", "2201",
        "1102", "2102", "1202", "2202", "1110", "2110", "1210", "2210", "1120", "2120", "1220", "2220",
        "1111", "2111", "1211", "2211", "1121", "1112", "1122", "2121", "1221", "2112", "1212", "2221",
        "2212", "2122", "1222", "2222", "w1100", "W2200", "w0011", "W0022", "3300", "0033", "0301", "0103",
        "0303", "3001", "1003", "3003", "0310", "0130", "0330", "3010", "1030", "3030", "0311", "0133",
        "0333", "3011", "1033", "3033", "3301", "1103", "3303", "3310", "1130", "3330", "3311", "1133",
        "3333", "a0101", "a1001", "a1010", "a0110", "x1", "x2", "x3", "1000", "0010", "0100", "0001",
        "2000", "0020", "0200", "0002", "1200", "0012", "2100", "0021",
    ];

    public static void Desenhar(DrawingContext ctx, int cp, Rect r, IBrush cor, Color corSolida, double escala)
    {
        if (cp is >= 0x2500 and <= 0x257F) Caixa(ctx, Bracos[cp - 0x2500], r, cor, escala);
        else if (cp is >= 0x2580 and <= 0x259F) Bloco(ctx, cp, r, cor, corSolida, escala);
        else if (cp is >= 0x2800 and <= 0x28FF) Braille(ctx, cp - 0x2800, r, cor, escala);
        else Powerline(ctx, cp, r, cor, escala);
    }

    private static double G(double v, double escala) => Math.Round(v * escala) / escala;

    private static void Caixa(DrawingContext ctx, string codigo, Rect r, IBrush cor, double escala)
    {
        var px = 1 / escala;
        var fino = Math.Max(G(r.Height / 18, escala), px);
        var grosso = Math.Max(G(fino * 2, escala), 2 * px);
        var vao = Math.Max(G(fino * 1.5, escala), 2 * px);
        var cx = G(r.X + r.Width / 2 - fino / 2, escala);
        var cy = G(r.Y + r.Height / 2 - fino / 2, escala);
        var mx = cx + fino / 2; // o meio de verdade
        var my = cy + fino / 2;

        char especial = char.IsLetter(codigo[0]) ? codigo[0] : ' ';
        var b = especial == ' ' ? codigo : codigo[1..];

        if (especial == 'a') { Arco(ctx, b, r, mx, my, fino, cor); return; }
        if (especial == 'x') { Diagonal(ctx, b[0], r, fino, cor); return; }

        int E = b[0] - '0', D = b[1] - '0', C = b[2] - '0', B = b[3] - '0';
        double Esp(int peso) => peso == 2 ? grosso : fino;

        if (especial is 't' or 'T' or 'q' or 'Q' or 'w' or 'W')
        {
            var partes = especial is 't' or 'T' ? 3 : especial is 'q' or 'Q' ? 4 : 2;
            var e = especial is 'T' or 'Q' or 'W' ? grosso : fino;
            var horizontal = E > 0;
            var total = horizontal ? r.Width : r.Height;
            var passo = total / partes;
            for (var i = 0; i < partes; i++)
            {
                var ini = i * passo + passo * 0.15;
                var tam = passo * 0.7;
                ctx.FillRectangle(cor, horizontal
                    ? new Rect(G(r.X + ini, escala), G(my - e / 2, escala), Math.Max(G(tam, escala), px), e)
                    : new Rect(G(mx - e / 2, escala), G(r.Y + ini, escala), e, Math.Max(G(tam, escala), px)));
            }
            return;
        }

        // o quanto cada braço passa do meio para emendar com o braço que cruza
        var largV = Math.Max(Esp(C), Esp(B)) / 2;
        var largH = Math.Max(Esp(E), Esp(D)) / 2;
        if (C == 3 || B == 3) largV = vao + fino / 2;
        if (E == 3 || D == 3) largH = vao + fino / 2;

        // braços simples (fino e grosso)
        if (E is 1 or 2) ctx.FillRectangle(cor, Retangulo(r.X, my - Esp(E) / 2, mx + largV, my + Esp(E) / 2, escala));
        if (D is 1 or 2) ctx.FillRectangle(cor, Retangulo(mx - largV, my - Esp(D) / 2, r.Right, my + Esp(D) / 2, escala));
        if (C is 1 or 2) ctx.FillRectangle(cor, Retangulo(mx - Esp(C) / 2, r.Y, mx + Esp(C) / 2, my + largH, escala));
        if (B is 1 or 2) ctx.FillRectangle(cor, Retangulo(mx - Esp(B) / 2, my - largH, mx + Esp(B) / 2, r.Bottom, escala));

        // braços duplos: duas linhas, que dobram juntas nos cantos e se abrem para o braço que chega
        var temC = C > 0;
        var temB = B > 0;
        var temE = E > 0;
        var temD = D > 0;
        double a = vao, f = fino / 2;
        if (E == 3)
        {
            ctx.FillRectangle(cor, Retangulo(r.X, my - a - f, mx + (temC ? -a : a) + f, my - a + f, escala));
            ctx.FillRectangle(cor, Retangulo(r.X, my + a - f, mx + (temB ? -a : a) + f, my + a + f, escala));
        }
        if (D == 3)
        {
            ctx.FillRectangle(cor, Retangulo(mx + (temC ? a : -a) - f, my - a - f, r.Right, my - a + f, escala));
            ctx.FillRectangle(cor, Retangulo(mx + (temB ? a : -a) - f, my + a - f, r.Right, my + a + f, escala));
        }
        if (C == 3)
        {
            ctx.FillRectangle(cor, Retangulo(mx - a - f, r.Y, mx - a + f, my + (temE ? -a : a) + f, escala));
            ctx.FillRectangle(cor, Retangulo(mx + a - f, r.Y, mx + a + f, my + (temD ? -a : a) + f, escala));
        }
        if (B == 3)
        {
            ctx.FillRectangle(cor, Retangulo(mx - a - f, my + (temE ? a : -a) - f, mx - a + f, r.Bottom, escala));
            ctx.FillRectangle(cor, Retangulo(mx + a - f, my + (temD ? a : -a) - f, mx + a + f, r.Bottom, escala));
        }
    }

    private static Rect Retangulo(double x0, double y0, double x1, double y1, double escala)
    {
        x0 = G(x0, escala); y0 = G(y0, escala); x1 = G(x1, escala); y1 = G(y1, escala);
        var px = 1 / escala;
        return new Rect(x0, y0, Math.Max(x1 - x0, px), Math.Max(y1 - y0, px));
    }

    private static void Arco(DrawingContext ctx, string b, Rect r, double mx, double my, double fino, IBrush cor)
    {
        var raio = Math.Min(r.Width, r.Height) / 2;
        bool direita = b[1] == '1', baixo = b[3] == '1';
        var ponta1 = new Point(mx, baixo ? r.Bottom : r.Top);
        var ponta2 = new Point(direita ? r.Right : r.Left, my);
        var antes = new Point(mx, my + (baixo ? raio : -raio));
        var depois = new Point(mx + (direita ? raio : -raio), my);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(ponta1, false);
            c.LineTo(antes);
            var horario = (direita && baixo) || (!direita && !baixo);
            c.ArcTo(depois, new Size(raio, raio), 0, false, horario ? SweepDirection.Clockwise : SweepDirection.CounterClockwise);
            c.LineTo(ponta2);
            c.EndFigure(false);
        }
        ctx.DrawGeometry(null, new Pen(cor, fino), g);
    }

    private static void Diagonal(DrawingContext ctx, char qual, Rect r, double fino, IBrush cor)
    {
        var pen = new Pen(cor, fino * 1.2);
        if (qual is '1' or '3') ctx.DrawLine(pen, r.BottomLeft, r.TopRight);
        if (qual is '2' or '3') ctx.DrawLine(pen, r.TopLeft, r.BottomRight);
    }

    private static void Bloco(DrawingContext ctx, int cp, Rect r, IBrush cor, Color corSolida, double escala)
    {
        double w = r.Width, h = r.Height;
        void Parte(double x0, double y0, double x1, double y1) =>
            ctx.FillRectangle(cor, Retangulo(r.X + w * x0, r.Y + h * y0, r.X + w * x1, r.Y + h * y1, escala));

        switch (cp)
        {
            case 0x2580: Parte(0, 0, 1, 0.5); break;
            case >= 0x2581 and <= 0x2588: Parte(0, 1 - (cp - 0x2580) / 8.0, 1, 1); break;
            case >= 0x2589 and <= 0x258F: Parte(0, 0, (0x2590 - cp) / 8.0, 1); break;
            case 0x2590: Parte(0.5, 0, 1, 1); break;
            case 0x2591 or 0x2592 or 0x2593:
                var alfa = cp == 0x2591 ? 0.25 : cp == 0x2592 ? 0.5 : 0.75;
                ctx.FillRectangle(new SolidColorBrush(corSolida, alfa), r);
                break;
            case 0x2594: Parte(0, 0, 1, 1 / 8.0); break;
            case 0x2595: Parte(7 / 8.0, 0, 1, 1); break;
            default:
                // os quadrantes: bits sup-esq, sup-dir, inf-esq, inf-dir
                var q = cp switch
                {
                    0x2596 => 0b0010, 0x2597 => 0b0001, 0x2598 => 0b1000, 0x2599 => 0b1011,
                    0x259A => 0b1001, 0x259B => 0b1110, 0x259C => 0b1101, 0x259D => 0b0100,
                    0x259E => 0b0110, 0x259F => 0b0111, _ => 0,
                };
                if ((q & 0b1000) != 0) Parte(0, 0, 0.5, 0.5);
                if ((q & 0b0100) != 0) Parte(0.5, 0, 1, 0.5);
                if ((q & 0b0010) != 0) Parte(0, 0.5, 0.5, 1);
                if ((q & 0b0001) != 0) Parte(0.5, 0.5, 1, 1);
                break;
        }
    }

    private static void Braille(DrawingContext ctx, int bits, Rect r, IBrush cor, double escala)
    {
        // os 8 pontos, em duas colunas de quatro
        ReadOnlySpan<(int Col, int Lin)> pontos = [(0, 0), (0, 1), (0, 2), (1, 0), (1, 1), (1, 2), (0, 3), (1, 3)];
        var lado = Math.Max(G(Math.Min(r.Width / 4, r.Height / 8), escala), 1 / escala);
        for (var i = 0; i < 8; i++)
        {
            if ((bits & (1 << i)) == 0) continue;
            var (c, l) = pontos[i];
            var x = r.X + r.Width * (c == 0 ? 0.3 : 0.7) - lado / 2;
            var y = r.Y + r.Height * (0.125 + l * 0.25) - lado / 2;
            ctx.FillRectangle(cor, new Rect(G(x, escala), G(y, escala), lado, lado));
        }
    }

    private static void Powerline(DrawingContext ctx, int cp, Rect r, IBrush cor, double escala)
    {
        var g = new StreamGeometry();
        var cheio = cp is 0xE0B0 or 0xE0B2 or 0xE0B4 or 0xE0B6 or 0xE0B8 or 0xE0BA or 0xE0BC or 0xE0BE;
        // um tico além da célula: sem isso aparece um fio do fundo entre o separador e o vizinho
        var x0 = r.X - 0.5 / escala;
        var x1 = r.Right + 0.5 / escala;
        using (var c = g.Open())
        {
            switch (cp)
            {
                case 0xE0B0 or 0xE0B1:
                    c.BeginFigure(new Point(x0, r.Y), cheio);
                    c.LineTo(new Point(r.Right, r.Y + r.Height / 2));
                    c.LineTo(new Point(x0, r.Bottom));
                    break;
                case 0xE0B2 or 0xE0B3:
                    c.BeginFigure(new Point(x1, r.Y), cheio);
                    c.LineTo(new Point(r.X, r.Y + r.Height / 2));
                    c.LineTo(new Point(x1, r.Bottom));
                    break;
                case 0xE0B4 or 0xE0B5:
                    c.BeginFigure(new Point(x0, r.Y), cheio);
                    c.ArcTo(new Point(x0, r.Bottom), new Size(r.Width, r.Height / 2), 0, false, SweepDirection.Clockwise);
                    break;
                case 0xE0B6 or 0xE0B7:
                    c.BeginFigure(new Point(x1, r.Y), cheio);
                    c.ArcTo(new Point(x1, r.Bottom), new Size(r.Width, r.Height / 2), 0, false, SweepDirection.CounterClockwise);
                    break;
                case 0xE0B8:
                    c.BeginFigure(new Point(x0, r.Y), true);
                    c.LineTo(new Point(x1, r.Bottom));
                    c.LineTo(new Point(x0, r.Bottom));
                    break;
                case 0xE0BA:
                    c.BeginFigure(new Point(x1, r.Y), true);
                    c.LineTo(new Point(x1, r.Bottom));
                    c.LineTo(new Point(x0, r.Bottom));
                    break;
                case 0xE0BC:
                    c.BeginFigure(new Point(x0, r.Y), true);
                    c.LineTo(new Point(x1, r.Y));
                    c.LineTo(new Point(x0, r.Bottom));
                    break;
                case 0xE0BE:
                    c.BeginFigure(new Point(x0, r.Y), true);
                    c.LineTo(new Point(x1, r.Y));
                    c.LineTo(new Point(x1, r.Bottom));
                    break;
            }
            c.EndFigure(cheio);
        }
        if (cheio) ctx.DrawGeometry(cor, null, g);
        else ctx.DrawGeometry(null, new Pen(cor, Math.Max(r.Height / 18, 1 / escala)), g);
    }
}
