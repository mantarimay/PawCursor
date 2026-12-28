use std::slice;

// The caller computes the subpixel footprint once per column and row. Each
// channel uses a 16-bit lane; the weights sum to 256, so carries never spill.
#[repr(C)]
#[derive(Clone, Copy)]
pub struct Footprint {
    first: i32,
    a: u32,
    b: u32,
    c: u32,
    d: u32,
}
const MASK: u64 = 0x00ff00ff00ff00ff;
const HALF: u64 = 0x0080008000800080;
#[inline(always)]
fn channels(c: u32) -> u64 {
    (c as u64 | ((c as u64) << 24)) & MASK
}
#[inline(always)]
fn round(sum: u64) -> u64 {
    ((sum + HALF) >> 8) & MASK
}

impl Footprint {
    #[inline(always)]
    unsafe fn row(self, src: *const u32) -> u64 {
        let mut sum = channels(*src.add(1)) * self.b as u64 + channels(*src.add(2)) * self.c as u64;
        if self.a != 0 {
            sum += channels(*src) * self.a as u64;
        }
        if self.d != 0 {
            sum += channels(*src.add(3)) * self.d as u64;
        }
        round(sum)
    }
    #[inline(always)]
    unsafe fn sample(self, src: *const u32, w: usize, col: Footprint) -> u32 {
        let mut sum = col.row(src.add(w)) * self.b as u64 + col.row(src.add(2 * w)) * self.c as u64;
        if self.a != 0 {
            sum += col.row(src) * self.a as u64;
        }
        if self.d != 0 {
            sum += col.row(src.add(3 * w)) * self.d as u64;
        }
        let color = round(sum);
        (color | (color >> 24)) as u32
    }
}

#[inline]
fn over(fg: u32, bg: u32) -> u32 {
    let alpha = fg >> 24;
    if alpha == 0 {
        return bg;
    }
    if alpha == 255 || bg == 0 {
        return fg;
    }
    let inv = 255 - alpha;
    let c = |shift: u32| {
        let s = (fg >> shift) & 255;
        let d = (bg >> shift) & 255;
        (s + (d * inv + 127) / 255).min(255) << shift
    };
    c(0) | c(8) | c(16) | c(24)
}

/// # Safety
/// src holds width*height premultiplied pixels. dst already points to the
/// top left of a writable nx-by-ny crop at the supplied stride. The two
/// arrays contain nx and ny footprints respectively. Buffers must not alias.
#[no_mangle]
pub unsafe extern "C" fn paw_resolve_v1(
    src: *const u32,
    width: i32,
    height: i32,
    dst: *mut u32,
    stride: i32,
    cols: *const Footprint,
    nx: i32,
    rows: *const Footprint,
    ny: i32,
) {
    let cols = slice::from_raw_parts(cols, nx as usize);
    let rows = slice::from_raw_parts(rows, ny as usize);
    // Footprints are sorted left to right. Clamp once, then skip transparent
    // groups on each scanline before doing the more expensive weighted taps.
    let lo = cols.partition_point(|col| col.first < 0);
    let hi = cols.partition_point(|col| col.first <= width - 4);
    if lo >= hi {
        return;
    }
    let cols = &cols[lo..hi];
    let w = width as usize;
    for (y, &row) in rows.iter().enumerate() {
        if row.first < 0 || row.first > height - 4 {
            continue;
        }
        let line = src.add((row.first * width) as usize);
        let mut left = cols[0].first as usize;
        let mut right = cols[cols.len() - 1].first as usize + 4;
        while left + 8 <= right && transparent(line.add(left), w) {
            left += 8;
        }
        if left == right {
            continue;
        }
        while left + 8 <= right && transparent(line.add(right - 8), w) {
            right -= 8;
        }
        let begin = cols.partition_point(|col| col.first as usize + 4 <= left);
        let end = cols.partition_point(|col| (col.first as usize) < right);
        if begin >= end {
            continue;
        }
        let dest =
            slice::from_raw_parts_mut(dst.add(y * stride as usize + lo + begin), end - begin);
        for (&col, out) in cols[begin..end].iter().zip(dest) {
            let color = row.sample(line.add(col.first as usize), w, col);
            if color >> 24 != 0 {
                *out = over(color, *out);
            }
        }
    }
}

#[inline(always)]
unsafe fn transparent(line: *const u32, w: usize) -> bool {
    let mut any = 0u64;
    for j in 0..4 {
        let row = line.add(j * w).cast::<u64>();
        any |= row.read_unaligned()
            | row.add(1).read_unaligned()
            | row.add(2).read_unaligned()
            | row.add(3).read_unaligned();
    }
    any == 0
}

