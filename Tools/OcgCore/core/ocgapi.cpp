/*
 * interface.cpp
 *
 *  Created on: 2010-5-2
 *      Author: Argon
 */
#include <cstdio>
#include <cstring>
#include <set>
#include "ocgapi.h"
#include "duel.h"
#include "card.h"
#include "group.h"
#include "effect.h"
#include "field.h"
#include "interpreter.h"
#include "buffer.h"
#include "arena.h"
#include <mutex>

#define ARENA_SCOPE(pduel) arena_scope arena_scope_guard(((duel*)(pduel))->arena)
constexpr size_t ARENA_RESERVE = 512u << 20;
static std::mutex duel_set_mutex;

static uint32_t default_card_reader(uint32_t code, card_data* data) {
	return 0;
}
static uint32_t default_message_handler(intptr_t pduel, uint32_t message_type) {
	return 0;
}
static script_reader sreader = default_script_reader;
static card_reader creader = default_card_reader;
static message_handler mhandler = default_message_handler;
static uint8_t buffer[0x100000];
static std::set<duel*> duel_set;

void set_script_reader(script_reader f) {
	sreader = f;
}
void set_card_reader(card_reader f) {
	creader = f;
}
void set_message_handler(message_handler f) {
	mhandler = f;
}
static int32_t default_era_reader(intptr_t pduel, const char* key, int32_t player, uint32_t code) {
	return 0;
}
static era_reader ereader = default_era_reader;
void set_era_reader(era_reader f) {
	ereader = f ? f : default_era_reader;
}
int32_t read_era(void* pduel, const char* key, int32_t player, uint32_t code) {
	return ereader((intptr_t)pduel, key, player, code);
}
uint8_t* read_script(const char* script_name, int* len) {
	return sreader(script_name, len);
}
// Mist Era: placeholder cards used by mask_hidden (common.h): a vanilla Level 4 1500 / 1500, a blank Trap.
uint32_t read_card(uint32_t code, card_data* data) {
	if (code == TEMP_CARD_ID) {
		data->clear();
		return 0;
	}
	if (code == MASK_MONSTER_CODE || code == MASK_SPELL_CODE) {
		data->clear();
		data->code = code;
		if (code == MASK_MONSTER_CODE) {
			data->type = TYPE_MONSTER | TYPE_NORMAL;
			data->level = 4;
			data->attribute = ATTRIBUTE_EARTH;
			data->race = RACE_WARRIOR;
			data->attack = 1500;
			data->defense = 1500;
		} else {
			data->type = TYPE_TRAP;
		}
		return 0;
	}
	return creader(code, data);
}
uint32_t handle_message(void* pduel, uint32_t message_type) {
	return mhandler((intptr_t)pduel, message_type);
}
uint8_t* default_script_reader(const char* script_name, int* slen) {
	FILE *fp;
	fp = std::fopen(script_name, "rb");
	if (!fp)
		return nullptr;
	size_t len = std::fread(buffer, 1, sizeof buffer, fp);
	std::fclose(fp);
	if (len >= sizeof buffer)
		return nullptr;
	*slen = (int)len;
	return buffer;
}
static duel* new_arena_duel() {
	arena_host* a = arena_create(ARENA_RESERVE);
	duel* pduel;
	{
		arena_scope scope(a);
		pduel = new duel();
		pduel->arena = a;
	}
	std::lock_guard<std::mutex> lock(duel_set_mutex);
	duel_set.insert(pduel);
	return pduel;
}
intptr_t create_duel(uint_fast32_t seed) {
	duel* pduel = new_arena_duel();
	ARENA_SCOPE(pduel);
	pduel->random.seed(seed);
	pduel->rng_version = 1;
	return (intptr_t)pduel;
}
intptr_t create_duel_v2(uint32_t seed_sequence[]) {
	duel* pduel = new_arena_duel();
	ARENA_SCOPE(pduel);
	pduel->random.seed(seed_sequence, SEED_COUNT);
	pduel->rng_version = 2;
	return (intptr_t)pduel;
}
#ifndef OCGCORE_BUILD_ID
#define OCGCORE_BUILD_ID "unversioned"
#endif
const char* get_core_build_id() {
	return OCGCORE_BUILD_ID;
}
void redeal_hidden(intptr_t pduel, uint8_t viewer, uint32_t seed) {
	if (!check_playerid(viewer))
		return;
	ARENA_SCOPE(pduel);
	duel* pd = (duel*)pduel;
	field* f = pd->game_field;
	mtrandom rng(seed);
	auto shuffle = [&](card_vector& v) {
		for (int32_t i = (int32_t)v.size() - 1; i > 0; --i) {
			int32_t j = rng.get_random_integer_v2(0, i);
			std::swap(v[i], v[j]);
		}
	};
	uint8_t saved_check = f->core.shuffle_check_disabled;
	f->core.shuffle_check_disabled = TRUE;
	// Opponent: hidden (not public) hand cards and the deck form one unknown pool.
	uint8_t opp = 1 - viewer;
	card_vector hidden, pool;
	for (auto& pcard : f->player[opp].list_hand)
		if (!pcard->is_position(POS_FACEUP))
			hidden.push_back(pcard);
	pool = hidden;
	pool.insert(pool.end(), f->player[opp].list_main.begin(), f->player[opp].list_main.end());
	shuffle(pool);
	for (auto& pcard : pool)
		f->remove_card(pcard);
	for (size_t i = 0; i < pool.size(); ++i) {
		card* pcard = pool[i];
		if (i < hidden.size())
			f->add_card(opp, pcard, LOCATION_HAND, 0);
		else
			f->add_card(opp, pcard, LOCATION_DECK, SEQ_DECKTOP);
		pcard->current.position = POS_FACEDOWN_DEFENSE;
	}
	// Viewer: only the deck order is unknown.
	shuffle(f->player[viewer].list_main);
	f->reset_sequence(viewer, LOCATION_DECK);
	f->core.shuffle_check_disabled = saved_check;
	// Future random results (shuffles, coin tosses) must not mirror the real duel either.
	pd->random.seed(seed ^ 0x9e3779b9u);
}
void mask_hidden(intptr_t pduel, uint8_t viewer, uint32_t seed) {
	if (!check_playerid(viewer))
		return;
	ARENA_SCOPE(pduel);
	duel* pd = (duel*)pduel;
	field* f = pd->game_field;
	uint8_t saved_check = f->core.shuffle_check_disabled;
	f->core.shuffle_check_disabled = TRUE;
	uint8_t opp = 1 - viewer;
	auto& op = f->player[opp];
	// Collect first: the lists change while cards are replaced.
	card_vector targets;
	for (auto& pcard : op.list_hand)
		if (!pcard->is_position(POS_FACEUP))
			targets.push_back(pcard);
	targets.insert(targets.end(), op.list_main.begin(), op.list_main.end());
	for (auto& pcard : op.list_extra)
		if (!pcard->is_position(POS_FACEUP))
			targets.push_back(pcard);
	for (auto& pcard : op.list_remove)
		if (pcard->is_position(POS_FACEDOWN))
			targets.push_back(pcard);
	for (auto& pcard : op.list_mzone)
		if (pcard && pcard->is_position(POS_FACEDOWN) && pcard->xyz_materials.empty() && pcard->equiping_cards.empty())
			targets.push_back(pcard);
	for (auto& pcard : op.list_szone)
		if (pcard && pcard->is_position(POS_FACEDOWN) && !pcard->equiping_target)
			targets.push_back(pcard);
	for (auto& pcard : targets) {
		uint8_t location = pcard->current.location;
		uint8_t sequence = pcard->current.sequence;
		uint8_t position = pcard->current.position;
		uint8_t owner = pcard->owner;
		f->remove_card(pcard);   // the original leaves play (location 0); its field effects are cancelled
		card* mask = pd->new_card(location == LOCATION_SZONE ? MASK_SPELL_CODE : MASK_MONSTER_CODE);
		mask->owner = owner;
		f->add_card(opp, mask, location, location == LOCATION_DECK ? SEQ_DECKTOP : sequence);
		mask->current.position = position;
		if (location == LOCATION_MZONE)
			mask->set_status(STATUS_PROC_COMPLETE, TRUE);
	}
	// Viewer: the deck's contents are its own decklist; only the order is unknown.
	mtrandom rng(seed);
	auto& mine = f->player[viewer].list_main;
	for (int32_t i = (int32_t)mine.size() - 1; i > 0; --i) {
		int32_t j = rng.get_random_integer_v2(0, i);
		std::swap(mine[i], mine[j]);
	}
	f->reset_sequence(viewer, LOCATION_DECK);
	f->core.shuffle_check_disabled = saved_check;
	// Future random results (shuffles, coin tosses) must not mirror the real duel.
	pd->random.seed(seed ^ 0x9e3779b9u);
}
int32_t snapshot_size(intptr_t pduel) {
	return (int32_t)arena_snapshot_size(((duel*)pduel)->arena);
}
void snapshot_save(intptr_t pduel, uint8_t* buf) {
	arena_snapshot_save(((duel*)pduel)->arena, buf);
}
void snapshot_load(intptr_t pduel, const uint8_t* buf) {
	arena_snapshot_load(((duel*)pduel)->arena, buf);
}
intptr_t state_save(intptr_t pduel) {
	return (intptr_t)arena_state_save(((duel*)pduel)->arena);
}
void state_load(intptr_t pduel, intptr_t state) {
	arena_state_load(((duel*)pduel)->arena, (const arena_page_state*)state);
}
void state_free(intptr_t pduel, intptr_t state) {
	arena_state_free(((duel*)pduel)->arena, (arena_page_state*)state);
}
void start_duel(intptr_t pduel, uint32_t options) {
	ARENA_SCOPE(pduel);
	duel* pd = (duel*)pduel;
	uint16_t duel_rule = options >> 16;
	uint16_t duel_options = options & 0xffff;
	pd->game_field->core.duel_options |= duel_options;
	if (duel_rule >= 1 && duel_rule <= CURRENT_RULE)
		pd->game_field->core.duel_rule = duel_rule;
	else if(options & DUEL_OBSOLETE_RULING)		//provide backward compatibility with replay
		pd->game_field->core.duel_rule = 1;
	if (pd->game_field->core.duel_rule < 1 || pd->game_field->core.duel_rule > CURRENT_RULE)
		pd->game_field->core.duel_rule = CURRENT_RULE;
	if (pd->game_field->core.duel_rule == MASTER_RULE3) {
		pd->game_field->player[0].szone_size = 8;
		pd->game_field->player[1].szone_size = 8;
	}
	pd->game_field->core.shuffle_hand_check[0] = FALSE;
	pd->game_field->core.shuffle_hand_check[1] = FALSE;
	pd->game_field->core.shuffle_deck_check[0] = FALSE;
	pd->game_field->core.shuffle_deck_check[1] = FALSE;
	if(pd->game_field->player[0].start_count > 0)
		pd->game_field->draw(0, REASON_RULE, PLAYER_NONE, 0, pd->game_field->player[0].start_count);
	if(pd->game_field->player[1].start_count > 0)
		pd->game_field->draw(0, REASON_RULE, PLAYER_NONE, 1, pd->game_field->player[1].start_count);
	if(options & DUEL_TAG_MODE) {
		for(int i = 0; i < pd->game_field->player[0].start_count && pd->game_field->player[0].tag_list_main.size(); ++i) {
			card* pcard = pd->game_field->player[0].tag_list_main.back();
			pd->game_field->player[0].tag_list_main.pop_back();
			pd->game_field->player[0].tag_list_hand.push_back(pcard);
			pcard->current.controler = 0;
			pcard->current.location = LOCATION_HAND;
			pcard->current.sequence = (uint8_t)pd->game_field->player[0].tag_list_hand.size() - 1;
			pcard->current.position = POS_FACEDOWN;
		}
		for(int i = 0; i < pd->game_field->player[1].start_count && pd->game_field->player[1].tag_list_main.size(); ++i) {
			card* pcard = pd->game_field->player[1].tag_list_main.back();
			pd->game_field->player[1].tag_list_main.pop_back();
			pd->game_field->player[1].tag_list_hand.push_back(pcard);
			pcard->current.controler = 1;
			pcard->current.location = LOCATION_HAND;
			pcard->current.sequence = (uint8_t)pd->game_field->player[1].tag_list_hand.size() - 1;
			pcard->current.position = POS_FACEDOWN;
		}
	}
	pd->game_field->add_process(PROCESSOR_TURN, 0, 0, 0, 0, 0);
}
void end_duel(intptr_t pduel) {
	duel* pd = (duel*)pduel;
	{
		std::lock_guard<std::mutex> lock(duel_set_mutex);
		if(!duel_set.count(pd))
			return;
		duel_set.erase(pd);
	}
	// everything the duel owns lives in its arena: release the region instead of running destructors
	arena_destroy(pd->arena);
}
void set_player_info(intptr_t pduel, int32_t playerid, int32_t lp, int32_t startcount, int32_t drawcount) {
	if (!check_playerid(playerid))
		return;
	ARENA_SCOPE(pduel);
	duel* pd = (duel*)pduel;
	if(lp > 0)
		pd->game_field->player[playerid].lp = lp;
	if(startcount >= 0)
		pd->game_field->player[playerid].start_count = startcount;
	if(drawcount >= 0)
		pd->game_field->player[playerid].draw_count = drawcount;
}
void get_log_message(intptr_t pduel, char* buf) {
	duel* pd = (duel*)pduel;
	std::strncpy(buf, pd->strbuffer, sizeof pd->strbuffer - 1);
	buf[sizeof pd->strbuffer - 1] = 0;
}
int32_t get_message(intptr_t pduel, uint8_t* buf) {
	ARENA_SCOPE(pduel);
	int32_t len = ((duel*)pduel)->read_buffer(buf);
	((duel*)pduel)->clear_buffer();
	return len;
}
uint32_t process(intptr_t pduel) {
	ARENA_SCOPE(pduel);
	duel* pd = (duel*)pduel;
	uint32_t result = 0; 
	do {
		result = pd->game_field->process();
	} while ((result & PROCESSOR_BUFFER_LEN) == 0 && (result & PROCESSOR_FLAG) == 0);
	return result;
}
void new_card(intptr_t pduel, uint32_t code, uint8_t owner, uint8_t playerid, uint8_t location, uint8_t sequence, uint8_t position) {
	if (!check_playerid(owner) || !check_playerid(playerid))
		return;
	ARENA_SCOPE(pduel);
	duel* ptduel = (duel*)pduel;
	if(ptduel->game_field->is_location_useable(playerid, location, sequence)) {
		card* pcard = ptduel->new_card(code);
		pcard->owner = owner;
		ptduel->game_field->add_card(playerid, pcard, location, sequence);
		pcard->current.position = position;
		if(!(location & LOCATION_ONFIELD) || (position & POS_FACEUP)) {
			pcard->enable_field_effect(true);
			ptduel->game_field->adjust_instant();
		} if(location & LOCATION_ONFIELD) {
			if(location == LOCATION_MZONE)
				pcard->set_status(STATUS_PROC_COMPLETE, TRUE);
		}
	}
}
void new_tag_card(intptr_t pduel, uint32_t code, uint8_t owner, uint8_t location) {
	ARENA_SCOPE(pduel);
	duel* ptduel = (duel*)pduel;
	if(owner > 1 || !(location & (LOCATION_DECK | LOCATION_EXTRA)))
		return;
	card* pcard = ptduel->new_card(code);
	switch(location) {
	case LOCATION_DECK:
		ptduel->game_field->player[owner].tag_list_main.push_back(pcard);
		pcard->owner = owner;
		pcard->current.controler = owner;
		pcard->current.location = LOCATION_DECK;
		pcard->current.sequence = (uint8_t)ptduel->game_field->player[owner].tag_list_main.size() - 1;
		pcard->current.position = POS_FACEDOWN_DEFENSE;
		break;
	case LOCATION_EXTRA:
		ptduel->game_field->player[owner].tag_list_extra.push_back(pcard);
		pcard->owner = owner;
		pcard->current.controler = owner;
		pcard->current.location = LOCATION_EXTRA;
		pcard->current.sequence = (uint8_t)ptduel->game_field->player[owner].tag_list_extra.size() - 1;
		pcard->current.position = POS_FACEDOWN_DEFENSE;
		break;
	}
}
/**
* @brief Get card information.
* @param buf int32_t array
* @return buffer length in bytes
*/
int32_t query_card(intptr_t pduel, uint8_t playerid, uint8_t location, uint8_t sequence, uint32_t query_flag, uint8_t* buf, int32_t use_cache) {
	if (!check_playerid(playerid))
		return LEN_FAIL;
	ARENA_SCOPE(pduel);
	duel* ptduel = (duel*)pduel;
	card* pcard = nullptr;
	location &= 0x7f;
	if (location == LOCATION_MZONE || location == LOCATION_SZONE)
		pcard = ptduel->game_field->get_field_card(playerid, location, sequence);
	else {
		auto ptr = ptduel->game_field->get_field_vector(playerid, location);
		if(!ptr)
			return LEN_FAIL;
		auto& lst = *ptr;
		if (sequence >= lst.size())
			return LEN_FAIL;
		pcard = lst[sequence];
	}
	if (pcard) {
		return pcard->get_infos(buf, query_flag, use_cache);
	}
	else {
		buffer_write<int32_t>(buf, LEN_EMPTY);
		return LEN_EMPTY;
	}
}
int32_t query_field_count(intptr_t pduel, uint8_t playerid, uint8_t location) {
	duel* ptduel = (duel*)pduel;
	if (!check_playerid(playerid))
		return 0;
	auto& player = ptduel->game_field->player[playerid];
	if(location == LOCATION_HAND)
		return (int32_t)player.list_hand.size();
	if(location == LOCATION_GRAVE)
		return (int32_t)player.list_grave.size();
	if(location == LOCATION_REMOVED)
		return (int32_t)player.list_remove.size();
	if(location == LOCATION_EXTRA)
		return (int32_t)player.list_extra.size();
	if(location == LOCATION_DECK)
		return (int32_t)player.list_main.size();
	if(location == LOCATION_MZONE) {
		int32_t count = 0;
		for(auto& pcard : player.list_mzone)
			if(pcard)
				++count;
		return count;
	}
	if(location == LOCATION_SZONE) {
		int32_t count = 0;
		for(auto& pcard : player.list_szone)
			if(pcard)
				++count;
		return count;
	}
	return 0;
}
int32_t query_field_card(intptr_t pduel, uint8_t playerid, uint8_t location, uint32_t query_flag, uint8_t* buf, int32_t use_cache) {
	if (!check_playerid(playerid))
		return LEN_FAIL;
	ARENA_SCOPE(pduel);
	duel* ptduel = (duel*)pduel;
	auto& player = ptduel->game_field->player[playerid];
	uint8_t* p = buf;
	if(location == LOCATION_MZONE) {
		for(auto& pcard : player.list_mzone) {
			if(pcard) {
				int32_t clen = pcard->get_infos(p, query_flag, use_cache);
				p += clen;
			} else {
				buffer_write<int32_t>(p, LEN_EMPTY);
			}
		}
	}
	else if(location == LOCATION_SZONE) {
		for(auto& pcard : player.list_szone) {
			if(pcard) {
				int32_t clen = pcard->get_infos(p, query_flag, use_cache);
				p += clen;
			} else {
				buffer_write<int32_t>(p, LEN_EMPTY);
			}
		}
	}
	else {
		card_vector* lst = nullptr;
		if(location == LOCATION_HAND)
			lst = &player.list_hand;
		else if(location == LOCATION_GRAVE)
			lst = &player.list_grave;
		else if(location == LOCATION_REMOVED)
			lst = &player.list_remove;
		else if(location == LOCATION_EXTRA)
			lst = &player.list_extra;
		else if(location == LOCATION_DECK)
			lst = &player.list_main;
		else
			return LEN_FAIL;
		for(auto& pcard : *lst) {
			int32_t clen = pcard->get_infos(p, query_flag, use_cache);
			p += clen;
		}
	}
	return (int32_t)(p - buf);
}
int32_t query_field_info(intptr_t pduel, uint8_t* buf) {
	duel* ptduel = (duel*)pduel;
	uint8_t* p = buf;
	*p++ = MSG_RELOAD_FIELD;
	*p++ = (uint8_t)ptduel->game_field->core.duel_rule;
	for(int playerid = 0; playerid < 2; ++playerid) {
		auto& player = ptduel->game_field->player[playerid];
		buffer_write<int32_t>(p, player.lp);
		for(auto& pcard : player.list_mzone) {
			if(pcard) {
				*p++ = 1;
				*p++ = pcard->current.position;
				*p++ = (uint8_t)pcard->xyz_materials.size();
			} else {
				*p++ = 0;
			}
		}
		for(auto& pcard : player.list_szone) {
			if(pcard) {
				*p++ = 1;
				*p++ = pcard->current.position;
			} else {
				*p++ = 0;
			}
		}
		*p++ = (uint8_t)player.list_main.size();
		*p++ = (uint8_t)player.list_hand.size();
		*p++ = (uint8_t)player.list_grave.size();
		*p++ = (uint8_t)player.list_remove.size();
		*p++ = (uint8_t)player.list_extra.size();
		*p++ = (uint8_t)player.extra_p_count;
	}
	*p++ = (uint8_t)ptduel->game_field->core.current_chain.size();
	for(const auto& ch : ptduel->game_field->core.current_chain) {
		effect* peffect = ch.triggering_effect;
		buffer_write<uint32_t>(p, peffect->get_handler()->data.code);
		buffer_write<uint32_t>(p, peffect->get_handler()->get_info_location());
		*p++ = ch.triggering_controler;
		*p++ = (uint8_t)ch.triggering_location;
		*p++ = ch.triggering_sequence;
		buffer_write<uint32_t>(p, peffect->description);
	}
	return (int32_t)(p - buf);
}
void set_responsei(intptr_t pduel, int32_t value) {
	ARENA_SCOPE(pduel);
	((duel*)pduel)->set_responsei(value);
}
void set_responseb(intptr_t pduel, uint8_t* buf) {
	ARENA_SCOPE(pduel);
	((duel*)pduel)->set_responseb(buf);
}
int32_t preload_script(intptr_t pduel, const char* script_name) {
	ARENA_SCOPE(pduel);
	return ((duel*)pduel)->lua->load_script(script_name);
}

