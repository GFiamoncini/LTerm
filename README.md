# LTerm

Terminal para Linux no jeito do Windows Terminal: abas na barra de título, painéis divididos, várias
janelas (com a aba passando de uma para outra arrastando), paleta de comandos e perfis. Em C# / .NET 10 /
Avalonia 11.3, com o motor VT do [XTerm.NET](https://github.com/tomlm/XTerm.NET) e o desenho daqui.

## Instalar

```bash
./publicar.sh --release  # baixa a última release e instala: ~/.local/opt/LTerm, "lterm" e o atalho no menu
./publicar.sh            # ou compila daqui (precisa do .NET SDK 10)
```

O executável é autocontido (não precisa de .NET instalado). Depois de instalado, ele se atualiza sozinho.

## Atualização

Uma vez por dia o LTerm consulta a última release do GitHub. Havendo versão nova, aparece uma pílula na
barra das abas ("Atualização 1.0.0.N"): o clique baixa e troca o executável **sem fechar os terminais**, e a
versão nova vale quando o LTerm abrir de novo. A pílula passa a "Reiniciar para a 1.0.0.N", que reabre na
hora (fechando os terminais, depois de confirmar). Também em Configurações → Sobre e na paleta ("Procurar
atualização"). O LTerm é um processo só: a versão nova entra quando **todas** as janelas fecharem.

### Publicar uma versão

O workflow (`.github/workflows/build.yml`) compila e testa a cada push na `main` (o executável fica como
artefato por 30 dias). Para lançar:

1. escreva a seção `## 1.0.0.N — data` no topo do `NOTAS-DA-VERSAO.md` (vira o texto da release);
2. `git tag 1.0.0.N && git push origin 1.0.0.N`.

O build da tag cria a Release com `LTerm-1.0.0.N-linux-x64`, de onde os LTerm instalados se atualizam. A
versão vem só das tags (fora delas, "última tag + dev.N"); build sem carimbo é "build local" e não se
atualiza.

## Usar

| | |
|---|---|
| Nova aba / nova janela | Ctrl+Shift+T / Ctrl+Shift+N |
| Aba com o perfil N | Ctrl+Shift+1…9 (ou o ⌄ ao lado do +) |
| Trocar de aba | Ctrl+Tab, Ctrl+Shift+Tab, Ctrl+PgUp/PgDn, Ctrl+Alt+1…8 (9 = a última) |
| Mover a aba | arrastar; Ctrl+Shift+PgUp/PgDn; soltar fora da janela abre uma nova, soltar na faixa de outra leva para ela |
| Dividir | Alt+Shift++ (à direita), Alt+Shift+- (abaixo), Alt+Shift+D (no lado maior) |
| Andar entre painéis | Alt+setas (só com mais de um painel; com um, o Alt+← é do shell) |
| Redimensionar | Alt+Shift+setas, ou arrastar o divisor (dois cliques voltam ao meio) |
| Ampliar o painel | Ctrl+Shift+Z |
| Fechar painel | Ctrl+Shift+W (pergunta se há um comando rodando) |
| Copiar / colar | Ctrl+Shift+C / Ctrl+Shift+V; Ctrl+C com seleção copia, Ctrl+V cola (no vim continua do vim) |
| Buscar | Ctrl+Shift+F (Enter sobe, Shift+Enter desce) |
| Fonte | Ctrl++ / Ctrl+- / Ctrl+0, ou Ctrl+roda (por painel) |
| Paleta de comandos | Ctrl+Shift+P |
| Configurações | Ctrl+, (ou o arquivo, Ctrl+Shift+,) |
| Tela cheia | F11 |

Mouse: dois cliques pegam a palavra (caminhos e endereços inteiros), três a linha, Alt+arrastar um
retângulo, Shift+clique estende. Ctrl+clique abre o endereço. O clique do meio cola a última seleção feita
no LTerm. Nos programas que pedem o mouse (vim, htop, tmux), Shift+arrastar seleciona.

Botão direito na aba: renomear, cor, duplicar, digitar em todos os painéis, mover para nova janela, fechar
as outras.

### Linha de comando

```
lterm                       # janela nova (na pasta de onde foi chamado)
lterm --aba -d ~/Projetos   # aba nova na última janela
lterm -p tmux               # com o perfil tmux
lterm -- htop               # rodando um comando no lugar do shell
lterm --separado            # um processo à parte, sem juntar com o LTerm aberto
```

## Configurações

`~/.config/lterm/configuracoes.json` (comentários e vírgula sobrando são aceitos). A tela de
Configurações grava o mesmo arquivo, e mexer nele à mão vale na hora, em todas as janelas. Com erro no
arquivo, fica valendo o anterior e a janela avisa.

```jsonc
{
  "fonte": "FiraCode Nerd Font Mono, monospace",   // a primeira que existir
  "tamanhoDaFonte": 14,
  "esquema": "Dracula AMOLED",                      // Dracula, Catppuccin Mocha, Campbell, One Half Dark,
                                                    // Tokyo Night, Gruvbox Dark, Nord, Solarized Dark, One Half Light
  "opacidade": 0.95,
  "cursor": "barra",                                // barra, bloco, sublinhado
  "perfilPadrao": "zsh",
  "perfis": [
    { "nome": "tmux", "comando": "tmux new -A -s main", "icone": "▦" },
    { "nome": "servidor", "comando": "ssh servidor", "corDaAba": "#e74856", "esquema": "Campbell" }
  ],
  "esquemas": [ { "nome": "Meu", "fundo": "#101010", "texto": "#e0e0e0", "cursor": "#ffffff",
                  "selecao": "#444444", "cores": [ "#000000", "…16 cores…" ] } ],
  "atalhos": {
    "ctrl+shift+t": null,           // a tecla volta para o programa
    "alt+t": "novaAba"              // os nomes dos comandos estão em Configurações → Atalhos
  }
}
```

Os shells do `/etc/shells` viram perfis sozinhos (o `$SHELL` primeiro). Um perfil da configuração com o
mesmo nome passa na frente do detectado.

## Limites conhecidos

- Roda pelo XWayland (o Avalonia 11 não tem Wayland nativo).
- Arrastar arquivo do Nautilus para o terminal não cola o caminho (o Avalonia 11 não recebe o XDND).
- O clique do meio cola só o que foi selecionado no próprio LTerm, não a seleção primária de outros apps.
- Sem ligaduras (a grade é célula a célula) e sem imagens (Sixel/Kitty) por enquanto.

## Licença

[GPL-3.0](LICENSE). O motor do terminal é o XTerm.NET (MIT).
