// SPDX-License-Identifier: GPL-3.0-only
//! Process-isolated wellen 0.25.6 adapter. No C ABI or native handles cross the boundary.
//! Only explicitly started by an approved caller. Binary little-endian u32 length + JSON v1.
//! Each request is independent. Oversized results are REFUSED, never silently truncated.
use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};
use std::collections::{HashMap, HashSet};
use std::fs::{self, File, OpenOptions};
use std::io::{self, BufReader, Read, Seek, SeekFrom, Write};
use std::path::Path;
use unicode_general_category::{GeneralCategory, get_general_category};
use wellen::{FileFormat, SignalRef, SignalValueRef, TimescaleUnit};

const PROTOCOL: u32 = 1;
const MAX_FRAME: usize = 1_048_576;
const MAX_REQUEST: usize = 32768;
const MAX_FILE_BYTES: u64 = 256 * 1024 * 1024; // experimental cap, NOT 1GiB qualification
const MAX_VARS: usize = 100_000;
const MAX_SIGNALS: usize = 16;
const MAX_TRANSITIONS: usize = 4096;
const MAX_WIDTH: u32 = 4096;
const VERSION: &str = "wellen/0.25.6";

#[derive(Debug, Deserialize)]
#[serde(deny_unknown_fields)]
struct Query {
    protocol_version: u32,
    request_id: String,
    path: String,
    waveform_sha256: String,
    signal_ids: Vec<String>,
    start_tick: u64,
    end_tick: u64,
    maximum_transitions: usize,
}

#[derive(Serialize)]
struct Timebase {
    factor: u32,
    unit: String,
}
#[derive(Serialize)]
struct Change {
    signal_id: String,
    tick: u64,
    value: String,
}
#[derive(Serialize)]
struct Response {
    protocol_version: u32,
    request_id: String,
    status: &'static str,
    waveform_sha256: String,
    reader_version: &'static str,
    timebase: Option<Timebase>,
    transitions: Vec<Change>,
    continuation_token: Option<String>,
    error: Option<String>,
}
impl Response {
    fn error(id: String, hash: String, msg: String) -> Self {
        Self {
            protocol_version: PROTOCOL,
            request_id: id,
            status: "error",
            waveform_sha256: hash,
            reader_version: VERSION,
            timebase: None,
            transitions: Vec::new(),
            continuation_token: None,
            error: Some(msg.chars().take(256).collect()),
        }
    }
}

fn is_sha256(value: &str) -> bool {
    value.len() == 64 && value.bytes().all(|b| b.is_ascii_hexdigit())
}

fn has_display_unsafe_character(value: &str) -> bool {
    value.chars().any(|ch| {
        matches!(
            get_general_category(ch),
            GeneralCategory::Control
                | GeneralCategory::Format
                | GeneralCategory::LineSeparator
                | GeneralCategory::ParagraphSeparator
        )
    })
}

fn validate(req: &Query) -> Result<(), String> {
    if req.protocol_version != PROTOCOL
        || req.request_id.len() != 32
        || !req.request_id.bytes().all(|x| x.is_ascii_hexdigit())
    {
        return Err("Unsupported protocol or request ID".into());
    }
    if !is_sha256(&req.waveform_sha256)
        || req.path.len() > 4096
        || !Path::new(&req.path).is_absolute()
        || has_display_unsafe_character(&req.path)
    {
        return Err("A pinned absolute path and SHA-256 are required".into());
    }
    #[cfg(windows)]
    if req.path.starts_with(r"\\") || req.path.get(2..).unwrap_or("").contains(':') {
        return Err("Windows UNC/device/alternate-stream paths are forbidden".into());
    }
    if req.start_tick > req.end_tick
        || !(1..=MAX_TRANSITIONS).contains(&req.maximum_transitions)
        || !(1..=MAX_SIGNALS).contains(&req.signal_ids.len())
    {
        return Err("Invalid tick interval or query budget".into());
    }
    let mut unique = HashSet::new();
    for id in &req.signal_ids {
        if id.is_empty() || id.len() > 256 || has_display_unsafe_character(id) || !unique.insert(id)
        {
            return Err("Signal ID must be nonempty, distinct, exact and bounded".into());
        }
    }
    Ok(())
}