// ---- Mist Era: live board debug manipulation ----

static card* find_debug_card(field* f, uint8_t playerid, uint8_t loc, uint8_t seq) {
	if(playerid > 1)
		return nullptr;
	auto& pl = f->player[playerid];
	switch(loc) {
	case LOCATION_MZONE:
		return seq < pl.list_mzone.size() ? pl.list_mzone[seq] : nullptr;
	case LOCATION_SZONE:
		return seq < pl.list_szone.size() ? pl.list_szone[seq] : nullptr;
	case LOCATION_HAND:
		return seq < pl.list_hand.size() ? pl.list_hand[seq] : nullptr;
	case LOCATION_DECK:
		return seq < pl.list_main.size() ? pl.list_main[seq] : nullptr;
	case LOCATION_GRAVE:
		return seq < pl.list_grave.size() ? pl.list_grave[seq] : nullptr;
	case LOCATION_REMOVED:
		return seq < pl.list_remove.size() ? pl.list_remove[seq] : nullptr;
	case LOCATION_EXTRA:
		return seq < pl.list_extra.size() ? pl.list_extra[seq] : nullptr;
	default:
		return nullptr;
	}
}

static void reset_card_effect_uses(field* f, card* pcard) {
	if(!pcard)
		return;
	auto reset_eff = [&](effect* peffect) {
		if(!peffect)
			return;
		if(peffect->count_limit_max)
			peffect->count_limit = peffect->count_limit_max;
		if(peffect->count_code) {
			uint32_t code = peffect->count_code;
			for(int p = 0; p < 3; ++p) {
				f->core.effect_count_code[p].erase(code);
				f->core.effect_count_code_duel[p].erase(code);
				f->core.effect_count_code_chain[p].erase(code);
			}
		}
	};
	for(const auto& kv : pcard->indexer)
		reset_eff(kv.first);
	for(effect* peffect : pcard->owning_effect)
		reset_eff(peffect);
	for(effect* peffect : pcard->initial_effect)
		reset_eff(peffect);

	uint32_t c0 = pcard->data.code;
	uint32_t c1 = pcard->data.alias;
	uint32_t c2 = pcard->get_original_code();
	auto erase_matching = [&](std::unordered_map<uint32_t, int32_t>& mp) {
		for(auto it = mp.begin(); it != mp.end(); ) {
			uint32_t base = it->first & 0x0fffffffU;
			if((c0 && base == c0) || (c1 && base == c1) || (c2 && base == c2))
				it = mp.erase(it);
			else
				++it;
		}
	};
	for(int p = 0; p < 3; ++p) {
		erase_matching(f->core.effect_count_code[p]);
		erase_matching(f->core.effect_count_code_duel[p]);
		erase_matching(f->core.effect_count_code_chain[p]);
	}

	std::vector<uint32_t> flag_codes;
	for(const auto& kv : pcard->single_effect) {
		if(kv.first & EFFECT_FLAG_EFFECT)
			flag_codes.push_back(kv.first);
	}
	for(uint32_t fc : flag_codes)
		pcard->reset(fc, RESET_CODE);

	pcard->attack_announce_count = 0;
	pcard->attacked_count = 0;
	pcard->announce_count = 0;
	pcard->set_status(STATUS_CANNOT_CHANGE_FORM | STATUS_SET_TURN, FALSE);
}

