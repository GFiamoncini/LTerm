# Notas da versão

A seção de cada versão (`## 1.0.0.N — data`) vira o texto da release no GitHub: escreva antes de criar a tag.

## 1.0.0.9 — 27/12/2026

- Nas Configurações, a lista que abre no campo da fonte usa a mesma letra do resto da tela.

## 1.0.0.8 — 27/12/2026

- Nas Configurações, o cinza no lugar da cor de destaque (o roxo, no Dracula): as caixas de marcar, o controle
  da opacidade, as pílulas, o "Fechar", o campo em foco e as listas. As abas, a paleta e os diálogos não mudam.

## 1.0.0.7 — 27/12/2026

- A tela de Configurações é sempre opaca: a opacidade do fundo vale para as janelas do terminal. Com o
  esquema claro e opacidade baixa, quase não se via qual seção estava escolhida.

## 1.0.0.6 — 27/12/2026

- As Configurações ganharam o desenho das do LNotas, no preto do LTerm: seções com ícone, a página num cartão
  arredondado e o botão "Fechar" embaixo. As cores continuam vindo do esquema.
- O cursor, o botão direito, o sino e o que acontece quando o processo sai são escolhidos em pílulas, com
  todas as opções à vista. Nos perfis, a lista fica ao lado do editor.

## 1.0.0.5 — 25/12/2026

- O teclado numérico volta a digitar no zsh com o oh-my-zsh, que liga o "modo de aplicação" do teclado a cada
  prompt: os números saíam como sequências que o shell ignora.

## 1.0.0.4 — 25/12/2026

- A aba ficou no desenho da do Windows Terminal: contorno redondo que abre embaixo e emenda no terminal, o
  ícone do perfil numa placa colorida e um divisor entre as abas apagadas. No fundo preto, a faixa das abas
  ficou mais clara, para a aba ativa aparecer.
- Na dock e no menu o nome é "Terminal" (a busca ainda acha por "lterm"). O nome vem do atalho, que só o
  `publicar.sh` grava: quem atualiza pelo aplicativo precisa rodar o `./publicar.sh --release` uma vez.

## 1.0.0.3 — 20/12/2026

- A janela nova abre no monitor primário. Antes ia para o monitor da esquerda, mesmo com o primário à
  direita, e a "Nova janela" não descia o degrau a partir da anterior.
- O tamanho lembrado é cortado para caber na área útil do monitor (sem o painel e a dock). Vindo de um
  monitor maior, a janela nascia com o topo fora da tela e o GNOME a levava para o outro monitor.
- As janelas novas abrem em cascata sem encolher: quando o degrau não cabe, a janela volta para o começo da
  área útil. Se a anterior estiver fora da tela, a nova abre dentro dela.
- O corte não muda o tamanho lembrado: uma janela fechada sem ser redimensionada mantém o tamanho de antes.

## 1.0.0.2 — 29/11/2026

- A procura por versão nova não usa mais a API do GitHub: a cota dela, sem login, é de 60 consultas por hora
  para a rede toda, e esgotada a busca falhava com "rate limit". Agora vai pela página da última versão.

## 1.0.0.1 — 29/11/2026

Primeira versão.

- Abas na barra de título: arrastar reordena, soltar fora abre uma janela nova, soltar na faixa de outra
  janela leva a aba para lá (com o terminal vivo). Renomear, cor, duplicar, fechar as outras.
- Painéis: dividir à direita e abaixo, andar e redimensionar pelo teclado ou pelo mouse, ampliar, mover o
  painel para uma aba nova, digitar em todos os painéis da aba.
- Várias janelas num processo só; abrir o `lterm` de novo abre uma janela (ou `--aba`) no que já está aberto.
- Paleta de comandos, busca, perfis (os shells do sistema entram sozinhos), 10 esquemas de cores, opacidade.
- Configurações numa tela e no `configuracoes.json`, valendo na hora; atalhos do Windows Terminal, trocáveis.
- Emoji colorido, ícones das Nerd Fonts, CJK, caixas e blocos desenhados emendados, sublinhado ondulado e
  colorido, links (OSC 8 e endereços no texto) com Ctrl+clique.
- Protocolo de teclado do kitty (o Shift+Enter do Claude Code), colagem protegida, mouse nos programas.
- Confirma antes de fechar um terminal com comando rodando.
- Atualiza sozinho pela release do GitHub: a pílula na barra avisa, o clique instala sem fechar os
  terminais, e a versão nova vale quando o LTerm abrir de novo (ou ao reiniciar pela pílula).
