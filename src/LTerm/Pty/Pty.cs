using System.Collections;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace LTerm.Pty;

/// <summary>
/// Um processo num pseudoterminal do Linux: o mestre fica com a gente, e o escravo vira a entrada, a
/// saída e o terminal de controle do processo, numa sessão própria (o Ctrl+C chega ao grupo dele, e
/// fechar o painel manda o SIGHUP). É o que o VTE faz.
/// </summary>
/// <remarks>
/// O processo sobe pelo <c>posix_spawn</c>: nada de código gerenciado entre o fork e o exec. O pai
/// segura uma ponta do escravo até o processo sair; sem isso o mestre acusaria desligamento antes de o
/// filho abrir o escravo, e a leitura acabaria antes de começar. Veio do PtyPosix do GTerm (o porte
/// para Linux), com o código de saída e o grupo em primeiro plano a mais.
/// </remarks>
public sealed class Pty : IDisposable
{
    private readonly int _mestre;
    private int _escravo;
    private int _emUso; // leituras e escritas em andamento: o fd só fecha sem nenhuma
    private bool _fechar;
    private readonly object _trava = new();
    private volatile bool _encerrado;
    private volatile bool _descartado;
    private readonly TaskCompletionSource _fimDaLeitura = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Disparado (fora da thread da tela) quando o processo termina, com o código de saída.</summary>
    public event Action<int>? Encerrou;

    public int Pid { get; }

    public bool Encerrado => _encerrado;

    /// <summary>O código de saída; sinal vira 128 + o número, como no shell.</summary>
    public int CodigoDeSaida { get; private set; }

    private Pty(int mestre, int escravo, int pid)
    {
        _mestre = mestre;
        _escravo = escravo;
        Pid = pid;
        new Thread(Esperar) { IsBackground = true, Name = "pty " + pid }.Start();
    }

    /// <param name="argv">O programa e os argumentos; o programa é procurado no PATH.</param>
    /// <param name="ambiente">Ajustes no ambiente herdado; null remove a variável.</param>
    public static Pty Iniciar(IReadOnlyList<string> argv, string pasta, int colunas, int linhas,
                              IDictionary<string, string?>? ambiente = null)
    {
        if (argv.Count == 0) throw new ArgumentException("Comando vazio", nameof(argv));
        if (!Directory.Exists(pasta)) pasta = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var mestre = posix_openpt(O_RDWR | O_NOCTTY | O_CLOEXEC);
        if (mestre < 0) throw Erro("Não foi possível criar o pseudoterminal");

        var escravo = -1;
        try
        {
            if (grantpt(mestre) != 0 || unlockpt(mestre) != 0) throw Erro("Não foi possível liberar o pseudoterminal");
            var caminho = NomeDoEscravo(mestre);

            // UTF-8 no modo de linha: o Backspace apaga o caractere inteiro, não um byte dele
            var termios = new byte[256];
            if (tcgetattr(mestre, termios) == 0)
            {
                BitConverter.TryWriteBytes(termios.AsSpan(0, 4), BitConverter.ToUInt32(termios, 0) | IUTF8);
                tcsetattr(mestre, 0, termios);
            }
            Tamanho(mestre, colunas, linhas);

            escravo = open(caminho, O_RDWR | O_NOCTTY | O_CLOEXEC);
            if (escravo < 0) throw Erro("Não foi possível abrir " + caminho);

            var pid = Subir(argv, caminho, pasta, MontarAmbiente(ambiente));
            return new Pty(mestre, escravo, pid);
        }
        catch
        {
            if (escravo >= 0) close(escravo);
            close(mestre);
            throw;
        }
    }

    /// <summary>Lê o que o processo escreveu. Bloqueia; 0 quando ele e quem herdou o terminal saíram.</summary>
    public int Ler(Span<byte> destino)
    {
        // espera em pedaços de 200 ms para notar o descarte: um read parado não acorda com o close de
        // outra thread, e o número do fd poderia ser reaproveitado por outro arquivo
        while (true)
        {
            if (_descartado || !Entrar()) return Fim();
            try
            {
                var p = new PollFd { Fd = _mestre, Events = POLLIN };
                var r = poll(ref p, 1, 200);
                if (r == 0) continue;
                if (r < 0)
                {
                    if (Marshal.GetLastPInvokeError() == EINTR) continue;
                    return Fim();
                }

                var n = read(_mestre, ref MemoryMarshal.GetReference(destino), destino.Length);
                if (n > 0) return (int)n;
                if (n == 0) return Fim();
                var errno = Marshal.GetLastPInvokeError();
                if (errno is EINTR or EAGAIN) continue;
                return Fim(); // EIO: ninguém mais com o escravo aberto
            }
            finally
            {
                Sair();
            }
        }
    }

