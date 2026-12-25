#include "arena.h"
#include <cstdlib>
#include <cstring>
#include <new>
#ifdef _WIN32
#define NOMINMAX
#include <windows.h>
#endif

// Layout: [arena_state][blocks ...]. Each block = 16-byte header (size class) + payload.
// Size classes: 16..512 step 16 (32 classes), then powers of two 1 KB .. 2 GB.
namespace {
constexpr size_t kHeader = 16;
constexpr int kSmall = 32;
constexpr int kClasses = kSmall + 22;
constexpr size_t kCommitStep = 4u << 20;

struct arena_state {
	size_t top;                  // bytes used from base (includes this header)
	size_t free_head[kClasses];  // offset of first free block per class, 0 = none
};

size_t class_size(int c) { return c < kSmall ? (size_t)(c + 1) * 16 : (size_t)1024 << (c - kSmall); }
int class_of(size_t n) {
	if (n == 0) n = 1;
	if (n <= 512) return (int)((n + 15) / 16) - 1;
	int c = kSmall;
	size_t s = 1024;
	while (s < n) { s <<= 1; ++c; }
	return c;
}
thread_local arena_host* g_current = nullptr;

constexpr size_t kPage = 4096;
constexpr size_t kChunkPages = 256;

// One saved memory page, shared by every state in which it has the same content.
struct saved_page {
	size_t refs;
	saved_page* next_free;
	uint8_t data[kPage];
};
struct page_chunk {
	page_chunk* next;
	saved_page pages[kChunkPages];
};
}

struct arena_page_state {
	arena_page_state *prev, *next;   // all states of the arena, released with it
	size_t count;
	saved_page* pages[1];            // `count` entries
};

struct arena_host {
	uint8_t* base;
	size_t reserved;
	size_t committed;
	arena_state* st() const { return (arena_state*)base; }

	// Page-sharing states. All bookkeeping is malloc'ed outside the arena, so it never affects the duel's layout.
	// Invariant: arena page i equals synced[i] for every i < synced_count that the write watch does not report.
	saved_page** synced;
	size_t synced_count, synced_capacity;
	void** written;                  // GetWriteWatch output
	size_t written_capacity;
	saved_page* free_pages;
	page_chunk* chunks;
	arena_page_state* states;
};

static bool ensure_commit(arena_host* a, size_t need) {
	if (need <= a->committed) return true;
	size_t target = (need + kCommitStep - 1) / kCommitStep * kCommitStep;
	if (target > a->reserved) return false;
#ifdef _WIN32
	if (!VirtualAlloc(a->base + a->committed, target - a->committed, MEM_COMMIT, PAGE_READWRITE)) return false;
#endif
	a->committed = target;
	return true;
}

arena_host* arena_create(size_t reserve_bytes) {
	auto* a = (arena_host*)std::malloc(sizeof(arena_host));
#ifdef _WIN32
	a->base = (uint8_t*)VirtualAlloc(nullptr, reserve_bytes, MEM_RESERVE | MEM_WRITE_WATCH, PAGE_READWRITE);
#endif
	a->reserved = reserve_bytes;
	a->synced = nullptr;
	a->synced_count = a->synced_capacity = 0;
	a->written = nullptr;
	a->written_capacity = 0;
	a->free_pages = nullptr;
	a->chunks = nullptr;
	a->states = nullptr;
	a->committed = 0;
	ensure_commit(a, sizeof(arena_state));
	std::memset(a->base, 0, sizeof(arena_state));
	size_t hdr = (sizeof(arena_state) + 15) / 16 * 16;
	a->st()->top = hdr;
	return a;
}

void arena_destroy(arena_host* a) {
	while (arena_page_state* s = a->states) { a->states = s->next; std::free(s); }
	while (page_chunk* c = a->chunks) { a->chunks = c->next; std::free(c); }
	std::free(a->synced);
	std::free(a->written);
#ifdef _WIN32
	VirtualFree(a->base, 0, MEM_RELEASE);
#endif
	std::free(a);
}