#[cfg(windows)]
fn is_reparse_point(md: &fs::Metadata) -> bool {
    // FILE_ATTRIBUTE_REPARSE_POINT: includes junctions/mount points, not only symlinks.
    use std::os::windows::fs::MetadataExt;
    const FILE_ATTRIBUTE_REPARSE_POINT: u32 = 0x400;
    md.file_attributes() & FILE_ATTRIBUTE_REPARSE_POINT != 0
}

#[cfg(not(windows))]
fn is_reparse_point(_: &fs::Metadata) -> bool {
    false
}

fn open_pinned_file(path: &Path) -> Result<File, String> {
    // Reject *all* observed path-component symlinks and Windows junction/reparse
    // points before opening. The final component is also opened without
    // following a reparse point. Windows denies new write/delete handles while
    // this handle is live; parser reads use a duplicate of this same file object.
    for component in path.ancestors() {
        let md = fs::symlink_metadata(component).map_err(|_| "Snapshot not accessible")?;
        if md.file_type().is_symlink() || is_reparse_point(&md) {
            return Err("Reparse/symlink path refused".into());
        }
    }
    let mut options = OpenOptions::new();
    options.read(true);
    #[cfg(windows)]
    {
        use std::os::windows::fs::OpenOptionsExt;
        const FILE_SHARE_READ: u32 = 0x0000_0001;
        const FILE_FLAG_OPEN_REPARSE_POINT: u32 = 0x0020_0000;
        options
            .share_mode(FILE_SHARE_READ)
            .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT);
    }
    #[cfg(target_os = "linux")]
    {
        use std::os::unix::fs::OpenOptionsExt;
        const O_NOFOLLOW: i32 = 0x0002_0000;
        options.custom_flags(O_NOFOLLOW);
    }
    let file = options
        .open(path)
        .map_err(|_| "Waveform cannot be opened as a pinned regular file")?;
    let md = file
        .metadata()
        .map_err(|_| "Snapshot metadata unavailable")?;
    if is_reparse_point(&md) || !md.is_file() || md.len() == 0 || md.len() > MAX_FILE_BYTES {
        return Err("Waveform must be a non-reparse regular file of 1..=256MiB".into());
    }
    Ok(file)
}

fn hash_open_file(file: &mut File) -> Result<String, String> {
    let length = file
        .metadata()
        .map_err(|_| "Snapshot metadata unavailable")?
        .len();
    if length == 0 || length > MAX_FILE_BYTES {
        return Err("Waveform must be a nonempty file no larger than 256MiB".into());
    }
    file.seek(SeekFrom::Start(0))
        .map_err(|_| "Waveform seek failed")?;
    let mut hasher = Sha256::new();
    let mut read_bytes = 0_u64;
    let mut buf = [0u8; 65536];
    loop {
        let n = file
            .read(&mut buf)
            .map_err(|_| "Waveform hash read failed")?;
        if n == 0 {
            break;
        }
        read_bytes = read_bytes
            .checked_add(n as u64)
            .ok_or("File size overflow")?;
        if read_bytes > MAX_FILE_BYTES {
            return Err("Waveform grew beyond size cap".into());
        }
        hasher.update(&buf[..n]);
    }
    if read_bytes != length {
        return Err("Waveform changed while hashing".into());
    }
    Ok(format!("{:x}", hasher.finalize()))
}

#[cfg(test)]
fn hash_file(path: &Path) -> Result<String, String> {
    hash_open_file(&mut open_pinned_file(path)?)
}