    public void Escrever(ReadOnlySpan<byte> dados)
    {
        if (_encerrado || !Entrar()) return;
        try
        {
            var feito = 0;
            while (feito < dados.Length)
            {
                var n = write(_mestre, ref MemoryMarshal.GetReference(dados[feito..]), dados.Length - feito);
                if (n > 0) { feito += (int)n; continue; }
                var errno = Marshal.GetLastPInvokeError();
                if (errno == EINTR) continue;
                if (errno == EAGAIN) { Thread.Sleep(1); continue; }
                return; // o processo saiu entre a tecla e a escrita: nada a fazer
            }
        }
        finally
        {
            Sair();
        }
    }

    public void Redimensionar(int colunas, int linhas)
    {
        if (colunas <= 0 || linhas <= 0 || !Entrar()) return;
        try { Tamanho(_mestre, colunas, linhas); }
        finally { Sair(); }
    }

    /// <summary>
    /// O grupo de processos em primeiro plano no terminal: o do shell quando ele espera um comando,
    /// o do comando enquanto ele roda. -1 se não deu para saber.
    /// </summary>
    public int GrupoEmPrimeiroPlano()
    {
        if (_encerrado || !Entrar()) return -1;
        try { return tcgetpgrp(_mestre); }
        finally { Sair(); }
    }

    public void Dispose()
    {
        if (_descartado) return;
        _descartado = true;

        if (!_encerrado)
        {
            // o grupo inteiro: o shell e o que estiver rodando nele. Quem segurar o SIGHUP morre à
            // força logo depois
            kill(-Pid, SIGHUP);
            kill(Pid, SIGHUP);
            var pid = Pid;
            Task.Delay(2000).ContinueWith(_ =>
            {
                if (_encerrado) return;
                kill(-pid, SIGKILL);
                kill(pid, SIGKILL);
            });
        }

        lock (_trava)
        {
            _fechar = true;
            if (_emUso == 0) Fechar();
        }
    }

    private void Esperar()
    {
        int status;
        while (waitpid(Pid, out status, 0) < 0)
        {
            if (Marshal.GetLastPInvokeError() != EINTR) { status = 0; break; }
        }
        // WIFEXITED: o código; senão foi um sinal
        CodigoDeSaida = (status & 0x7f) == 0 ? (status >> 8) & 0xff : 128 + (status & 0x7f);
        _encerrado = true;

        // solta a ponta do escravo: sem outro dono, a leitura chega ao fim depois de entregar o que
        // ficou no terminal
        lock (_trava)
        {
            if (_escravo >= 0) close(_escravo);
            _escravo = -1;
        }

        // o que ele escreveu antes de sair vem antes do aviso; um neto que herdou o terminal (um
        // "comando &") seguraria a leitura, e aí o aviso vai sem esperar
        _fimDaLeitura.Task.Wait(1000);
        Encerrou?.Invoke(CodigoDeSaida);
    }

    private bool Entrar()
    {
        lock (_trava)
        {
            if (_fechar) return false;
            _emUso++;
            return true;
        }
    }

    private void Sair()
    {
        lock (_trava)
        {
            _emUso--;
            if (_fechar && _emUso == 0) Fechar();
        }
    }

    private void Fechar()
    {
        close(_mestre);
        if (_escravo >= 0) close(_escravo);
        _escravo = -1;
        _fimDaLeitura.TrySetResult();
    }

    private int Fim()
    {
        _fimDaLeitura.TrySetResult();
        return 0;
    }

