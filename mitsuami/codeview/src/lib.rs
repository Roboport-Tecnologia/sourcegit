//! SourceGit's libmitsuami: mitsuami's C API (mitsuami-ffi), this platform's
//! extensions, mitsuami-extras' widgets (`MIMI_ROP_extras`) and bemtvi's editor
//! (`MIMI_BTV_editor`), as one shared library. An extension has to be in
//! mitsuami's library, as two copies of mitsuami in one process would be two
//! cores, so the port ships this in libmitsuami's place.
//!
//! The functions are theirs; this crate links them in and lists the
//! extensions. The code view's features are Lua plugins in `editor/`, which
//! the app reaches through the editor's own calls.

pub use bemtvi_mitsuami_ffi;
pub use mitsuami_extras_ffi;
pub use mitsuami_ffi;
pub use mitsuami_ffi_platform;

mitsuami_ffi::extensions![mitsuami_extras_ffi, bemtvi_mitsuami_ffi; mitsuami_ffi_platform::EXTENSIONS];
