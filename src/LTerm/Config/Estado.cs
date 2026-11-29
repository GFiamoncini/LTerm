using System.Text.Json;

namespace LTerm.Config;

/// <summary>
/// O que o LTerm lembra sozinho, fora das configurações (estado.json, ao lado delas): o tamanho da
/// última janela e a última consulta de atualização. Ninguém edita à mão, e perder não faz falta.
/// </summary>
public sealed class Estado
{
    public double Largura { get; set; }
    public double Altura { get; set; }

    /// <summary>Quando a API foi consultada pela última vez (ISO 8601, UTC) e a tag que ela deu.</summary>
    public string? UltimaChecagem { get; set; }
    public string? UltimaTagVista { get; set; }

    public static string Arquivo => Path.Combine(Configuracao.Pasta, "estado.json");

    public static Estado Ler()
    {
        try
        {
            return File.Exists(Arquivo) ? JsonSerializer.Deserialize<Estado>(File.ReadAllText(Arquivo)) ?? new() : new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    /// <summary>Lê, muda e grava (cada parte do app mexe no seu pedaço).</summary>
    public static void Alterar(Action<Estado> mudanca)
    {
        var e = Ler();
        mudanca(e);
        try
        {
            Directory.CreateDirectory(Configuracao.Pasta);
            var tmp = Arquivo + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(e));
            File.Move(tmp, Arquivo, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // sem lembrar, nada se perde
        }
    }
}
