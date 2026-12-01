/*
 * File: video_preview.c
 * Project: backend
 *
 * Plays short game videos from /cd/VIDEO.DAT in place of the box art.
 *
 * Every frame of a clip is a PowerVR VQ texture (2 KB codebook + 1 byte per
 * 2x2 block), so the SH4 does no decoding at all. A reader thread pulls fixed
 * size chunks (one frame of video plus that frame's slice of AICA ADPCM audio)
 * off the disc into a small ring. The main loop copies the frame that is due
 * into one of three VRAM textures, and the audio goes to a KOS ADPCM stream,
 * the same way BGM.ADP is played.
 *
 * Layout of VIDEO.DAT and of each clip: docs/OMV_FORMAT.md
 */

#include <malloc.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

#include <arch/timer.h>
#include <dc/pvr.h>
#include <dc/sound/stream.h>
#include <kos.h>
#include <kos/mutex.h>
#include <kos/thread.h>

#include <openmenu_settings.h>
#include <texture/serial_sanitize.h>
#include "backend/bgm.h"
#include "backend/video_preview.h"
#include "ui/draw_prototypes.h"

#define VP_FILE             "/cd/VIDEO.DAT"
#define VP_SECTOR           2048

/* Largest clip this player accepts: 256x256 VQ + one audio sector */
#define VP_MAX_SIZE         256
#define VP_MAX_VIDEO_BYTES  (2048 + (VP_MAX_SIZE / 2) * (VP_MAX_SIZE / 2))
#define VP_MAX_CHUNK        (VP_MAX_VIDEO_BYTES + VP_SECTOR)

/* 12 frames of read-ahead, 240 KB of main RAM */
#define VP_SLOTS            12
/* Frames ready before the clip starts */
#define VP_MIN_PREFILL      4
/* Three textures so the PVR never samples the one being written */
#define VP_TEXTURES         3

/* Audio sits here between the reader thread and the AICA stream */
#define VP_AUDIO_RING       (64 << 10)
/* Per channel AICA buffer. KOS prefills bufsize * channels bytes at start,
 * which for 22 kHz stereo is about 0.37 s of sound. */
#define VP_STREAM_BUF       4096
#define VP_STAGING          (VP_STREAM_BUF * 2)

/* How long the cursor must rest on a game before its video starts */
#define VP_START_DELAY_MS   600
/* The UI must call vp_select at least this often or playback stops */
#define VP_SELECT_TIMEOUT   3

#define VP_FLAG_LOOP        1

typedef struct vp_index_entry {
    char id[16];
    uint32_t start_sector;
    uint32_t sector_count;
    uint32_t frame_count;
    uint32_t reserved;
} vp_index_entry;

typedef struct vp_clip_header {
    char magic[4];
    uint16_t width;
    uint16_t height;
    uint16_t fps_num;
    uint16_t fps_den;
    uint32_t frame_count;
    uint32_t audio_rate;
    uint16_t audio_channels;
    uint16_t chunk_sectors;
    uint32_t video_bytes;
    uint16_t display_w;
    uint16_t display_h;
    uint32_t flags;
} vp_clip_header;

_Static_assert(sizeof(vp_index_entry) == 32, "index entry layout");
_Static_assert(sizeof(vp_clip_header) == 36, "clip header layout");

typedef enum vp_state {
    VP_IDLE,      /* nothing selected or no video for it */
    VP_WAITING,   /* cursor resting, start delay running */
    VP_BUFFERING, /* reader filling the ring */
    VP_PLAYING,
} vp_state;

typedef struct vp_slot {
    uint8_t data[VP_MAX_CHUNK] __attribute__((aligned(32)));
    uint32_t frame;
} vp_slot;

/* ---- set up once ---- */
static int vp_ok = 0;
static vp_index_entry* index_entries = NULL;
static uint32_t index_count = 0;
static pvr_ptr_t textures[VP_TEXTURES];
static kthread_t* reader = NULL;

/* ---- main thread only ---- */
static vp_state state = VP_IDLE;
static char cur_id[16];
static int cur_entry = -1;
static int force_on = 0;
static uint64_t select_ms = 0;
static uint32_t frame_tick = 0;
static uint32_t last_select_tick = 0;
static uint64_t play_start_ms = 0;
static int32_t shown_frame = -1;
static int cur_tex = -1;
static int next_tex = 0;
static vp_clip_header clip; /* copy of the playing clip's header */
static snd_stream_hnd_t stream_hnd = SND_STREAM_INVALID;
static int audio_on = 0;
static uint8_t staging[VP_STAGING] __attribute__((aligned(32)));

