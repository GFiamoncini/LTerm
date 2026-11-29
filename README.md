# LTerm

Terminal para Linux no jeito do Windows Terminal: abas na barra de título, painéis divididos, várias
janelas (com a aba passando de uma para outra arrastando), paleta de comandos e perfis. Em C# / .NET 10 /
Avalonia 11.3, com o motor VT do [XTerm.NET](https://github.com/tomlm/XTerm.NET) e o desenho daqui.

## Instalar

```bash
./publicar.sh            # ~/.local/opt/LTerm, o comando "lterm" e o atalho no menu
```

Precisa do .NET SDK 10 só para compilar (o executável é autocontido). Para atualizar, rode de novo e
**feche todas as janelas do LTerm**: é um processo só, e abrir com ele aberto só abre uma janela no antigo.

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
