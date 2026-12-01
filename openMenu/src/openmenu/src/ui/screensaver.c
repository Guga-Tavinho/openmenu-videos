/*
 * File: screensaver.c
 * Project: ui
 *
 * After the menu sits idle for the chosen time (3, 5 or 10 minutes) this
 * takes over the screen with either the games' box art, one after another
 * with a fade, or their videos from VIDEO.DAT, one clip after another. Any
 * button, the stick, the keyboard or the mouse brings the menu back exactly
 * as it was; that first input is not passed on to the menu.
 */

#include <stdlib.h>
#include <string.h>

#include <arch/timer.h>
#include <kos.h>

#include <backend/gd_item.h>
#include <backend/gd_list.h>
#include <openmenu_settings.h>
#include "backend/video_preview.h"
#include "texture/txr_manager.h"
#include "ui/dc/mouse.h"
#include "ui/draw_prototypes.h"
#include "ui/font_prototypes.h"
#include "ui/screensaver.h"

extern image img_empty_boxart;

/* How long each picture stays up, and its fade in / fade out */
#define SS_SLIDE_MS      8000
#define SS_FADE_MS       700
/* A clip that has not started after this long is skipped */
#define SS_VIDEO_WAIT_MS 5000
/* Upper bound for one clip, in case one never reports its end */
#define SS_VIDEO_MAX_MS  90000
/* The game's name shows this long at the start of each clip */
#define SS_VIDEO_NAME_MS 5000
/* Box art drawn full height, centred on the 640x480 screen */
#define SS_ART_SIZE      480
/* Name bar along the bottom */
#define SS_BAR_H         32

static int active = 0;
static int waking = 0; /* swallow input until everything is let go */
static int mode = SCREENSAVER_IMAGES;
static uint64_t last_input_ms = 0;
static uint64_t item_ms = 0;

static const gd_item** games = NULL;
static int game_count = 0;
static int pos = 0;

static uint32_t
idle_limit_ms(void) {
#ifdef SS_IDLE_SECONDS_OVERRIDE
    /* test builds only: -DSS_IDLE_SECONDS_OVERRIDE=10 */
    return SS_IDLE_SECONDS_OVERRIDE * 1000u;
#else
    static const uint32_t minutes[] = {3, 5, 10};
    int i = sf_screensaver_idle[0];
    if (i < SCREENSAVER_IDLE_START || i > SCREENSAVER_IDLE_END) {
        i = SCREENSAVER_IDLE_5;
    }
    return minutes[i] * 60u * 1000u;
#endif
}

/* Every game on the SD card (not only the current folder or filter), one
 * entry per game even when it has several discs, in random order. */
static void
build_list(int need_video) {
    free(games);
    games = NULL;
    game_count = 0;

    int n = list_all_count();
    if (n <= 0) {
        return;
    }
    games = malloc((size_t)n * sizeof(*games));
    if (!games) {
        return;
    }
    for (int i = 0; i < n; i++) {
        const gd_item* it = list_all_get(i);
        if (!it || !strncmp(it->disc, "DIR", 3) || it->product[0] == '\0') {
            continue;
        }
        if (gd_item_disc_num(it->disc) > 1) {
            continue;
        }
        if (need_video && !vp_has(it->product)) {
            continue;
        }
        games[game_count++] = it;
    }
    for (int i = game_count - 1; i > 0; i--) {
        int j = rand() % (i + 1);
        const gd_item* t = games[i];
        games[i] = games[j];
        games[j] = t;
    }
}

static const gd_item*
current_game(void) {
    return game_count > 0 ? games[pos] : NULL;
}

static int
art_for(const gd_item* it, image* img) {
    if (!it || txr_get_large(it->product, img) == TXR_DEFERRED) {
        return 0;
    }
    return img->texture != img_empty_boxart.texture;
}

static void
next_item(void) {
    if (mode == SCREENSAVER_VIDEOS) {
        vp_select(NULL); /* stop, so even the same clip starts over */
    }
    if (game_count > 0) {
        pos = (pos + 1) % game_count;
        /* Pictures: skip games without box art (looks at most a full lap) */
        if (mode == SCREENSAVER_IMAGES) {
            image img;
            for (int tries = 0; tries < game_count && !art_for(games[pos], &img); tries++) {
                pos = (pos + 1) % game_count;
            }
        }
    }
    item_ms = timer_ms_gettime64();
}