    private static int Subir(IReadOnlyList<string> argv, string escravo, string pasta, List<string> ambiente)
    {
        var acoes = Marshal.AllocHGlobal(256);
        var atributos = Marshal.AllocHGlobal(1024);
        var todos = Marshal.AllocHGlobal(256);
        var nenhum = Marshal.AllocHGlobal(256);
        var args = Vetor(argv);
        var amb = Vetor(ambiente);
        try
        {
            posix_spawn_file_actions_init(acoes);
            posix_spawnattr_init(atributos);
            try
            {
                // o escravo, aberto depois do setsid e sem O_NOCTTY, vira o terminal de controle da
                // sessão nova; as outras duas saídas são cópias dele
                posix_spawn_file_actions_addopen(acoes, 0, escravo, O_RDWR, 0);
                posix_spawn_file_actions_adddup2(acoes, 0, 1);
                posix_spawn_file_actions_adddup2(acoes, 0, 2);
                posix_spawn_file_actions_addchdir_np(acoes, pasta);

                // o .NET ignora o SIGPIPE e bloqueia sinais nas threads dele, e o filho herdaria os
                // dois: o "yes | head" nunca terminaria
                sigfillset(todos);
                sigemptyset(nenhum);
                posix_spawnattr_setsigdefault(atributos, todos);
                posix_spawnattr_setsigmask(atributos, nenhum);
                posix_spawnattr_setflags(atributos, (short)(POSIX_SPAWN_SETSID | POSIX_SPAWN_SETSIGDEF | POSIX_SPAWN_SETSIGMASK));

                var erro = posix_spawnp(out var pid, argv[0], acoes, atributos, args, amb);
                if (erro != 0)
                    throw new Win32Exception(erro, "Não foi possível iniciar " + string.Join(' ', argv));
                return pid;
            }
            finally
            {
                posix_spawn_file_actions_destroy(acoes);
                posix_spawnattr_destroy(atributos);
            }
        }
        finally
        {
            Liberar(args, argv.Count);
            Liberar(amb, ambiente.Count);
            Marshal.FreeHGlobal(acoes);
            Marshal.FreeHGlobal(atributos);
            Marshal.FreeHGlobal(todos);
            Marshal.FreeHGlobal(nenhum);
        }
    }

    /// <summary>
    /// O ambiente herdado com os ajustes pedidos (null remove a variável). O TERM é o do LTerm, não o
    /// de onde o app foi aberto; e sai o que só vale para outro terminal.
    /// </summary>
    internal static List<string> MontarAmbiente(IDictionary<string, string?>? ajustes)
    {
        var vars = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (DictionaryEntry e in Environment.GetEnvironmentVariables())
            vars[(string)e.Key] = (string?)e.Value ?? "";
        vars["TERM"] = "xterm-256color";
        vars["COLORTERM"] = "truecolor";
        vars["TERM_PROGRAM"] = "LTerm";
        vars["TERM_PROGRAM_VERSION"] = typeof(Pty).Assembly.GetName().Version?.ToString(3) ?? "0";
        foreach (var nome in new[]
                 {
                     "VTE_VERSION", "KITTY_WINDOW_ID", "KITTY_PID", "GHOSTTY_RESOURCES_DIR", "WINDOWID",
                     "TERMINAL_EMULATOR", "COLUMNS", "LINES", "WT_SESSION", "WT_PROFILE_ID",
                     "DOTNET_STARTUP_HOOKS",
                 })
            vars.Remove(nome);
        if (ajustes is not null)
            foreach (var (nome, valor) in ajustes)
                if (valor is null) vars.Remove(nome);
                else vars[nome] = valor;
        return vars.Select(v => v.Key + "=" + v.Value).ToList();
    }

