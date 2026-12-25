// Mist Era: inspect a paused duel without running scripts or changing its arena.
#include "ocgapi.h"
#include "duel.h"
#include "effect.h"
#include "field.h"
#include <cstring>
#include <iterator>
#include <lstate.h>
#include <ltable.h>

namespace {
// Keep in sync with OcgEffectInfo. No native pointers or Lua registry ids cross the ABI.
struct inspection {
	uint64_t category, flags;
	uint32_t source, description, type, code, range, count_code, maximum, used, reset, reset_count;
	uint32_t operation_line, target_line, cost_line, condition_line, id, script, traits;
	int32_t value;
};
static_assert(sizeof(inspection) == 88);
constexpr uint32_t arousal_flag = EFFECT_FLAG_EFFECT | 0xe0e5, arousal_effect = 0xe0eb;

bool visible(const card* c, int viewer) {
	if(!c || !c->current.location || c->current.location == LOCATION_DECK)
		return false;
	if(c->current.controler == viewer)
		return true;
	if(c->current.location == LOCATION_HAND)
		return false;
	return c->current.location == LOCATION_GRAVE || c->is_position(POS_FACEUP);
}

// Read function prototypes directly. Even a balanced lua_rawgeti/lua_pop pair
// would write to the Lua stack captured by snapshot_save.
uint32_t line(lua_State* state, int ref, uint32_t& script) {
	if(ref <= 0)
		return 0;
	auto value = luaH_getint(hvalue(&G(state)->l_registry), ref);
	if(!ttisLclosure(value))
		return 0;
	auto proto = getproto(value);
	if(!proto->source || proto->linedefined <= 0)
		return 0;
	const char* path = getstr(proto->source);
	const char* name = std::strrchr(path, '/');
	name = name ? name + 1 : path;
	if(*name++ != 'c')
		return 0;
	uint32_t code = 0;
	while(*name >= '0' && *name <= '9')
		code = code * 10 + (*name++ - '0');
	if(!code || std::strcmp(name, ".lua") || (script && script != code))
		return 0;
	script = code;
	return proto->linedefined;
}

uint32_t used(effect* e, int player) {
	if(!e->is_flag(EFFECT_FLAG_COUNT_LIMIT))
		return 0;
	int n = e->count_limit_max - e->count_limit;
	if(e->count_code) {
		uint32_t key = e->count_code;
		if((key & MAX_CARD_ID) == EFFECT_COUNT_CODE_SINGLE) {
			key = (key & ~MAX_CARD_ID) | e->get_handler()->activate_count_id;
			player = PLAYER_NONE;
		}
		int shared = e->pduel->game_field->get_effect_code(key, player);
		if(shared > n)
			n = shared;
	}
	return n > e->count_limit_max ? e->count_limit_max : n;
}

// Mirror the non-script gates of effect::is_available and is_target. Conditions,
// function-valued protection and immunity checks are possibilities, never claims.
bool applies(effect* e, card* c) {
	if(e->type & EFFECT_TYPE_ACTIONS)
		return e->get_handler() == c;
	auto h = e->get_handler();
	auto owner = e->get_owner();
	if(!h || !owner)
		return false;
	if(e->code == arousal_flag || e->code == arousal_effect)
		if(c->current.location != LOCATION_MZONE || !c->is_position(POS_FACEUP))
			return false;
	if(!e->is_flag(EFFECT_FLAG_FIELD_ONLY)) {
		if(h->current.controler == PLAYER_NONE)
			return false;
		if(e->is_flag(EFFECT_FLAG_OWNER_RELATE) || owner == h) {
			if(e->is_can_be_forbidden() && owner->is_status(STATUS_FORBIDDEN))
				return false;
			if(!e->is_flag(EFFECT_FLAG_CANNOT_DISABLE) && owner->is_status(STATUS_DISABLED))
				return false;
		}
		if(e->is_flag(EFFECT_FLAG_SINGLE_RANGE) || (e->type & (EFFECT_TYPE_FIELD | EFFECT_TYPE_TARGET))) {
			if(!e->in_range(h) || (!h->get_status(STATUS_EFFECT_ENABLED) && !e->is_flag(EFFECT_FLAG_IMMEDIATELY_APPLY)))
				return false;
			if(h->current.is_location(LOCATION_ONFIELD) && !h->is_position(POS_FACEUP))
				return false;
		}
		if((e->type & EFFECT_TYPE_EQUIP) && !e->is_flag(EFFECT_FLAG_SET_AVAILABLE)
				&& (!h->is_position(POS_FACEUP) || !h->get_status(STATUS_EFFECT_ENABLED)))
			return false;
		if((e->type & (EFFECT_TYPE_FIELD | EFFECT_TYPE_TARGET)) && h->is_status(STATUS_BATTLE_DESTROYED))
			return false;
	}
	if(e->type & EFFECT_TYPE_FIELD) {
		if(e->is_flag(EFFECT_FLAG_PLAYER_TARGET))
			return false;
		if(!e->is_flag(EFFECT_FLAG_SET_AVAILABLE) && c->current.is_location(LOCATION_ONFIELD) && !c->is_position(POS_FACEUP))
			return false;
		if(!e->is_flag(EFFECT_FLAG_IGNORE_RANGE)) {
			if(c->is_treated_as_not_on_field() || e->is_flag(EFFECT_FLAG_SPSUM_PARAM))
				return false;
			int self = e->is_flag(EFFECT_FLAG_ABSOLUTE_TARGET) ? 0 : e->get_handler_player();
			if(!c->current.is_location(c->current.controler == self ? e->s_range : e->o_range))
				return false;
		}
	}
	return true;
}

struct writer {
	inspection* out;
	int capacity, viewer, size = 0;