fn process(req: Query) -> Result<Response, String> {
    validate(&req)?;
    let path = Path::new(&req.path);
    let mut pinned_file = open_pinned_file(path)?;
    let before = hash_open_file(&mut pinned_file)?;
    if before != req.waveform_sha256.to_ascii_lowercase() {
        return Err("Snapshot SHA-256 does not match request".into());
    }
    // Parse from a duplicate handle for the already-open file object. Do not
    // ask wellen to reopen a mutable pathname after digest validation.
    pinned_file
        .seek(SeekFrom::Start(0))
        .map_err(|_| "Waveform seek failed before parsing")?;
    let parser_input = BufReader::new(
        pinned_file
            .try_clone()
            .map_err(|_| "Could not duplicate pinned waveform handle")?,
    );
    let mut wave = wellen::simple::read_from_reader(parser_input)
        .map_err(|e| format!("Waveform reader refused file: {e}"))?;
    let hierarchy = wave.hierarchy();
    if !matches!(
        hierarchy.file_format(),
        FileFormat::Vcd | FileFormat::Fst | FileFormat::Ghw
    ) {
        return Err("Unsupported waveform format".into());
    }
    if hierarchy.all_vars().take(MAX_VARS + 1).count() > MAX_VARS {
        return Err("Waveform hierarchy exceeds selected limit".into());
    }
    let ts = hierarchy
        .timescale()
        .ok_or("Missing explicit source timescale")?;
    if ts.factor == 0 || ts.unit == TimescaleUnit::Unknown {
        return Err("Unknown source timescale".into());
    }
    let timebase = Timebase {
        factor: ts.factor,
        unit: format!("{:?}", ts.unit),
    };
    // A variable identity is a full hierarchical name. Aliases may share SignalRef.
    let mut selected: HashMap<String, SignalRef> = HashMap::new();
    let mut refs = HashSet::new();
    for id in &req.signal_ids {
        let mut matching = hierarchy
            .all_vars()
            .filter(|v| hierarchy[*v].full_name(hierarchy) == *id);
        let var = matching
            .next()
            .ok_or_else(|| format!("Unknown exact signal: {id}"))?;
        if matching.next().is_some() {
            return Err("Ambiguous hierarchical signal name".into());
        }
        let v = &hierarchy[var];
        let width = v.length(hierarchy).ok_or("Non-bitvector signal refused")?;
        if width == 0 || width > MAX_WIDTH {
            return Err("Bitvector width exceeds bridge budget".into());
        }
        selected.insert(id.clone(), v.signal_ref());
        refs.insert(v.signal_ref());
    }
    let unique_refs: Vec<SignalRef> = refs.into_iter().collect();
    wave.load_signals(&unique_refs);
    let mut transitions = Vec::new();
    for id in &req.signal_ids {
        let signal_ref = selected[id];
        let signal = wave.get_signal(signal_ref).ok_or("Signal failed to load")?;
        for (table_index, value) in signal.iter_changes() {
            let tick = *wave
                .time_table()
                .get(table_index as usize)
                .ok_or("Out-of-range internal time table index")?;
            if tick < req.start_tick || tick > req.end_tick {
                continue;
            }
            let bits = match value {
                SignalValueRef::BitVec(bv) => bv.bit_string().to_ascii_uppercase(),
                _ => return Err("Non-four-state (real/event/string) waveform refused".into()),
            };
            if bits.is_empty()
                || bits.len() > MAX_WIDTH as usize
                || !bits.bytes().all(|b| matches!(b, b'0' | b'1' | b'X' | b'Z'))
            {
                return Err("Nine-state or malformed value refused (never coerced)".into());
            }
            if transitions.len() == req.maximum_transitions {
                return Err("Transition budget exceeded; split the exact tick window".into());
            }
            transitions.push(Change {
                signal_id: id.clone(),
                tick,
                value: bits,
            });
        }
    }
    transitions.sort_by(|a, b| a.tick.cmp(&b.tick).then(a.signal_id.cmp(&b.signal_id)));
    // The same Windows file object remained open with sharing limited to reads.
    // Rehash it to detect a pre-existing writer or non-Windows host mutation.
    let after = hash_open_file(&mut pinned_file)?;
    if before != after {
        return Err("Waveform changed during parsing; retry on a new immutable snapshot".into());
    }
    Ok(Response {
        protocol_version: PROTOCOL,
        request_id: req.request_id,
        status: "ok",
        waveform_sha256: before,
        reader_version: VERSION,
        timebase: Some(timebase),
        transitions,
        continuation_token: None,
        error: None,
    })
}

