/*
 * File: i18n.c
 * Project: ui
 * -----
 * Menu text translation, see i18n.h.
 */

#include "ui/i18n.h"

#include <stdlib.h>
#include <string.h>

#include <openmenu_settings.h>

typedef struct i18n_pair {
    const char* en;
    const char* pt; /* UTF-8 */
} i18n_pair;

#include "ui/i18n_pt_br.inc"

#define I18N_COUNT ((int)(sizeof(i18n_pt_br) / sizeof(i18n_pt_br[0])))
#define I18N_SLOTS 2048 /* power of two, well above I18N_COUNT */

/* Unicode code point -> private glyph code -> plain letter */
static const struct {
    uint16_t cp;
    uint8_t code;
    uint8_t ascii;
} accent_map[] = {
    {0xE1, 0x80, 'a'}, {0xE0, 0x81, 'a'}, {0xE2, 0x82, 'a'}, {0xE3, 0x83, 'a'}, {0xE9, 0x84, 'e'},
    {0xEA, 0x85, 'e'}, {0xED, 0x86, 'i'}, {0xF3, 0x87, 'o'}, {0xF4, 0x88, 'o'}, {0xF5, 0x89, 'o'},
    {0xFA, 0x8A, 'u'}, {0xE7, 0x8B, 'c'}, {0xFC, 0x8C, 'u'}, {0xC1, 0x8D, 'A'}, {0xC0, 0x8E, 'A'},
    {0xC2, 0x8F, 'A'}, {0xC3, 0x90, 'A'}, {0xC9, 0x91, 'E'}, {0xCA, 0x92, 'E'}, {0xCD, 0x93, 'I'},
    {0xD3, 0x94, 'O'}, {0xD4, 0x95, 'O'}, {0xD5, 0x96, 'O'}, {0xDA, 0x97, 'U'}, {0xC7, 0x98, 'C'},
};
#define ACCENT_COUNT ((int)(sizeof(accent_map) / sizeof(accent_map[0])))

static uint16_t slots[I18N_SLOTS]; /* entry index + 1, 0 = empty */
static char* encoded[I18N_COUNT];
static int ready;

/* Program literals live between the end of .text and the end of .data
 * (KOS shlelf.xc); heap, stack and .bss buffers do not */
extern char etext[];
extern char edata[];

static uint32_t
hash_str(const char* s) {
    uint32_t h = 2166136261u;
    while (*s) {
        h ^= (unsigned char)*s++;
        h *= 16777619u;
    }
    return h;
}

/* UTF-8 -> private glyph codes; anything else outside ASCII becomes '?' */
static char*
encode(const char* utf8) {
    char* out = malloc(strlen(utf8) + 1);
    if (!out) {
        return NULL;
    }
    const unsigned char* s = (const unsigned char*)utf8;
    char* o = out;
    while (*s) {
        uint32_t cp;
        if (*s < 0x80) {
            cp = *s++;
        } else if ((*s & 0xE0) == 0xC0 && s[1]) {
            cp = ((uint32_t)(s[0] & 0x1F) << 6) | (s[1] & 0x3F);
            s += 2;
        } else {
            /* 3/4-byte sequences are not used by the table */
            s++;
            while ((*s & 0xC0) == 0x80) {
                s++;
            }
            *o++ = '?';
            continue;
        }
        if (cp < 0x80) {
            *o++ = (char)cp;
            continue;
        }
        char c = '?';
        for (int i = 0; i < ACCENT_COUNT; i++) {
            if (accent_map[i].cp == cp) {
                c = (char)accent_map[i].code;
                break;
            }
        }
        *o++ = c;
    }
    *o = '\0';
    return out;
}

static void
i18n_build(void) {
    ready = 1;
    for (int i = 0; i < I18N_COUNT; i++) {
        encoded[i] = encode(i18n_pt_br[i].pt);
        if (!encoded[i]) {
            continue;
        }
        uint32_t slot = hash_str(i18n_pt_br[i].en) & (I18N_SLOTS - 1);
        while (slots[slot]) {
            slot = (slot + 1) & (I18N_SLOTS - 1);
        }
        slots[slot] = (uint16_t)(i + 1);
    }
}

const char*
tr(const char* str) {
    if (!str || !*str || !sf_language || sf_language[0] != LANGUAGE_PT_BR) {
        return str;
    }
    if (!ready) {
        i18n_build();
    }
    uint32_t slot = hash_str(str) & (I18N_SLOTS - 1);
    while (slots[slot]) {
        const int i = slots[slot] - 1;
        if (!strcmp(i18n_pt_br[i].en, str)) {
            return encoded[i];
        }
        slot = (slot + 1) & (I18N_SLOTS - 1);
    }
    return str;
}

const char*
i18n_auto(const char* str) {
    if ((const char*)str >= etext && (const char*)str < edata) {
        return tr(str);
    }
    return str;
}

unsigned char
i18n_fold(unsigned char c) {
    if (c >= I18N_GLYPH_FIRST && c <= I18N_GLYPH_LAST) {
        return accent_map[c - I18N_GLYPH_FIRST].ascii;
    }
    return c;
}
