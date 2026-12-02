"""Builds CardManager/src/GDMENUCardManager.Core/Localization/pt-BR.json.

Inputs (all in tools/i18n):
- cm_keys.json   English keys, in order (written by extract_cardmanager.py + filter_cm.py)
- cm_pt_*.txt    "index|translation" lines, JSON string escapes (\\n, \\")
- EXTRA below    text the extractor cannot see (labels split around bound runs,
                 converter output, strings added for the language option)

Button names quoted inside messages ("click Save Changes") are switched to the
Portuguese labels the buttons now show.
"""
import glob
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "..", "CardManager", "src", "GDMENUCardManager.Core",
                                    "Localization", "pt-BR.json"))

EXTRA = {
    # About window
    "Check GitHub for a newer version of this edition": "Procurar no GitHub uma versão mais nova desta edição",
    "Game videos, screensaver and PT-BR translation - Tavinho Games; GDEMU - Deunan; gdMenu - neuroacid; openMenu - mrneo240; GdiBuilder - Paul Kratt; GdiShrink - FamilyGuy; Aaru - Natalia Portillo; PuyoTools - Nick Woronekin; Redump2CDI - darc; gdidrop - feyris-tan; libchdr - Romain Tisserand; ImageSharp - SixLabors; ClosedXML - Jan Havlíček; 7z - Igor Pavlov; SevenZipSharp - Joel Ahlgren":
        "Vídeos dos jogos, protetor de tela e tradução PT-BR - Tavinho Games; GDEMU - Deunan; gdMenu - neuroacid; openMenu - mrneo240; GdiBuilder - Paul Kratt; GdiShrink - FamilyGuy; Aaru - Natalia Portillo; PuyoTools - Nick Woronekin; Redump2CDI - darc; gdidrop - feyris-tan; libchdr - Romain Tisserand; ImageSharp - SixLabors; ClosedXML - Jan Havlíček; 7z - Igor Pavlov; SevenZipSharp - Joel Ahlgren",
    "Games List [": "Lista de jogos [",
    "Assign": "Atribuir",
    "Credits of this edition": "Créditos desta edição",
    "Game videos, screensaver and Brazilian Portuguese translation":
        "Vídeos dos jogos, protetor de tela e tradução para português do Brasil",
    "Based on": "Baseado em",
    # video preview in the artwork window
    "Click to pause or play": "Clique para pausar ou tocar",
    "Video as openMenu plays it. Click it to pause.": "Vídeo como o openMenu mostra. Clique para pausar.",
    "Cover. Press > to watch the video.": "Capa. Clique em > para ver o vídeo.",
    # online videos
    "Search Online": "Buscar online",
    "Find this game's video in the online video repository, then download and convert it":
        "Procura o vídeo deste jogo no repositório online, baixa e converte",
    "Search Online Video": "Buscar vídeo online",
    "Videos from {0}": "Vídeos de {0}",
    "Search:": "Buscar:",
    "Download and Convert": "Baixar e converter",
    "Download and Convert ({0})": "Baixar e converter ({0})",
    "Nothing found. Try fewer words.": "Nada encontrado. Tente menos palavras.",
    "{0} video(s)": "{0} vídeo(s)",
    "Could not read the online video list:": "Não foi possível ler a lista de vídeos online:",
    "Downloading {0}...": "Baixando {0}...",
    "Online Videos": "Vídeos online",
    "Find, download and convert videos from the online repository for the games that have none":
        "Procura, baixa e converte vídeos do repositório online para os jogos que ainda não têm",
    "(none, double-click to choose)": "(nenhum, clique duas vezes para escolher)",
    "good": "boa",
    "check": "conferir",
    "Finds a video in {0} for each game that has none. Check the list: untick what you don't want and double-click a game to pick another video.":
        "Procura em {0} um vídeo para cada jogo que ainda não tem. Confira a lista: desmarque o que não quiser e clique duas vezes num jogo para escolher outro vídeo.",
    "Select all": "Marcar todos",
    "Select none": "Desmarcar todos",
    "Use": "Usar",
    "Game": "Jogo",
    "Video found": "Vídeo encontrado",
    "Match": "Semelhança",
    "Result": "Resultado",
    "Reading the online video list...": "Lendo a lista de vídeos online...",
    "Every game on the list already has a video.": "Todos os jogos da lista já têm vídeo.",
    "{0} game(s) without a video. {1} with a good match are ticked.":
        "{0} jogo(s) sem vídeo. {1} com boa semelhança já estão marcados.",
    "Stop": "Parar",
    "downloading...": "baixando...",
    "converting...": "convertendo...",
    "{0} of {1}: downloading {2}": "{0} de {1}: baixando {2}",
    "{0} of {1}: converting {2}": "{0} de {1}: convertendo {2}",
    "stopped": "parado",
    "{0} video(s) converted, {1} failed.": "{0} vídeo(s) convertido(s), {1} com erro.",
    "Click \"Save Changes\" in the main window to send them to the SD card.":
        "Clique em \"Salvar alterações\" na janela principal para enviar ao SD.",
    "Converting videos needs ffmpeg.": "Converter vídeos precisa do ffmpeg.",
    "Close": "Fechar",
    "Manage": "Editar",
    "The new language is used after GD MENU Card Manager restarts. Restart now?":
        "O novo idioma passa a valer quando o GD MENU Card Manager reiniciar. Reiniciar agora?",
    "Video converted ({0} s, {1}, {2}).": "Vídeo convertido ({0} s, {1}, {2}).",
    "Changes take effect after clicking \"Save Changes\" in the main window.":
        "As alterações valem depois de clicar em \"Salvar alterações\" na janela principal.",
    "with sound": "com som",
    "stereo": "estéreo",
    "mono": "mono",
    "Location": "Local",
    "SD #": "SD nº",
    "Information": "Informação",
    "Confirmation": "Confirmação",
    "Error": "Erro",
    "Yes": "Sim",
    "No": "Não",
    "OK": "OK",
}

