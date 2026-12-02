# openMenu com Vídeos

Versão modificada do [openMenu Virtual Folder Bundle](https://github.com/DerekPascarella/openMenu-Virtual-Folder-Bundle)
para Dreamcast com GDEMU. Ela traz:

- **Vídeos dos jogos no lugar da capa**, com som, quando o cursor para num jogo.
- **Protetor de tela** com as capas ou os vídeos em tela cheia.
- **Menu e GD MENU Card Manager em português do Brasil**, com acentos.
- **Tema FoldersDefaultPTBR**, com a legenda dos botões em português.

*English summary at the end.*

![Vídeo tocando no lugar da capa](docs/capturas/flycast_video_16x9.png)

## O que tem de novo

### Vídeos no lugar da capa

Ao parar num jogo, o menu espera meio segundo e toca um vídeo curto dele no
lugar da capa. A música de fundo pausa e volta depois. Funciona nos quatro
estilos: Folders, Scroll, List e Grid. Jogo sem vídeo continua mostrando a capa.

Em *Configurações → Vídeos dos jogos*: `Desligado`, `Ligado` ou `Sem som`.

### Protetor de tela

Em *Configurações → Protetor de tela*: `Desligado`, `Imagens` (as capas de todos
os jogos do SD, em tela cheia) ou `Vídeos` (os vídeos dos jogos em tela cheia,
um depois do outro). Em *Ativar protetor após*: 3, 5 ou 10 minutos parado.
Qualquer botão volta ao menu exatamente como estava.

| Imagens | Vídeos |
|---|---|
| ![](docs/capturas/openmenu_protetor_imagens.png) | ![](docs/capturas/openmenu_protetor_videos.png) |

### Português do Brasil

- **No openMenu:** *Settings → Language → Português (BR)*. As fontes do menu
  ganharam as letras acentuadas.
- **No GD MENU Card Manager:** seletor *Idioma / Language*. Na primeira vez ele
  segue o idioma do Windows.
- **Tema FoldersDefaultPTBR:** a legenda dos botões (Iniciar disco, Pasta
  anterior...) fica em português. Escolha em *Configurações → Tema*.

| openMenu | Card Manager |
|---|---|
| ![](docs/capturas/openmenu_tema_ptbr.png) | ![](docs/capturas/cardmanager_ptbr.png) |

## Como usar

1. Baixe o `.zip` em **[Releases](../../releases)** e descompacte numa pasta.
   Não precisa instalar nada: o .NET e o ffmpeg, que converte os vídeos, já
   vêm junto.
2. Abra o `GDMENUCardManager.exe` e carregue o seu SD normalmente.
3. Coloque os vídeos, de um destes jeitos:
   - **Todos de uma vez:** botão **Vídeos online**, acima da lista de jogos.
     Ele procura na pasta [`videos`](videos) deste repositório um vídeo para
     cada jogo que ainda não tem, pelo nome do jogo, e mostra a lista para
     conferir. Os que batem certinho já vêm marcados. Desmarque o que não quiser,
     clique duas vezes num jogo para escolher outro vídeo e clique em
     **Baixar e converter**.
   - **Um jogo:** abra a janela de artes do jogo (a mesma de trocar a capa) e,
     na seção **Vídeo do jogo**, escolha a duração (15, 20 ou 30 s) e clique em
     **Buscar online** para escolher um vídeo da pasta `videos`, ou em
     **Adicionar vídeo** para usar um arquivo do seu computador (MP4, MKV,
     AVI...).
4. Clique em **Salvar alterações**. O menu novo e os vídeos vão para o SD.

| Vídeos online (todos os jogos) | Buscar online (um jogo) |
|---|---|
| ![](docs/capturas/cardmanager_videos_online.png) | ![](docs/capturas/cardmanager_buscar_online.png) |

Para ver o vídeo de um jogo, abra a janela de artes e clique em **>**: o vídeo
toca no lugar da capa, com som, do jeito que o openMenu vai mostrar (clique nele
para pausar). Outro **>** vai para o próximo jogo e **<** volta para a capa.

| Capa | Vídeo |
|---|---|
| ![](docs/capturas/cardmanager_ptbr_capa.png) | ![](docs/capturas/cardmanager_previa_video.png) |

**Espaço no SD:** cada 10 s de vídeo ocupam cerca de 4 MB (30 s ≈ 12 MB por
jogo). Os vídeos são convertidos para 256×256, 20 fps, com som estéreo.

**Atualizações:** o Card Manager desta versão procura atualizações *neste*
repositório. Assim, ele não troca sozinho pelo bundle original, que não tem os
vídeos.

## Avisos

- **Configurações salvas:** as opções novas (vídeos, idioma, protetor de tela)
  mudam o formato do arquivo de configurações do openMenu, no VMU e no SD. Se
  você voltar para o openMenu oficial, as configurações podem voltar ao padrão.

## Para desenvolvedores

Como compilar, o formato do `VIDEO.DAT`, as ferramentas de tradução e de temas
e o teste no emulador estão em [docs/DESENVOLVIMENTO.md](docs/DESENVOLVIMENTO.md).

| Pasta | O que é |
|---|---|
| `openMenu/` | código do openMenu com o player de vídeo, o protetor de tela e a tradução |
| `CardManager/` | GD MENU Card Manager com o botão de vídeo e a tradução |
| `tools/omv/` | conversor de vídeos para `VIDEO.DAT`, simulador no navegador e montador de imagem de teste |
| `tools/i18n/` | traduções e o gerador das letras acentuadas das fontes |
| `tools/tema/` | conversor de fundos de tema (PNG ⇄ PVR) e tradutor da legenda dos botões |
| `docs/` | formato dos arquivos, guia de desenvolvimento e capturas de tela |

## Créditos

- **Tavinho Games**: vídeos dos jogos, protetor de tela e tradução PT-BR.
  [GitHub](https://github.com/Guga-Tavinho) ·
  [YouTube](https://www.youtube.com/@tavinho-games) ·
  [Instagram](https://www.instagram.com/tavinho.games)
- **[openMenu](https://github.com/mrneo240/openMenu)**: Hayden Kowalchuk (mrneo240)
  e colaboradores.
- **[openMenu Virtual Folder Bundle](https://github.com/DerekPascarella/openMenu-Virtual-Folder-Bundle)**:
  Derek Pascarella e equipe. Esta versão parte do código do bundle.
- **[GD MENU Card Manager](https://github.com/sonik-br/GDMENUCardManager)**:
  sonik-br e colaboradores.
- **[KallistiOS](https://github.com/KallistiOS/KallistiOS)**: a base de
  desenvolvimento do Dreamcast.

## Licenças

| Parte | Licença |
|---|---|
| `openMenu/` | BSD modificada, ver [openMenu/LICENSE.md](openMenu/LICENSE.md) |
| `CardManager/` | GPL-3.0, ver [CardManager/LICENSE](CardManager/LICENSE) |
| `tools/` e o restante deste repositório | GPL-3.0, ver [LICENSE](LICENSE) |
| ffmpeg incluído no `.zip` (`tools\ffmpeg`) | GPL-3.0, build 8.1.1 de [gyan.dev](https://www.gyan.dev/ffmpeg/builds/), sem modificações; código-fonte em [ffmpeg.org](https://ffmpeg.org/releases/ffmpeg-8.1.1.tar.xz) |

As alterações feitas em cada parte seguem a licença dela. O código-fonte de
tudo que vai no `.zip` da Release está neste repositório, como a GPL exige.

---

## English summary

A modified [openMenu Virtual Folder Bundle](https://github.com/DerekPascarella/openMenu-Virtual-Folder-Bundle)
for Dreamcast + GDEMU that adds:

- short **game videos with sound in place of the box art**;
- a **screensaver** that shows box art or game videos full screen after 3, 5
  or 10 idle minutes;
- a **Brazilian Portuguese** translation of openMenu (with accented font glyphs)
  and of GD MENU Card Manager, which keeps English as an option;
- a **FoldersDefaultPTBR** theme with the button legend in Portuguese.

Download the `.zip` from **Releases** (ffmpeg and .NET are included), then add
a video per game in the artwork window of the Card Manager and press
*Save Changes*. **Only tested in the Flycast emulator so far.** Developer notes
are in [docs/DESENVOLVIMENTO.md](docs/DESENVOLVIMENTO.md) (Portuguese).