/* ---- shared with the reader, guarded by lock ---- */
static mutex_t lock = MUTEX_INITIALIZER;
static volatile int reader_quit = 0;
static uint32_t req_gen = 0;   /* bumped on every start/stop */
static int req_entry = -1;     /* clip the reader should stream, -1 none */
static uint32_t hdr_gen = 0;   /* generation whose header is in hdr */
static vp_clip_header hdr;
static int hdr_bad = 0;        /* header for req_gen failed to load */
static uint32_t slot_r = 0, slot_w = 0;
static int reader_done = 0;    /* non looping clip fully read */
static vp_slot slots[VP_SLOTS];
static uint8_t audio_ring[VP_AUDIO_RING] __attribute__((aligned(32)));
static uint32_t a_head = 0, a_tail = 0, a_level = 0;

static uint16_t
rd16(const uint8_t* p) {
    return (uint16_t)(p[0] | (p[1] << 8));
}

static uint32_t
rd32(const uint8_t* p) {
    return p[0] | (p[1] << 8) | (p[2] << 16) | ((uint32_t)p[3] << 24);
}

static int
entry_cmp(const void* key, const void* item) {
    return strcmp((const char*)key, ((const vp_index_entry*)item)->id);
}

static int
find_entry(const char* id) {
    const vp_index_entry* e = bsearch(id, index_entries, index_count, sizeof(vp_index_entry), entry_cmp);
    return e ? (int)(e - index_entries) : -1;
}

/* Index ids are serials with only letters and digits, uppercase */
static void
make_id(const char* product, char out[16]) {
    const char* s = serial_santize_art(product);
    int n = 0;
    for (; *s && n < 15; s++) {
        char c = *s;
        if (c >= 'a' && c <= 'z') {
            c -= 32;
        }
        if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) {
            out[n++] = c;
        }
    }
    out[n] = '\0';
}

static int
header_valid(const vp_clip_header* h) {
    if (memcmp(h->magic, "OMV1", 4) != 0) {
        return 0;
    }
    if (h->width != h->height || h->width < 64 || h->width > VP_MAX_SIZE || (h->width & (h->width - 1))) {
        return 0;
    }
    if (h->video_bytes != 2048u + (h->width / 2u) * (h->width / 2u)) {
        return 0;
    }
    if (!h->chunk_sectors || h->chunk_sectors * VP_SECTOR > VP_MAX_CHUNK) {
        return 0;
    }
    if (!h->fps_num || !h->fps_den || !h->frame_count) {
        return 0;
    }
    if (h->audio_rate && (h->audio_rate < 8000 || h->audio_rate > 44100
                          || (h->audio_channels != 1 && h->audio_channels != 2))) {
        return 0;
    }
    if (h->audio_rate && h->chunk_sectors * VP_SECTOR < ((h->video_bytes + VP_SECTOR - 1) & ~(VP_SECTOR - 1)) + VP_SECTOR) {
        return 0;
    }
    return 1;
}

static void
parse_header(const uint8_t* b, vp_clip_header* h) {
    memcpy(h->magic, b, 4);
    h->width = rd16(b + 4);
    h->height = rd16(b + 6);
    h->fps_num = rd16(b + 8);
    h->fps_den = rd16(b + 10);
    h->frame_count = rd32(b + 12);
    h->audio_rate = rd32(b + 16);
    h->audio_channels = rd16(b + 20);
    h->chunk_sectors = rd16(b + 22);
    h->video_bytes = rd32(b + 24);
    h->display_w = rd16(b + 28);
    h->display_h = rd16(b + 30);
    h->flags = rd32(b + 32);
}

/* -------------------------------------------------------------------------
 * Reader thread
 * ---------------------------------------------------------------------- */

static void
audio_push(const uint8_t* src, uint32_t n) {
    /* caller holds lock */
    if (n > VP_AUDIO_RING - a_level) {
        n = VP_AUDIO_RING - a_level; /* should not happen, the slot ring bounds read-ahead */
    }
    uint32_t first = VP_AUDIO_RING - a_head;
    if (first > n) {
        first = n;
    }
    memcpy(audio_ring + a_head, src, first);
    memcpy(audio_ring, src + first, n - first);
    a_head = (a_head + n) % VP_AUDIO_RING;
    a_level += n;
}

