# Notas da versão

A seção de cada versão (`## 1.0.0.N — data`) vira o texto da release no GitHub: escreva antes de criar a tag.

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