const fn make_ink() -> [u32; 256] {
    let mut colors = [0; 256];
    let mut i = 0;
    while i < 256 {
        let a = i as u32;
        let r = (45 * a + 127) / 255;
        let g = (32 * a + 127) / 255;
        let b = (31 * a + 127) / 255;
        colors[i] = (a << 24) | (r << 16) | (g << 8) | b;
        i += 1;
    }
    colors
}
static SHADOW: [u32; 256] = make_ink();

/// # Safety
/// dst must hold a writable side-by-side square of premultiplied pixels.
#[no_mangle]
pub unsafe extern "C" fn paw_shadow_v1(
    dst: *mut u32,
    side: i32,
    cx: f32,
    cy: f32,
    rx: f32,
    ry: f32,
    alpha: i32,
) {
    if rx < 1.0 || ry < 1.0 || alpha <= 0 || alpha > 255 || side <= 0 {
        return;
    }
    let x0 = ((cx - rx).floor() as i32).max(0);
    let x1 = ((cx + rx).ceil() as i32).min(side - 1);
    let y0 = ((cy - ry).floor() as i32).max(0);
    let y1 = ((cy + ry).ceil() as i32).min(side - 1);
    let inv_x = 1.0 / (rx * rx);
    let inv_y = 1.0 / (ry * ry);
    for y in y0..=y1 {
        let dy = (y as f32 + 0.5) - cy;
        let dy2 = dy * dy * inv_y;
        if dy2 >= 1.0 {
            continue;
        }
        let reach = rx * (1.0 - dy2).sqrt();
        let l = ((cx - reach).floor() as i32).max(x0);
        let r = ((cx + reach).ceil() as i32).min(x1);
        for x in l..=r {
            let dx = (x as f32 + 0.5) - cx;
            let r2 = dx * dx * inv_x + dy2;
            if r2 >= 1.0 {
                continue;
            }
            let fall = 1.0 - r2;
            let a = (alpha as f32 * fall * fall + 0.5) as usize;
            if a != 0 {
                let out = dst.add((y * side + x) as usize);
                *out = over(SHADOW[a], *out);
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn cropped_resolve_matches_independent_channel_math_over_a_background() {
        assert_eq!(std::mem::size_of::<Footprint>(), 20);
        let (w, h) = (61usize, 8usize);
        let mut src = vec![0u32; w * h];
        for y in 2..=5 {
            for x in 21..=35 {
                let shade = ((x * 17 + y * 9) % 191) as u32;
                src[y * w + x] = 0xc0000000 | shade | (shade / 2) << 8 | (shade / 3) << 16;
            }
        }
        let cols: Vec<_> = (-1..w as i32)
            .map(|first| Footprint {
                first,
                a: 21,
                b: 110,
                c: 111,
                d: 14,
            })
            .collect();
        let row = Footprint {
            first: 1,
            a: 50,
            b: 103,
            c: 100,
            d: 3,
        };
        let bg = 0x40251612;
        let mut dst = vec![bg; cols.len()];
        unsafe {
            paw_resolve_v1(
                src.as_ptr(),
                w as i32,
                h as i32,
                dst.as_mut_ptr(),
                dst.len() as i32,
                cols.as_ptr(),
                cols.len() as i32,
                &row,
                1,
            );
        }
        for (i, col) in cols.iter().enumerate() {
            let mut fg = 0;
            if (0..=w as i32 - 4).contains(&col.first) {
                for shift in [0, 8, 16, 24] {
                    let mut vertical = 0;
                    for (j, wy) in [50, 103, 100, 3].into_iter().enumerate() {
                        let mut horizontal = 0;
                        for (k, wx) in [21, 110, 111, 14].into_iter().enumerate() {
                            horizontal +=
                                ((src[(1 + j) * w + col.first as usize + k] >> shift) & 255) * wx;
                        }
                        vertical += ((horizontal + 128) >> 8) * wy;
                    }
                    fg |= ((vertical + 128) >> 8) << shift;
                }
            }
            assert_eq!(dst[i], over(fg, bg), "column {i}");
        }
    }

    #[test]
    fn clipped_shadow_uses_premultiplied_channels() {
        let mut dst = [0u32; 16];
        unsafe {
            paw_shadow_v1(dst.as_mut_ptr(), 4, 0.5, 0.5, 2.0, 2.0, 46);
        }
        assert_eq!(dst[0], 0x2e080606);
        assert_eq!(dst[1], dst[4]);
        assert_eq!(dst[2], 0);
        assert_eq!(dst[15], 0);
    }
}