void* arena_alloc(arena_host* a, size_t n) {
	int c = class_of(n);
	arena_state* s = a->st();
	size_t off = s->free_head[c];
	if (off) {
		s->free_head[c] = *(size_t*)(a->base + off + kHeader);
		return a->base + off + kHeader;
	}
	size_t need = kHeader + class_size(c);
	if (!ensure_commit(a, s->top + need)) throw std::bad_alloc();
	off = s->top;
	s->top += need;
	*(size_t*)(a->base + off) = (size_t)c;
	return a->base + off + kHeader;
}

void arena_free(arena_host* a, void* p) {
	size_t off = (size_t)((uint8_t*)p - a->base) - kHeader;
	int c = (int)*(size_t*)(a->base + off);
	arena_state* s = a->st();
	*(size_t*)p = s->free_head[c];
	s->free_head[c] = off;
}

bool arena_owns(const arena_host* a, const void* p) {
	return a && (const uint8_t*)p >= a->base && (const uint8_t*)p < a->base + a->reserved;
}

void* arena_lua_alloc(void* ud, void* ptr, size_t osize, size_t nsize) {
	auto* a = (arena_host*)ud;
	if (nsize == 0) {
		if (ptr) arena_free(a, ptr);
		return nullptr;
	}
	if (ptr) {
		size_t off = (size_t)((uint8_t*)ptr - a->base) - kHeader;
		int c = (int)*(size_t*)(a->base + off);
		if (nsize <= class_size(c)) return ptr;
	}
	void* np;
	try { np = arena_alloc(a, nsize); } catch (...) { return nullptr; }
	if (ptr) {
		std::memcpy(np, ptr, osize < nsize ? osize : nsize);
		arena_free(a, ptr);
	}
	return np;
}

size_t arena_snapshot_size(const arena_host* a) { return a->st()->top; }
void arena_snapshot_save(const arena_host* a, uint8_t* out) { std::memcpy(out, a->base, a->st()->top); }
void arena_snapshot_load(arena_host* a, const uint8_t* in) {
	size_t top = ((const arena_state*)in)->top;
	ensure_commit(a, top);
	std::memcpy(a->base, in, top);
}

// ---- Page-sharing states: saving and loading cost what changed, not the size of the duel ----
static saved_page* take_page(arena_host* a) {
	if (!a->free_pages) {
		auto* c = (page_chunk*)std::malloc(sizeof(page_chunk));
		if (!c) throw std::bad_alloc();
		c->next = a->chunks;
		a->chunks = c;
		for (size_t i = 0; i < kChunkPages; ++i) { c->pages[i].next_free = a->free_pages; a->free_pages = &c->pages[i]; }
	}
	saved_page* p = a->free_pages;
	a->free_pages = p->next_free;
	p->refs = 1;
	return p;
}
static void drop_page(arena_host* a, saved_page* p) {
	if (--p->refs) return;
	p->next_free = a->free_pages;
	a->free_pages = p;
}
static void reserve_synced(arena_host* a, size_t count) {
	if (count <= a->synced_capacity) return;
	size_t capacity = count + count / 2;
	auto* grown = (saved_page**)std::realloc(a->synced, capacity * sizeof(saved_page*));
	if (!grown) throw std::bad_alloc();
	a->synced = grown;
	a->synced_capacity = capacity;
}
// Pages written since the last restart_watch, ascending. False = unknown, treat every page as written.
static bool written_pages(arena_host* a, size_t* count) {
#ifdef _WIN32
	size_t capacity = a->committed / kPage;
	if (capacity > a->written_capacity) {
		auto* grown = (void**)std::realloc(a->written, capacity * sizeof(void*));
		if (!grown) return false;
		a->written = grown;
		a->written_capacity = capacity;
	}
	ULONG_PTR n = capacity;
	DWORD page = 0;
	if (GetWriteWatch(0, a->base, a->committed, a->written, &n, &page) != 0 || page != kPage) return false;
	*count = (size_t)n;
	return true;
#else
	return false;
#endif
}
static void restart_watch(arena_host* a) {
#ifdef _WIN32
	ResetWriteWatch(a->base, a->committed);
#endif
}

