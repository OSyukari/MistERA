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
}

struct arena_host {
	uint8_t* base;
	size_t reserved;
	size_t committed;
	arena_state* st() const { return (arena_state*)base; }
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
	a->base = (uint8_t*)VirtualAlloc(nullptr, reserve_bytes, MEM_RESERVE, PAGE_READWRITE);
#endif
	a->reserved = reserve_bytes;
	a->committed = 0;
	ensure_commit(a, sizeof(arena_state));
	std::memset(a->base, 0, sizeof(arena_state));
	size_t hdr = (sizeof(arena_state) + 15) / 16 * 16;
	a->st()->top = hdr;
	return a;
}

void arena_destroy(arena_host* a) {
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
