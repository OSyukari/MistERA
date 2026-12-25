// Per-duel arena: every allocation a duel makes (C++ objects and the Lua state) lives in one
// contiguous region, so the whole duel can be snapshotted / restored with a memcpy.
#ifndef ARENA_H_
#define ARENA_H_

#include <cstddef>
#include <cstdint>

struct arena_host;

arena_host* arena_create(size_t reserve_bytes);
void arena_destroy(arena_host* a);
void* arena_alloc(arena_host* a, size_t n);
void arena_free(arena_host* a, void* p);
bool arena_owns(const arena_host* a, const void* p);
void* arena_lua_alloc(void* ud, void* ptr, size_t osize, size_t nsize);

size_t arena_snapshot_size(const arena_host* a);
void arena_snapshot_save(const arena_host* a, uint8_t* out);
void arena_snapshot_load(arena_host* a, const uint8_t* in);

// Same as a snapshot, but states of one arena share their unchanged memory pages and are kept by the arena:
// saving and loading only copy the pages that differ. Freed one by one or with the arena.
struct arena_page_state;
arena_page_state* arena_state_save(arena_host* a);
void arena_state_load(arena_host* a, const arena_page_state* s);
void arena_state_free(arena_host* a, arena_page_state* s);

// Allocations made by operator new on this thread go to the current arena while it is set.
arena_host* arena_current();
void arena_set_current(arena_host* a);

struct arena_scope {
	arena_host* prev;
	explicit arena_scope(arena_host* a) : prev(arena_current()) { arena_set_current(a); }
	~arena_scope() { arena_set_current(prev); }
};

#endif
