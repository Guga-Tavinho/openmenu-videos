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
    "Games List [": "Lista de jogos [",
    "Assign": "Atribuir",
    "Credits of this edition": "Créditos desta edição",
    "Game videos, screensaver and Brazilian Portuguese translation":
        "Vídeos dos jogos, protetor de tela e tradução para português do Brasil",
    "Based on": "Baseado em",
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
