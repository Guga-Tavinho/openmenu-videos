/*
 * File: screensaver.h
 * Project: ui
 *
 * Full screen box art or game videos after the menu sits idle
 * (Settings -> Screensaver / Idle Time).
 */

#pragma once

#include "ui/common.h"

/* Called every frame with the frame's input before the UI sees it. Returns 1
 * when the input belongs to the screensaver (it was showing and this input
 * woke the menu up) and the UI must not act on it. */
int ss_input(enum control input);

/* Main loop tick: starts the screensaver once the idle time has passed */
void ss_poll(void);

int ss_active(void);

/* Draw passes used in place of the UI's while the screensaver shows */
void ss_draw_OP(void);
void ss_draw_TR(void);