	void add(effect* e, card* c, int player, bool offered = false) {
		if(!e || !c)
			return;
		bool action = (e->type & EFFECT_TYPE_ACTIONS) != 0;
		bool identifiable = visible(e->owner, viewer) || (offered && e->owner == c);
		if(!offered && !applies(e, c))
			return;
		if(!identifiable && e->owner != c && !offered && !visible(e->handler, viewer))
			return;
		if(size++ >= capacity)
			return;
		auto& data = out[size - 1];
		data = {};
		data.category = e->category;
		data.flags = e->flag[0];
		data.type = e->type;
		data.code = e->code;
		data.id = e->id;
		data.range = e->range;
		data.reset = e->reset_flag;
		data.reset_count = e->reset_count;
		if(e->is_flag(EFFECT_FLAG_COUNT_LIMIT)) {
			data.count_code = identifiable ? e->count_code : 0;
			data.maximum = e->count_limit_max;
			data.used = used(e, player);
		}
		if(e->condition || e->target || e->is_flag(EFFECT_FLAG_FUNC_VALUE)
				|| (!action && e->owner != c && !e->is_flag(EFFECT_FLAG_IGNORE_IMMUNE) && !c->immune_effect.empty()))
			data.traits |= 1;
		if(e->owner != c || !e->is_flag(EFFECT_FLAG_INITIAL))
			data.traits |= 2;
		if(!e->is_flag(EFFECT_FLAG_FUNC_VALUE))
			data.value = e->value;
		if(identifiable) {
			data.source = e->owner->data.code;
			data.description = e->description;
			auto state = e->pduel->lua->lua_state;
			data.operation_line = line(state, e->operation, data.script);
			data.target_line = line(state, e->target, data.script);
			data.cost_line = line(state, e->cost, data.script);
			data.condition_line = line(state, e->condition, data.script);
		}
	}
};
}

// mode 0: card at (player, location, index); 1: current activation option;
// 2: chain link; 3: continuous effects of the card at (player, location, index) that reach the opponent's side.
// Returns required element count, or -1 for unavailable.
extern "C" OCGCORE_API int32_t inspect_effects_v1(intptr_t handle, int mode, int player, int location,
		int index, int viewer, inspection* out, int capacity) {
	if(!handle || !out || capacity < 1 || index < 0 || viewer < -1 || viewer > 1)
		return -1;
	auto field = reinterpret_cast<duel*>(handle)->game_field;
	auto& core = field->core;
	writer w{out, capacity, viewer};
	if(mode == 0) {
		if(player < 0 || player > 1 || index > 255 || location == LOCATION_DECK)
			return -1;
		card* c = field->get_field_card(player, location, index);
		if(!visible(c, viewer))
			return -1;
		for(auto& entry : c->single_effect)
			w.add(entry.second, c, player);
		for(auto& entry : c->field_effect)
			if(entry.second->type & EFFECT_TYPE_ACTIONS)
				w.add(entry.second, c, player);
		for(auto equip : c->equiping_cards)
			for(auto& entry : equip->equip_effect)
				w.add(entry.second, c, player);
		for(auto source : c->effect_target_owner)
			for(auto& entry : source->target_effect)
				w.add(entry.second, c, player);
		for(auto material : c->xyz_materials)
			for(auto& entry : material->xmaterial_effect)
				if(!(entry.second->type & EFFECT_TYPE_FIELD))
					w.add(entry.second, c, player);
		for(auto& entry : field->effects.aura_effect)
			w.add(entry.second, c, player);
		return w.size;
	}
	if(mode == 3) {
		if(player < 0 || player > 1 || index > 255 || !(location & LOCATION_ONFIELD))
			return -1;
		card* c = field->get_field_card(player, location, index);
		if(!visible(c, viewer))
			return -1;
		if(!c->is_position(POS_FACEUP) || c->is_status(STATUS_DISABLED | STATUS_FORBIDDEN))
			return 0;
		for(auto& entry : c->field_effect) {
			effect* e = entry.second;
			if(!(e->type & EFFECT_TYPE_ACTIONS) && !(e->type & EFFECT_TYPE_CONTINUOUS) && e->o_range && e->in_range(c))
				w.add(e, c, player, true);
		}
		return w.size;
	}
	if(mode == 1) {
		if(core.units.empty() || static_cast<size_t>(index) >= core.select_chains.size())
			return -1;
		auto& u = core.units.front();
		if(u.step != 1 || (viewer >= 0 && u.arg1 != static_cast<uint32_t>(viewer)))
			return -1;
		if(u.type == PROCESSOR_SELECT_EFFECTYN) {
			// Lua can also ask a yes/no question with the same description.
			// Only the engine-generated phase and point events own select_chains.
			auto parent = std::next(core.units.begin());
			if(parent == core.units.end() ||
					!((u.arg2 == 0 && parent->type == PROCESSOR_PHASE_EVENT) ||
						(u.arg2 == 221 && parent->type == PROCESSOR_POINT_EVENT)) ||
					core.select_chains.size() != 1 || !core.select_chains[0].triggering_effect ||
					core.select_chains[0].triggering_effect->get_handler() != reinterpret_cast<card*>(u.ptarget))
				return -1;
		} else if(u.type != PROCESSOR_SELECT_IDLECMD && u.type != PROCESSOR_SELECT_BATTLECMD && u.type != PROCESSOR_SELECT_CHAIN)
			return -1;
		auto e = core.select_chains[index].triggering_effect;
		if(e)
			w.add(e, e->get_handler(), u.arg1, true);
	} else if(mode == 2 && static_cast<size_t>(index) < core.current_chain.size()) {
		auto& link = core.current_chain[index];
		auto e = link.triggering_effect;
		if(e)
			w.add(e, e->get_handler(), link.triggering_player, true);
	}
	return w.size;
}
