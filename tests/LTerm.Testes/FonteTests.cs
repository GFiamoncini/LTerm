using Avalonia.Headless.XUnit;
using Avalonia.Media;
using LTerm.Config;
using LTerm.Emulador;
using Xunit;
using Xunit.Abstractions;

namespace LTerm.Testes;

public class FonteTests(ITestOutputHelper saida)
{
    [AvaloniaFact]
    public void AFontePadraoEMonoespacadaETemOsIcones()
    {
        var (familia, gt) = Fontes.Escolher(Configuracao.FontePadrao);
        saida.WriteLine($"família: {familia} ({gt.GetType().Name})");
        Assert.True(Fontes.Monoespacada(gt));
        var f = new Fontes(Configuracao.FontePadrao, 14, 1, 1);
        foreach (var cp in new[] { 'a', 0xE0B0, 0xF02A2, 0x1F600, 0x4E2D })
        {
            var g = f.Glifo(cp, false, false, cp > 0x2000);
            saida.WriteLine($"U+{cp:X4}: {(g is { } x ? $"{x.Fonte.FamilyName} glifo {x.Glifo}" : "nenhuma")}");
        }
        // se a Nerd Font está instalada, é ela, com os ícones
        if (FontManager.Current.SystemFonts.Any(s => s.Name == "FiraCode Nerd Font Mono"))
        {
            Assert.Equal("FiraCode Nerd Font Mono", familia);
            Assert.Equal("FiraCode Nerd Font Mono", f.Glifo(0xF02A2, false, false)?.Fonte.FamilyName);
        }
        Assert.Equal(Math.Round(f.Largura), f.Largura);
    }
}