static void detach_xyz_to_grave(field* f, card* pcard) {
	if(!pcard || pcard->xyz_materials.empty())
		return;
	card_vector mats = pcard->xyz_materials;
	for(card* mat : mats) {
		pcard->xyz_remove(mat);
		mat->current.location = 0;
		mat->current.sequence = 0;
		mat->current.position = POS_FACEUP;
		mat->sendto_param.position = POS_FACEUP;
		f->add_card(mat->owner, mat, LOCATION_GRAVE, 0);
		mat->current.position = POS_FACEUP;
		mat->apply_field_effect();
		mat->enable_field_effect(true);
		mat->fieldid = f->infos.field_id++;
	}
}

int32_t debug_move_card(intptr_t pduel, uint8_t src_player, uint8_t src_loc, uint8_t src_seq,
	uint8_t dst_player, uint8_t dst_loc, uint8_t dst_seq, uint8_t dst_pos, uint32_t flags) {
	ARENA_SCOPE(pduel);
	duel* ptduel = (duel*)pduel;
	field* f = ptduel->game_field;
	if(dst_player > 1)
		return 0;
	card* pcard = find_debug_card(f, src_player, src_loc, src_seq);
	if(!pcard)
		return 0;

	if(dst_loc == LOCATION_MZONE) {
		if(dst_seq == 0xff) {
			bool found = false;
			for(uint8_t s = 0; s < 5; ++s) {
				if(f->is_location_useable(dst_player, LOCATION_MZONE, s)) {
					dst_seq = s;
					found = true;
					break;
				}
			}
			if(!found)
				return 0;
		} else if(!(src_loc == LOCATION_MZONE && src_player == dst_player && src_seq == dst_seq)) {
			if(!f->is_location_useable(dst_player, LOCATION_MZONE, dst_seq))
				return 0;
		}
	} else if(dst_loc == LOCATION_SZONE) {
		if(dst_seq == 0xff) {
			bool found = false;
			for(uint8_t s = 0; s < 5; ++s) {
				if(f->is_location_useable(dst_player, LOCATION_SZONE, s)) {
					dst_seq = s;
					found = true;
					break;
				}
			}
			if(!found)
				return 0;
		} else if(!(src_loc == LOCATION_SZONE && src_player == dst_player && src_seq == dst_seq)) {
			if(!f->is_location_useable(dst_player, LOCATION_SZONE, dst_seq))
				return 0;
		}
	}

	if(src_loc == dst_loc && src_player == dst_player &&
		((dst_loc & LOCATION_ONFIELD) && src_seq == dst_seq)) {
		return debug_set_position(pduel, src_player, src_loc, src_seq, dst_pos);
	}

	if(pcard->current.location & LOCATION_ONFIELD) {
		if(dst_loc != LOCATION_MZONE)
			detach_xyz_to_grave(f, pcard);
		if(pcard->equiping_target)
			pcard->unequip();
		if(!pcard->equiping_cards.empty()) {
			card_set eqs = pcard->equiping_cards;
			for(card* eq : eqs)
				eq->unequip();
		}
	}

	pcard->enable_field_effect(false);
	pcard->cancel_field_effect();
	f->remove_card(pcard);

	// Allow moving Extra Deck monsters back to Extra cleanly; avoid forcing non-extra into Extra unless requested.
	uint8_t actual_loc = dst_loc;
	uint8_t actual_pos = dst_pos;
	if(actual_loc == LOCATION_EXTRA && actual_pos == 0)
		actual_pos = POS_FACEDOWN_DEFENSE;
	if(actual_loc == LOCATION_GRAVE && actual_pos == 0)
		actual_pos = POS_FACEUP;
	if(actual_loc == LOCATION_HAND && actual_pos == 0)
		actual_pos = POS_FACEUP;
	if(actual_loc == LOCATION_DECK && actual_pos == 0)
		actual_pos = POS_FACEDOWN;
	if(actual_loc == LOCATION_REMOVED && actual_pos == 0)
		actual_pos = POS_FACEUP;

	pcard->sendto_param.position = actual_pos;
	f->add_card(dst_player, pcard, actual_loc, dst_seq);
	pcard->current.position = actual_pos;
	pcard->set_status(STATUS_DISABLED | STATUS_BATTLE_DESTROYED | STATUS_DESTROY_CONFIRMED | STATUS_LEAVE_CONFIRMED | STATUS_CANNOT_CHANGE_FORM | STATUS_SET_TURN, FALSE);

	if(actual_loc == LOCATION_MZONE) {
		pcard->turnid = f->infos.turn_id;
		if(flags & 1U) {
			pcard->set_status(STATUS_PROC_COMPLETE | STATUS_SUMMON_TURN, TRUE);
			pcard->summon_info = SUMMON_TYPE_SPECIAL | ((uint32_t)src_loc << 16);
			pcard->summon_player = dst_player;
		}
		if(actual_pos & POS_FACEUP) {
			pcard->apply_field_effect();
			pcard->enable_field_effect(true);
		}
	} else if(actual_loc == LOCATION_SZONE) {
		pcard->turnid = f->infos.turn_id;
		if(actual_pos & POS_FACEUP) {
			pcard->apply_field_effect();
			pcard->enable_field_effect(true);
		}
	} else {
		pcard->apply_field_effect();
		pcard->enable_field_effect(true);
	}

	if(actual_loc == LOCATION_DECK && dst_seq == SEQ_DECKSHUFFLE)
		f->shuffle(dst_player, LOCATION_DECK);

	pcard->fieldid = f->infos.field_id++;
	f->refresh_player_info(0);
	f->refresh_player_info(1);
	f->adjust_instant();
	return 1;
}

