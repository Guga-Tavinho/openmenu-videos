/*
 * File: video_preview.h
 * Project: backend
 *
 * Game video previews from /cd/VIDEO.DAT, drawn in place of the box art.
 * Format: docs/OMV_FORMAT.md
 */

#pragma once

/* Looks for VIDEO.DAT, loads its index and starts the reader thread.
 * Does nothing if the file is missing. */
void vp_init(void);

int vp_available(void);

/* Called by the UI every frame with the product (serial) of the item whose
 * art is on screen, or NULL when no art is shown. Playback starts after the
 * selection has stayed on the same item for a short delay, and stops on its
 * own if the UI stops calling this. */
void vp_select(const char* product);

/* Draws the current frame inside the box (letterboxed to the clip's aspect).
 * Returns 1 if something was drawn, 0 if the caller should draw the box art. */
int vp_draw(int x, int y, int w, int h);

/* Main loop tick: start/stop, frame upload, audio refill */
void vp_poll(void);

void vp_shutdown(void);

/* For the screensaver */
int vp_has(const char* product); /* the product has a clip in VIDEO.DAT */
void vp_force(int on);           /* while on, vp_select ignores Game Videos = Off */
int vp_playing(void);
int vp_clip_done(void); /* the playing clip has reached its last frame at least once */
