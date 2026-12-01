#pragma once

void bgm_init(void);

int bgm_available(void);

void bgm_poll(void);

void bgm_shutdown(void);

/* Brings up the KOS stream system once (shared with the video preview).
 * Returns 0 if there is no sound. */
int bgm_ensure_sound(void);

/* While suspended the music stream is stopped without rewinding */
void bgm_set_suspended(int on);