static void
start(void) {
    mode = sf_screensaver[0];
    if (mode == SCREENSAVER_VIDEOS && vp_available()) {
        build_list(1);
        if (game_count == 0) {
            mode = SCREENSAVER_IMAGES; /* no game on the card has a video */
        }
    } else {
        mode = SCREENSAVER_IMAGES;
    }
    if (mode == SCREENSAVER_IMAGES) {
        build_list(0);
    }
    if (mode == SCREENSAVER_VIDEOS) {
        vp_force(1); /* plays even with Game Videos set to Off */
    }
    pos = game_count > 0 ? game_count - 1 : 0;
    active = 1;
    next_item();
}

static void
stop(void) {
    if (mode == SCREENSAVER_VIDEOS) {
        vp_select(NULL);
        vp_force(0);
    }
    active = 0;
    waking = 1;
}

int
ss_input(enum control input) {
    uint64_t now = timer_ms_gettime64();
    const mouse_frame_t* m = mouse_get_state();
    int any = input != NONE || (m && m->present && (m->moved || m->pressed || m->wheel));

    if (last_input_ms == 0) {
        last_input_ms = now;
    }
    if (waking) {
        /* The input that woke the menu up stays with the screensaver until
         * it is let go, so a held button does not also act on the menu. */
        last_input_ms = now;
        if (!any) {
            waking = 0;
        }
        return 1;
    }
    if (any) {
        last_input_ms = now;
        if (active) {
            stop();
            return 1;
        }
    }
    return 0;
}

void
ss_poll(void) {
    uint64_t now = timer_ms_gettime64();

    if (!active) {
        if (sf_screensaver[0] != SCREENSAVER_OFF && !waking && last_input_ms
            && now - last_input_ms >= idle_limit_ms()) {
            start();
        }
        return;
    }

    uint64_t t = now - item_ms;
    if (mode == SCREENSAVER_IMAGES) {
        if (t >= SS_SLIDE_MS) {
            next_item();
        }
        return;
    }

    /* Videos: keep the clip selected, move on when it has played once */
    const gd_item* it = current_game();
    if (!it) {
        return;
    }
    vp_select(it->product);
    if (vp_clip_done() || (!vp_playing() && t >= SS_VIDEO_WAIT_MS) || t >= SS_VIDEO_MAX_MS) {
        next_item();
    }
}

int
ss_active(void) {
    return active;
}

void
ss_draw_OP(void) {
    draw_draw_quad(0, 0, 640, 480, 0xFF000000);

    if (mode == SCREENSAVER_VIDEOS && vp_draw(0, 0, 640, 480)) {
        return;
    }
    /* Pictures, or the box art while the next clip loads */
    image img;
    if (art_for(current_game(), &img)) {
        draw_draw_image((640 - SS_ART_SIZE) / 2, (480 - SS_ART_SIZE) / 2, SS_ART_SIZE, SS_ART_SIZE, 0xFFFFFFFF, &img);
    }
}

static void
draw_name(const char* name) {
    char text[77];
    strncpy(text, name, sizeof(text) - 1);
    text[sizeof(text) - 1] = '\0';

    draw_draw_quad(0, 480 - SS_BAR_H, 640, SS_BAR_H, 0xA0000000);
    if (sf_ui[0] == UI_FOLDERS || sf_ui[0] == UI_SCROLL) {
        /* 8x16 bitmap font */
        font_bmp_begin_draw();
        font_bmp_set_color(0xFFFFFFFF);
        font_bmp_draw_main(320 - (int)strlen(text) * 4, 480 - SS_BAR_H + (SS_BAR_H - 16) / 2, text);
    } else {
        font_bmf_begin_draw();
        font_bmf_set_height(16.0f);
        font_bmf_draw_centered(320, 480 - SS_BAR_H + (SS_BAR_H - 16) / 2, 0xFFFFFFFF, text);
        font_bmf_set_height_default();
    }
}

void
ss_draw_TR(void) {
    const gd_item* it = current_game();
    uint64_t t = timer_ms_gettime64() - item_ms;

    if (it && (mode == SCREENSAVER_IMAGES || t < SS_VIDEO_NAME_MS)) {
        draw_name(it->name);
    }

    if (mode == SCREENSAVER_IMAGES) {
        /* Fade from black at the start of each picture and back at the end */
        int fade = 0;
        if (t < SS_FADE_MS) {
            fade = (int)(255 - t * 255 / SS_FADE_MS);
        } else if (t > SS_SLIDE_MS - SS_FADE_MS) {
            fade = (int)((t - (SS_SLIDE_MS - SS_FADE_MS)) * 255 / SS_FADE_MS);
        }
        if (fade > 255) {
            fade = 255;
        }
        if (fade > 0) {
            draw_draw_quad(0, 0, 640, 480, (uint32_t)fade << 24);
        }
    }
}
