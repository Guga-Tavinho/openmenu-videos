/*
 * File: i18n.h
 * Project: ui
 * -----
 * Menu text translation (English / Brazilian Portuguese).
 *
 * Every string in the code stays in English and doubles as the lookup key.
 * The fonts translate program text on their own (i18n_auto), so most call
 * sites need nothing; text that is assembled at runtime (snprintf, strcpy)
 * translates its literal pieces with tr() before formatting.
 *
 * Accented letters: the fonts only cover ASCII, so translations are stored in
 * UTF-8 and converted at startup to the private byte codes below, which the
 * bundled GDMNUFNT.PVR and BASILEA fonts carry as extra glyphs. A font without
 * them (a custom theme font) draws the plain letter instead (i18n_fold).
 */

#pragma once

#include <stdint.h>

/* Private glyph codes, shared with tools/i18n/add_accents.py */
#define I18N_GLYPH_FIRST 0x80 /* a-acute */
#define I18N_GLYPH_LAST  0x98 /* C-cedilla */

/* Translated text for the current language, or str itself */
const char* tr(const char* str);

/* tr() for program literals only: text read from the SD card (game names,
 * folder names) is returned untouched even if it matches an English key */
const char* i18n_auto(const char* str);

/* Plain ASCII letter for a private glyph code; other bytes are returned as is */
unsigned char i18n_fold(unsigned char c);