# English button/tab names as they appear inside messages -> their Portuguese labels
UI_NAMES = [
    ("\"Save Changes\"", "\"Salvar alterações\""),
    ("Save Changes", "Salvar alterações"),
    ("\"Begin Import\"", "\"Começar importação\""),
    ("\"Begin Export\"", "\"Começar exportação\""),
    ("\"Clear DATs\"", "\"Limpar DATs\""),
    ("\"Browse\"", "\"Procurar\""),
    ("\"Apply\"", "\"Aplicar\""),
    ("Apply Changes", "Aplicar alterações"),
    ("Assign/Manage", "Atribuir/Gerenciar"),
    ("Folder Tools", "Ferramentas de pastas"),
    ("aba Folder Artwork", "aba Capas de pasta"),
    ("Batch Folder Move/Rename", "Mover/renomear pastas em lote"),
    ("Assign Additional Folder Paths", "Atribuir caminhos de pasta adicionais"),
    ("Assign Folder Path", "Atribuir caminho de pasta"),
    ("Auto Rename", "Renomear automaticamente"),
    ("[Sort List]", "[Ordenar lista]"),
    ("coluna Artwork", "coluna Capas"),
    ("\"Honor Menu Defaults\"", "\"Usar padrões do menu\""),
    ("\"Play BGM\"", "\"Música de fundo\""),
    ("\"Exit to BIOS\"", "\"Sair para a BIOS\""),
]


def main():
    keys = json.load(open(os.path.join(HERE, "cm_keys.json"), encoding="utf-8"))
    table = {}
    for path in sorted(glob.glob(os.path.join(HERE, "cm_pt_*.txt"))):
        for line in open(path, encoding="utf-8"):
            line = line.rstrip("\n")
            if not line.strip():
                continue
            idx, _, text = line.partition("|")
            text = json.loads('"' + text + '"')
            for en, pt in UI_NAMES:
                text = text.replace(en, pt)
            table[keys[int(idx)]] = text
    for en, pt in EXTRA.items():
        table.setdefault(en, pt)
    # Pieces of a sentence split around a bold word keep the English spacing
    for en, pt in table.items():
        lead = en[:len(en) - len(en.lstrip())]
        trail = en[len(en.rstrip()):]
        table[en] = lead + pt.strip() + trail
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(dict(sorted(table.items())), f, ensure_ascii=False, indent=1)
    print(len(table), "translations ->", OUT)


if __name__ == "__main__":
    main()
