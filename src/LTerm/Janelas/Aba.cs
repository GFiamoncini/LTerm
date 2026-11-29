using Avalonia.Media;

namespace LTerm.Janelas;

/// <summary>
/// Uma aba: a árvore de painéis, o painel ativo e o que a aba mostra (título, cor, aviso). A aba não é
/// da janela: arrastar para outra janela leva a árvore inteira, com os terminais vivos.
/// </summary>
public sealed class Aba
{
    private Painel _ativo;

    public Aba(Painel primeiro)
    {
        Arvore = new ArvoreDePaineis(primeiro);
        _ativo = primeiro;
        Ligar(primeiro);
        Destacar();
    }

    public ArvoreDePaineis Arvore { get; }

    public Painel Ativo
    {
        get => _ativo;
        set
        {
            if (_ativo == value) return;
            _ativo = value;
            Destacar();
            Mudou?.Invoke();
        }
    }

    /// <summary>O nome que o usuário deu (Renomear); null volta ao título do programa.</summary>
    public string? NomeDado { get; set; }

    public Color? Cor { get; set; }

    /// <summary>O sino tocou com a aba no fundo: a aba ganha um ponto até ser vista.</summary>
    public bool Atencao { get; set; }

    /// <summary>O que se digita vai para todos os painéis da aba.</summary>
    public bool TodosOsPaineis { get; private set; }

    public string Titulo => !string.IsNullOrWhiteSpace(NomeDado) ? NomeDado! : Ativo.Titulo;

    public string? Icone => Ativo.Perfil.Icone;

    public event Action? Mudou;

    /// <summary>O último painel fechou: a aba acabou.</summary>
    public event Action<Aba>? Vazia;

    /// <summary>Um painel pediu atenção (sino).</summary>
    public event Action<Aba>? Tocou;

    /// <summary>O painel passa a ser desta aba (o que ele avisa vem para cá).</summary>
    public void Ligar(Painel p)
    {
        p.Aba = this;
        p.Terminal.Digitado = TodosOsPaineis ? Difundir : null;
    }

    internal void PainelMudou(Painel p)
    {
        if (p == _ativo) Mudou?.Invoke();
    }

    internal void PainelFocado(Painel p) => Ativo = p;

    internal void PainelTocou(Painel p) => Tocou?.Invoke(this);

    public void Dividir(Painel novo, bool ladoALado)
    {
        Ligar(novo);
        Arvore.Dividir(Ativo, novo, ladoALado);
        Ativo = novo;
        Destacar();
    }

    /// <summary>Fecha o painel (o processo morre junto). Sem painéis, a aba acaba.</summary>
    public void Fechar(Painel p)
    {
        var proximo = Arvore.Remover(p);
        p.Fechar();
        if (proximo is null)
        {
            Vazia?.Invoke(this);
            return;
        }
        if (p == _ativo) Ativo = proximo;
        Destacar();
        Mudou?.Invoke();
    }

    /// <summary>Tira o painel desta aba sem fechar o processo (para ir para outra aba).</summary>
    public Painel? Soltar(Painel p)
    {
        if (Arvore.Quantos < 2) return null;
        var proximo = Arvore.Remover(p);
        if (proximo is not null && p == _ativo) Ativo = proximo;
        Destacar();
        Mudou?.Invoke();
        return p;
    }

    public void AlternarTodosOsPaineis()
    {
        TodosOsPaineis = !TodosOsPaineis;
        foreach (var p in Arvore.Paineis) p.Terminal.Digitado = TodosOsPaineis ? Difundir : null;
        Mudou?.Invoke();
    }

    private void Difundir(string texto)
    {
        foreach (var p in Arvore.Paineis)
            if (!p.Encerrado) p.Sessao.Escrever(texto);
    }

    private void Destacar()
    {
        foreach (var p in Arvore.Paineis) p.Destacado = p == _ativo && Arvore.Quantos > 1;
    }

    /// <summary>Algum painel tem um comando rodando (para confirmar antes de fechar).</summary>
    public IEnumerable<(Painel Painel, string Comando)> Ocupados() =>
        Arvore.Paineis.Where(p => p.Sessao.Ocupada())
            .Select(p => (p, p.Sessao.ComandoEmPrimeiroPlano() ?? p.Sessao.Programa ?? p.Perfil.Nome));
}