static void*
reader_main(void* param) {
    (void)param;
    static uint8_t sector[VP_SECTOR] __attribute__((aligned(32)));
    file_t fd = fs_open(VP_FILE, O_RDONLY);
    uint32_t my_gen = 0;
    vp_clip_header h = {0};
    uint32_t base = 0;     /* byte offset of the clip header */
    uint32_t next = 0;     /* next frame number to read (keeps counting across loops) */
    int active = 0;
    int expect_pos = -1;   /* frame index the file position is at, -1 unknown */

    if (fd == -1) {
        return NULL;
    }

    while (!reader_quit) {
        mutex_lock(&lock);
        uint32_t gen = req_gen;
        int entry = req_entry;
        uint32_t used = slot_w - slot_r;
        int done = reader_done;
        mutex_unlock(&lock);

        if (gen != my_gen) {
            my_gen = gen;
            active = 0;
            next = 0;
            expect_pos = -1;
            if (entry >= 0) {
                base = index_entries[entry].start_sector * VP_SECTOR;
                int ok = fs_seek(fd, base, SEEK_SET) >= 0 && fs_read(fd, sector, VP_SECTOR) == VP_SECTOR;
                if (ok) {
                    parse_header(sector, &h);
                    ok = header_valid(&h);
                }
                mutex_lock(&lock);
                if (gen == req_gen) {
                    if (ok) {
                        hdr = h;
                        hdr_gen = gen;
                        active = 1;
                        expect_pos = 0;
                    } else {
                        hdr_bad = 1;
                    }
                }
                mutex_unlock(&lock);
            }
            continue;
        }

        if (!active || done || used >= VP_SLOTS) {
            thd_sleep(2);
            continue;
        }

        const uint32_t chunk = h.chunk_sectors * VP_SECTOR;
        const uint32_t idx = next % h.frame_count;
        vp_slot* s = &slots[slot_w % VP_SLOTS]; /* only this thread moves slot_w */

        if (expect_pos != (int)idx) {
            fs_seek(fd, base + VP_SECTOR + idx * chunk, SEEK_SET);
        }
        ssize_t got = fs_read(fd, s->data, chunk);
        if (got != (ssize_t)chunk) {
            /* read error: try the same frame again from a known position */
            expect_pos = -1;
            thd_sleep(5);
            continue;
        }
        expect_pos = (int)idx + 1;
        if (expect_pos >= (int)h.frame_count) {
            expect_pos = -1; /* loop wraps to the first chunk */
        }
        s->frame = next;

        mutex_lock(&lock);
        if (gen == req_gen) {
            if (h.audio_rate) {
                const uint8_t* a = s->data + ((h.video_bytes + VP_SECTOR - 1) & ~(VP_SECTOR - 1));
                uint32_t n = rd32(a);
                if (n <= VP_SECTOR - 4) {
                    audio_push(a + 4, n);
                }
            }
            slot_w++;
            next++;
            if (!(h.flags & VP_FLAG_LOOP) && next >= h.frame_count) {
                reader_done = 1;
            }
        }
        mutex_unlock(&lock);
    }

    fs_close(fd);
    return NULL;
}

/* -------------------------------------------------------------------------
 * Audio
 * ---------------------------------------------------------------------- */

static void*
vp_stream_callback(snd_stream_hnd_t hnd, int bytes_req, int* bytes_recv) {
    (void)hnd;
    if (bytes_req > VP_STAGING) {
        bytes_req = VP_STAGING;
    }

    mutex_lock(&lock);
    uint32_t have = a_level < (uint32_t)bytes_req ? a_level : (uint32_t)bytes_req;
    uint32_t first = VP_AUDIO_RING - a_tail;
    if (first > have) {
        first = have;
    }
    memcpy(staging, audio_ring + a_tail, first);
    memcpy(staging + first, audio_ring, have - first);
    a_tail = (a_tail + have) % VP_AUDIO_RING;
    a_level -= have;
    mutex_unlock(&lock);

    /* Underrun: silence keeps KOS in step (same as bgm.c) */
    if (have < (uint32_t)bytes_req) {
        memset(staging + have, 0, (uint32_t)bytes_req - have);
    }
    *bytes_recv = bytes_req;
    return staging;
}

