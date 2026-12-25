/*
 * interface.h
 *
 *  Created on: 2010-4-28
 *      Author: Argon
 */

#ifndef OCGAPI_H_
#define OCGAPI_H_

#include "common.h"

#if defined(OCGCORE_EXPORT_FUNCTIONS)
#ifdef _WIN32
#define OCGCORE_API __declspec(dllexport)
#else
#define OCGCORE_API [[gnu::visibility("default")]]
#endif
#else
#define OCGCORE_API
#endif

struct card_data;

typedef uint8_t* (*script_reader)(const char* script_name, int* len);
typedef uint32_t (*card_reader)(uint32_t code, card_data* data);
typedef uint32_t (*message_handler)(intptr_t pduel, uint32_t msg_type);

// Mist Era: host value read for Era.Get(key, player, code)
typedef int32_t (*era_reader)(intptr_t pduel, const char* key, int32_t player, uint32_t code);
int32_t read_era(void* pduel, const char* key, int32_t player, uint32_t code);

uint8_t* read_script(const char* script_name, int* len);
uint32_t read_card(uint32_t code, card_data* data);
uint32_t handle_message(void* pduel, uint32_t message_type);

#ifdef __cplusplus
extern "C" {
#endif

OCGCORE_API void set_script_reader(script_reader f);
OCGCORE_API void set_card_reader(card_reader f);
OCGCORE_API void set_message_handler(message_handler f);
OCGCORE_API void set_era_reader(era_reader f);

OCGCORE_API intptr_t create_duel(uint_fast32_t seed);
OCGCORE_API intptr_t create_duel_v2(uint32_t seed_sequence[]);
OCGCORE_API void start_duel(intptr_t pduel, uint32_t options);
OCGCORE_API void end_duel(intptr_t pduel);
OCGCORE_API void set_player_info(intptr_t pduel, int32_t playerid, int32_t lp, int32_t startcount, int32_t drawcount);
OCGCORE_API void get_log_message(intptr_t pduel, char* buf);
OCGCORE_API int32_t get_message(intptr_t pduel, uint8_t* buf);
OCGCORE_API uint32_t process(intptr_t pduel);
OCGCORE_API void new_card(intptr_t pduel, uint32_t code, uint8_t owner, uint8_t playerid, uint8_t location, uint8_t sequence, uint8_t position);
OCGCORE_API void new_tag_card(intptr_t pduel, uint32_t code, uint8_t owner, uint8_t location);
OCGCORE_API int32_t query_card(intptr_t pduel, uint8_t playerid, uint8_t location, uint8_t sequence, uint32_t query_flag, uint8_t* buf, int32_t use_cache);
OCGCORE_API int32_t query_field_count(intptr_t pduel, uint8_t playerid, uint8_t location);
OCGCORE_API int32_t query_field_card(intptr_t pduel, uint8_t playerid, uint8_t location, uint32_t query_flag, uint8_t* buf, int32_t use_cache);
OCGCORE_API int32_t query_field_info(intptr_t pduel, uint8_t* buf);
OCGCORE_API void set_responsei(intptr_t pduel, int32_t value);
OCGCORE_API void set_responseb(intptr_t pduel, uint8_t* buf);
OCGCORE_API int32_t preload_script(intptr_t pduel, const char* script_name);
OCGCORE_API uint8_t* default_script_reader(const char* script_name, int* len);

// Mist Era: hash of the sources + flags this DLL was built from (build_id.ps1). Replays and saved paused
// duels store it; a different id means a recorded game may play out differently.
OCGCORE_API const char* get_core_build_id();

// Mist Era: fog of war for a bot's private search state. Every card `viewer` cannot know (the opponent's non-public
// hand, deck, face-down Extra Deck / banished / field cards) is replaced by an inert placeholder; viewer's own deck
// keeps its contents but is shuffled; the duel RNG is reseeded. No messages, no events. Never call on a real duel.
OCGCORE_API void mask_hidden(intptr_t pduel, uint8_t viewer, uint32_t seed);

OCGCORE_API int32_t snapshot_size(intptr_t pduel);
OCGCORE_API void snapshot_save(intptr_t pduel, uint8_t* buf);
OCGCORE_API void snapshot_load(intptr_t pduel, const uint8_t* buf);
// Fast in-core snapshots for searches (arena.h). A state belongs to its duel; end_duel releases the remaining ones.
OCGCORE_API intptr_t state_save(intptr_t pduel);
OCGCORE_API void state_load(intptr_t pduel, intptr_t state);
OCGCORE_API void state_free(intptr_t pduel, intptr_t state);

// Mist Era: live board debug manipulation (sandbox / testing).
OCGCORE_API int32_t debug_move_card(intptr_t pduel, uint8_t src_player, uint8_t src_loc, uint8_t src_seq,
	uint8_t dst_player, uint8_t dst_loc, uint8_t dst_seq, uint8_t dst_pos, uint32_t flags);
OCGCORE_API int32_t debug_set_position(intptr_t pduel, uint8_t playerid, uint8_t loc, uint8_t seq, uint8_t pos);
OCGCORE_API int32_t debug_reset_uses(intptr_t pduel, uint8_t mode, uint8_t playerid, uint8_t loc, uint8_t seq);
OCGCORE_API int32_t debug_set_lp(intptr_t pduel, uint8_t playerid, int32_t lp);
OCGCORE_API int32_t debug_add_counter(intptr_t pduel, uint8_t playerid, uint8_t loc, uint8_t seq, uint16_t counter_type, int32_t delta);
OCGCORE_API int32_t debug_detach_all(intptr_t pduel, uint8_t playerid, uint8_t loc, uint8_t seq);
OCGCORE_API int32_t debug_shuffle_deck(intptr_t pduel, uint8_t playerid);
OCGCORE_API int32_t debug_refresh_prompt(intptr_t pduel);

#ifdef __cplusplus
} /* end of the 'extern "C"' block */
#endif

#endif /* OCGAPI_H_ */
