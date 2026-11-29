using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Avalonia.Threading;
using LTerm.Config;
using LTerm.Janelas;

namespace LTerm;

/// <summary>
/// Um LTerm só por usuário: o primeiro escuta num socket em $XDG_RUNTIME_DIR, e o lterm aberto de novo
/// (o atalho, o "Abrir terminal aqui", outro terminal) manda para ele o pedido e sai. Assim todas as
/// janelas são do mesmo processo, e a aba pode passar de uma para outra.
/// </summary>
public static class Instancia
{
    private static Socket? _escuta;
    private static string? _caminho;

    public static string Caminho
    {
        get
        {
            var home = Environment.GetEnvironmentVariable("LTERM_HOME");
            if (!string.IsNullOrEmpty(home)) return Path.Combine(home, "lterm.sock");
            var runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            if (string.IsNullOrEmpty(runtime) || !Directory.Exists(runtime)) runtime = Path.GetTempPath();
            return Path.Combine(runtime, "lterm.sock");
        }
    }

    /// <summary>Entrega o pedido ao LTerm que já está aberto. False se não há nenhum.</summary>
    public static bool Enviar(Pedido pedido)
    {
        var caminho = Caminho;
        if (!File.Exists(caminho)) return false;
        try
        {
            using var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            s.Connect(new UnixDomainSocketEndPoint(caminho));
            s.Send(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(pedido) + "\n"));
            s.Shutdown(SocketShutdown.Send);
            // espera o "ok": sem ele, o outro pode ter morrido no meio
            var resposta = new byte[8];
            s.ReceiveTimeout = 3000;
            return s.Receive(resposta) > 0;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    public static void Servir(Action<Pedido> atender)
    {
        var caminho = Caminho;
        try
        {
            // um socket de um LTerm que morreu sem apagar: ninguém atende, então é lixo
            if (File.Exists(caminho)) File.Delete(caminho);
            var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            s.Bind(new UnixDomainSocketEndPoint(caminho));
            s.Listen(8);
            _escuta = s;
            _caminho = caminho;
        }
        catch (Exception e) when (e is SocketException or IOException or UnauthorizedAccessException)
        {
            return; // sem o socket, cada lterm abre o seu processo, como antes
        }
        new Thread(() => Escutar(atender)) { IsBackground = true, Name = "instância" }.Start();
    }

    private static void Escutar(Action<Pedido> atender)
    {
        while (_escuta is { } escuta)
        {
            try
            {
                using var c = escuta.Accept();
                c.ReceiveTimeout = 3000;
                var buffer = new MemoryStream();
                var pedaco = new byte[4096];
                int n;
                while ((n = c.Receive(pedaco)) > 0 && buffer.Length < 1 << 20) buffer.Write(pedaco, 0, n);
                var pedido = JsonSerializer.Deserialize<Pedido>(Encoding.UTF8.GetString(buffer.ToArray()));
                if (pedido is not null) Dispatcher.UIThread.Post(() => atender(pedido));
                c.Send("ok"u8.ToArray());
            }
            catch (Exception e) when (e is SocketException or JsonException or ObjectDisposedException)
            {
                if (_escuta is null) return;
            }
        }
    }

    public static void Parar()
    {
        var s = _escuta;
        _escuta = null;
        s?.Dispose();
        try
        {
            if (_caminho is not null && File.Exists(_caminho)) File.Delete(_caminho);
        }
        catch (IOException)
        {
        }
    }
}
