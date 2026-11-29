//! XUser: this HLE has no authenticated platform account. Account-dependent
//! operations fail closed instead of manufacturing a signed-in identity,
//! privileges, or age status.
#![allow(clippy::not_unsafe_ptr_arg_deref)]

use std::ffi::{c_char, c_void};

use super::xasync::{self, AsyncBlock};
use super::xgameruntime::{
    Guid, HRESULT, Interface, Methods, Object, add_ref, missing, put, text, token,
};

/// The user provider.
pub const PROVIDER: Guid = Guid {
    data1: 0x01ac_d177,
    data2: 0x91f9,
    data3: 0x4763,
    data4: [0xa3, 0x8e, 0xcc, 0xbb, 0x55, 0xce, 0x32, 0xe0],
};

/// Its main interface.
pub const IID: Guid = Guid {
    data1: 0xeb9b_f948,
    data2: 0x18dc,
    data3: 0x4d82,
    data4: [0xbb, 0xcc, 0x40, 0xe0, 0xa8, 0x09, 0xc4, 0xc0],
};

/// The interface titles ask for to read a gamertag.
pub const GAMERTAG_IID: Guid = Guid {
    data1: 0xcef4_fac0,
    data2: 0x7676,
    data3: 0x4a94,
    data4: [0xa1, 0x19, 0x4c, 0x43, 0xf9, 0xeb, 0x5b, 0x74],
};

/// The user's devices and audio endpoints.
pub const DEVICE_PROVIDER: Guid = Guid::new(
    0x7d82_4997,
    0x10dc,
    0x45ab,
    [0x86, 0xb7, 0x27, 0x37, 0x76, 0x7c, 0x0b, 0xf1],
);

/// The device interface as Minecraft (2022) asks for it.
pub const DEVICE_IID: Guid = Guid::new(
    0x0cc6_a956,
    0xe7e1,
    0x4fdf,
    [0x93, 0x41, 0x9d, 0x5d, 0xa6, 0x49, 0xeb, 0xc8],
);

/// The documented "no such user" error.
pub const USER_NOT_FOUND: HRESULT = 0x8924_5104_u32 as i32;
pub const NO_DEFAULT_USER: HRESULT = 0x8924_5106_u32 as i32;
pub const USER_SIGNED_OUT: HRESULT = 0x8924_5101_u32 as i32;
/// Stable local save-directory namespace only; never returned as an account ID.
pub const LOCAL_SAVE_NAMESPACE: u64 = 0x0009_0000_0000_0001;

/// Placeholder storage only; no successful call returns this handle.
pub struct User;
type Handle = *const User;

pub static OBJECT: Object = Object::new("user", &VTABLE);
pub static GAMERTAG_OBJECT: Object = Object::new("user gamertag", &GAMERTAG_VTABLE);
pub static DEVICE_OBJECT: Object = Object::new("user devices", &DEVICE_VTABLE);

pub const INTERFACES: &[Interface] = &[
    (PROVIDER, IID, &OBJECT),
    // The title (2026) asks with the provider's id; its thunks call
    // the same slots with the same arguments (0x108/0x110 change events).
    (PROVIDER, PROVIDER, &OBJECT),
    (PROVIDER, GAMERTAG_IID, &GAMERTAG_OBJECT),
    (DEVICE_PROVIDER, DEVICE_IID, &DEVICE_OBJECT),
];

type This = *const Object;
extern "system" fn duplicate(_: This, _: Handle, out: *mut Handle) -> HRESULT {
    let _ = out;
    USER_SIGNED_OUT
}
extern "system" fn close(_: This, _: Handle) {}
extern "system" fn compare(_: This, a: Handle, b: Handle) -> i32 {
    i32::from(a != b)
}

/// Tells account-add calls apart from other asynchronous operations.
static ADD: u8 = 0;

