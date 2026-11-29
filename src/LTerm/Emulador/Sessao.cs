using Avalonia.Threading;
using LTerm.Config;
using LTerm.Pty;
using XTerm.Options;
using Motor = XTerm.Terminal;

namespace LTerm.Emulador;

/// <summary>
/// Um terminal vivo: o processo no pseudoterminal e o motor (XTerm.NET) que entende o que ele escreve.
/// O motor só é tocado na thread da tela. A leitura junta o que chega numa fila, e a tela tira dela em
/// fatias, com prioridade abaixo da do teclado e do desenho: um "cat" de arquivo grande não trava a
/// janela, e o Ctrl+C chega. A fila tem teto: cheia, a leitura espera, e quem escreve demais espera
/// junto (é o que segura a memória).
/// </summary>
public sealed class Sessao : IDisposable
{
    // o quanto a tela processa de cada vez, e o teto da fila antes de a leitura esperar
    internal const int Fatia = 128 * 1024;
    internal const int TetoDaFila = 2 * 1024 * 1024;

    private readonly object _trava = new();
    private byte[] _fila = new byte[64 * 1024];
    private int _naFila;
    private bool _agendada;
    private Pty.Pty? _pty;
    private bool _descartada;
    private long _aparadasAntes;

    public Motor Motor { get; }

