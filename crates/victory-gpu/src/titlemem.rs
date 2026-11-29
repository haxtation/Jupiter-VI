//! Where the title's own memory is, for the resident line (`ramline`): ranges the
//! runtime tells us about when it allocates, maps, unmaps or frees for the title.
//! Not per-frame: a lock and a map insert per call, and only large heap blocks.

use std::collections::BTreeMap;
use std::sync::Mutex;
use std::sync::atomic::{AtomicU64, Ordering};

/// `XMemVirtualAlloc` reservations (the title frees them itself, so entries can go stale).
pub const VIRTUAL: u8 = 1;
/// Views of physical pages (pool views, page mappings).
pub const VIEW: u8 = 2;
/// Large `XMemAlloc` heap blocks (small ones are not listed).
pub const HEAP: u8 = 3;
/// The title's exe and DLLs.
pub const IMAGE: u8 = 4;

static RANGES: Mutex<BTreeMap<usize, (usize, u8)>> = Mutex::new(BTreeMap::new());
static RANGE_BYTES: [AtomicU64; 5] = [
    AtomicU64::new(0),
    AtomicU64::new(0),
    AtomicU64::new(0),
    AtomicU64::new(0),
    AtomicU64::new(0),
];

fn ranges() -> std::sync::MutexGuard<'static, BTreeMap<usize, (usize, u8)>> {
    RANGES.lock().unwrap_or_else(|e| e.into_inner())
}

/// `[base, base + size)` is title memory of `kind` (replaces a range at `base`).
pub fn title_range(base: usize, size: usize, kind: u8) {
    if size != 0 && (kind as usize) < RANGE_BYTES.len() {
        let mut ranges = ranges();
        if let Some((old_size, old_kind)) = ranges.insert(base, (size, kind)) {
            RANGE_BYTES[old_kind as usize].fetch_sub(old_size as u64, Ordering::Relaxed);
        }
        RANGE_BYTES[kind as usize].fetch_add(size as u64, Ordering::Relaxed);
    }
}

/// The range that began at `base` is gone.
pub fn title_range_free(base: usize) {
    let mut ranges = ranges();
    if let Some((size, kind)) = ranges.remove(&base) {
        RANGE_BYTES[kind as usize].fetch_sub(size as u64, Ordering::Relaxed);
    }
}

/// Bytes in the runtime's current tagged title ranges, by kind: image,
/// physical-page views, virtual reservations, and large heap blocks. These
/// are logical range sizes, not claims about resident or committed bytes.
pub fn guest_allocation_bytes() -> [u64; 4] {
    [IMAGE, VIEW, VIRTUAL, HEAP].map(|kind| RANGE_BYTES[kind as usize].load(Ordering::Relaxed))
}

/// A copy of the ranges as (base, size, kind), by base. The lock is not held after.
pub(crate) fn snapshot() -> Vec<(usize, usize, u8)> {
    ranges().iter().map(|(&b, &(s, k))| (b, s, k)).collect()
}

/// Forgets a `VIRTUAL` range the title freed behind our back (its base is no longer an allocation base).
pub(crate) fn forget_if_stale(base: usize) {
    let mut r = ranges();
    if r.get(&base).is_some_and(|e| e.1 == VIRTUAL)
        && let Some((size, kind)) = r.remove(&base)
    {
        RANGE_BYTES[kind as usize].fetch_sub(size as u64, Ordering::Relaxed);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn tracked_guest_range_bytes_follow_replace_and_free() {
        let base = usize::MAX - 0x1000;
        let before = guest_allocation_bytes();
        title_range(base, 0x100, VIEW);
        assert_eq!(guest_allocation_bytes()[1] - before[1], 0x100);
        title_range(base, 0x180, VIEW);
        assert_eq!(guest_allocation_bytes()[1] - before[1], 0x180);
        title_range_free(base);
        assert_eq!(guest_allocation_bytes()[1], before[1]);
    }
}
