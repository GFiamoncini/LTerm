namespace LTerm.Pty;

/// <summary>O que o /proc conta de um processo: a pasta em que está e o nome do programa.</summary>
public static class Processos
{
    /// <summary>A pasta atual do processo, ou null se ele já saiu (ou é de outro usuário).</summary>
    public static string? Pasta(int pid)
    {
        if (pid <= 0) return null;
        try
        {
            var alvo = new FileInfo($"/proc/{pid}/cwd").LinkTarget;
            return alvo is not null && Directory.Exists(alvo) ? alvo : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>O nome do programa (o comm do kernel, até 15 letras), ou null.</summary>
    public static string? Nome(int pid)
    {
        if (pid <= 0) return null;
        try
        {
            return File.ReadAllText($"/proc/{pid}/comm").Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Os shells: com um deles em primeiro plano, o terminal está à espera de comando.</summary>
    public static bool EhShell(string? nome) => nome is not null && Path.GetFileName(nome) is
        "sh" or "bash" or "zsh" or "fish" or "dash" or "ksh" or "mksh" or "tcsh" or "csh" or "nu" or "pwsh"
        or "elvish" or "xonsh" or "oil" or "ysh";
}
