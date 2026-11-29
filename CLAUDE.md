# CLAUDE.md

## O que é

LTerm: terminal de uso geral para Linux, no jeito do Windows Terminal (abas na barra de título, painéis,
várias janelas, paleta, perfis). C# / .NET 10 / Avalonia 11.3; o motor VT é o XTerm.NET 3 (pacote), o
desenho e a entrada são daqui. **Não é o GTerm**: o GTerm (`Projetos/GTerm`, `Projetos/GTerm-Windows`) é o
gerenciador das sessões de IA; este é só terminal. Fale com o usuário em português do Brasil; o código
também é em português, como nos outros projetos dele.

## Comandos

```bash
dotnet build                                  # compila
dotnet test                                   # xUnit + Avalonia.Headless (bash de verdade nos painéis)
LTERM_FOTOS=/tmp/fotos dotnet test            # grava as fotos das telas, para conferir o visual
dotnet run --project src/LTerm -- --separado  # abre (uma janela de verdade no desktop: avise antes)
./publicar.sh                                 # compila, carimba a versão pelas tags e instala
./publicar.sh --release                       # instala a última release do GitHub, sem compilar
```

## Versão, release e atualização

A versão vem **só das tags** `1.0.0.N` (nada de `<Version>` no Directory.Build.props): o workflow e o
`publicar.sh` passam `VersionPrefix`/`VersionSuffix` (a última tag e `dev.N` fora dela; `0.0.0.0-dev.N`
antes da primeira). `Servicos/Atualizador.VersaoPublicada` só aceita quatro números: build sem carimbo é
"build local" e não procura atualização. Push de tag gera a Release com `LTerm-<tag>-linux-x64` (o sufixo é
como o app acha o arquivo); o texto sai da seção da tag no `NOTAS-DA-VERSAO.md` (escreva antes da tag). A
esteira confere que o executável diz `LTerm <versão>`.

A atualização (`Janelas/Atualizacao`): consulta diária (estado em `estado.json`) **pela página, não pela
API** — `releases/latest` redireciona para a tag, e o executável tem endereço fixo (HEAD dá o tamanho). A API
sem login tem cota de 60/h por IP, dividida com a rede toda; esgotada (foi o que aconteceu na 1.0.0.1), a
busca falhava com "rate limit". Pílula na barra, troca por
renomeação (`atual → .old`, apagado na abertura seguinte) **sem reiniciar** — um terminal não pode fechar os
shells sozinho. Reiniciar é a pedido: solta o socket antes (o novo vira o servidor) e fecha as janelas. O
caminho do executável é guardado no `Main` (depois da troca o /proc/self/exe aponta para o `.old`).

`LTERM_HOME` troca a pasta da configuração, do estado e do socket (os testes põem numa temporária, pelo
`Isolamento` em `tests/LTerm.Testes/Base.cs`; não tire). Teste de janela não abre nada na tela.

## Estrutura

- `Pty/` — `Pty`: posix_spawn num pseudoterminal (o PtyPosix do porte do GTerm, com código de saída e
  `tcgetpgrp` para saber se há comando rodando). `Processos`: pasta e nome pelo /proc.
- `Emulador/` — `Sessao` (PTY + motor; a leitura enche uma fila e a tela tira em fatias de 128 KB com
  prioridade Background, teto de 2 MB que segura quem escreve rápido demais), `ControleDoTerminal`
  (desenho e entrada), `Teclado` (clássico e protocolo do kitty), `Selecao` (pontos em linha absoluta =
  `TrimmedLines` + índice), `Busca`/`Links`, `Desenhos` (caixas, blocos, braille, Powerline à mão),
  `Fontes` (família da lista, célula no grão do pixel, reserva por caractere).