static void
audio_start(void) {
    if (!clip.audio_rate || sf_video[0] == VIDEO_SILENT || !bgm_ensure_sound()) {
        return;
    }
    if (stream_hnd == SND_STREAM_INVALID) {
        stream_hnd = snd_stream_alloc(vp_stream_callback, VP_STREAM_BUF);
        if (stream_hnd == SND_STREAM_INVALID) {
            return;
        }
    }
    bgm_set_suspended(1);
    bgm_poll(); /* lets the music stream stop before ours starts */
    snd_stream_start_adpcm(stream_hnd, clip.audio_rate, clip.audio_channels == 2);
    snd_stream_volume(stream_hnd, 255);
    audio_on = 1;
}

static void
audio_stop(void) {
    if (audio_on) {
        snd_stream_stop(stream_hnd);
        audio_on = 0;
    }
    bgm_set_suspended(0);
}

/* -------------------------------------------------------------------------
 * Main thread
 * ---------------------------------------------------------------------- */

static void
request(int entry) {
    mutex_lock(&lock);
    req_gen++;
    req_entry = entry;
    hdr_bad = 0;
    slot_r = slot_w = 0;
    reader_done = 0;
    a_head = a_tail = a_level = 0;
    mutex_unlock(&lock);
}

static void
stop_playback(void) {
    if (state == VP_BUFFERING || state == VP_PLAYING) {
        request(-1);
    }
    audio_stop();
    state = VP_IDLE;
    cur_tex = -1;
    shown_frame = -1;
}

void
vp_init(void) {
    uint8_t* sector = NULL;
    uint32_t index_sectors = 0;
    file_t fd = fs_open(VP_FILE, O_RDONLY);
    if (fd == -1) {
        return;
    }

    sector = memalign(32, VP_SECTOR);
    if (!sector || fs_read(fd, sector, VP_SECTOR) != VP_SECTOR || memcmp(sector, "OMVP", 4) != 0
        || rd32(sector + 4) != 1) {
        goto fail;
    }
    index_count = rd32(sector + 8);
    index_sectors = rd32(sector + 12);
    if (!index_count || index_count > 4096 || index_sectors * VP_SECTOR < index_count * sizeof(vp_index_entry)) {
        goto fail;
    }
    index_entries = memalign(32, index_sectors * VP_SECTOR);
    if (!index_entries || fs_read(fd, index_entries, index_sectors * VP_SECTOR) != (ssize_t)(index_sectors * VP_SECTOR)) {
        goto fail;
    }
    for (uint32_t i = 0; i < index_count; i++) {
        index_entries[i].id[15] = '\0';
    }

    for (int i = 0; i < VP_TEXTURES; i++) {
        textures[i] = pvr_mem_malloc(VP_MAX_VIDEO_BYTES);
        if (!textures[i]) {
            goto fail;
        }
    }

    fs_close(fd);
    free(sector);

    reader_quit = 0;
    reader = thd_create(false, reader_main, NULL);
    if (!reader) {
        vp_shutdown();
        return;
    }
    vp_ok = 1;
    return;

fail:
    for (int i = 0; i < VP_TEXTURES; i++) {
        if (textures[i]) {
            pvr_mem_free(textures[i]);
            textures[i] = NULL;
        }
    }
    free(index_entries);
    index_entries = NULL;
    index_count = 0;
    free(sector);
    fs_close(fd);
}

int
vp_available(void) {
    return vp_ok;
}

void
vp_select(const char* product) {
    if (!vp_ok) {
        return;
    }
    last_select_tick = frame_tick;

    char id[16] = {0};
    if (product && (sf_video[0] != VIDEO_OFF || force_on)) {
        make_id(product, id);
    }
    if (!strcmp(id, cur_id)) {
        return;
    }

    stop_playback();
    strcpy(cur_id, id);
    cur_entry = id[0] ? find_entry(id) : -1;
    if (cur_entry >= 0) {
        state = VP_WAITING;
        select_ms = timer_ms_gettime64();
    }
}

static void
upload_due_frames(void) {
    uint64_t now = timer_ms_gettime64();
    int64_t due = (int64_t)((now - play_start_ms) * clip.fps_num / (1000ull * clip.fps_den));
    if (!(clip.flags & VP_FLAG_LOOP) && due >= (int64_t)clip.frame_count) {
        due = clip.frame_count - 1;
    }

    /* Skip every ready frame up to the one that is due and only upload that
     * one: if the disc fell behind, the picture catches up with the sound. */
    vp_slot* pick = NULL;
    uint32_t consumed = 0;
    mutex_lock(&lock);
    uint32_t r = slot_r, w = slot_w;
    mutex_unlock(&lock);
    while (r + consumed < w) {
        vp_slot* s = &slots[(r + consumed) % VP_SLOTS];
        if ((int64_t)s->frame > due) {
            break;
        }
        pick = s;
        consumed++;
    }
    if (!pick) {
        return;
    }

    pvr_txr_load(pick->data, textures[next_tex], clip.video_bytes);
    cur_tex = next_tex;
    next_tex = (next_tex + 1) % VP_TEXTURES;
    shown_frame = (int32_t)pick->frame;

    mutex_lock(&lock);
    slot_r += consumed;
    mutex_unlock(&lock);
}