    private static string NomeDoEscravo(int mestre)
    {
        var buffer = new byte[256];
        if (ptsname_r(mestre, buffer, (nuint)buffer.Length) != 0) throw Erro("Pseudoterminal sem nome");
        return Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0));
    }

    private static void Tamanho(int fd, int colunas, int linhas)
    {
        var ws = new WinSize
        {
            Linhas = (ushort)Math.Clamp(linhas, 1, ushort.MaxValue),
            Colunas = (ushort)Math.Clamp(colunas, 1, ushort.MaxValue),
        };
        ioctl(fd, TIOCSWINSZ, ref ws);
    }

    // vetor de strings C terminado em NULL, como o argv e o envp
    private static IntPtr Vetor(IReadOnlyList<string> itens)
    {
        var vetor = Marshal.AllocHGlobal(IntPtr.Size * (itens.Count + 1));
        for (var i = 0; i < itens.Count; i++)
            Marshal.WriteIntPtr(vetor, i * IntPtr.Size, Marshal.StringToCoTaskMemUTF8(itens[i]));
        Marshal.WriteIntPtr(vetor, itens.Count * IntPtr.Size, IntPtr.Zero);
        return vetor;
    }

    private static void Liberar(IntPtr vetor, int quantos)
    {
        for (var i = 0; i < quantos; i++) Marshal.FreeCoTaskMem(Marshal.ReadIntPtr(vetor, i * IntPtr.Size));
        Marshal.FreeHGlobal(vetor);
    }

    private static Win32Exception Erro(string mensagem) => new(Marshal.GetLastPInvokeError(), mensagem);

    // ------------------------------------------------------------------ libc (glibc, Linux)

    private const string Libc = "libc.so.6";

    private const int O_RDWR = 0x2;
    private const int O_NOCTTY = 0x100;
    private const int O_CLOEXEC = 0x80000;
    private const uint IUTF8 = 0x4000;
    private const nuint TIOCSWINSZ = 0x5414;
    private const short POLLIN = 0x1;
    private const short POSIX_SPAWN_SETSIGDEF = 0x04;
    private const short POSIX_SPAWN_SETSIGMASK = 0x08;
    private const short POSIX_SPAWN_SETSID = 0x80;
    private const int SIGHUP = 1;
    private const int SIGKILL = 9;
    private const int EINTR = 4;
    private const int EAGAIN = 11;

    [StructLayout(LayoutKind.Sequential)]
    private struct WinSize
    {
        public ushort Linhas, Colunas, LarguraPx, AlturaPx;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd
    {
        public int Fd;
        public short Events, REvents;
    }

    [DllImport(Libc, SetLastError = true)] private static extern int posix_openpt(int flags);
    [DllImport(Libc, SetLastError = true)] private static extern int grantpt(int fd);
    [DllImport(Libc, SetLastError = true)] private static extern int unlockpt(int fd);
    [DllImport(Libc, SetLastError = true)] private static extern int ptsname_r(int fd, byte[] buffer, nuint tamanho);
    [DllImport(Libc, SetLastError = true)] private static extern int tcgetattr(int fd, byte[] termios);
    [DllImport(Libc, SetLastError = true)] private static extern int tcsetattr(int fd, int quando, byte[] termios);
    [DllImport(Libc, SetLastError = true)] private static extern int tcgetpgrp(int fd);
    [DllImport(Libc, SetLastError = true)] private static extern int ioctl(int fd, nuint pedido, ref WinSize ws);
    [DllImport(Libc, SetLastError = true)] private static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string caminho, int flags);
    [DllImport(Libc, SetLastError = true)] private static extern int close(int fd);
    [DllImport(Libc, SetLastError = true)] private static extern nint read(int fd, ref byte buffer, nint tamanho);
    [DllImport(Libc, SetLastError = true)] private static extern nint write(int fd, ref byte buffer, nint tamanho);
    [DllImport(Libc, SetLastError = true)] private static extern int poll(ref PollFd fds, nuint quantos, int prazo);
    [DllImport(Libc, SetLastError = true)] private static extern int waitpid(int pid, out int status, int opcoes);
    [DllImport(Libc, SetLastError = true)] private static extern int kill(int pid, int sinal);
    [DllImport(Libc)] private static extern int sigfillset(IntPtr conjunto);
    [DllImport(Libc)] private static extern int sigemptyset(IntPtr conjunto);
    [DllImport(Libc)] private static extern int posix_spawn_file_actions_init(IntPtr acoes);
    [DllImport(Libc)] private static extern int posix_spawn_file_actions_destroy(IntPtr acoes);
    [DllImport(Libc)] private static extern int posix_spawn_file_actions_addopen(IntPtr acoes, int fd,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string caminho, int flags, uint modo);
    [DllImport(Libc)] private static extern int posix_spawn_file_actions_adddup2(IntPtr acoes, int fd, int novo);
    [DllImport(Libc)] private static extern int posix_spawn_file_actions_addchdir_np(IntPtr acoes,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string pasta);
    [DllImport(Libc)] private static extern int posix_spawnattr_init(IntPtr atributos);
    [DllImport(Libc)] private static extern int posix_spawnattr_destroy(IntPtr atributos);
    [DllImport(Libc)] private static extern int posix_spawnattr_setflags(IntPtr atributos, short flags);
    [DllImport(Libc)] private static extern int posix_spawnattr_setsigdefault(IntPtr atributos, IntPtr conjunto);
    [DllImport(Libc)] private static extern int posix_spawnattr_setsigmask(IntPtr atributos, IntPtr conjunto);
    [DllImport(Libc)] private static extern int posix_spawnp(out int pid,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string arquivo, IntPtr acoes, IntPtr atributos, IntPtr argv, IntPtr envp);
}