int32_t debug_set_position(intptr_t pduel, uint8_t playerid, uint8_t loc, uint8_t seq, uint8_t pos) {
	ARENA_SCOPE(pduel);
	duel* ptduel = (duel*)pduel;
	field* f = ptduel->game_field;
	card* pcard = find_debug_card(f, playerid, loc, seq);
	if(!pcard || pos == 0)
		return 0;
	bool was_up = (pcard->current.position & POS_FACEUP) != 0;
	bool now_up = (pos & POS_FACEUP) != 0;
	pcard->current.position = pos;
	pcard->set_status(STATUS_CANNOT_CHANGE_FORM | STATUS_SET_TURN, FALSE);
	if(loc & LOCATION_ONFIELD) {
		if(was_up && !now_up) {
			pcard->enable_field_effect(false);
			pcard->cancel_field_effect();
		} else if(!was_up && now_up) {
			pcard->apply_field_effect();
			pcard->enable_field_effect(true);
		}
	}
	f->refresh_player_info(playerid);
	f->adjust_instant();
	return 1;
}

int32_t debug_reset_uses(intptr_t pduel, uint8_t mode, uint8_t playerid, uint8_t loc, uint8_t seq) {
	ARENA_SCOPE(pduel);
	duel* ptduel = (duel*)pduel;
	field* f = ptduel->game_field;
	if(mode == 0) {
		card* pcard = find_debug_card(f, playerid, loc, seq);
		if(!pcard)
			return 0;
		reset_card_effect_uses(f, pcard);
		f->adjust_instant();
		return 1;
	}
	if(playerid > 1)
		return 0;
	f->core.effect_count_code[playerid].clear();
	f->core.effect_count_code_duel[playerid].clear();
	f->core.effect_count_code_chain[playerid].clear();
	f->core.summon_count[playerid] = 0;
	for(card* pcard : ptduel->cards) {
		if(pcard && (pcard->current.controler == playerid || pcard->owner == playerid))
			reset_card_effect_uses(f, pcard);
	}
	f->adjust_instant();
	return 1;
}

