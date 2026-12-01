# Formato OMV (vídeos do openMenu)

Todos os números são *little-endian*. Um setor = 2048 bytes, o mesmo do GD-ROM,
então toda leitura do disco cai em limite de setor.

## VIDEO.DAT (pacote)

Fica na raiz da imagem do menu, ao lado de `BOX.DAT`.

| Setor | Conteúdo |
|---|---|
| 0 | Cabeçalho do pacote |
| 1 … N | Índice (32 bytes por vídeo, ordenado pelo serial) |
| N+1 … | Clipes OMV, um atrás do outro |

Cabeçalho do pacote (setor 0):

| Offset | Tipo | Campo |
|---|---|---|
| 0 | char[4] | `OMVP` |
| 4 | u32 | versão = 1 |
| 8 | u32 | número de vídeos |
| 12 | u32 | setores do índice (N) |

Entrada do índice (32 bytes):

| Offset | Tipo | Campo |
|---|---|---|
| 0 | char[16] | serial (só letras e números, maiúsculo, completado com `\0`) |
| 16 | u32 | setor inicial do clipe (contado do começo do VIDEO.DAT) |
| 20 | u32 | tamanho do clipe em setores |
| 24 | u32 | número de frames |
| 28 | u32 | reservado |

O serial é o mesmo que o openMenu usa para achar a capa no `BOX.DAT`
(`serial_santize_art`), sem hífens nem espaços. Ex.: `T-8119N` → `T8119N`.

## Clipe OMV

Setor 0 é o cabeçalho do clipe; depois vêm `frame_count` *chunks* de tamanho
fixo (`chunk_sectors` setores cada).

| Offset | Tipo | Campo |
|---|---|---|
| 0 | char[4] | `OMV1` |
| 4 | u16 | largura da textura (64, 128 ou 256; quadrada) |
| 6 | u16 | altura (igual à largura) |
| 8 | u16 | fps (numerador) |
| 10 | u16 | fps (denominador) |
| 12 | u32 | número de frames |
| 16 | u32 | taxa do áudio em Hz (0 = sem áudio) |
| 20 | u16 | canais de áudio (1 ou 2) |
| 22 | u16 | setores por chunk |
| 24 | u32 | bytes de vídeo por frame (`2048 + (largura/2)²`) |
| 28 | u16 | proporção de exibição, largura (ex. 4) |
| 30 | u16 | proporção de exibição, altura (ex. 3) |
| 32 | u32 | flags (bit 0 = repetir) |

### Chunk

```
[ textura VQ do frame ][ preenchimento até o setor ][ setor de áudio ]
```

**Vídeo** – textura PowerVR VQ, *twiddled*, RGB565, sem mipmap. É exatamente o
que o PVR lê da VRAM, então o Dreamcast só copia:

- 2048 bytes de *codebook*: 256 entradas × 4 texels × 2 bytes. A ordem dos
  texels numa entrada é (x0,y0), (x0,y1), (x1,y0), (x1,y1).
- `(largura/2)²` bytes de índices, um por bloco 2×2, na ordem *twiddled*
  (bit 0 = y, bit 1 = x, bit 2 = y …).

O frame inteiro do vídeo é esticado para a textura quadrada; o player desenha de
volta na proporção `display_w:display_h`.

**Áudio** – um setor: `u32 n` seguido de `n` bytes de ADPCM Yamaha/AICA de 4 bits
(o mesmo do `BGM.ADP`). Estéreo: um byte por amostra estéreo, esquerdo no nibble
alto. Mono: duas amostras por byte, nibble baixo primeiro. O estado do
codificador continua de um chunk para o outro (o fluxo é contínuo), e o chunk
*i* carrega as amostras `floor(i·taxa/fps)` até `floor((i+1)·taxa/fps)`.

## Banda de leitura

Com 256×256 e áudio, cada chunk tem 10 setores (20 KB):

| fps | leitura |
|---|---|
| 15 | 300 KB/s |
| 20 | 400 KB/s |
| 24 | 480 KB/s |
| 30 | 600 KB/s |

Um clipe de 15 s a 20 fps ocupa ≈ 5,9 MB.