    public Sessao(int colunas, int linhas, int historico, Esquema? esquema = null)
    {
        Motor = new Motor(new TerminalOptions
        {
            Cols = Math.Max(colunas, 2),
            Rows = Math.Max(linhas, 1),
            Scrollback = historico,
            TermName = "xterm-256color",
            // o OSC 52 (o tmux e o nvim copiando pelo terminal) pode gravar; ler, nunca: um ssh qualquer
            // levaria o que está na área de transferência
            ClipboardWriteEnabled = true,
            ClipboardReadEnabled = false,
            SixelEnabled = false,
            KittyGraphicsEnabled = false,
            ITerm2ImagesEnabled = false,
        });
        if (esquema is not null) AplicarEsquema(esquema);

        // as respostas do motor (posição do cursor, atributos, cores) voltam para o processo
        Motor.DataReceived += (_, e) => Escrever(e.Data);
        Motor.TitleChanged += (_, e) => TituloMudou?.Invoke(e.Title);
        Motor.BellRang += (_, _) => Sino?.Invoke();
        Motor.ClipboardWriteRequested += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Text)) CopiaPedida?.Invoke(e.Text);
        };
        Motor.NotificationReceived += (_, e) => Notificacao?.Invoke(e.Title ?? "", e.Body ?? e.Text ?? "");
    }

    /// <summary>Saiu saída nova e o motor já processou (thread da tela).</summary>
    public event Action? Mudou;
    public event Action<string>? TituloMudou;
    public event Action? Sino;
    public event Action<string>? CopiaPedida;
    public event Action<string, string>? Notificacao;

    /// <summary>O processo terminou e tudo o que ele escreveu já está na tela (thread da tela).</summary>
    public event Action<int>? Encerrou;

    public bool Iniciada => _pty is not null;
    public bool Encerrada { get; private set; }
    public int CodigoDeSaida { get; private set; }
    public int Pid => _pty?.Pid ?? -1;

    /// <summary>O primeiro argumento do comando: diz se é um shell (para confirmar ao fechar).</summary>
    public string? Programa { get; private set; }

    public void AplicarEsquema(Esquema esquema) => Motor.Colors.ApplyTheme(esquema.ParaOMotor());

    public void Iniciar(IReadOnlyList<string> argv, string pasta, IDictionary<string, string?>? ambiente = null)
    {
        if (_pty is not null || _descartada) return;
        Programa = argv.Count > 0 ? Path.GetFileName(argv[0]) : null;
        var pty = Pty.Pty.Iniciar(argv, pasta, Motor.Cols, Motor.Rows, ambiente);
        _pty = pty;
        pty.Encerrou += codigo => Dispatcher.UIThread.Post(() => AoEncerrar(codigo), DispatcherPriority.Background);
        new Thread(() => Ler(pty)) { IsBackground = true, Name = "leitura " + pty.Pid }.Start();
    }

    public void Escrever(string texto)
    {
        if (string.IsNullOrEmpty(texto)) return;
        _pty?.Escrever(System.Text.Encoding.UTF8.GetBytes(texto));
    }

    public void Escrever(ReadOnlySpan<byte> dados) => _pty?.Escrever(dados);

    /// <summary>Cola pelo motor: com o modo de colagem do programa ligado, entre as marcas dele.</summary>
    public void Colar(string texto)
    {
        if (string.IsNullOrEmpty(texto)) return;
        Motor.Paste(texto.Replace("\r\n", "\n"));
    }

    public void Redimensionar(int colunas, int linhas)
    {
        colunas = Math.Max(colunas, 2);
        linhas = Math.Max(linhas, 1);
        if (colunas == Motor.Cols && linhas == Motor.Rows) return;
        Motor.Resize(colunas, linhas);
        _pty?.Redimensionar(colunas, linhas);
    }

    /// <summary>
    /// Se há um comando rodando: o grupo em primeiro plano não é o do shell. Num perfil que não é shell
    /// (um ssh direto), basta estar vivo.
    /// </summary>
    public bool Ocupada()
    {
        if (_pty is null || Encerrada) return false;
        if (!Processos.EhShell(Programa)) return true;
        var grupo = _pty.GrupoEmPrimeiroPlano();
        return grupo > 0 && grupo != _pty.Pid;
    }

    /// <summary>O nome do comando que roda agora, ou null se é o próprio shell esperando.</summary>
    public string? ComandoEmPrimeiroPlano()
    {
        if (_pty is null || Encerrada) return null;
        var grupo = _pty.GrupoEmPrimeiroPlano();
        return grupo > 0 && grupo != _pty.Pid ? Processos.Nome(grupo) : null;
    }

    /// <summary>A pasta do processo em primeiro plano (o OSC 7 do shell, se ele manda; senão o /proc).</summary>
    public string? PastaAtual()
    {
        if (!string.IsNullOrEmpty(Motor.CurrentDirectory) && Directory.Exists(Motor.CurrentDirectory))
            return Motor.CurrentDirectory;
        if (_pty is null) return null;
        var grupo = _pty.GrupoEmPrimeiroPlano();
        return Processos.Pasta(grupo > 0 ? grupo : _pty.Pid) ?? Processos.Pasta(_pty.Pid);
    }

    private void Ler(Pty.Pty pty)
    {
        var buffer = new byte[64 * 1024];
        while (true)
        {
            var n = pty.Ler(buffer);
            if (n <= 0) break;
            Juntar(buffer, n);
        }
    }

    private void Juntar(byte[] origem, int quantos)
    {
        bool agendar;
        lock (_trava)
        {
            // fila cheia: espera a tela tirar (é o freio de quem escreve rápido demais)
            while (_naFila > TetoDaFila && !_descartada) Monitor.Wait(_trava, 500);
            if (_descartada) return;
            if (_naFila + quantos > _fila.Length)
                Array.Resize(ref _fila, Math.Max(_fila.Length * 2, _naFila + quantos));
            Buffer.BlockCopy(origem, 0, _fila, _naFila, quantos);
            _naFila += quantos;
            agendar = !_agendada;
            _agendada = true;
        }
        if (agendar) Dispatcher.UIThread.Post(Processar, DispatcherPriority.Background);
    }

    /// <summary>Uma fatia da fila para o motor. Sobrou? Agenda a próxima, depois do teclado e do desenho.</summary>
    internal void Processar()
    {
        byte[] dados;
        int n;
        bool falta;
        lock (_trava)
        {
            n = Math.Min(_naFila, Fatia);
            dados = new byte[n];
            Buffer.BlockCopy(_fila, 0, dados, 0, n);
            Buffer.BlockCopy(_fila, n, _fila, 0, _naFila - n);
            _naFila -= n;
            falta = _naFila > 0;
            _agendada = falta;
            Monitor.PulseAll(_trava);
        }
        if (_descartada) return;

        if (n > 0) Alimentar(dados);
        if (falta) Dispatcher.UIThread.Post(Processar, DispatcherPriority.Background);
    }

    /// <summary>Passa bytes ao motor, mantendo parada a vista de quem rolou para cima.</summary>
    internal void Alimentar(ReadOnlySpan<byte> dados)
    {
        var buffer = Motor.Buffer;
        var noFim = buffer.IsAtBottom || Motor.IsAlternateBufferActive;
        var vista = buffer.YDisp;
        _aparadasAntes = buffer.TrimmedLines;

        Motor.Write(dados);

        // com o histórico cheio, as linhas do começo saem e o motor não desconta isso de quem está
        // lendo lá em cima: o texto andaria debaixo dos olhos dele
        buffer = Motor.Buffer;
        if (!noFim && !Motor.IsAlternateBufferActive)
        {
            var aparadas = (int)(buffer.TrimmedLines - _aparadasAntes);
            var alvo = Math.Clamp(vista - aparadas, 0, buffer.YBase);
            if (alvo != buffer.YDisp) Motor.ScrollLines(alvo - buffer.YDisp);
        }
        Mudou?.Invoke();
    }

    private void AoEncerrar(int codigo)
    {
        // o que ainda estava na fila entra antes do aviso
        while (true)
        {
            bool resta;
            lock (_trava) resta = _naFila > 0;
            if (!resta || _descartada) break;
            Processar();
        }
        if (_descartada) return;
        Encerrada = true;
        CodigoDeSaida = codigo;
        Encerrou?.Invoke(codigo);
    }

    public void Dispose()
    {
        lock (_trava)
        {
            if (_descartada) return;
            _descartada = true;
            Monitor.PulseAll(_trava);
        }
        _pty?.Dispose();
        Motor.Dispose();
    }
}
