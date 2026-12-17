/*
 * libmistera.cpp — Mist Era Lua extensions.
 *
 *  Stage.Notify(id [, player [, int params...]])
 *      Writes MSG_STAGE_NOTIFY into the message stream (ordered with every other message). Action contexts only.
 *  Stage.Ask(player, id, option_count, bot_default [, int params...]) -> option index
 *      Prompt (MSG_STAGE_ASK); pauses like Duel.SelectOption. Effect operations only.
 *  Era.Get(key [, player [, code]]) -> integer
 *      Synchronous read from the host (set_era_reader). Usable anywhere, including conditions and filters.
 *      The host must answer from state that stays fixed while the duel runs.
 */
#include "scriptlib.h"
#include "interpreter.h"
#include "duel.h"
#include "field.h"
#include "ocgapi.h"
#include <lauxlib.h>
#include <lua.h>

static constexpr int32_t STAGE_MAX_PARAMS = 32;
static constexpr size_t STAGE_MAX_ID = 255;

static void read_stage_id(lua_State* L, int32_t index, std::vector<uint8_t>& out) {
	size_t len = 0;
	const char* id = lua_tolstring(L, index, &len);
	if(len > STAGE_MAX_ID)
		len = STAGE_MAX_ID;
	out.assign((const uint8_t*)id, (const uint8_t*)id + (id ? len : 0));
}

int32_t scriptlib::stage_notify(lua_State* L) {
	check_action_permission(L);
	check_param_count(L, 1);
	duel* pduel = interpreter::get_duel_info(L);
	int32_t top = lua_gettop(L);
	uint8_t playerid = top >= 2 ? (uint8_t)lua_tointeger(L, 2) : PLAYER_NONE;
	std::vector<uint8_t> id;
	read_stage_id(L, 1, id);
	int32_t count = top >= 3 ? top - 2 : 0;
	if(count > STAGE_MAX_PARAMS)
		count = STAGE_MAX_PARAMS;
	pduel->write_buffer8(MSG_STAGE_NOTIFY);
	pduel->write_buffer8(playerid);
	pduel->write_buffer16((uint16_t)id.size());
	if(id.size())
		pduel->write_buffer(id.data(), id.size());
	pduel->write_buffer8((uint8_t)count);
	for(int32_t i = 0; i < count; ++i)
		pduel->write_buffer32((uint32_t)(int32_t)lua_tointeger(L, 3 + i));
	return 0;
}

int32_t scriptlib::stage_ask(lua_State* L) {
	check_action_permission(L);
	check_param_count(L, 4);
	int32_t playerid = (int32_t)lua_tointeger(L, 1);
	if(playerid != 0 && playerid != 1)
		return 0;
	int32_t options = (int32_t)lua_tointeger(L, 3);
	if(options < 1)
		options = 1;
	if(options > 64)
		options = 64;
	duel* pduel = interpreter::get_duel_info(L);
	auto& core = pduel->game_field->core;
	read_stage_id(L, 2, core.stage_ask_id);
	core.stage_ask_default = (int32_t)lua_tointeger(L, 4);
	core.stage_ask_params.clear();
	int32_t top = lua_gettop(L);
	for(int32_t i = 5; i <= top && (int32_t)core.stage_ask_params.size() < STAGE_MAX_PARAMS; ++i)
		core.stage_ask_params.push_back((int32_t)lua_tointeger(L, i));
	core.select_options.clear();
	for(int32_t i = 0; i < options; ++i)
		core.select_options.push_back((uint32_t)i);
	core.stage_ask = TRUE;
	pduel->game_field->add_process(PROCESSOR_SELECT_OPTION, 0, 0, 0, playerid, 0);
	return lua_yieldk(L, 0, (lua_KContext)pduel, [](lua_State* L, int32_t status, lua_KContext ctx) {
		duel* pduel = (duel*)ctx;
		pduel->game_field->core.stage_ask = FALSE;
		lua_pushinteger(L, pduel->game_field->returns.ivalue[0]);
		return 1;
	});
}

int32_t scriptlib::era_get(lua_State* L) {
	check_param_count(L, 1);
	duel* pduel = interpreter::get_duel_info(L);
	const char* key = lua_tostring(L, 1);
	int32_t top = lua_gettop(L);
	int32_t playerid = top >= 2 ? (int32_t)lua_tointeger(L, 2) : 0;
	uint32_t code = top >= 3 ? (uint32_t)lua_tointeger(L, 3) : 0;
	lua_pushinteger(L, read_era(pduel, key ? key : "", playerid, code));
	return 1;
}

static const struct luaL_Reg stagelib[] = {
	{ "Notify", scriptlib::stage_notify },
	{ "Ask", scriptlib::stage_ask },
	{ nullptr, nullptr }
};

static const struct luaL_Reg eralib[] = {
	{ "Get", scriptlib::era_get },
	{ nullptr, nullptr }
};

void scriptlib::open_misteralib(lua_State* L) {
	luaL_newlib(L, stagelib);
	lua_setglobal(L, "Stage");
	luaL_newlib(L, eralib);
	lua_setglobal(L, "Era");
}