void
vp_poll(void) {
    if (!vp_ok) {
        return;
    }
    frame_tick++;

    if (state != VP_IDLE && frame_tick - last_select_tick > VP_SELECT_TIMEOUT) {
        /* the UI no longer shows this item's art */
        stop_playback();
        cur_id[0] = '\0';
        return;
    }

    switch (state) {
        case VP_IDLE: break;

        case VP_WAITING:
            if (timer_ms_gettime64() - select_ms >= VP_START_DELAY_MS) {
                request(cur_entry);
                state = VP_BUFFERING;
            }
            break;

        case VP_BUFFERING: {
            mutex_lock(&lock);
            int have_hdr = (hdr_gen == req_gen);
            int bad = hdr_bad;
            uint32_t ready = slot_w - slot_r;
            uint32_t alevel = a_level;
            int done = reader_done;
            if (have_hdr) {
                clip = hdr;
            }
            mutex_unlock(&lock);

            if (bad) {
                stop_playback(); /* cur_id stays, so this clip is not retried */
                break;
            }
            if (!have_hdr) {
                break;
            }
            uint32_t want = clip.frame_count < VP_MIN_PREFILL ? clip.frame_count : VP_MIN_PREFILL;
            uint32_t audio_want = clip.audio_rate ? VP_STREAM_BUF * clip.audio_channels : 0;
            int full = (ready >= VP_SLOTS) || done;
            if (ready >= want && (alevel >= audio_want || full)) {
                audio_start();
                play_start_ms = timer_ms_gettime64();
                shown_frame = -1;
                state = VP_PLAYING;
                upload_due_frames();
            }
            break;
        }

        case VP_PLAYING:
            upload_due_frames();
            if (audio_on && sf_video[0] == VIDEO_SILENT) {
                audio_stop(); /* switched to "No Sound" while playing */
            }
            if (audio_on) {
                snd_stream_poll(stream_hnd);
            }
            break;
    }
}

int
vp_draw(int x, int y, int w, int h) {
    if (!vp_ok || state != VP_PLAYING || cur_tex < 0) {
        return 0;
    }

    image img;
    memset(&img, 0, sizeof(img));
    img.width = clip.width;
    img.height = clip.height;
    img.format = PVR_TXRFMT_RGB565 | PVR_TXRFMT_VQ_ENABLE | PVR_TXRFMT_TWIDDLED;
    img.texture = textures[cur_tex];

    /* fit the clip's display aspect inside the box */
    float dw = (float)w, dh = (float)h;
    if (clip.display_w && clip.display_h) {
        float aspect = (float)clip.display_w / (float)clip.display_h;
        if (dw / dh > aspect) {
            dw = dh * aspect;
        } else {
            dh = dw / aspect;
        }
    }
    draw_draw_quad(x, y, (float)w, (float)h, 0xFF000000);
    draw_draw_image(x + (int)((w - dw) / 2), y + (int)((h - dh) / 2), dw, dh, 0xFFFFFFFF, &img);
    return 1;
}

int
vp_has(const char* product) {
    if (!vp_ok || !product) {
        return 0;
    }
    char id[16];
    make_id(product, id);
    return id[0] && find_entry(id) >= 0;
}

void
vp_force(int on) {
    force_on = on;
}

int
vp_playing(void) {
    return vp_ok && state == VP_PLAYING && cur_tex >= 0;
}

int
vp_clip_done(void) {
    return vp_playing() && shown_frame >= (int32_t)clip.frame_count - 1;
}

void
vp_shutdown(void) {
    if (reader) {
        reader_quit = 1;
        thd_join(reader, NULL);
        reader = NULL;
    }
    if (stream_hnd != SND_STREAM_INVALID) {
        if (audio_on) {
            snd_stream_stop(stream_hnd);
            audio_on = 0;
        }
        snd_stream_destroy(stream_hnd);
        stream_hnd = SND_STREAM_INVALID;
    }
    bgm_set_suspended(0);
    state = VP_IDLE;
    cur_tex = -1;
    vp_ok = 0;
}
