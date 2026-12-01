# Guia de desenvolvimento

Como o projeto funciona por dentro, como compilar e como testar. Para usar,
veja o [README](../README.md) principal.

Custom do [openMenu Virtual Folder Bundle](https://github.com/DerekPascarella/openMenu-Virtual-Folder-Bundle)
que mostra um vídeo curto do jogo no lugar da capa, com som, quando o cursor
para em cima do jogo.

## Como funciona

- Cada frame do vídeo é uma textura **VQ do PowerVR** (256×256). O chip de vídeo
  do Dreamcast decodifica sozinho, então o processador só copia ~18 KB por frame.
- O áudio é **ADPCM do AICA**, o mesmo formato do `BGM.ADP`.
- Vídeo e áudio ficam intercalados num arquivo só, `VIDEO.DAT`, na imagem do
  menu (pasta `01` do SD), ao lado do `BOX.DAT`. Leitura: ~400 KB/s a 20 fps.
- Ao parar em um jogo, o menu espera 0,6 s, carrega e começa o vídeo. A música
  de fundo pausa enquanto o vídeo toca e volta de onde parou.
- Jogo sem vídeo continua mostrando a capa normal.
- Em **Settings → Game Videos** (só aparece se a imagem do menu tiver
  `VIDEO.DAT`): `Off` mostra só as capas, `On` toca vídeo com som e
  `On (No Sound)` toca o vídeo sem som, mantendo a música de fundo. A opção é
  salva no VMU e no SD como as outras; saves antigos começam em `On`.

Formato completo: [OMV_FORMAT.md](OMV_FORMAT.md)

## Pastas

| Pasta | O que é |
|---|---|
| `openMenu/` | código do openMenu com o player (`src/openmenu/src/backend/video_preview.c`) |
| `tools/omv/omv_tool.py` | conversor de vídeos → `VIDEO.DAT` |
| `tools/omv/simulador.html` | simulador no navegador (vídeo, áudio e velocidade do GD) |
| `tools/omv/montar_gdi_teste.py` | monta uma imagem GDI do menu para testar no Flycast |
| `CardManager/` | GD MENU Card Manager com o botão de vídeo por jogo |
| `tools/i18n/` | traduções (openMenu e Card Manager) e o gerador das letras acentuadas das fontes |

## 1. Converter vídeos

Precisa de Python 3 com `numpy` e do `ffmpeg` no PATH.

Coloque os vídeos numa pasta, cada um com o **serial do jogo** como nome
(o mesmo usado para as capas, sem hífen):

```
videos\T8119N.mp4
videos\MK51000.mp4
```

```powershell
python tools\omv\omv_tool.py build videos -o VIDEO.DAT
```

Opções úteis: `--duration 15` (segundos), `--start 30` (começar no segundo 30),
`--fps 20`, `--mono`, `--no-audio`. Veja o que ficou dentro:

```powershell
python tools\omv\omv_tool.py info VIDEO.DAT
```

## 2. Testar no simulador (sem compilar nada)

```powershell
python -m http.server 8765
```

Abra `http://localhost:8765/tools/omv/simulador.html` e solte o `VIDEO.DAT`
na página. Use ↑/↓ para trocar de jogo. Os controles do lado simulam a
velocidade de leitura do GD, o tempo de busca e a música disputando o disco; o
painel mostra se o vídeo trava.

## 3. Compilar o openMenu

Com o Docker Desktop aberto, dentro de `openMenu/`:

```powershell
docker build --platform linux/amd64 -t openmenu-build ./docker
```

```powershell
docker run --rm -v "${PWD}:/workspaces/openmenu" -w /workspaces/openmenu openmenu-build bash -lc "source /opt/toolchains/dc/kos/environ.sh && cmake --preset dc-release && cmake --build --preset dc-release"
```

Sai em `openMenu/cmake-build-dc-release/bin/1ST_READ.BIN`. (A primeira
construção da imagem Docker compila o GCC do Dreamcast e demora bastante.)

## 4. Testar no emulador

Baixe o [Flycast](https://github.com/flyinghead/flycast/releases) (testado com a 2.7).

```powershell
python tools\omv\montar_gdi_teste.py --openmenu-tools "<pasta do GD MENU Card Manager>\tools\openMenu" --bin openMenu\cmake-build-dc-release\bin\1ST_READ.BIN --video VIDEO.DAT -o gdi_teste
```

```powershell
flycast.exe gdi_teste\disc.gdi
```

No emulador dá para navegar (setas do teclado) e ver os vídeos; abrir um jogo
não funciona (isso depende do GDEMU).
`tools\omv\capturar_flycast.ps1` tira um print da janela do Flycast e pode
mandar teclas para ela antes (`-Keys down,right,x`), útil para testes
automáticos. As teclas vão direto para a janela do Flycast, mesmo sem foco.
Teclas padrão do Flycast: setas = direcional, X = A, C = B, S = X, D = Y,
Enter = Start.

![Vídeo tocando no lugar da capa (Flycast)](capturas/flycast_video_16x9.png)

Para testar um estilo específico: `--estilo FOLDERS`, `LINEDESC`, `GRID3` ou
`SCROLL` (grava um `DEFAULTS.INI` na imagem). Para abrir já em português:
`--idioma PT_BR`.

## 5. No console, pelo GD MENU Card Manager

A pasta `CardManager/` é o GD MENU Card Manager do bundle com:

- o `1ST_READ.BIN` do openMenu com vídeo em `tools\openMenu\menu_data`;
- uma seção **Game Video** na janela de artes de cada jogo (a mesma que abre
  para trocar a capa), com **Add Video** e **Remove Video**.

Como usar:

1. Abra a janela de artes do jogo, escolha a duração em **Length** (15, 20 ou
   30 s; começa em 30 s e fica a última escolha enquanto o programa estiver
   aberto) e clique em **Add Video**. Escolha um MP4 (ou MKV, AVI…). Ele
   converte o início do vídeo nessa duração (256×256, 20 fps, som estéreo
   22 kHz). Cada 10 s ocupam cerca de 4 MB no SD (30 s ≈ 12 MB por jogo).
2. Clique em **Save Changes** na janela principal. O `VIDEO.DAT` vai para a
   imagem do menu na pasta `01` do SD, junto com o openMenu novo.

![Seção Game Video no Card Manager](capturas/cardmanager_game_video.png)

Os vídeos convertidos ficam em `tools\openMenu\video_data\<SERIAL>.OMV` e o
pacote em `tools\openMenu\menu_data\VIDEO.DAT`. Para converter, o Card Manager
procura `ffmpeg.exe` e `ffprobe.exe` primeiro em `tools\ffmpeg`, ao lado do
programa, e depois no PATH.

Versão pronta (não precisa instalar o .NET nem o ffmpeg): o `.zip` na página
de Releases.

### Montar o `.zip` de uma Release

1. Publique com o `dotnet publish` mostrado logo abaixo.
2. Copie para `tools\ffmpeg` da pasta publicada o `ffmpeg.exe`, o `ffprobe.exe`
   e o `LICENSE` do build do ffmpeg (hoje o 8.1.1 *full* do
   [gyan.dev](https://www.gyan.dev/ffmpeg/builds/), o mesmo do
   `winget install ffmpeg`), mais um texto dizendo a versão e onde está o
   código-fonte, como a GPL pede.
3. Antes de publicar, suba a versão em `CardManager/src/version.txt` (o build
   gera o `Constants.cs` a partir dele). O Card Manager só oferece atualização
   quando a Release tem número maior.
4. Nome do arquivo: `GDMENUCardManager.v<tag>-win-x64.zip`, com `<tag>` igual à
   tag da Release (ex.: tag `1.7.2.2-videos2`). É esse nome que a atualização
   automática procura.

Para compilar de novo (precisa do .NET 8 SDK):

```powershell
dotnet publish CardManager\src\GDMENUCardManager\GDMENUCardManager.csproj -c Release -r win-x64 --self-contained true -o CardManager\_releases\GDMENUCardManager-video-win-x64
```

Correção feita no caminho: o projeto WPF tinha uma cópia antiga de
`FolderTreeNode.cs` que impedia a compilação no Windows; ela foi removida (a
versão completa está em `GDMENUCardManager.Core`).

## Estilos

O vídeo aparece nos quatro estilos: Folders e Scroll (no lugar da capa), List
(na capa grande) e Grid (dentro do quadrado do jogo selecionado).

## Protetor de tela

Em *Configurações → Protetor de tela* (*Settings → Screensaver*):

- **Desligado**: nada muda.
- **Imagens**: as capas de todos os jogos do SD, em tela cheia, em ordem
  aleatória, cada uma por 8 s, com fade e o nome do jogo embaixo.
- **Vídeos**: os vídeos do `VIDEO.DAT` em tela cheia, um depois do outro (cada
  um toca uma vez inteiro). Só aparece se o menu tiver `VIDEO.DAT`; toca mesmo
  com *Vídeos dos jogos* desligado, e sem som se ele estiver em *Sem som*.

*Ativar protetor após* (*Idle Time* em inglês; só aparece com o protetor
ligado): 3, 5 ou 10 minutos sem tocar em nada. Qualquer botão, direcional, analógico, teclado ou mouse volta ao menu
do jeito que estava; esse primeiro toque não mexe no menu. Saves antigos
começam com o protetor desligado e 5 minutos.

No `DEFAULTS.INI` (seção `[DEFAULTS]`): `SCREENSAVER=OFF|IMAGES|VIDEOS` e
`SCREENSAVER_IDLE=3|5|10`. No teste com emulador: `--protetor IMAGES` e
`--protetor-tempo 3`.

![Protetor de tela com capas](capturas/openmenu_protetor_imagens.png)
![Protetor de tela com vídeos](capturas/openmenu_protetor_videos.png)

## Idioma (português / inglês)

**No openMenu:** *Settings → Language* (em português, *Configurações →
Idioma*): `English` ou `Português (BR)`. Fica salvo no VMU e no SD como as outras
opções; saves antigos começam em inglês. O `DEFAULTS.INI` do disco também aceita
`LANGUAGE=PT_BR` ou `LANGUAGE=EN` na seção `[DEFAULTS]` (vale quando *Usar
padrões do menu* está ligado).

![openMenu em português (Folders)](capturas/openmenu_ptbr_folders.png)
![openMenu em português (List)](capturas/openmenu_ptbr_list.png)

- As duas fontes do menu ganharam as letras acentuadas (á à â ã é ê í ó ô õ ú ç
  e maiúsculas). Um tema com fonte própria sem esses desenhos mostra a letra sem
  acento.
- A legenda dos botões (*Launch Disc*, *Previous Folder*...) faz parte da
  imagem de fundo de cada tema. Para ela em português existe o tema
  **FoldersDefaultPTBR** (pasta `FOLDERS_16`), escolhido em *Configurações →
  Tema*. Os outros temas continuam com a legenda em inglês.
- Continuam em inglês: os textos da telinha do VMU e a tela técnica de
  diagnóstico do relógio do VMU.

![Tema FoldersDefaultPTBR](capturas/openmenu_tema_ptbr.png)

## Temas

Ficam em `CardManager\...\tools\openMenu\menu_data\theme\` (na versão pronta,
`tools\openMenu\menu_data\theme\` ao lado do `.exe`) e vão para o SD com o menu.

| Pasta | Estilo | Arquivos |
|---|---|---|
| `FOLDERS_0` … `FOLDERS_19` | Folders | `THEME.INI`, `BG_L.PVR`, `BG_R.PVR` |
| `scroll_0` … `scroll_19` | Scroll | `theme.ini`, `bg_l.pvr`, `bg_r.pvr` |
| `cust_0` … `cust_19` | List e Grid | `theme.ini`, `bg_l.pvr`, `bg_r.pvr` |

- `THEME.INI`: nome (até 19 letras), cores `R,G,B` e posições em pixels.
- `BG_L`: lado esquerdo da tela, 512×512. `BG_R`: faixa direita, 128×512.
  Só as primeiras 480 linhas aparecem.

Ferramenta `tools\tema\tema.py`:

```powershell
python tools\tema\tema.py pvr2png BG_L.PVR BG_L.PNG
```

```powershell
python tools\tema\tema.py png2pvr BG_L.PNG BG_L.PVR
```

```powershell
python tools\tema\tema.py legenda <pasta do tema origem> <pasta destino> --nome MeuTemaPTBR
```

O terceiro copia um tema Folders e troca a legenda dos botões pelo texto em
português (a lista fica em `LEGENDA_PT` no começo do script), com a fonte do
próprio menu. Para testar um tema no emulador:
`montar_gdi_teste.py ... --estilo FOLDERS --tema FOLDERS_16`.

**No GD MENU Card Manager:** seletor **Idioma / Language** na barra de
configurações. Na primeira vez ele segue o idioma do Windows; a troca vale
depois de reiniciar o programa (ele oferece reiniciar na hora).

![Card Manager em português](capturas/cardmanager_ptbr.png)

Como funciona e como editar:

| Arquivo | O que é |
|---|---|
| `tools/i18n/openmenu_pt_br.py` | traduções do openMenu (inglês → português). Depois de editar: `python tools\i18n\gen_openmenu_table.py` e compile o openMenu |
| `openMenu/src/openmenu/src/ui/i18n.c` | troca o texto na hora de desenhar; o texto em inglês do código é a chave |
| `tools/i18n/add_accents.py` | desenha as letras acentuadas nas fontes do menu (`menu_data/font`); os originais ficam em `tools/i18n/font_orig` |
| `CardManager/src/GDMENUCardManager.Core/Localization/pt-BR.json` | traduções do Card Manager. Gerado por `tools/i18n/build_cm_json.py` a partir de `cm_pt_*.txt` |
| `CardManager/src/*/LocalizationHooks.cs` | traduz cada janela ao abrir e todas as mensagens; nomes de jogos e pastas não são tocados |

O openMenu tem um limite de 38 caracteres por linha nas configurações (nome +
valor), por isso algumas traduções são curtas (ex.: *On (UTC-3)* virou só
*UTC-3*).

## Falta fazer

- Medir a velocidade real de leitura do GDEMU e ajustar fps/buffer.
- Escolher no Card Manager onde o trecho começa (hoje é sempre do início;
  o `omv_tool.py` já aceita `--start`).
- Versão Linux/macOS do Card Manager em português: compila, mas não foi aberta
  para conferir; nela os botões de algumas caixas de mensagem (*Create*, *Skip*...)
  ficam em inglês.
- Traduzir a legenda dos botões nas imagens de fundo dos temas do openMenu.