fn serve<R: Read, W: Write>(mut input: R, mut output: W) -> io::Result<()> {
    loop {
        let mut length = [0_u8; 4];
        if input.read(&mut length[..1])? == 0 {
            return Ok(());
        }
        input.read_exact(&mut length[1..])?;
        let size = u32::from_le_bytes(length) as usize;
        if size == 0 || size > MAX_REQUEST {
            return Err(io::Error::new(
                io::ErrorKind::InvalidData,
                "Invalid request frame size",
            ));
        }
        let mut data = vec![0_u8; size];
        input.read_exact(&mut data)?;
        let reply = match serde_json::from_slice::<Query>(&data) {
            Ok(req) => {
                let id = req.request_id.clone();
                let sha = req.waveform_sha256.clone();
                match std::panic::catch_unwind(|| process(req)) {
                    Ok(Ok(page)) => page,
                    Ok(Err(message)) => Response::error(id, sha, message),
                    Err(_) => {
                        // Native parser panicked: send failure and exit rather than reuse state.
                        let response =
                            Response::error(id, sha, "Native reader panic; session closed".into());
                        write_response(&mut output, &response)?;
                        return Err(io::Error::other("Native reader panic"));
                    }
                }
            }
            Err(_) => Response::error(String::new(), String::new(), "Malformed IPC request".into()),
        };
        write_response(&mut output, &reply)?;
    }
}

fn write_response<W: Write>(output: &mut W, reply: &Response) -> io::Result<()> {
    let mut bytes = serde_json::to_vec(reply).map_err(io::Error::other)?;
    if bytes.len() > MAX_FRAME {
        let fallback = Response::error(
            reply.request_id.clone(),
            reply.waveform_sha256.clone(),
            "Response exceeded 1MiB frame; narrow signal/tick selection".into(),
        );
        bytes = serde_json::to_vec(&fallback).map_err(io::Error::other)?;
    }
    output.write_all(&(bytes.len() as u32).to_le_bytes())?;
    output.write_all(&bytes)?;
    output.flush()
}