/// No authenticated default account or account picker is available here.
extern "system" fn add_async(_: This, options: u32, block: *mut AsyncBlock) -> HRESULT {
    tracing::warn!(
        options,
        "XUserAddAsync: no authenticated platform user is available"
    );
    xasync::finished(block, (&raw const ADD).cast(), NO_DEFAULT_USER)
}
extern "system" fn add_result(_: This, block: *mut AsyncBlock, out: *mut Handle) -> HRESULT {
    xasync::XAsyncGetResult(
        block,
        (&raw const ADD).cast(),
        size_of::<Handle>(),
        out.cast(),
        std::ptr::null_mut(),
    )
}
extern "system" fn get_local_id(_: This, _: Handle, out: *mut u64) -> HRESULT {
    let _ = out;
    USER_SIGNED_OUT
}
extern "system" fn find_by_local_id(_: This, _: u64, _: *mut Handle) -> HRESULT {
    USER_NOT_FOUND
}
extern "system" fn get_id(_: This, _: Handle, out: *mut u64) -> HRESULT {
    let _ = out;
    USER_SIGNED_OUT
}
extern "system" fn find_by_id(_: This, _: u64, _: *mut Handle) -> HRESULT {
    USER_NOT_FOUND
}
extern "system" fn get_is_guest(_: This, _: Handle, out: *mut bool) -> HRESULT {
    let _ = out;
    USER_SIGNED_OUT
}
/// XUserState::SignedOut.
extern "system" fn get_state(_: This, _: Handle, out: *mut u32) -> HRESULT {
    put(out, 2)
}
/// The user's gamertag as the component asked for (`XUserGamertagComponent`):
/// it has no suffix, so the modern suffix is empty and every other component
/// (classic, modern, unique modern) is the name itself.
extern "system" fn get_gamertag(
    _: This,
    _: Handle,
    component: u32,
    size: usize,
    buffer: *mut u8,
    used: *mut usize,
) -> HRESULT {
    let _ = (component, size, buffer, used);
    USER_SIGNED_OUT
}
/// The privilege cannot be verified without an authenticated user.
extern "system" fn check_privilege(
    _: This,
    _: Handle,
    _options: u32,
    _privilege: u32,
    has: *mut bool,
    reason: *mut u32,
) -> HRESULT {
    if !has.is_null() {
        // SAFETY: the caller supplied this optional output pointer.
        unsafe { has.write(false) };
    }
    if !reason.is_null() {
        // Unknown: there is no account service to determine a deny reason.
        // SAFETY: the caller supplied this optional output pointer.
        unsafe { reason.write(u32::MAX) };
    }
    USER_SIGNED_OUT
}

extern "system" fn get_age_group(_: This, _: Handle, out: *mut u32) -> HRESULT {
    let _ = out;
    USER_SIGNED_OUT
}

static RESOLVE: u8 = 0;
static TOKEN: u8 = 0;

/// This core has no account UI or platform sign-in service.
extern "system" fn resolve_privilege_async(
    _: This,
    _: Handle,
    _options: u32,
    _privilege: u32,
    block: *mut AsyncBlock,
) -> HRESULT {
    xasync::finished(block, (&raw const RESOLVE).cast(), USER_SIGNED_OUT)
}
extern "system" fn resolve_privilege_result(_: This, block: *mut AsyncBlock) -> HRESULT {
    let none = std::ptr::null_mut();
    xasync::XAsyncGetResult(block, (&raw const RESOLVE).cast(), 0, none, none.cast())
}

/// The documented "failed to get token": tokens come from the service.
pub const FAILED_TO_GET_TOKEN: HRESULT = 0x8924_5111_u32 as i32;

#[allow(clippy::too_many_arguments)]
extern "system" fn token_async(
    _: This,
    _: Handle,
    _options: u32,
    _method: *const c_char,
    url: *const c_char,
    _header_count: usize,
    _headers: *const c_void,
    _body_size: usize,
    _body: *const c_void,
    block: *mut AsyncBlock,
) -> HRESULT {
    tracing::info!(
        url = text(url).unwrap_or_default(),
        "token and signature: offline"
    );
    static TOKEN: u8 = 0;
    xasync::finished(block, (&raw const TOKEN).cast(), FAILED_TO_GET_TOKEN)
}
extern "system" fn token_size(_: This, block: *mut AsyncBlock, out: *mut usize) -> HRESULT {
    xasync::XAsyncGetResultSize(block, out)
}
extern "system" fn token_result(
    _: This,
    block: *mut AsyncBlock,
    size: usize,
    buffer: *mut c_void,
    _data: *mut *const c_void,
    used: *mut usize,
) -> HRESULT {
    xasync::XAsyncGetResult(block, (&raw const TOKEN).cast(), size, buffer, used)
}

/// The user never changes and no device is ever associated, so these
/// callbacks are never called.
extern "system" fn register(
    _: This,
    _queue: *const c_void,
    _context: *mut c_void,
    _callback: *const c_void,
    out: *mut u64,
) -> HRESULT {
    put(out, token())
}
extern "system" fn unregister(_: This, _token: u64, _wait: bool) -> bool {
    true
}

/// No input device belongs to a user.
extern "system" fn find_for_device(_: This, _device: *const c_void, _: *mut Handle) -> HRESULT {
    USER_NOT_FOUND
}

