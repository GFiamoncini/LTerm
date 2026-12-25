#!/usr/bin/env bash
# Instala (ou atualiza) o LTerm para o usuário atual: um executável autocontido, de arquivo único, em
# ~/.local/opt/LTerm, o comando "lterm" em ~/.local/bin e o atalho no menu (com "Nova janela" e "Nova aba"
# no botão direito do ícone). Nada precisa de root, e nada vira padrão do sistema sozinho.
#
# Uso:
#   ./publicar.sh                              # compila daqui e instala (ou atualiza)
#   ./publicar.sh --release                    # baixa a última release do GitHub e instala, sem compilar
#   ./publicar.sh --arquivo LTerm-1.0.0.N-linux-x64   # instala um executável já baixado
#   ./publicar.sh -d /tmp/lterm --sem-atalho   # uma cópia de teste: o instalado e o menu ficam como estão
#
# Compilando daqui, a versão sai das tags do git como no workflow (a última tag mais "dev.N"): assim o
# LTerm instalado reconhece a próxima release e se atualiza sozinho. Fora de um clone, é "build local".
# O LTerm aberto continua com a versão antiga até fechar TODAS as janelas dele (é um processo só: abrir
# de novo com ele aberto só abre uma janela no antigo).
set -euo pipefail

raiz="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
destino="$HOME/.local/opt/LTerm"
atalho=1
arquivo=""
release=0
while [ $# -gt 0 ]; do
    case "$1" in
        -d|--destino) destino="${2:?falta a pasta depois de $1}"; shift 2 ;;
        --sem-atalho) atalho=0; shift ;;
        --arquivo) arquivo="$(readlink -f "${2:?falta o arquivo depois de $1}")"; shift 2 ;;
        --release) release=1; shift ;;
        -h|--help) sed -n '2,15p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        *) echo "opção desconhecida: $1" >&2; exit 2 ;;
    esac
done

case "$(uname -m)" in
    x86_64) rid=linux-x64 ;;
    aarch64|arm64) rid=linux-arm64 ;;
    *) echo "arquitetura não suportada: $(uname -m)" >&2; exit 1 ;;
esac

# monta numa pasta temporária e só troca no fim: falha no meio não deixa a instalação pela metade
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

if [ "$release" = 1 ]; then
    # a última release pela página, não pela API (como o app, em Servicos/Atualizador.cs): /releases/latest
    # redireciona para /releases/tag/<tag>, e o executável tem endereço fixo. A API sem login tem cota de 60/h
    # por IP, dividida com a rede toda; esgotada, o --release falhava
    repo=https://github.com/GFiamoncini/LTerm
    pagina="$(curl -fsS -o /dev/null -w '%{redirect_url}' "$repo/releases/latest")" || pagina=""
    case "$pagina" in
        "$repo"/releases/tag/?*) tag="${pagina##*/releases/tag/}" ;;
        *) echo "Não achei a última release: $repo/releases/latest não levou a uma versão." >&2; exit 1 ;;
    esac
    url="$repo/releases/download/$tag/LTerm-$tag-$rid"
    echo "  baixando $url"
    curl -fL --progress-bar -o "$tmp/LTerm" "$url" || { echo "A release $tag não tem o executável para $rid." >&2; exit 1; }
elif [ -n "$arquivo" ]; then
    [ -f "$arquivo" ] || { echo "não achei $arquivo" >&2; exit 1; }
    cp "$arquivo" "$tmp/LTerm"
else
    command -v dotnet >/dev/null || { echo "Falta o .NET SDK 10 (no Fedora: sudo dnf install dotnet-sdk-10.0)." >&2; exit 1; }
    # a versão das tags, como no workflow (.github/workflows/build.yml); sem git, build local
    carimbo=()
    git_() { git -C "$raiz" -c safe.directory='*' "$@"; }
    if git_ rev-parse --git-dir >/dev/null 2>&1; then
        if ultima="$(git_ describe --tags --abbrev=0 --match '[0-9]*.[0-9]*.[0-9]*.[0-9]*' 2>/dev/null)"; then
            prefixo="$ultima"; commits="$(git_ rev-list --count "$ultima..HEAD")"
        else
            prefixo=0.0.0.0; commits="$(git_ rev-list --count HEAD)"
        fi
        sufixo=""; [ "$commits" -gt 0 ] && sufixo="dev.$commits"
        carimbo=("-p:VersionPrefix=$prefixo" "-p:VersionSuffix=$sufixo")
    fi
    dotnet publish "$raiz/src/LTerm/LTerm.csproj" -r "$rid" -c Release --self-contained true \
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none "${carimbo[@]}" \
        -o "$tmp" -nologo -v quiet
fi
chmod 755 "$tmp/LTerm"

mkdir -p "$destino"
# copia ao lado e troca com um mv: o LTerm aberto continua com o executável antigo até fechar
cp "$tmp/LTerm" "$destino/.LTerm.novo"
chmod 755 "$destino/.LTerm.novo"
mv -f "$destino/.LTerm.novo" "$destino/LTerm"

printf '  %s  %s  %s\n' "$destino/LTerm" "$(du -h "$destino/LTerm" | cut -f1)" "$("$destino/LTerm" --version)"
[ "$atalho" = 1 ] || exit 0

dados="${XDG_DATA_HOME:-$HOME/.local/share}"
mkdir -p "$HOME/.local/bin" "$dados/applications" "$dados/icons/hicolor/256x256/apps" "$dados/icons/hicolor/scalable/apps"
ln -sfn "$destino/LTerm" "$HOME/.local/bin/lterm"
cp "$raiz/src/LTerm/Assets/lterm.png" "$dados/icons/hicolor/256x256/apps/lterm.png"
cp "$raiz/src/LTerm/Assets/lterm.svg" "$dados/icons/hicolor/scalable/apps/lterm.svg"
cat > "$dados/applications/lterm.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=Terminal
GenericName=Terminal
Comment=Terminal com abas, divisões e várias janelas
Exec="$destino/LTerm"
Icon=lterm
Terminal=false
Categories=System;TerminalEmulator;
Keywords=lterm;shell;prompt;command;commandline;terminal;console;
StartupWMClass=LTerm
StartupNotify=false
Actions=nova-janela;nova-aba;

[Desktop Action nova-janela]
Name=Nova janela
Exec="$destino/LTerm"

[Desktop Action nova-aba]
Name=Nova aba
Exec="$destino/LTerm" --aba
EOF
command -v update-desktop-database >/dev/null && update-desktop-database "$dados/applications" || true
command -v gtk-update-icon-cache >/dev/null && gtk-update-icon-cache -q -t -f "$dados/icons/hicolor" || true
echo "  atalho: $dados/applications/lterm.desktop e o comando $HOME/.local/bin/lterm"