int32_t debug_set_lp(intptr_t pduel, uint8_t playerid, int32_t lp) {
	ARENA_SCOPE(pduel);
	duel* ptduel = (duel*)pduel;
	if(playerid > 1)
		return 0;
	ptduel->game_field->player[playerid].lp = lp < 0 ? 0 : lp;
	ptduel->game_field->adjust_instant();
	return 1;
}

int32_t debug_add_counter(intptr_t pduel, uint8_t playerid, uint8_t loc, uint8_t seq, uint16_t counter_type, int32_t delta) {
	ARENA_SCOPE(pduel);
	duel* ptduel = (duel*)pduel;
	field* f = ptduel->game_field;
	card* pcard = find_debug_card(f, playerid, loc, seq);
	if(!pcard || delta == 0)
		return 0;
	uint16_t ct = counter_type;
	if(ct == 0) {
		if(!pcard->counters.empty())
			ct = pcard->counters.begin()->first;
		else
			ct = 0x1;
	}
	if(delta > 0) {
		pcard->counters[ct] = (uint16_t)(pcard->counters[ct] + (uint16_t)delta);
	} else {
		auto it = pcard->counters.find(ct);
		if(it == pcard->counters.end())
			return 0;
		uint16_t sub = (uint16_t)(-delta);
		if(sub >= it->second)
			pcard->counters.erase(it);
		else
			it->second = (uint16_t)(it->second - sub);
	}
	f->adjust_instant();
	return 1;
}