arena_page_state* arena_state_save(arena_host* a) {
	size_t count = (a->st()->top + kPage - 1) / kPage;
	size_t written = 0, w = 0;
	bool known = written_pages(a, &written);
	reserve_synced(a, count);
	auto* s = (arena_page_state*)std::malloc(sizeof(arena_page_state) + count * sizeof(saved_page*));
	if (!s) throw std::bad_alloc();
	for (size_t i = 0; i < count; ++i) {
		uint8_t* live = a->base + i * kPage;
		bool changed = !known;
		if (w < written && a->written[w] == live) { changed = true; ++w; }
		if (changed || i >= a->synced_count) {
			saved_page* p = take_page(a);
			std::memcpy(p->data, live, kPage);
			if (i < a->synced_count) drop_page(a, a->synced[i]);
			a->synced[i] = p;
			if (i >= a->synced_count) a->synced_count = i + 1;
		}
		s->pages[i] = a->synced[i];
		++s->pages[i]->refs;
	}
	while (a->synced_count > count) drop_page(a, a->synced[--a->synced_count]);
	s->count = count;
	s->prev = nullptr;
	s->next = a->states;
	if (a->states) a->states->prev = s;
	a->states = s;
	restart_watch(a);
	return s;
}
void arena_state_load(arena_host* a, const arena_page_state* s) {
	size_t written = 0, w = 0;
	bool known = written_pages(a, &written);
	bool moved = !known || a->synced_count != s->count;
	reserve_synced(a, s->count);
	for (size_t i = 0; i < s->count; ++i) {
		uint8_t* live = a->base + i * kPage;
		saved_page* p = s->pages[i];
		bool changed = !known;
		if (w < written && a->written[w] == live) { changed = true; ++w; }
		bool other = i >= a->synced_count || a->synced[i] != p;
		if (changed || other) std::memcpy(live, p->data, kPage);
		if (other) {
			++p->refs;
			if (i < a->synced_count) drop_page(a, a->synced[i]);
			else a->synced_count = i + 1;
			a->synced[i] = p;
			moved = true;
		}
	}
	while (a->synced_count > s->count) drop_page(a, a->synced[--a->synced_count]);
	// Going back to the same state keeps the watch running: restoring a few pages again is cheaper than having
	// the system track the first write to each of them again.
	if (moved) restart_watch(a);
}
void arena_state_free(arena_host* a, arena_page_state* s) {
	for (size_t i = 0; i < s->count; ++i) drop_page(a, s->pages[i]);
	if (s->prev) s->prev->next = s->next; else a->states = s->next;
	if (s->next) s->next->prev = s->prev;
	std::free(s);
}

arena_host* arena_current() { return g_current; }
void arena_set_current(arena_host* a) { g_current = a; }

// ---- operator new/delete for this module (DLL-local with the static CRT) ----
static void* plain_alloc(size_t n) {
	if (arena_host* a = g_current) return arena_alloc(a, n);
	void* p = std::malloc(n ? n : 1);
	if (!p) throw std::bad_alloc();
	return p;
}
static void plain_free(void* p) noexcept {
	if (!p) return;
	if (arena_owns(g_current, p)) arena_free(g_current, p);
	else std::free(p);
}
void* operator new(size_t n) { return plain_alloc(n); }
void* operator new[](size_t n) { return plain_alloc(n); }
void* operator new(size_t n, const std::nothrow_t&) noexcept { try { return plain_alloc(n); } catch (...) { return nullptr; } }
void* operator new[](size_t n, const std::nothrow_t&) noexcept { try { return plain_alloc(n); } catch (...) { return nullptr; } }
void operator delete(void* p) noexcept { plain_free(p); }
void operator delete[](void* p) noexcept { plain_free(p); }
void operator delete(void* p, size_t) noexcept { plain_free(p); }
void operator delete[](void* p, size_t) noexcept { plain_free(p); }