- `Janelas/` — `Gerenciador` (configuração viva, janelas, soltar aba), `JanelaPrincipal` (+ `.Comandos`),
  `FaixaDeAbas`, `Aba`, `ArvoreDePaineis` (divisões; os painéis nunca trocam de pai ao dividir), `Painel`,
  `Paleta`, `Dialogos` (dentro da janela), `JanelaDeConfiguracoes`, `Moldura` + `BotoesDoGnome` (sem a
  barra do Mutter; botões do gtk.css do usuário, cópia do GRepos), `Tema` (cores da janela a partir do
  esquema).
- `Config/` — `Configuracao` (JSON camelCase), `Esquemas`, `Perfis` (+ `LinhaDeComando`), `Atalhos`
  (catálogo de comandos, padrão do Windows Terminal, `Combinacao`).
- `Instancia` — um processo por usuário: socket em `$XDG_RUNTIME_DIR/lterm.sock`; o segundo `lterm` manda
  o pedido e sai.

## Regras e armadilhas

- **O motor só na thread da tela.** A leitura do PTY nunca chama o XTerm.NET; passa pela fila da `Sessao`.
- **Nada de `IGlyphTypeface` em campo estático.** Guardado além da aplicação que o criou aponta para
  memória nativa liberada: SIGSEGV no Skia (os testes sobem uma aplicação por classe; foi assim que
  apareceu). Cache de fonte é da instância de `Fontes`.
- **Seletor de tipo no AXAML não pega subclasse.** `Border.aba` não valia para `FaixaDeAbas.Botao` sem o
  `StyleKeyOverride`; `Window` não valia para `JanelaPrincipal` (usar `:is(Window)`).
- **SkiaSharp 3 de propósito** (o Avalonia 11.3 vem com o 2.88): o único emoji do Fedora é o Noto Color
  Emoji COLRv1, que o 2.88 não desenha. E emoji vai pedido à fonte de emoji (`Fontes.Emoji`): sem pedir, o
  fontconfig daqui acha o Symbola (preto e branco) antes.
- **A célula é arredondada no pixel** (`Fontes`): letras nítidas e caixas emendadas. Por isso um passo de
  zoom pode não mudar a grade.
- **Teclado:** teclas especiais e Ctrl/Alt saem no KeyDown; texto pelo TextInput (acento, AltGr). A marca
  que evita mandar duas vezes (`_textoDaTecla`) vale só para o texto daquela tecla e morre no KeyUp: uma
  marca solta comia a primeira letra depois de um Enter.
- **Protocolo do kitty:** com ele ativo, `Motor.EncodeKey`; sem ele, `GenerateKeyInput` (o `EncodeKey`
  no modo clássico manda `\r;` para Shift+Enter).
- **Testes headless:** `DispatcherTimer` só dispara com o laço girando (`Esperar.Ate` usa `MainLoop`), e
  o `KeyRelease` numa janela que a tecla fechou estoura.
- **`ScrollViewer.Padding` não serve para folga:** o `ScrollContentPresenter` mede o conteúdo sem descontar
  o Padding (só desconta ao arrumar), e o que coubesse na diferença passava da borda em vez de quebrar
  linha. Folga é `Margin` do conteúdo. E o conteúdo do `CheckBox` do Fluent não quebra linha direito:
  `Marcar` põe o texto ao lado.
- **Painel sem `Background` não recebe clique no vazio** (a barra das Configurações não arrastava).
- **`Progress<T>` entrega depois:** o último aviso pode chegar depois do fim da tarefa (a pílula ficava em
  "Baixando… 100%"); ignore avisos fora da tarefa.
- Git em `/mnt/3C0CEC910CEC478A` (NTFS) precisa de `safe.directory` e `core.filemode=false`. Nunca
  commitar sem pedido; commits só em repositório da conta GFiamoncini.

## Próximos passos (não feitos)

- Restaurar as janelas e abas ao abrir (o layout salvo, como o `persistedWindowLayout` do WT).
- Cache de linha no desenho (hoje redesenha a tela toda; o pior caso, cor trocando a cada letra, leva
  ~25 ms por quadro).
- XDND (arrastar arquivo), seleção primária do X, imagens (Sixel/Kitty: o motor já decodifica).