int32_t debug_detach_all(intptr_t pduel, uint8_t playerid, uint8_t loc, uint8_t seq) {
	ARENA_SCOPE(pduel);
	duel* ptduel = (duel*)pduel;
	field* f = ptduel->game_field;
	card* pcard = find_debug_card(f, playerid, loc, seq);
	if(!pcard || pcard->xyz_materials.empty())
		return 0;
	detach_xyz_to_grave(f, pcard);
	f->refresh_player_info(0);
	f->refresh_player_info(1);
	f->adjust_instant();
	return 1;
}

int32_t debug_shuffle_deck(intptr_t pduel, uint8_t playerid) {
	ARENA_SCOPE(pduel);
	duel* ptduel = (duel*)pduel;
	if(playerid > 1)
		return 0;
	ptduel->game_field->shuffle(playerid, LOCATION_DECK);
	return 1;
}

int32_t debug_refresh_prompt(intptr_t pduel) {
	ARENA_SCOPE(pduel);
	duel* ptduel = (duel*)pduel;
	auto& core = ptduel->game_field->core;
	ptduel->game_field->adjust_instant();
	if(core.units.size() >= 2) {
		auto top = core.units.begin();
		if(top->type == PROCESSOR_SELECT_IDLECMD || top->type == PROCESSOR_SELECT_BATTLECMD) {
			core.units.pop_front();
			core.units.begin()->step = 0;
			return 1;
		}
	}
	return 0;
}