fn main() {
    // No arguments, PATH discovery, networking, shell or implicit execution.
    // The parent must apply Windows Job Object / Linux cgroup memory+CPU+deadline limits.
    if let Err(error) = serve(io::stdin().lock(), io::stdout().lock()) {
        eprintln!("EXT04 wellen IPC failed: {error}");
        std::process::exit(2);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    fn request(path: &Path, sha: &str) -> Query {
        Query {
            protocol_version: 1,
            request_id: "0123456789abcdef0123456789abcdef".into(),
            path: path.to_str().unwrap().into(),
            waveform_sha256: sha.into(),
            signal_ids: vec!["top.clk".into(), "top.alias".into()],
            start_tick: 0,
            end_tick: 8,
            maximum_transitions: 8,
        }
    }
    const VCD: &str = "$timescale 10 ps $end\n$scope module top $end\n\
$var wire 1 ! clk $end\n$var wire 1 ! alias $end\n$upscope $end\n\
$enddefinitions $end\n$dumpvars\nx!\n$end\n#5\n1!\n#7\n0!\n#8\nz!\n";
    #[test]
    fn strict_request_rejection() {
        let path = std::env::temp_dir().join("irrelevant.vcd");
        let mut q = request(&path, &"a".repeat(64));
        assert!(validate(&q).is_ok());
        q.maximum_transitions = 4097;
        assert!(validate(&q).is_err());
        q.maximum_transitions = 8;
        q.signal_ids.push("top.clk".into());
        assert!(validate(&q).is_err());
        q.signal_ids.pop();
        q.end_tick = 0;
        q.start_tick = 1;
        assert!(validate(&q).is_err());
    }
    #[test]
    fn display_unsafe_unicode_is_refused_and_ordinary_unicode_is_allowed() {
        let path = std::env::temp_dir().join("irrelevant.vcd");
        let mut q = request(&path, &"a".repeat(64));
        q.signal_ids = vec!["top.电源".into()];
        assert!(validate(&q).is_ok());
        for ch in [
            '\u{202e}', '\u{2066}', '\u{2028}', '\u{2029}', '\u{00ad}', '\u{061c}',
        ] {
            q.signal_ids = vec![format!("top.a{ch}b")];
            assert!(
                validate(&q).is_err(),
                "accepted display-unsafe U+{:04X}",
                ch as u32
            );
        }
    }
    #[test]
    fn actual_vcd_alias_unknowns_and_timebase() {
        let dir = std::env::temp_dir();
        let file = dir.join(format!(
            "cw-ext04-{}-{}.vcd",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        fs::write(&file, VCD).unwrap();
        let hash = hash_file(&file).unwrap();
        let mut q = request(&file, &hash);
        let result = process(q).unwrap();
        assert_eq!(result.status, "ok");
        assert_eq!(result.timebase.unwrap().unit, "PicoSeconds");
        assert_eq!(result.transitions.len(), 8);
        assert!(result.transitions.iter().any(|t| t.value == "X"));
        assert!(result.transitions.iter().any(|t| t.value == "Z"));
        q = request(&file, &hash);
        q.maximum_transitions = 7;
        assert!(process(q).is_err()); // no silently truncated transitions
        q = request(&file, &"0".repeat(64));
        assert!(process(q).is_err()); // hash pin
        fs::remove_file(file).unwrap();
    }
    #[cfg(windows)]
    #[test]
    fn pinned_windows_handle_denies_new_write_and_delete_handles() {
        use std::io::Write as _;

        let file = std::env::temp_dir().join(format!(
            "cw-ext04-share-{}-{}.vcd",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        fs::write(&file, VCD).unwrap();
        let mut pinned = open_pinned_file(&file).unwrap();
        let original_hash = hash_open_file(&mut pinned).unwrap();

        assert!(
            OpenOptions::new().write(true).open(&file).is_err(),
            "read-pinned handle must prevent a new writer"
        );
        assert!(
            fs::remove_file(&file).is_err(),
            "read-pinned handle must prevent delete/replacement"
        );
        assert_eq!(
            hash_open_file(&mut pinned).unwrap(),
            original_hash,
            "pinned bytes remain readable through the same handle"
        );

        drop(pinned);
        let mut writer = OpenOptions::new().write(true).open(&file).unwrap();
        writer.write_all(b" ").unwrap();
        drop(writer);
        fs::remove_file(file).unwrap();
    }
    #[test]
    fn truncated_invalid_file_refused_without_host_panic() {
        let file = std::env::temp_dir().join(format!("cw-ext04-bad-{}.vcd", std::process::id()));
        fs::write(&file, b"\x00garbage").unwrap();
        let hash = hash_file(&file).unwrap();
        let result = std::panic::catch_unwind(|| process(request(&file, &hash)));
        assert!(result.is_ok() && result.unwrap().is_err());
        // A plausible but unfinished VCD header must not turn into a complete waveform.
        fs::write(&file, b"$timescale 1 ns $end\n$scope module top $end\n").unwrap();
        let hash = hash_file(&file).unwrap();
        assert!(process(request(&file, &hash)).is_err());
        fs::remove_file(file).unwrap();
    }
    #[cfg(unix)]
    #[test]
    fn symbolic_file_and_ancestor_are_refused_before_parsing() {
        use std::os::unix::fs::symlink;
        let dir = std::env::temp_dir().join(format!(
            "cw-ext04-link-{}-{}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        let real_dir = dir.join("real");
        fs::create_dir_all(&real_dir).unwrap();
        let real = real_dir.join("wave.vcd");
        fs::write(&real, VCD).unwrap();
        let leaf_link = dir.join("leaf.vcd");
        symlink(&real, &leaf_link).unwrap();
        assert!(
            hash_file(&leaf_link)
                .unwrap_err()
                .contains("Reparse/symlink")
        );
        let dir_link = dir.join("dir-link");
        symlink(&real_dir, &dir_link).unwrap();
        assert!(
            hash_file(&dir_link.join("wave.vcd"))
                .unwrap_err()
                .contains("Reparse/symlink")
        );
        fs::remove_dir_all(dir).unwrap();
    }
    #[cfg(target_os = "linux")]
    #[test]
    fn sparse_one_gib_input_is_refused_before_native_parse() {
        // This is a size-gate test, NOT a >=1GiB waveform performance measurement.
        let file = std::env::temp_dir().join(format!("cw-ext04-1gib-{}.vcd", std::process::id()));
        let output = File::create(&file).unwrap();
        output.set_len(1024 * 1024 * 1024).unwrap();
        drop(output);
        assert!(hash_file(&file).unwrap_err().contains("256MiB"));
        fs::remove_file(file).unwrap();
    }
    #[test]
    fn malformed_and_oversized_frames_fail_closed() {
        let mut frame = Vec::new();
        frame.extend_from_slice(&1_u32.to_le_bytes());
        frame.push(b'{');
        let mut output = Vec::new();
        serve(frame.as_slice(), &mut output).unwrap();
        assert!(output.len() > 4);
        let mut oversized = Vec::new();
        oversized.extend_from_slice(&((MAX_REQUEST + 1) as u32).to_le_bytes());
        assert!(serve(oversized.as_slice(), Vec::new()).is_err());
    }
}