// Unset slots (no title seen calls them): maximum users, gamer pictures,
// the UTF-16 token calls, issue resolution.
static VTABLE: Methods<35> = Methods([
    missing::<0> as *const (),             // 0x00 QueryInterface
    add_ref as *const (),                  // 0x08 AddRef
    add_ref as *const (),                  // 0x10 Release: the object is static
    duplicate as *const (),                // 0x18
    close as *const (),                    // 0x20
    compare as *const (),                  // 0x28
    missing::<6> as *const (),             // 0x30 maximum users
    add_async as *const (),                // 0x38
    add_result as *const (),               // 0x40
    get_local_id as *const (),             // 0x48
    find_by_local_id as *const (),         // 0x50
    get_id as *const (),                   // 0x58
    find_by_id as *const (),               // 0x60
    get_is_guest as *const (),             // 0x68
    get_state as *const (),                // 0x70
    get_gamertag as *const (),             // 0x78 older gamertag slot
    missing::<16> as *const (),            // 0x80 gamer picture: begin
    missing::<17> as *const (),            // 0x88 result size
    missing::<18> as *const (),            // 0x90 result
    get_age_group as *const (),            // 0x98
    check_privilege as *const (),          // 0xa0
    resolve_privilege_async as *const (),  // 0xa8 with UI
    resolve_privilege_result as *const (), // 0xb0
    token_async as *const (),              // 0xb8 token and signature
    token_size as *const (),               // 0xc0
    token_result as *const (),             // 0xc8
    missing::<26> as *const (),            // 0xd0 the same, UTF-16: begin
    missing::<27> as *const (),            // 0xd8 result size
    missing::<28> as *const (),            // 0xe0 result
    missing::<29> as *const (),            // 0xe8 resolve issue with UI: begin
    missing::<30> as *const (),            // 0xf0 result
    missing::<31> as *const (),            // 0xf8 the same, UTF-16: begin
    missing::<32> as *const (),            // 0x100 result
    register as *const (),                 // 0x108 change event
    unregister as *const (),               // 0x110
]);

static GAMERTAG_VTABLE: Methods<4> = Methods([
    missing::<0> as *const (),
    add_ref as *const (),
    add_ref as *const (),
    get_gamertag as *const (), // 0x18
]);

static DEVICE_VTABLE: Methods<6> = Methods([
    missing::<0> as *const (),
    add_ref as *const (),
    add_ref as *const (),
    find_for_device as *const (), // 0x18
    register as *const (),        // 0x20 device association changed
    unregister as *const (),      // 0x28
]);

#[cfg(test)]
mod tests {
    use super::*;
    use crate::modules::xgameruntime::S_OK;
    use crate::modules::xgameruntime::method as slot;

    #[test]
    fn a_gamertag_is_not_fabricated_when_no_user_is_signed_in() {
        type Gamertag =
            extern "system" fn(This, Handle, u32, usize, *mut u8, *mut usize) -> HRESULT;
        let this: This = &OBJECT;
        let user = std::ptr::null();
        for (object, at) in [(&GAMERTAG_OBJECT, 0x18), (&OBJECT, 0x78)] {
            let get = slot::<Gamertag>(object, at);
            let (mut name, mut used) = ([0xff_u8; 16], 0);
            assert_eq!(
                get(this, user, 0, 16, name.as_mut_ptr(), &mut used),
                USER_SIGNED_OUT
            );
        }
    }

    #[test]
    fn account_and_privilege_queries_fail_closed_without_sign_in() {
        type Add = extern "system" fn(This, u32, *mut AsyncBlock) -> HRESULT;
        type AddResult = extern "system" fn(This, *mut AsyncBlock, *mut Handle) -> HRESULT;
        type State = extern "system" fn(This, Handle, *mut u32) -> HRESULT;
        type Privilege = extern "system" fn(This, Handle, u32, u32, *mut bool, *mut u32) -> HRESULT;
        let this: This = &OBJECT;
        let mut block = AsyncBlock {
            queue: std::ptr::null(),
            context: std::ptr::null_mut(),
            callback: None,
            internal: [0; 4],
        };
        assert_eq!(slot::<Add>(&OBJECT, 0x38)(this, 1, &mut block), S_OK);
        let mut handle = std::ptr::null();
        assert_eq!(xasync::XAsyncGetStatus(&mut block, true), NO_DEFAULT_USER);
        assert_eq!(
            slot::<AddResult>(&OBJECT, 0x40)(this, &mut block, &mut handle),
            NO_DEFAULT_USER
        );
        assert!(handle.is_null());

        let mut state = 0;
        assert_eq!(
            slot::<State>(&OBJECT, 0x70)(this, std::ptr::null(), &mut state),
            S_OK
        );
        assert_eq!(state, 2, "SignedOut");
        let mut has_privilege = true;
        let mut deny_reason = 0;
        assert_eq!(
            slot::<Privilege>(&OBJECT, 0xa0)(
                this,
                std::ptr::null(),
                0,
                0,
                &mut has_privilege,
                &mut deny_reason
            ),
            USER_SIGNED_OUT
        );
        assert!(!has_privilege);
        assert_eq!(deny_reason, u32::MAX, "Unknown");

        type Token = extern "system" fn(
            This,
            Handle,
            u32,
            *const c_char,
            *const c_char,
            usize,
            *const c_void,
            usize,
            *const c_void,
            *mut AsyncBlock,
        ) -> HRESULT;
        let (null, url) = (std::ptr::null(), c"https://example.invalid/");
        let token = slot::<Token>(&OBJECT, 0xb8);
        assert_eq!(
            token(
                this,
                handle,
                0,
                c"GET".as_ptr(),
                url.as_ptr(),
                0,
                null,
                0,
                null,
                &mut block
            ),
            S_OK
        );
        assert_eq!(
            xasync::XAsyncGetStatus(&mut block, true),
            FAILED_TO_GET_TOKEN
        );
    }
}
