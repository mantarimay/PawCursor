//! Decoder for PawCursor's data-only companion packs. Authentication belongs
//! to the host and precedes this ABI. No file paths, network or code execution.
use serde::Deserialize;
use std::panic::catch_unwind;

const HEADER: &[u8; 8] = b"PAWPACK1";
const MAX_JSON: usize = 16 * 1024;
const MAX_AUDIO: usize = 44 + 48_000 * 3;
const MAX_INPUT: usize = 16 + MAX_JSON + MAX_AUDIO;
const MAX_RECORD: usize = 2048;
const PIGMENTS: [&str; 9] = [
    "coat", "cream", "ink", "detail", "inner", "iris", "accent", "edge", "sole",
];

#[derive(Debug, PartialEq)]
#[repr(i32)]
enum Error {
    Envelope = 1,
    Json,
    Identity,
    Model,
    Voice,
    Size,
}
type Result<T> = std::result::Result<T, Error>;

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Names {
    zh: String,
    en: String,
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Family {
    key: String,
    zh: String,
    en: String,
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Body {
    length: f64,
    fluff: f64,
    bands: u8,
    ear: f64,
    spread: f64,
    step: f64,
    dash: f64,
    drop: f64,
    cheek: f64,
    wag: f64,
    eye: f64,
    socks: f64,
    bounce: f64,
    nose: f64,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Palette {
    coat: String,
    cream: String,
    ink: String,
    detail: String,
    inner: String,
    iris: String,
    accent: String,
    edge: String,
    sole: String,
}
type Mark = (f64, f64, f64, f64, f64, String);

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Model {
    schema: u32,
    key: String,
    revision: u32,
    template: u8,
    name: Names,
    family: Option<Family>,
    scale: f64,
    body: Body,
    palette: Palette,
    marks: Vec<Mark>,
    hat: String,
    collar: String,
    print: String,
}

fn segment(s: &str) -> bool {
    !s.is_empty()
        && s.len() <= 24
        && s.as_bytes()[0].is_ascii_lowercase()
        && !s.ends_with('-')
        && s.bytes()
            .all(|b| b.is_ascii_lowercase() || b.is_ascii_digit() || b == b'-')
}
fn key(s: &str) -> bool {
    let mut parts = s.split('.');
    let Some(first) = parts.next() else {
        return false;
    };
    let Some(second) = parts.next() else {
        return false;
    };
    segment(first)
        && segment(second)
        && parts.next().is_none()
        && !matches!(first, "base" | "builtin" | "core" | "system")
}
fn label(s: &str, n: usize) -> bool {
    !s.is_empty()
        && s.len() <= 80
        && s.chars().count() <= n
        && s.trim() == s
        && s.chars()
            .all(|c| c.is_alphanumeric() || matches!(c, ' ' | '-' | '·' | '\'' | '’'))
}
fn push_str(record: &mut Vec<u8>, s: &str) {
    debug_assert!(s.len() <= 255);
    record.push(s.len() as u8);
    record.extend_from_slice(s.as_bytes());
}
fn num(record: &mut Vec<u8>, v: f64, low: f64, high: f64) -> Result<()> {
    if !(low..=high).contains(&v) {
        return Err(Error::Model);
    }
    record.extend_from_slice(&v.to_le_bytes());
    Ok(())
}
fn color(s: &str) -> Result<u32> {
    if s.len() != 7
        || !s.starts_with('#')
        || !s.as_bytes()[1..].iter().all(|x| x.is_ascii_hexdigit())
    {
        return Err(Error::Model);
    }
    u32::from_str_radix(&s[1..], 16)
        .map(|x| x | 0xff000000)
        .map_err(|_| Error::Model)
}
fn le32(b: &[u8]) -> u32 {
    u32::from_le_bytes([b[0], b[1], b[2], b[3]])
}

fn pcm(w: &[u8]) -> bool {
    (44 + 2400..=MAX_AUDIO).contains(&w.len())
        && w.len().is_multiple_of(2)
        && &w[..4] == b"RIFF"
        && le32(&w[4..]) as usize == w.len() - 8
        && &w[8..16] == b"WAVEfmt "
        && le32(&w[16..]) == 16
        && w[20..24] == [1, 0, 1, 0]
        && le32(&w[24..]) == 24000
        && le32(&w[28..]) == 48000
        && w[32..36] == [2, 0, 16, 0]
        && &w[36..40] == b"data"
        && le32(&w[40..]) as usize == w.len() - 44
        && w[44..]
            .chunks_exact(2)
            .any(|x| i16::from_le_bytes([x[0], x[1]]).unsigned_abs() >= 64)
}

// Canonical, bounded, little-endian representation for both .NET Framework and NativeAOT.
// A pack references a stable, shipped model template, never another downloadable pack.
fn decode(bytes: &[u8]) -> Result<Vec<u8>> {
    if !(16..=MAX_INPUT).contains(&bytes.len()) || &bytes[..8] != HEADER {
        return Err(Error::Envelope);
    }
    let n = le32(&bytes[8..]) as usize;
    let a = le32(&bytes[12..]) as usize;
    if n == 0 || n > MAX_JSON || a > MAX_AUDIO || 16 + n + a != bytes.len() {
        return Err(Error::Size);
    }
    let model: Model = serde_json::from_slice(&bytes[16..16 + n]).map_err(|_| Error::Json)?;
    if model.schema != 1
        || model.revision == 0
        || model.revision > i32::MAX as u32
        || !key(&model.key)
        || !label(&model.name.zh, 10)
        || !label(&model.name.en, 17)
    {
        return Err(Error::Identity);
    }
    if !(16..=88).contains(&model.template) {
        return Err(Error::Model);
    }
    if a > 0 && !pcm(&bytes[16 + n..]) {
        return Err(Error::Voice);
    }
    let mut record = Vec::with_capacity(600);
    record.extend_from_slice(b"PCR1");
    record.extend_from_slice(&model.revision.to_le_bytes());
    record.push(model.template);
    push_str(&mut record, &model.key);
    push_str(&mut record, &model.name.zh);
    push_str(&mut record, &model.name.en);
    if let Some(f) = model.family.as_ref() {
        if !key(&f.key)
            || f.key.split('.').next() != model.key.split('.').next()
            || !label(&f.zh, 6)
            || !label(&f.en, 12)
        {
            return Err(Error::Identity);
        }
        if a == 0 {
            return Err(Error::Voice);
        }
        push_str(&mut record, &f.key);
        push_str(&mut record, &f.zh);
        push_str(&mut record, &f.en);
    } else {
        push_str(&mut record, "");
    }
    if !matches!(
        model.hat.as_str(),
        "none" | "leaf" | "beret" | "knit" | "ribbon"
    ) || !matches!(
        model.collar.as_str(),
        "none" | "scarf" | "bell" | "bow" | "bandana"
    ) || !segment(&model.print)
    {
        return Err(Error::Model);
    }
    push_str(&mut record, &model.hat);
    push_str(&mut record, &model.collar);
    push_str(&mut record, &model.print);
    num(&mut record, model.scale, 0.72, 1.15)?;
    let b = model.body;
    if b.dash < b.step {
        return Err(Error::Model);
    }
    for (v, lo, hi) in [
        (b.length, 0., 62.),
        (b.fluff, 1., 13.),
        (f64::from(b.bands), 0., 7.),
        (b.ear, 4., 34.),
        (b.spread, -0.3, 1.25),
        (b.step, 20., 53.),
        (b.dash, 42., 110.),
        (b.drop, -3., 9.),
        (b.cheek, 0., 4.5),
        (b.wag, 0., 1.3),
        (b.eye, 4., 6.7),
        (b.socks, 0., 22.),
        (b.bounce, 0., 16.),
        (b.nose, 0., 6.5),
    ] {
        num(&mut record, v, lo, hi)?;
    }
    let p = &model.palette;
    for s in [
        &p.coat, &p.cream, &p.ink, &p.detail, &p.inner, &p.iris, &p.accent, &p.edge, &p.sole,
    ] {
        record.extend_from_slice(&color(s)?.to_le_bytes());
    }
    if model.marks.len() > 12 {
        return Err(Error::Model);
    }
    record.push(model.marks.len() as u8);
    for (x, y, w, h, angle, pigment) in model.marks {
        num(&mut record, x, 0., 25.)?;
        num(&mut record, y, -18., 18.)?;
        num(&mut record, w, 0.1, 30.)?;
        num(&mut record, h, 0.1, 22.)?;
        num(&mut record, angle, -1.58, 1.58)?;
        let i = PIGMENTS
            .iter()
            .position(|s| *s == pigment)
            .ok_or(Error::Model)?;
        record.push(i as u8);
    }
    record.extend_from_slice(&(a as u32).to_le_bytes());
    if record.len() > MAX_RECORD {
        return Err(Error::Size);
    }
    Ok(record)
}

/// Decode a previously authenticated buffer. Returns the positive record size
/// or a negative status. Neither pointer is retained beyond this call.
///
/// # Safety
/// Caller pins 'len' readable input bytes and 'capacity' writable output bytes
/// in separate buffers for the duration of this synchronous call.
#[no_mangle]
pub unsafe extern "C" fn paw_decode_v1(
    input: *const u8,
    len: usize,
    output: *mut u8,
    capacity: usize,
) -> i32 {
    if input.is_null()
        || output.is_null()
        || !(16..=MAX_INPUT).contains(&len)
        || capacity < MAX_RECORD
    {
        return -6;
    }
    match catch_unwind(|| decode(std::slice::from_raw_parts(input, len))) {
        Ok(Ok(v)) => {
            std::ptr::copy_nonoverlapping(v.as_ptr(), output, v.len());
            v.len() as i32
        }
        Ok(Err(e)) => -(e as i32),
        Err(_) => -7,
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    fn packet(json: &[u8], audio: &[u8]) -> Vec<u8> {
        let mut b = HEADER.to_vec();
        b.extend_from_slice(&(json.len() as u32).to_le_bytes());
        b.extend_from_slice(&(audio.len() as u32).to_le_bytes());
        b.extend(json);
        b.extend(audio);
        b
    }
    fn sample() -> String {
        include_str!("../../../tools/runtime/examples/fox.json").into()
    }
    #[test]
    fn decode_good() {
        let b = packet(sample().as_bytes(), &[]);
        let v = decode(&b).unwrap();
        assert_eq!(&v[..4], b"PCR1");
        let mut dst = [0u8; MAX_RECORD];
        assert_eq!(
            unsafe { paw_decode_v1(b.as_ptr(), b.len(), dst.as_mut_ptr(), dst.len()) },
            v.len() as i32
        );
        assert_eq!(&dst[..v.len()], v.as_slice());
    }
    #[test]
    fn invalid_bytes() {
        let mut b = packet(sample().as_bytes(), &[]);
        for k in 0..b.len() {
            assert!(decode(&b[..k]).is_err());
        }
        b.push(0);
        assert!(decode(&b).is_err());
        b[8..12].fill(0xff);
        assert!(decode(&b).is_err());
        assert!(!pcm(&[0; 3000]));
        assert_eq!(
            unsafe { paw_decode_v1(std::ptr::null(), 0, std::ptr::null_mut(), 0) },
            -6
        );
    }
    #[test]
    fn invalid_inputs() {
        let json = sample();
        for (key, bad) in [
            ("schema", "2"),
            ("key", r#""x/../../bad""#),
            ("revision", "0"),
            ("template", "89"),
            ("code", r#""script""#),
            ("palette", "null"),
            ("scale", "1.6"),
            ("marks", "[[1,2,0,1,2,\"ink\"]]"),
            ("family", r#"{"key":"paw.other","zh":"新","en":"Another"}"#),
        ] {
            let mut v: serde_json::Value = serde_json::from_str(&json).unwrap();
            v[key] = serde_json::from_str(bad).unwrap();
            assert!(
                decode(&packet(v.to_string().as_bytes(), &[])).is_err(),
                "{}",
                key
            );
        }
        let duplicate = json.replacen('{', "{\"schema\":1,", 1);
        assert_eq!(decode(&packet(duplicate.as_bytes(), &[])), Err(Error::Json));
        assert!(color("#0000g0").is_err() && color("＃aabbcc").is_err());
        assert!(decode(&packet(json.as_bytes(), &[1; 4000])).is_err());
    }
}
