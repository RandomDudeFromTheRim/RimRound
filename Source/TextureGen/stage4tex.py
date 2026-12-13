"""
Vanilla-faithful RimWorld sprites for RimRound Stage 4 buildings and items.

Art style rules (matching official RimWorld Core / Biotech / Anomaly / VNPE / Rimatomics):
  - Outer-ONLY crisp uniform black silhouette outline (zero comic-book interior black ink).
  - Smooth flat-to-cylindrical shading lit from top-left with subtle matte/metal micro-grain.
  - Muted, grounded, low-saturation RimWorld colony palette.
  - Strict top-down / gently foreshortened orthographic perspective aligned to cell footprints.
  - Rendered at 4x supersampling and downsampled with LANCZOS for razor-clean edges.

Run:
    python stage4tex.py
"""
import math
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))


# ---------------------------------------------------------------------------
# Core 2D Vector / Shading Compositing Helpers (float32 RGBA canvas [0..1])
# ---------------------------------------------------------------------------

def make_canvas(w, h):
    return np.zeros((h, w, 4), dtype=np.float32)


def coords(w, h):
    """Normalized coordinates: x in [-1, 1] (scaled by aspect w/h if non-square? No, per-axis [-1, 1])."""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    x = (xx + 0.5) / w * 2.0 - 1.0
    y = (yy + 0.5) / h * 2.0 - 1.0  # +y is DOWN (screen/image coordinates)
    return x, y


def smoothstep(edge0, edge1, x):
    t = np.clip((x - edge0) / (edge1 - edge0 + 1e-8), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def sdf_to_alpha(d, aa=0.004):
    """Negative inside, positive outside -> antialiased alpha in [0, 1]."""
    return 1.0 - smoothstep(-aa, aa, d)


def sdf_rrect(x, y, cx, cy, hw, hh, r):
    dx = np.abs(x - cx) - (hw - r)
    dy = np.abs(y - cy) - (hh - r)
    outside = np.hypot(np.maximum(dx, 0.0), np.maximum(dy, 0.0))
    inside = np.minimum(np.maximum(dx, dy), 0.0)
    return outside + inside - r


def sdf_oct(x, y, cx, cy, hw, hh, cut):
    """Chamfered rectangle (octagon-like industrial plate)."""
    ax = np.abs(x - cx)
    ay = np.abs(y - cy)
    d_box = np.maximum(ax - hw, ay - hh)
    d_diag = ((ax - (hw - cut)) + (ay - (hh - cut))) * 0.70710678 - cut * 0.70710678
    return np.maximum(d_box, d_diag)


def sdf_circle(x, y, cx, cy, r):
    return np.hypot(x - cx, y - cy) - r


def sdf_ellipse(x, y, cx, cy, rx, ry):
    """Approximate Euclidean SDF for ellipse."""
    px = (x - cx) / rx
    py = (y - cy) / ry
    k0 = np.hypot(px, py)
    k1 = np.hypot(px / rx, py / ry) + 1e-8
    return k0 * (k0 - 1.0) / k1


def sdf_segment(x, y, x0, y0, x1, y1, r):
    vx, vy = x1 - x0, y1 - y0
    wx, wy = x - x0, y - y0
    denom = vx * vx + vy * vy + 1e-8
    t = np.clip((wx * vx + wy * vy) / denom, 0.0, 1.0)
    px, py = x0 + t * vx, y0 + t * vy
    return np.hypot(x - px, y - py) - r


def composite(canvas, rgb, alpha):
    """Porter-Duff source-over compositing onto float32 RGBA canvas."""
    a = np.clip(alpha, 0.0, 1.0).astype(np.float32)
    if np.ndim(rgb) == 1:
        rgb_arr = np.broadcast_to(np.asarray(rgb, dtype=np.float32)[None, None, :], canvas[..., :3].shape)
    else:
        rgb_arr = rgb.astype(np.float32)
    src_a = a[..., None]
    dst_a = canvas[..., 3:4]
    out_a = src_a + dst_a * (1.0 - src_a)
    safe_a = np.maximum(out_a, 1e-6)
    canvas[..., :3] = (rgb_arr * src_a + canvas[..., :3] * dst_a * (1.0 - src_a)) / safe_a
    canvas[..., 3:4] = out_a


def rgb_hex(h):
    h = h.lstrip("#")
    return np.array([int(h[0:2], 16) / 255.0, int(h[2:4], 16) / 255.0, int(h[4:6], 16) / 255.0], dtype=np.float32)


def grain_field(h, w, seed, strength=0.025):
    """Subtle vanilla RimWorld matte metal noise."""
    rng = np.random.default_rng(seed)
    small = rng.normal(0.0, 1.0, (max(8, h // 8), max(8, w // 8))).astype(np.float32)
    img = Image.fromarray(np.clip((small * 0.25 + 0.5) * 255, 0, 255).astype(np.uint8))
    up = np.asarray(img.resize((w, h), Image.BILINEAR), dtype=np.float32) / 255.0 - 0.5
    return 1.0 + up * (strength * 4.0)


def lit_metal(x, y, base_hex, dark_hex=None, hi_hex=None, cx=0.0, cy=0.0,
              dir_x=-0.55, dir_y=-0.65, grain=None):
    """Smooth top-left directional metallic fill (no harsh specular cartoon bands)."""
    base = rgb_hex(base_hex)
    dark = rgb_hex(dark_hex) if dark_hex else base * 0.68
    hi = rgb_hex(hi_hex) if hi_hex else np.minimum(base * 1.22 + 0.04, 1.0)
    t = np.clip(0.5 + (x - cx) * dir_x * 0.45 + (y - cy) * dir_y * 0.45, 0.0, 1.0)
    col = dark[None, None, :] * (1.0 - t[..., None]) + hi[None, None, :] * t[..., None]
    # Blend toward base in midtones
    col = col * 0.72 + base[None, None, :] * 0.28
    if grain is not None:
        col = np.clip(col * grain[..., None], 0.0, 1.0)
    return col


def cyl_shade(x, cx, radius, base_hex, dark_hex=None, hi_hex=None, grain=None):
    """Smooth horizontal cylinder shading (top-left lit, RimWorld GrowthVat/Hemopump style)."""
    base = rgb_hex(base_hex)
    dark = rgb_hex(dark_hex) if dark_hex else base * 0.58
    hi = rgb_hex(hi_hex) if hi_hex else np.minimum(base * 1.24 + 0.04, 1.0)
    u = np.clip((x - cx) / (radius + 1e-6), -1.0, 1.0)
    # Cosine lighting shifted left (-0.32)
    light = np.clip(np.cos((u + 0.30) * 1.35), 0.0, 1.0)
    col = dark[None, None, :] * (1.0 - light[..., None]) + hi[None, None, :] * light[..., None]
    col = col * 0.80 + base[None, None, :] * 0.20
    if grain is not None:
        col = np.clip(col * grain[..., None], 0.0, 1.0)
    return col


def add_rim_shadow(canvas, d, width=0.025, strength=0.32):
    """Soft inner occlusion shadow along shape border (replaces comic black interior lines!)."""
    edge = smoothstep(-width, 0.0, d) * (1.0 - smoothstep(0.0, 0.004, d))
    composite(canvas, np.array([0.08, 0.08, 0.09]), edge * strength)


def add_bevel_highlight(canvas, x, y, d, width=0.02, strength=0.22):
    """Subtle top-left rim highlight inside a shape."""
    edge = smoothstep(-width, -0.002, d) * (1.0 - smoothstep(-0.002, 0.003, d))
    # Only where gradient points top-left
    gy, gx = np.gradient(d)
    tl = np.clip((-gx - gy) / (np.hypot(gx, gy) + 1e-6), 0.0, 1.0)
    composite(canvas, np.array([0.92, 0.94, 0.96]), edge * tl * strength)


def draw_rivets(canvas, x, y, points, r=0.016, color="#4A4C4F"):
    col = rgb_hex(color)
    hi = np.minimum(col * 1.35 + 0.05, 1.0)
    for px, py in points:
        d = sdf_circle(x, y, px, py, r)
        a = sdf_to_alpha(d, 0.003)
        composite(canvas, col, a)
        dh = sdf_circle(x, y, px - r * 0.28, py - r * 0.28, r * 0.45)
        composite(canvas, hi, sdf_to_alpha(dh, 0.003) * 0.6)


def draw_hazard_bar(canvas, x, y, d_mask, stripe_w=0.08, ochre="#A58F3E", dark="#2D2F31"):
    """Muted RimWorld industrial hazard stripe bar inside d_mask < 0."""
    m = sdf_to_alpha(d_mask, 0.003)
    phase = np.sin(((x + y) / stripe_w) * math.pi)
    is_ochre = smoothstep(-0.08, 0.08, phase)
    c_o = rgb_hex(ochre)
    c_d = rgb_hex(dark)
    col = c_d[None, None, :] * (1.0 - is_ochre[..., None]) + c_o[None, None, :] * is_ochre[..., None]
    composite(canvas, col, m)
    add_rim_shadow(canvas, d_mask, 0.022, 0.35)


def finalize_rimworld_sprite(canvas_hi, out_w, out_h, outline_px_final=4.5, outline_rgb=(12, 12, 13)):
    """
    Apply RimWorld's signature crisp OUTER-ONLY black silhouette outline at high res,
    then downsample cleanly with LANCZOS to final resolution.
    """
    hi_h, hi_w = canvas_hi.shape[:2]
    scale = hi_w / float(out_w)
    r_px = max(1, int(round(outline_px_final * scale)))

    # Binary/soft silhouette alpha
    alpha_u8 = np.clip(canvas_hi[..., 3] * 255.0, 0, 255).astype(np.uint8)
    alpha_img = Image.fromarray(alpha_u8, mode="L")

    # Circular morphological dilation via distance transform approximation (MaxFilter + smooth blur)
    # Using exact Euclidean dilation via numpy FFT/sliding or iterative disk kernel
    # Fast exact circular dilation on binary mask:
    mask = canvas_hi[..., 3] > 0.35
    # Distance-based dilation with separable-ish multi-pass or scipy-free exact disk check
    dilated = dilate_disk(mask, r_px)
    # Smooth 1.5px antialiasing on the outer outline edge
    dil_img = Image.fromarray((dilated.astype(np.uint8) * 255), mode="L").filter(ImageFilter.GaussianBlur(scale * 0.45))
    out_alpha = np.asarray(dil_img, dtype=np.float32) / 255.0
    out_alpha = np.clip((out_alpha - 0.25) / 0.5, 0.0, 1.0)

    # Start with outer silhouette outline color, then composite sprite cleanly on top
    res = make_canvas(hi_w, hi_h)
    ocol = np.array([outline_rgb[0] / 255.0, outline_rgb[1] / 255.0, outline_rgb[2] / 255.0], dtype=np.float32)
    composite(res, ocol, out_alpha)
    # Composite the inner artwork over the outline
    src_a = canvas_hi[..., 3]
    composite(res, canvas_hi[..., :3], src_a)

    # Convert to RGBA uint8 and downsample cleanly
    out_u8 = np.clip(res * 255.0, 0, 255).astype(np.uint8)
    img = Image.fromarray(out_u8, mode="RGBA")
    img = img.resize((out_w, out_h), Image.LANCZOS)
    return img


def dilate_disk(mask, radius):
    """Fast exact circular morphological dilation using Pillow / numpy offsets."""
    if radius <= 0:
        return mask
    h, w = mask.shape
    # Build disk by shifting mask over perimeter/interior? Even faster:
    # Pillow MaxFilter is square; combine two rotated/stepped passes or exact FFT/EDT!
    # At 1024x1024 and r=16, 2D separable box approx isn't circular, so let's compute exact EDT
    # using a super fast 2-pass Felzenszwalb-Huttenlocher 1D squared distance transform in numpy!
    inf = np.float32(1e9)
    f = np.where(mask, np.float32(0.0), inf)

    # Pass 1: along rows (x) - vectorized exact 1D EDT via shifted min for r <= 32
    # Since we only care about distance <= radius, we only need offsets in [-radius, radius]!
    # That's O(2*radius) numpy ops per axis = blazing fast (~15ms at 1024x1024)!
    d1 = np.full_like(f, inf)
    for dx in range(-radius, radius + 1):
        sq = np.float32(dx * dx)
        if dx == 0:
            d1 = np.minimum(d1, f)
        elif dx > 0:
            d1[:, dx:] = np.minimum(d1[:, dx:], f[:, :-dx] + sq)
        else:
            d1[:, :dx] = np.minimum(d1[:, :dx], f[:, -dx:] + sq)

    d2 = np.full_like(f, inf)
    for dy in range(-radius, radius + 1):
        sq = np.float32(dy * dy)
        if dy == 0:
            d2 = np.minimum(d2, d1)
        elif dy > 0:
            d2[dy:, :] = np.minimum(d2[dy:, :], d1[:-dy, :] + sq)
        else:
            d2[:dy, :] = np.minimum(d2[:dy, :], d1[-dy:, :] + sq)

    return d2 <= float(radius * radius)


def save_sprite(img, rel_path):
    full = os.path.join(ROOT, rel_path)
    os.makedirs(os.path.dirname(full), exist_ok=True)
    img.save(full, "PNG")
    print(f"Saved {rel_path} ({img.size[0]}x{img.size[1]})")


# ---------------------------------------------------------------------------
# 1. RR_VNPEPasteInlet (1x1 -> 256x256)
# Directly styled after Vanilla Nutrient Paste Expanded's NutrientPasteVat.png
# ---------------------------------------------------------------------------
def gen_vnpe_paste_inlet():
    S = 1024
    c = make_canvas(S, S)
    x, y = coords(S, S)
    g = grain_field(S, S, 101, 0.022)

    # Rounded square riveted steel baseplate (exact NutrientPasteVat.png style)
    d_base = sdf_rrect(x, y, 0.0, 0.0, 0.78, 0.78, 0.14)
    composite(c, lit_metal(x, y, "#808488", "#5A5E62", "#9A9EA2", grain=g), sdf_to_alpha(d_base))
    add_rim_shadow(c, d_base, 0.06, 0.30)
    add_bevel_highlight(c, x, y, d_base, 0.03, 0.18)

    # Subtle steel panel cross-seams on baseplate
    seam_v = sdf_rrect(x, y, 0.0, 0.0, 0.010, 0.75, 0.002)
    seam_h = sdf_rrect(x, y, 0.0, 0.0, 0.75, 0.010, 0.002)
    composite(c, rgb_hex("#53575B"), np.maximum(sdf_to_alpha(seam_v), sdf_to_alpha(seam_h)) * 0.65 * sdf_to_alpha(d_base))
    draw_rivets(c, x, y, [
        (-0.64, -0.64), (0.64, -0.64), (-0.64, 0.64), (0.64, 0.64),
        (-0.08, -0.64), (0.08, -0.64), (-0.08, 0.64), (0.08, 0.64),
    ], r=0.022, color="#4E5155")

    # Soft cast ambient occlusion under machine onto baseplate
    d_ao = sdf_rrect(x, y, 0.02, 0.07, 0.68, 0.30, 0.12)
    composite(c, np.array([0.12, 0.13, 0.14]), smoothstep(0.08, -0.04, d_ao) * 0.32 * sdf_to_alpha(d_base))

    # Left: Muted VNPE olive-green vertical paste intake drum (matches NutrientPasteVat)
    d_drum_body = sdf_rrect(x, y, -0.44, 0.04, 0.22, 0.28, 0.16)
    d_drum_top = sdf_ellipse(x, y, -0.44, -0.14, 0.22, 0.14)
    # Connect pipe stub into center pump
    d_stub_l = sdf_rrect(x, y, -0.22, 0.02, 0.12, 0.13, 0.02)
    composite(c, cyl_shade(y, 0.02, 0.14, "#58664B", "#3E4835", "#718262", g), sdf_to_alpha(d_stub_l))
    add_rim_shadow(c, d_stub_l, 0.025, 0.32)

    composite(c, cyl_shade(x, -0.44, 0.23, "#5F6E52", "#434E39", "#778967", g), sdf_to_alpha(d_drum_body))
    add_rim_shadow(c, d_drum_body, 0.03, 0.35)
    # Top cap rim + recessed dark-grey lid (exact VNPE vat look)
    composite(c, lit_metal(x, y, "#687859", "#4B5740", "#829471", -0.44, -0.14, grain=g), sdf_to_alpha(d_drum_top))
    d_drum_inner = sdf_ellipse(x, y, -0.44, -0.14, 0.16, 0.095)
    composite(c, lit_metal(x, y, "#5B6850", "#3D4636", "#748466", -0.44, -0.14, grain=g), sdf_to_alpha(d_drum_inner))
    add_rim_shadow(c, d_drum_inner, 0.02, 0.38)

    # Right: Flanged brass-and-steel RimRound feeding-tube outlet coupler
    d_pipe_r = sdf_rrect(x, y, 0.44, 0.02, 0.18, 0.11, 0.02)
    composite(c, cyl_shade(y, 0.02, 0.12, "#9E8956", "#6D5D37", "#BEA870", g), sdf_to_alpha(d_pipe_r))
    add_rim_shadow(c, d_pipe_r, 0.02, 0.30)
    # Coupler flange rings
    d_flange1 = sdf_rrect(x, y, 0.56, 0.02, 0.045, 0.20, 0.015)
    composite(c, cyl_shade(y, 0.02, 0.21, "#A8935E", "#6F5F3A", "#C7B278", g), sdf_to_alpha(d_flange1))
    add_rim_shadow(c, d_flange1, 0.015, 0.30)
    d_flange2 = sdf_rrect(x, y, 0.63, 0.02, 0.038, 0.21, 0.012)
    composite(c, cyl_shade(y, 0.02, 0.22, "#878B8E", "#55585B", "#A7ABAE", g), sdf_to_alpha(d_flange2))
    add_rim_shadow(c, d_flange2, 0.015, 0.32)

    # Center: Brushed steel transfer pump block
    d_pump = sdf_oct(x, y, 0.07, 0.02, 0.28, 0.27, 0.05)
    composite(c, lit_metal(x, y, "#92969A", "#63676B", "#B3B7BB", 0.07, 0.02, grain=g), sdf_to_alpha(d_pump))
    add_rim_shadow(c, d_pump, 0.035, 0.35)
    add_bevel_highlight(c, x, y, d_pump, 0.02, 0.22)
    # Center band seam on pump housing
    d_pband = sdf_rrect(x, y, 0.10, 0.02, 0.012, 0.26, 0.002)
    composite(c, rgb_hex("#565A5E"), sdf_to_alpha(d_pband) * 0.75 * sdf_to_alpha(d_pump))

    # Circular paste sight-glass on left half of pump
    d_bezel = sdf_circle(x, y, -0.05, -0.04, 0.115)
    composite(c, lit_metal(x, y, "#5B5F63", "#3B3E41", "#797E82", -0.05, -0.04), sdf_to_alpha(d_bezel))
    d_glass = sdf_circle(x, y, -0.05, -0.04, 0.085)
    composite(c, lit_metal(x, y, "#877D4E", "#605836", "#A49964", -0.05, -0.04), sdf_to_alpha(d_glass))
    add_rim_shadow(c, d_glass, 0.025, 0.42)
    # Subtle glass reflection dot (soft, not cartoon!)
    d_spec = sdf_ellipse(x, y, -0.08, -0.07, 0.032, 0.018)
    composite(c, np.array([0.92, 0.94, 0.88]), sdf_to_alpha(d_spec, 0.008) * 0.38)

    # Muted red industrial valve wheel on right half of pump
    vx, vy = 0.21, -0.04
    d_vring = np.abs(sdf_circle(x, y, vx, vy, 0.082)) - 0.018
    d_vsp1 = sdf_segment(x, y, vx - 0.075, vy, vx + 0.075, vy, 0.012)
    d_vsp2 = sdf_segment(x, y, vx, vy - 0.075, vx, vy + 0.075, 0.012)
    d_valve = np.minimum(d_vring, np.minimum(d_vsp1, d_vsp2))
    composite(c, lit_metal(x, y, "#92423D", "#632B28", "#B25852", vx, vy), sdf_to_alpha(d_valve))
    d_vhub = sdf_circle(x, y, vx, vy, 0.028)
    composite(c, lit_metal(x, y, "#A69054", "#6D5E34", "#C4AE6E", vx, vy), sdf_to_alpha(d_vhub))

    img = finalize_rimworld_sprite(c, 256, 256, outline_px_final=4.2)
    save_sprite(img, "Textures/Things/Building/Production/RR_VNPEPasteInlet.png")


# ---------------------------------------------------------------------------
# 2. RR_GluttoniumFuelRod (1x1 item -> 256x256)
# Directly styled after Rimatomics fuelRod.png + RimWorld Uranium/Component icons
# ---------------------------------------------------------------------------
def gen_gluttonium_fuel_rod():
    S = 1024
    c = make_canvas(S, S)
    x, y = coords(S, S)
    g = grain_field(S, S, 202, 0.025)

    # Rotate coordinate frame by -42 degrees so the fuel rod assembly sits diagonally like Rimatomics fuelRod.png
    ang = math.radians(42.0)
    ca, sa = math.cos(ang), math.sin(ang)
    rx = x * ca - y * sa
    ry = x * sa + y * ca

    # 3 parallel cylindrical fuel cladding tubes with glowing cyan-emerald gluttonium core windows
    rod_len = 0.72
    rod_r = 0.095
    offsets = [-0.185, 0.0, 0.185]

    # Backing dark core shadow plate between rods so silhouette is solid & readable at 32px
    d_back = sdf_rrect(rx, ry, 0.0, 0.0, rod_len - 0.04, 0.25, 0.04)
    composite(c, rgb_hex("#2B3033"), sdf_to_alpha(d_back))

    for oy in offsets:
        d_rod = sdf_rrect(rx, ry, 0.0, oy, rod_len, rod_r, 0.045)
        col = cyl_shade(ry, oy, rod_r, "#8D9396", "#585D60", "#B4BABC", g)
        composite(c, col, sdf_to_alpha(d_rod))
        add_rim_shadow(c, d_rod, 0.018, 0.35)

        # Dark metallic end-caps on each rod
        for ex in (-rod_len + 0.065, rod_len - 0.065):
            d_cap = sdf_rrect(rx, ry, ex, oy, 0.075, rod_r * 0.96, 0.03)
            composite(c, cyl_shade(ry, oy, rod_r, "#4E5357", "#313538", "#6B7176", g), sdf_to_alpha(d_cap))

        # 3 recessed glowing Cherenkov cyan-emerald gluttonium pellet slots per rod
        for sx in (-0.42, 0.0, 0.42):
            d_slot_bg = sdf_rrect(rx, ry, sx, oy, 0.135, 0.046, 0.022)
            composite(c, rgb_hex("#263A38"), sdf_to_alpha(d_slot_bg))
            d_slot = sdf_rrect(rx, ry, sx, oy, 0.122, 0.035, 0.016)
            # Soft radial luminosity across the pellet
            glow_t = np.clip(1.0 - np.hypot((rx - sx) / 0.13, (ry - oy) / 0.045) * 0.65, 0.0, 1.0)
            c_lo = rgb_hex("#3BA696")
            c_hi = rgb_hex("#9EFCEB")
            gcol = c_lo[None, None, :] * (1.0 - glow_t[..., None]) + c_hi[None, None, :] * glow_t[..., None]
            composite(c, gcol, sdf_to_alpha(d_slot))

    # Two heavy dark-gunmetal spacer clamp collars holding the 3-rod bundle together (matches fuelRod.png!)
    for cx in (-0.23, 0.23):
        d_cl = sdf_rrect(rx, ry, cx, 0.0, 0.068, 0.31, 0.026)
        composite(c, cyl_shade(ry, 0.0, 0.32, "#5D6266", "#393D40", "#7C8287", g), sdf_to_alpha(d_cl))
        add_rim_shadow(c, d_cl, 0.018, 0.36)
        add_bevel_highlight(c, rx, ry, d_cl, 0.015, 0.20)

    # Outer square end-collar brackets (echoing Rimatomics fuelRod.png square caps)
    for cx in (-0.62, 0.62):
        d_ec = sdf_rrect(rx, ry, cx, 0.0, 0.055, 0.30, 0.025)
        composite(c, cyl_shade(ry, 0.0, 0.31, "#6C7175", "#43474A", "#8B9196", g), sdf_to_alpha(d_ec))
        add_rim_shadow(c, d_ec, 0.016, 0.35)

    img = finalize_rimworld_sprite(c, 256, 256, outline_px_final=4.5)
    save_sprite(img, "Textures/Things/Item/Resource/RR_GluttoniumFuelRod.png")


# ---------------------------------------------------------------------------
# 3. RR_GluttoniumFluxReactor (3x3 -> 512x512)
# Directly styled after Rimatomics CoreA.png + vanilla RimWorld industrial reactors
# ---------------------------------------------------------------------------
def gen_gluttonium_flux_reactor():
    S = 1536
    c = make_canvas(S, S)
    x, y = coords(S, S)
    g = grain_field(S, S, 303, 0.022)

    # Chamfered square heavy armored 3x3 baseplate
    d_base = sdf_oct(x, y, 0.0, 0.0, 0.86, 0.86, 0.16)
    composite(c, lit_metal(x, y, "#4B4F54", "#33363A", "#63686E", grain=g), sdf_to_alpha(d_base))
    add_rim_shadow(c, d_base, 0.05, 0.38)
    add_bevel_highlight(c, x, y, d_base, 0.025, 0.20)

    # Inner recessed reactor deck plate
    d_deck = sdf_oct(x, y, 0.0, 0.0, 0.76, 0.76, 0.12)
    composite(c, lit_metal(x, y, "#3E4246", "#2B2E31", "#51565B", grain=g), sdf_to_alpha(d_deck))
    add_rim_shadow(c, d_deck, 0.04, 0.40)

    # Panel seams & corner bolts
    for sv in (sdf_rrect(x, y, 0.0, 0.0, 0.007, 0.74, 0.002), sdf_rrect(x, y, 0.0, 0.0, 0.74, 0.007, 0.002)):
        composite(c, rgb_hex("#27292C"), sdf_to_alpha(sv) * 0.7 * sdf_to_alpha(d_deck))

    # Top and bottom muted hazard stripe trim strips
    d_haz_t = sdf_rrect(x, y, 0.0, -0.805, 0.56, 0.036, 0.006)
    d_haz_b = sdf_rrect(x, y, 0.0, 0.805, 0.56, 0.036, 0.006)
    draw_hazard_bar(c, x, y, d_haz_t, stripe_w=0.09)
    draw_hazard_bar(c, x, y, d_haz_b, stripe_w=0.09)

    # 4 symmetrical diagonal cooling-fin arrays (clean RimWorld metal slats, zero black outlines)
    for qx in (-1.0, 1.0):
        for qy in (-1.0, 1.0):
            ang = math.atan2(qy, qx)
            ca, sa = math.cos(-ang), math.sin(-ang)
            ux = x * ca - y * sa
            uy = x * sa + y * ca
            # Backing radiator trough
            d_tr = sdf_rrect(ux, uy, 0.56, 0.0, 0.22, 0.21, 0.02)
            composite(c, rgb_hex("#26282B"), sdf_to_alpha(d_tr) * sdf_to_alpha(d_deck))
            for fi in range(-3, 4):
                fy = fi * 0.056
                d_fin = sdf_rrect(ux, uy, 0.56, fy, 0.21, 0.017, 0.005)
                composite(c, lit_metal(x, y, "#64696F", "#42464A", "#80868D", grain=g), sdf_to_alpha(d_fin) * sdf_to_alpha(d_deck))

    # Central circular armored pressure vessel (echoing Rimatomics CoreA.png!)
    d_v_ao = sdf_circle(x, y, 0.02, 0.03, 0.54)
    composite(c, np.array([0.08, 0.09, 0.10]), smoothstep(0.06, -0.02, d_v_ao) * 0.45)

    d_v_out = sdf_circle(x, y, 0.0, 0.0, 0.52)
    composite(c, lit_metal(x, y, "#60656B", "#3F4348", "#7D838A", grain=g), sdf_to_alpha(d_v_out))
    add_rim_shadow(c, d_v_out, 0.035, 0.40)
    add_bevel_highlight(c, x, y, d_v_out, 0.022, 0.22)

    # Subtle cyan-teal pressure seal ring (echoing CoreA's thin accent ring)
    d_accent = np.abs(sdf_circle(x, y, 0.0, 0.0, 0.475)) - 0.010
    composite(c, rgb_hex("#48A89B"), sdf_to_alpha(d_accent) * 0.85)

    # Recessed dark steel reactor core deck inside pressure ring
    d_v_in = sdf_circle(x, y, 0.0, 0.0, 0.445)
    composite(c, lit_metal(x, y, "#43474C", "#2C2F33", "#585D63", grain=g), sdf_to_alpha(d_v_in))
    add_rim_shadow(c, d_v_in, 0.035, 0.45)

    # 8 circular fuel-rod channel caps arranged symmetrically around core
    for k in range(8):
        a = k * (math.pi / 4.0) + math.pi / 8.0
        px, py = math.cos(a) * 0.34, math.sin(a) * 0.34
        d_ch = sdf_circle(x, y, px, py, 0.055)
        composite(c, rgb_hex("#25282B"), sdf_to_alpha(d_ch))
        d_cap = sdf_circle(x, y, px, py, 0.042)
        composite(c, lit_metal(x, y, "#6D7379", "#474B50", "#8D949B", px, py), sdf_to_alpha(d_cap))
        d_pin = sdf_circle(x, y, px, py, 0.016)
        composite(c, rgb_hex("#355953"), sdf_to_alpha(d_pin))

    # Central bolted armored viewport ring
    d_bz = sdf_circle(x, y, 0.0, 0.0, 0.245)
    composite(c, lit_metal(x, y, "#696F75", "#43474C", "#888F96", grain=g), sdf_to_alpha(d_bz))
    add_rim_shadow(c, d_bz, 0.025, 0.35)
    draw_rivets(c, x, y, [
        (math.cos(k * math.pi / 6.0) * 0.215, math.sin(k * math.pi / 6.0) * 0.215)
        for k in range(12)
    ], r=0.012, color="#3A3D41")

    # Luminous recessed Cherenkov cyan-emerald gluttonium core window
    d_core = sdf_circle(x, y, 0.0, 0.0, 0.185)
    r_core = np.hypot(x, y) / 0.185
    c_edge = rgb_hex("#226E63")
    c_mid = rgb_hex("#4AC9B6")
    c_ctr = rgb_hex("#A6FFF0")
    t1 = smoothstep(1.0, 0.35, r_core)
    t2 = smoothstep(0.55, 0.0, r_core)
    core_col = c_edge[None, None, :] * (1.0 - t1[..., None]) + c_mid[None, None, :] * t1[..., None]
    core_col = core_col * (1.0 - t2[..., None] * 0.7) + c_ctr[None, None, :] * (t2[..., None] * 0.7)
    composite(c, core_col, sdf_to_alpha(d_core))
    add_rim_shadow(c, d_core, 0.032, 0.45)

    # Subtle internal fuel-grid crosshairs visible inside the glowing Cherenkov water
    for gx in (-0.06, 0.06):
        d_g = sdf_rrect(x, y, gx, 0.0, 0.008, 0.17, 0.002)
        composite(c, rgb_hex("#1B524A"), sdf_to_alpha(d_g) * 0.32 * sdf_to_alpha(d_core))
    for gy in (-0.06, 0.06):
        d_g = sdf_rrect(x, y, 0.0, gy, 0.17, 0.008, 0.002)
        composite(c, rgb_hex("#1B524A"), sdf_to_alpha(d_g) * 0.32 * sdf_to_alpha(d_core))

    # Corner mounting rivets on outer armor frame
    draw_rivets(c, x, y, [
        (-0.77, -0.68), (-0.68, -0.77), (0.77, -0.68), (0.68, -0.77),
        (-0.77, 0.68), (-0.68, 0.77), (0.77, 0.68), (0.68, 0.77),
    ], r=0.016, color="#2D3033")

    img = finalize_rimworld_sprite(c, 512, 512, outline_px_final=6.0)
    save_sprite(img, "Textures/Things/Building/RR_GluttoniumReactor/RR_GluttoniumFluxReactor.png")


# ---------------------------------------------------------------------------
# 4. RR_GluttoniumDeconArch (1x1 -> 256x256)
# True top-down orthographic RimWorld pass-through decontamination arch
# ---------------------------------------------------------------------------
def gen_gluttonium_decon_arch():
    S = 1024
    c = make_canvas(S, S)
    x, y = coords(S, S)
    g = grain_field(S, S, 404, 0.022)

    # Two vertical brushed-steel side plinths on left & right (center walkway completely transparent!)
    for sx in (-0.68, 0.68):
        # Foot pads with muted hazard stripes
        d_foot = sdf_oct(x, y, sx, 0.0, 0.21, 0.80, 0.05)
        composite(c, lit_metal(x, y, "#6B7075", "#484C50", "#878D93", sx, 0.0, grain=g), sdf_to_alpha(d_foot))
        add_rim_shadow(c, d_foot, 0.03, 0.36)
        add_bevel_highlight(c, x, y, d_foot, 0.02, 0.18)

        # Hazard strip at front & back feet
        draw_hazard_bar(c, x, y, sdf_rrect(x, y, sx, 0.68, 0.16, 0.065, 0.01), stripe_w=0.08)
        draw_hazard_bar(c, x, y, sdf_rrect(x, y, sx, -0.68, 0.16, 0.065, 0.01), stripe_w=0.08)

        # Raised steel pillar cap
        d_cap = sdf_rrect(x, y, sx, 0.0, 0.15, 0.56, 0.03)
        composite(c, lit_metal(x, y, "#888E94", "#5F6469", "#A6ACB3", sx, 0.0, grain=g), sdf_to_alpha(d_cap))
        add_rim_shadow(c, d_cap, 0.025, 0.30)

        # Two symmetric icy-cyan indicator bars cleanly above & below the central gantry beam
        for ly in (-0.38, 0.38):
            d_led = sdf_rrect(x, y, sx, ly, 0.030, 0.10, 0.012)
            composite(c, rgb_hex("#69D8DA"), sdf_to_alpha(d_led))

        # Two inward-facing misting nozzles per pillar (symmetric top & bottom)
        nx = sx - (0.19 if sx > 0 else -0.19)
        for ny in (-0.38, 0.38):
            d_noz = sdf_rrect(x, y, nx, ny, 0.065, 0.042, 0.014)
            composite(c, lit_metal(x, y, "#5B6066", "#393D41", "#7B8188", nx, ny), sdf_to_alpha(d_noz))
            tip_x = nx - (0.045 if sx > 0 else -0.045)
            d_tip = sdf_circle(x, y, tip_x, ny, 0.024)
            composite(c, rgb_hex("#76E6E8"), sdf_to_alpha(d_tip))

    # Overhead gantry arch beam centered cleanly across the arch (y = 0.0)
    d_beam = sdf_rrect(x, y, 0.0, 0.0, 0.72, 0.145, 0.03)
    composite(c, cyl_shade(y, 0.0, 0.155, "#8E949A", "#5B6065", "#AEB4BB", g), sdf_to_alpha(d_beam))
    add_rim_shadow(c, d_beam, 0.025, 0.32)

    # Overhead gantry mounting brackets at pillar junctions
    for bx in (-0.64, 0.64):
        d_br = sdf_rrect(x, y, bx, 0.0, 0.125, 0.175, 0.025)
        composite(c, lit_metal(x, y, "#74797F", "#4E5257", "#92989F", bx, 0.0, grain=g), sdf_to_alpha(d_br))
        add_rim_shadow(c, d_br, 0.02, 0.30)

    # Central overhead scrubber manifold & 2 symmetric misting nozzles on front & back edges
    d_man = sdf_rrect(x, y, 0.0, 0.0, 0.34, 0.09, 0.02)
    composite(c, lit_metal(x, y, "#6C7278", "#484D52", "#8B9198", 0.0, 0.0), sdf_to_alpha(d_man))
    for nx in (-0.20, 0.20):
        for ny in (-0.12, 0.12):
            d_cn = sdf_circle(x, y, nx, ny, 0.032)
            composite(c, rgb_hex("#4B5055"), sdf_to_alpha(d_cn))
            d_ct = sdf_circle(x, y, nx, ny, 0.018)
            composite(c, rgb_hex("#7CEBED"), sdf_to_alpha(d_ct))

    img = finalize_rimworld_sprite(c, 256, 256, outline_px_final=4.2)
    save_sprite(img, "Textures/Things/Building/RR_GluttoniumDeconArch/RR_GluttoniumDeconArch.png")


# ---------------------------------------------------------------------------
# 5. RR_FatteningPlatform (3x3 -> 512x512)
# Directly styled after official RimWorld Anomaly HoldingPlatform + Biotech
# ---------------------------------------------------------------------------
def gen_fattening_platform():
    S = 1536
    c = make_canvas(S, S)
    x, y = coords(S, S)
    g = grain_field(S, S, 505, 0.020)

    # Left & right hose coupler flange ports protruding slightly from sides
    for sx in (-0.86, 0.86):
        d_port = sdf_rrect(x, y, sx, 0.0, 0.075, 0.11, 0.018)
        composite(c, cyl_shade(y, 0.0, 0.12, "#6E7378", "#45494D", "#8E949A", g), sdf_to_alpha(d_port))
        add_rim_shadow(c, d_port, 0.018, 0.35)
        d_lip = sdf_rrect(x, y, sx + (0.045 if sx > 0 else -0.045), 0.0, 0.025, 0.135, 0.008)
        composite(c, cyl_shade(y, 0.0, 0.14, "#8E835C", "#5E563B", "#B0A376", g), sdf_to_alpha(d_lip))

    # Main heavy square chamfered industrial steel frame
    d_frame = sdf_oct(x, y, 0.0, 0.0, 0.84, 0.84, 0.12)
    composite(c, lit_metal(x, y, "#6C7176", "#4A4E52", "#888E94", grain=g), sdf_to_alpha(d_frame))
    add_rim_shadow(c, d_frame, 0.04, 0.36)
    add_bevel_highlight(c, x, y, d_frame, 0.022, 0.20)

    # Frame plate seams + rivets along perimeter
    for off in (-0.50, 0.50):
        composite(c, rgb_hex("#3F4347"), sdf_to_alpha(sdf_rrect(x, y, off, 0.0, 0.006, 0.82, 0.001)) * 0.6 * sdf_to_alpha(d_frame))
        composite(c, rgb_hex("#3F4347"), sdf_to_alpha(sdf_rrect(x, y, 0.0, off, 0.82, 0.006, 0.001)) * 0.6 * sdf_to_alpha(d_frame))
    rivs = []
    for p in (-0.42, -0.16, 0.16, 0.42):
        rivs.extend([(p, -0.78), (p, 0.78), (-0.78, p), (0.78, p)])
    draw_rivets(c, x, y, rivs, r=0.014, color="#3E4145")

    # Subtle muted hazard accents near corners
    for sx in (-0.58, 0.58):
        draw_hazard_bar(c, x, y, sdf_rrect(x, y, sx, -0.80, 0.11, 0.024, 0.005), stripe_w=0.065)
        draw_hazard_bar(c, x, y, sdf_rrect(x, y, sx, 0.80, 0.11, 0.024, 0.005), stripe_w=0.065)

    # Recessed dark steel well around cushion
    d_well = sdf_rrect(x, y, 0.0, 0.0, 0.72, 0.72, 0.06)
    composite(c, rgb_hex("#33363A"), sdf_to_alpha(d_well))

    # Plush quilted muted slate-blue-grey medical vinyl padded mat filling center
    d_pad = sdf_rrect(x, y, 0.0, 0.0, 0.69, 0.69, 0.055)
    pad_base = lit_metal(x, y, "#6D7B87", "#535F6A", "#8393A0", grain=g)
    # Soft 5x5 quilted cushion pillowing (purely smooth tonal shading — NO black lines!)
    gx = np.cos((x / 0.69) * 5.0 * math.pi)
    gy = np.cos((y / 0.69) * 5.0 * math.pi)
    tuft = np.clip((1.0 - gx) * 0.5, 0.0, 1.0) * np.clip((1.0 - gy) * 0.5, 0.0, 1.0)
    seam_x = smoothstep(0.92, 1.0, np.abs(np.cos((x / 0.69) * 2.5 * math.pi)))
    seam_y = smoothstep(0.92, 1.0, np.abs(np.cos((y / 0.69) * 2.5 * math.pi)))
    pillow = 0.90 + 0.14 * np.sqrt(np.maximum(tuft, 0.0)) - 0.10 * np.maximum(seam_x, seam_y)
    pad_col = np.clip(pad_base * pillow[..., None], 0.0, 1.0)
    composite(c, pad_col, sdf_to_alpha(d_pad))
    add_rim_shadow(c, d_pad, 0.045, 0.38)

    # Four hydraulic corner expansion pistons + heavy dark-steel restraint anchor rings
    # Positioned right at the corners to visually anchor the 4 diagonal straps drawn by Building_FatteningPlatform!
    for qx in (-1.0, 1.0):
        for qy in (-1.0, 1.0):
            # Hydraulic piston rod running diagonally inward from corner
            x0, y0 = qx * 0.80, qy * 0.80
            x1, y1 = qx * 0.60, qy * 0.60
            # Piston housing sleeve
            d_sl = sdf_segment(x, y, qx * 0.76, qy * 0.76, qx * 0.63, qy * 0.63, 0.052)
            composite(c, lit_metal(x, y, "#5B6066", "#393D41", "#7D838A", (x0 + x1) * 0.5, (y0 + y1) * 0.5), sdf_to_alpha(d_sl))
            add_rim_shadow(c, d_sl, 0.015, 0.35)
            # Inner chrome rod stub
            d_rod = sdf_segment(x, y, qx * 0.62, qy * 0.62, qx * 0.56, qy * 0.56, 0.028)
            composite(c, lit_metal(x, y, "#9CA2A8", "#6C7278", "#BCC2C8", x1, y1), sdf_to_alpha(d_rod))
            # Corner steel anchor ring (shackle eyelet)
            d_ring = np.abs(sdf_circle(x, y, x0, y0, 0.072)) - 0.024
            composite(c, lit_metal(x, y, "#555A60", "#34373B", "#777D84", x0, y0), sdf_to_alpha(d_ring))
            add_rim_shadow(c, d_ring, 0.012, 0.35)

    img = finalize_rimworld_sprite(c, 512, 512, outline_px_final=6.0)
    save_sprite(img, "Textures/Things/Building/FatteningRig/RR_FatteningPlatform.png")


# ---------------------------------------------------------------------------
# 6. RR_IndustrialSlurryPump (2x2 -> 512x512)
# Directly styled after NutrientPasteVat.png + GrowthVat_south.png
# ---------------------------------------------------------------------------
def gen_industrial_slurry_pump():
    S = 1536
    c = make_canvas(S, S)
    x, y = coords(S, S)
    g = grain_field(S, S, 606, 0.022)

    # Rounded square riveted grey steel baseplate (exact NutrientPasteVat.png language)
    d_base = sdf_rrect(x, y, 0.0, 0.05, 0.82, 0.78, 0.12)
    composite(c, lit_metal(x, y, "#757A7E", "#525659", "#91969B", grain=g), sdf_to_alpha(d_base))
    add_rim_shadow(c, d_base, 0.05, 0.34)
    add_bevel_highlight(c, x, y, d_base, 0.025, 0.18)

    # Baseplate seams & rivets
    for sv in (sdf_rrect(x, y, 0.0, 0.05, 0.008, 0.74, 0.002), sdf_rrect(x, y, 0.0, 0.05, 0.78, 0.008, 0.002)):
        composite(c, rgb_hex("#4D5054"), sdf_to_alpha(sv) * 0.65 * sdf_to_alpha(d_base))
    draw_rivets(c, x, y, [
        (-0.70, -0.60), (0.70, -0.60), (-0.70, 0.70), (0.70, 0.70),
        (-0.56, 0.70), (0.56, 0.70), (-0.70, 0.56), (0.70, 0.56),
    ], r=0.018, color="#494C50")

    # Rear/top flexible dark hose outlet stub (lines up with CableConnection0 at (0,0,0.6))
    d_hose = sdf_rrect(x, y, 0.0, -0.78, 0.08, 0.12, 0.03)
    composite(c, cyl_shade(x, 0.0, 0.09, "#46494D", "#2B2D30", "#62666B", g), sdf_to_alpha(d_hose))

    # Soft cast shadow of cylindrical tank onto baseplate
    d_ao = sdf_ellipse(x, y, 0.0, 0.14, 0.74, 0.58)
    composite(c, np.array([0.10, 0.11, 0.12]), smoothstep(0.08, -0.04, d_ao) * 0.38 * sdf_to_alpha(d_base))

    # Wide cylindrical pressurized steel vat body (slight RimWorld top-down foreshortening)
    d_cyl_side = sdf_rrect(x, y, 0.0, 0.06, 0.68, 0.52, 0.34)
    d_cyl_bot = sdf_ellipse(x, y, 0.0, 0.32, 0.68, 0.34)
    d_cyl_top = sdf_ellipse(x, y, 0.0, -0.18, 0.68, 0.44)
    d_vat = np.minimum(np.minimum(d_cyl_side, d_cyl_bot), d_cyl_top)
    composite(c, cyl_shade(x, 0.0, 0.69, "#7D8287", "#53575B", "#9EA4AA", g), sdf_to_alpha(d_vat))
    add_rim_shadow(c, d_vat, 0.035, 0.34)

    # Two horizontal riveted tension steel bands curving around lower cylinder
    for by in (0.18, 0.38):
        d_band = np.abs((y - by) - 0.14 * np.cos(np.clip(x / 0.68, -1.0, 1.0) * math.pi * 0.5)) - 0.042
        m_band = sdf_to_alpha(d_band, 0.004) * sdf_to_alpha(d_vat) * (1.0 - sdf_to_alpha(d_cyl_top))
        composite(c, cyl_shade(x, 0.0, 0.69, "#64696E", "#414549", "#838990", g), m_band)

    # Top flat rim deck of cylindrical vat
    composite(c, lit_metal(x, y, "#888E94", "#62676C", "#A4AAB1", 0.0, -0.18, grain=g), sdf_to_alpha(d_cyl_top))
    add_rim_shadow(c, d_cyl_top, 0.03, 0.32)

    # Recessed dark steel flange ring around sight-glass dome
    d_fl = sdf_ellipse(x, y, 0.0, -0.19, 0.50, 0.31)
    composite(c, lit_metal(x, y, "#5B6065", "#3A3E42", "#787E85", 0.0, -0.19, grain=g), sdf_to_alpha(d_fl))
    draw_rivets(c, x, y, [
        (math.cos(k * math.pi / 6.0) * 0.445, -0.19 + math.sin(k * math.pi / 6.0) * 0.275)
        for k in range(12)
    ], r=0.015, color="#36393D")

    # Reinforced sight-glass dome filled with rich golden-amber nutrient slurry
    d_gl = sdf_ellipse(x, y, 0.0, -0.19, 0.39, 0.235)
    # Warm RimWorld muted golden-amber nutrient liquid (rich & grounded, not neon)
    r_liq = np.hypot(x / 0.39, (y + 0.16) / 0.24)
    c_dk = rgb_hex("#7D561E")
    c_md = rgb_hex("#B58435")
    c_lt = rgb_hex("#CFA04E")
    t_l = smoothstep(1.05, 0.15, r_liq)
    liq = c_dk[None, None, :] * (1.0 - t_l[..., None]) + c_md[None, None, :] * t_l[..., None]
    # Subtle soft highlight on upper-left of dome glass
    d_sh = sdf_ellipse(x, y, -0.13, -0.27, 0.13, 0.055)
    composite(c, liq, sdf_to_alpha(d_gl))
    add_rim_shadow(c, d_gl, 0.045, 0.45)
    composite(c, c_lt, sdf_to_alpha(d_sh, 0.025) * 0.45 * sdf_to_alpha(d_gl))
    d_sh2 = sdf_ellipse(x, y, -0.16, -0.29, 0.06, 0.025)
    composite(c, np.array([0.96, 0.94, 0.86]), sdf_to_alpha(d_sh2, 0.015) * 0.42 * sdf_to_alpha(d_gl))

    # Front lower pump manifold block + brass pressure coupler
    d_man = sdf_rrect(x, y, 0.0, 0.62, 0.24, 0.11, 0.025)
    composite(c, lit_metal(x, y, "#6D7277", "#484C50", "#8C9298", 0.0, 0.62, grain=g), sdf_to_alpha(d_man))
    add_rim_shadow(c, d_man, 0.022, 0.38)
    for nx in (-0.12, 0.0, 0.12):
        d_n = sdf_circle(x, y, nx, 0.62, 0.036)
        composite(c, lit_metal(x, y, "#9B8650", "#685932", "#BAA468", nx, 0.62), sdf_to_alpha(d_n))
        composite(c, rgb_hex("#2C2F32"), sdf_to_alpha(sdf_circle(x, y, nx, 0.62, 0.018)))

    # Compact brass analog pressure dial mounted on top-right rim
    gx, gy = 0.50, -0.44
    d_gb = sdf_circle(x, y, gx, gy, 0.105)
    composite(c, lit_metal(x, y, "#9C8852", "#675933", "#BCA76D", gx, gy), sdf_to_alpha(d_gb))
    d_gf = sdf_circle(x, y, gx, gy, 0.075)
    composite(c, rgb_hex("#D6CEBA"), sdf_to_alpha(d_gf))
    add_rim_shadow(c, d_gf, 0.018, 0.30)
    d_nd = sdf_segment(x, y, gx, gy, gx + 0.042, gy - 0.038, 0.009)
    composite(c, rgb_hex("#383430"), sdf_to_alpha(d_nd))
    composite(c, rgb_hex("#6B3A35"), sdf_to_alpha(sdf_circle(x, y, gx, gy, 0.015)))

    img = finalize_rimworld_sprite(c, 512, 512, outline_px_final=6.0)
    save_sprite(img, "Textures/Things/Building/FatteningRig/RR_IndustrialSlurryPump.png")


# ---------------------------------------------------------------------------
# 7. RR_StabilizerInjector (1x2 -> 256x512)
# Directly styled after Biotech Hemopump_south.png & GrowthVat_south.png
# ---------------------------------------------------------------------------
def gen_stabilizer_injector():
    W, H = 768, 1536
    c = make_canvas(W, H)
    x, y = coords(W, H)
    # Use aspect-true coordinates (x in [-1, 1], y in [-2, 2]) so circles are circular!
    ya = y * 2.0
    g = grain_field(H, W, 707, 0.020)

    # Top IV manifold port stub (aligns with CableConnection0 at z=+0.5)
    d_stub = sdf_rrect(x, ya, 0.0, -1.78, 0.22, 0.14, 0.05)
    composite(c, cyl_shade(x, 0.0, 0.24, "#5A5E63", "#383B3E", "#7A8087", g), sdf_to_alpha(d_stub))

    # Vertical rounded-corner riveted steel baseplate (exact 1x2 RimWorld footprint)
    d_base = sdf_rrect(x, ya, 0.0, 0.0, 0.80, 1.72, 0.16)
    composite(c, lit_metal(x, ya, "#686D72", "#474B4F", "#848A90", grain=g), sdf_to_alpha(d_base))
    add_rim_shadow(c, d_base, 0.05, 0.35)

    # Clean spacer medical off-white housing chassis (Biotech style)
    d_body = sdf_rrect(x, ya, 0.0, -0.02, 0.72, 1.56, 0.14)
    composite(c, lit_metal(x, ya, "#C8C6BE", "#99978F", "#DFDDD5", grain=g), sdf_to_alpha(d_body))
    add_rim_shadow(c, d_body, 0.045, 0.30)
    add_bevel_highlight(c, x, ya, d_body, 0.025, 0.20)

    # Dark recessed bay holding the two vertical glass ampoule canisters
    d_bay = sdf_rrect(x, ya, 0.0, -0.08, 0.58, 1.02, 0.08)
    composite(c, rgb_hex("#35393D"), sdf_to_alpha(d_bay))
    add_rim_shadow(c, d_bay, 0.04, 0.45)

    # Two side-by-side pressurized glass ampoule cylinders:
    # Left = icy cyan stabilizer serum, Right = muted crimson luciferium serum
    tanks = [
        (-0.27, "#5DBFC4", "#388388", "#9AE6EA", 0.32),
        (0.27,  "#9E383A", "#6B2224", "#C95D5F", 0.22),
    ]
    for tx, c_mid, c_dk, c_hi, fill_top in tanks:
        # Empty glass upper chamber
        d_tube = sdf_rrect(x, ya, tx, -0.08, 0.21, 0.88, 0.08)
        composite(c, cyl_shade(x, tx, 0.22, "#627374", "#404E4F", "#879B9D", g), sdf_to_alpha(d_tube))

        # Liquid fill inside lower 65-75% of cylinder
        d_liq = np.maximum(d_tube, -(ya - (-0.96 + fill_top * 1.4)))
        composite(c, cyl_shade(x, tx, 0.21, c_mid, c_dk, c_hi, g), sdf_to_alpha(d_liq))
        # Meniscus ellipse at liquid surface
        my = -0.96 + fill_top * 1.4
        d_men = sdf_ellipse(x, ya, tx, my, 0.195, 0.055)
        composite(c, rgb_hex(c_hi), sdf_to_alpha(d_men) * 0.72 * sdf_to_alpha(d_tube))

        # Soft RimWorld GrowthVat-style subtle bubbles inside serum
        for bx, by, br in [(-0.06, 0.18, 0.032), (0.05, 0.42, 0.024), (-0.02, -0.08, 0.020)]:
            composite(c, rgb_hex(c_hi), sdf_to_alpha(sdf_circle(x, ya, tx + bx, by, br), 0.008) * 0.32 * sdf_to_alpha(d_liq))

        # Soft vertical glass reflection strip (GrowthVat style)
        d_gl = sdf_rrect(x, ya, tx - 0.10, -0.08, 0.035, 0.78, 0.015)
        composite(c, np.array([0.95, 0.98, 0.99]), sdf_to_alpha(d_gl, 0.015) * 0.22 * sdf_to_alpha(d_tube))

        # Metallic top & bottom end-caps on each cylinder
        for cy_cap in (-0.92, 0.76):
            d_cap = sdf_rrect(x, ya, tx, cy_cap, 0.23, 0.09, 0.035)
            composite(c, cyl_shade(x, tx, 0.24, "#6D7278", "#464A4E", "#8D939A", g), sdf_to_alpha(d_cap))
            add_rim_shadow(c, d_cap, 0.02, 0.32)

    # Top and bottom heavy steel structural clamp bands (matching Hemopump_south.png!)
    for by in (-1.36, 1.24):
        d_hb = sdf_rrect(x, ya, 0.0, by, 0.74, 0.18, 0.06)
        composite(c, cyl_shade(x, 0.0, 0.75, "#74797F", "#4D5156", "#9399A0", g), sdf_to_alpha(d_hb))
        add_rim_shadow(c, d_hb, 0.025, 0.34)

    # Bottom metering dial & valve bar
    d_dial_bg = sdf_circle(x, ya, 0.0, 1.24, 0.12)
    composite(c, rgb_hex("#393D41"), sdf_to_alpha(d_dial_bg))
    d_dial = sdf_circle(x, ya, 0.0, 1.24, 0.085)
    composite(c, rgb_hex("#D8D3C4"), sdf_to_alpha(d_dial))
    composite(c, rgb_hex("#383B3F"), sdf_to_alpha(sdf_segment(x, ya, 0.0, 1.24, 0.045, 1.19, 0.012)))
    # Tiny status dots flanking bottom bar
    composite(c, rgb_hex("#5AC5CA"), sdf_to_alpha(sdf_circle(x, ya, -0.44, 1.24, 0.045)))
    composite(c, rgb_hex("#B34446"), sdf_to_alpha(sdf_circle(x, ya, 0.44, 1.24, 0.045)))

    # Top connector collar
    d_topc = sdf_circle(x, ya, 0.0, -1.36, 0.11)
    composite(c, lit_metal(x, ya, "#5A5F65", "#383B3F", "#7B8188", 0.0, -1.36), sdf_to_alpha(d_topc))
    composite(c, rgb_hex("#2C2F33"), sdf_to_alpha(sdf_circle(x, ya, 0.0, -1.36, 0.055)))

    img = finalize_rimworld_sprite(c, 256, 512, outline_px_final=4.5)
    save_sprite(img, "Textures/Things/Building/FatteningRig/RR_StabilizerInjector.png")


# ---------------------------------------------------------------------------
# 8. RR_MilkExtractor (1x2 -> 256x512)
# Directly styled after Biotech GrowthVat_south.png & sanitary stainless dairy unit
# ---------------------------------------------------------------------------
def gen_milk_extractor():
    W, H = 768, 1536
    c = make_canvas(W, H)
    x, y = coords(W, H)
    ya = y * 2.0
    g = grain_field(H, W, 808, 0.018)

    # Top stainless hose coupler port (aligns with CableConnection0)
    d_port = sdf_rrect(x, ya, 0.0, -1.78, 0.18, 0.14, 0.05)
    composite(c, cyl_shade(x, 0.0, 0.20, "#8B9197", "#5B6065", "#AEB4BB", g), sdf_to_alpha(d_port))

    # Rounded vertical 1x2 stainless steel baseplate
    d_base = sdf_rrect(x, ya, 0.0, 0.0, 0.80, 1.72, 0.16)
    composite(c, lit_metal(x, ya, "#7E8489", "#595E63", "#9CA2A8", grain=g), sdf_to_alpha(d_base))
    add_rim_shadow(c, d_base, 0.045, 0.32)

    # Sanitary enamel off-white cradle body
    d_cradle = sdf_rrect(x, ya, 0.0, -0.10, 0.72, 1.44, 0.14)
    composite(c, lit_metal(x, ya, "#D6D4CC", "#ABA9A0", "#ECEAE3", grain=g), sdf_to_alpha(d_cradle))
    add_rim_shadow(c, d_cradle, 0.04, 0.28)

    # Large vertical cylindrical glass dairy tank (GrowthVat_south.png silhouette!)
    d_tank = sdf_rrect(x, ya, 0.0, -0.22, 0.56, 1.12, 0.30)
    composite(c, cyl_shade(x, 0.0, 0.58, "#7B8E90", "#556668", "#A3B6B8", g), sdf_to_alpha(d_tank))

    # Warm creamy milk filling lower 72% of clear glass tank
    milk_top = -0.66
    d_milk = np.maximum(d_tank, -(ya - milk_top))
    composite(c, cyl_shade(x, 0.0, 0.56, "#DFD8C6", "#BFB6A1", "#F2ECE0", g), sdf_to_alpha(d_milk))
    # Soft milk meniscus ellipse
    d_men = sdf_ellipse(x, ya, 0.0, milk_top, 0.52, 0.13)
    composite(c, rgb_hex("#EFEAE0"), sdf_to_alpha(d_men) * 0.85 * sdf_to_alpha(d_tank))

    # Subtle vertical glass specular band
    d_spec = sdf_rrect(x, ya, -0.26, -0.22, 0.08, 0.92, 0.04)
    composite(c, np.array([0.98, 0.99, 1.0]), sdf_to_alpha(d_spec, 0.025) * 0.26 * sdf_to_alpha(d_tank))
    add_rim_shadow(c, d_tank, 0.035, 0.30)

    # Top domed stainless lid cap with central intake nozzle
    d_lid = sdf_ellipse(x, ya, 0.0, -1.16, 0.56, 0.24)
    composite(c, lit_metal(x, ya, "#9EA4AA", "#6C7278", "#BEC4CB", 0.0, -1.16, grain=g), sdf_to_alpha(d_lid))
    add_rim_shadow(c, d_lid, 0.03, 0.32)
    d_noz = sdf_circle(x, ya, 0.0, -1.18, 0.15)
    composite(c, lit_metal(x, ya, "#747A80", "#4B4F54", "#989FA6", 0.0, -1.18), sdf_to_alpha(d_noz))
    composite(c, rgb_hex("#D7D0BE"), sdf_to_alpha(sdf_circle(x, ya, 0.0, -1.18, 0.07)))

    # Two horizontal brushed-stainless clamp bands across the glass tank
    for by in (-0.54, 0.24):
        d_band = sdf_rrect(x, ya, 0.0, by, 0.62, 0.10, 0.03)
        composite(c, cyl_shade(x, 0.0, 0.64, "#8E949A", "#5F6469", "#B0B7BE", g), sdf_to_alpha(d_band))
        add_rim_shadow(c, d_band, 0.02, 0.32)
        draw_rivets(c, x, ya, [(-0.54, by), (0.54, by)], r=0.024, color="#4A4E52")

    # Lower vacuum pump motor block (clean orthographic RimWorld machine block)
    d_pump = sdf_rrect(x, ya, 0.0, 1.18, 0.68, 0.38, 0.09)
    composite(c, lit_metal(x, ya, "#72787E", "#4D5257", "#91989F", 0.0, 1.18, grain=g), sdf_to_alpha(d_pump))
    add_rim_shadow(c, d_pump, 0.035, 0.36)
    add_bevel_highlight(c, x, ya, d_pump, 0.022, 0.18)

    # Ribbed motor cooling fins on left side of pump block
    for fy in (0.98, 1.08, 1.18, 1.28, 1.38):
        d_f = sdf_rrect(x, ya, -0.22, fy, 0.30, 0.024, 0.008)
        composite(c, rgb_hex("#45494D"), sdf_to_alpha(d_f))

    # Subtle blue vacuum-active status indicator on right side of pump block
    d_lb = sdf_circle(x, ya, 0.36, 1.18, 0.12)
    composite(c, rgb_hex("#44494E"), sdf_to_alpha(d_lb))
    d_ld = sdf_circle(x, ya, 0.36, 1.18, 0.075)
    composite(c, rgb_hex("#5EB3DA"), sdf_to_alpha(d_ld))
    composite(c, rgb_hex("#AEE4FC"), sdf_to_alpha(sdf_circle(x, ya, 0.34, 1.16, 0.028)))

    img = finalize_rimworld_sprite(c, 256, 512, outline_px_final=4.5)
    save_sprite(img, "Textures/Things/Building/FatteningRig/RR_MilkExtractor.png")


# ---------------------------------------------------------------------------
# 9. RR_ConstrictorFeedingRig (1x2 -> 256x512)
# Directly styled after RimWorld Anomaly BioferriteHarvester + Hemopump_south
# ---------------------------------------------------------------------------
def gen_constrictor_feeding_rig():
    W, H = 768, 1536
    c = make_canvas(W, H)
    x, y = coords(W, H)
    ya = y * 2.0
    g = grain_field(H, W, 909, 0.024)

    # Dark bioferrite steel rounded baseplate (1x2 Anomaly style)
    d_base = sdf_rrect(x, ya, 0.0, 0.06, 0.74, 1.66, 0.15)
    composite(c, lit_metal(x, ya, "#423E44", "#2B282D", "#58535B", grain=g), sdf_to_alpha(d_base))
    add_rim_shadow(c, d_base, 0.05, 0.40)
    draw_rivets(c, x, ya, [
        (-0.56, -1.42), (0.56, -1.42), (-0.56, 1.54), (0.56, 1.54),
        (-0.56, 0.06), (0.56, 0.06),
    ], r=0.024, color="#252227")

    # Twin organic fleshy-plum Anomaly siphon tubes hugging the left & right sides
    # Smooth cubic Bezier sampling so curves are silky organic (zero polygon corners!)
    for side in (-1.0, 1.0):
        p0 = (side * 0.16, -1.46)
        p1 = (side * 0.94, -1.42)
        p2 = (side * 0.94, 0.88)
        p3 = (side * 0.42, 0.96)
        pts = []
        steps = 20
        for i in range(steps + 1):
            t = i / float(steps)
            u = 1.0 - t
            bx = u**3 * p0[0] + 3 * u**2 * t * p1[0] + 3 * u * t**2 * p2[0] + t**3 * p3[0]
            by = u**3 * p0[1] + 3 * u**2 * t * p1[1] + 3 * u * t**2 * p2[1] + t**3 * p3[1]
            pts.append((bx, by))
        d_tube = np.full_like(x, 10.0)
        for i in range(len(pts) - 1):
            d_seg = sdf_segment(x, ya, pts[i][0], pts[i][1], pts[i + 1][0], pts[i + 1][1], 0.105)
            d_tube = np.minimum(d_tube, d_seg)
        # Organic subtle ribbing along tube
        rib = 0.88 + 0.12 * np.sin((ya * 12.0 + x * side * 6.0))
        t_col = lit_metal(x, ya, "#7E4B6A", "#522E44", "#9F6688", grain=g) * rib[..., None]
        composite(c, np.clip(t_col, 0.0, 1.0), sdf_to_alpha(d_tube))
        add_rim_shadow(c, d_tube, 0.032, 0.42)

    # Central dark bioferrite-steel vertical chassis housing
    d_body = sdf_rrect(x, ya, 0.0, 0.02, 0.56, 1.38, 0.14)
    composite(c, cyl_shade(x, 0.0, 0.58, "#4A464D", "#2E2B30", "#656069", g), sdf_to_alpha(d_body))
    add_rim_shadow(c, d_body, 0.04, 0.42)

    # Central heavy bio-slurry glass vat chamber
    d_vat = sdf_rrect(x, ya, 0.0, 0.04, 0.44, 0.82, 0.14)
    composite(c, cyl_shade(x, 0.0, 0.46, "#586264", "#394042", "#788487", g), sdf_to_alpha(d_vat))

    # Rich dark crimson-magenta organic bio-slurry inside glass vat
    sl_top = -0.46
    d_sl = np.maximum(d_vat, -(ya - sl_top))
    swirl = 0.88 + 0.14 * np.sin(x * 6.0 + np.cos(ya * 4.5)) * np.cos(ya * 3.5)
    sl_col = cyl_shade(x, 0.0, 0.45, "#7F2547", "#4D1329", "#A63B63", g) * swirl[..., None]
    composite(c, np.clip(sl_col, 0.0, 1.0), sdf_to_alpha(d_sl))
    d_men = sdf_ellipse(x, ya, 0.0, sl_top, 0.40, 0.10)
    composite(c, rgb_hex("#AC4A70"), sdf_to_alpha(d_men) * 0.78 * sdf_to_alpha(d_vat))
    # Subtle glass sheen
    d_gl = sdf_rrect(x, ya, -0.20, 0.04, 0.06, 0.68, 0.03)
    composite(c, np.array([0.92, 0.90, 0.94]), sdf_to_alpha(d_gl, 0.02) * 0.20 * sdf_to_alpha(d_vat))
    add_rim_shadow(c, d_vat, 0.035, 0.40)

    # Muted antique-bronze Anomaly clamp collars above and below glass vat
    for cy_col in (-0.82, 0.88):
        d_col = sdf_rrect(x, ya, 0.0, cy_col, 0.56, 0.13, 0.04)
        composite(c, cyl_shade(x, 0.0, 0.58, "#8A764E", "#5A4C30", "#AC9668", g), sdf_to_alpha(d_col))
        add_rim_shadow(c, d_col, 0.025, 0.36)
        draw_rivets(c, x, ya, [(-0.42, cy_col), (0.0, cy_col), (0.42, cy_col)], r=0.022, color="#453A24")

    # Side bronze coupler blocks where siphon tubes attach
    for sx in (-0.54, 0.54):
        for sy in (-0.34, 0.44):
            d_cb = sdf_rrect(x, ya, sx, sy, 0.10, 0.11, 0.025)
            composite(c, lit_metal(x, ya, "#8A764E", "#584A2F", "#AE986A", sx, sy), sdf_to_alpha(d_cb))
            add_rim_shadow(c, d_cb, 0.018, 0.35)

    # Top antique-bronze cross/tee valve manifold (connects both tubes + CableConnection0)
    d_t_h = sdf_rrect(x, ya, 0.0, -1.46, 0.32, 0.085, 0.025)
    d_t_v = sdf_rrect(x, ya, 0.0, -1.52, 0.095, 0.24, 0.03)
    d_tee = np.minimum(d_t_h, d_t_v)
    composite(c, lit_metal(x, ya, "#947F55", "#605134", "#B8A273", 0.0, -1.48, grain=g), sdf_to_alpha(d_tee))
    add_rim_shadow(c, d_tee, 0.02, 0.35)
    # Central dark-bronze valve cap
    composite(c, lit_metal(x, ya, "#6D5D3E", "#463B27", "#8F7B55", 0.0, -1.46), sdf_to_alpha(sdf_circle(x, ya, 0.0, -1.46, 0.10)))

    img = finalize_rimworld_sprite(c, 256, 512, outline_px_final=4.5)
    save_sprite(img, "Textures/Things/Building/FatteningRig/RR_ConstrictorFeedingRig.png")


# ---------------------------------------------------------------------------
# 10. RR_FatteningPlatform_Mk2 (3x3 -> 512x512)
# Industrial Mk II: heavier side hydraulic rails, 3 piston struts per side, top sensor bar
# ---------------------------------------------------------------------------
def gen_fattening_platform_mk2():
    S = 1536
    c = make_canvas(S, S)
    x, y = coords(S, S)
    g = grain_field(S, S, 1010, 0.020)

    # Reinforced chamfered steel main deck
    d_frame = sdf_oct(x, y, 0.0, 0.0, 0.80, 0.82, 0.12)
    composite(c, lit_metal(x, y, "#656B71", "#44484D", "#838A91", grain=g), sdf_to_alpha(d_frame))
    add_rim_shadow(c, d_frame, 0.04, 0.36)
    add_bevel_highlight(c, x, y, d_frame, 0.022, 0.20)

    # Recessed dark steel well + quilted plush slate-blue cushion
    d_well = sdf_rrect(x, y, 0.0, 0.02, 0.64, 0.66, 0.06)
    composite(c, rgb_hex("#2E3135"), sdf_to_alpha(d_well))
    d_pad = sdf_rrect(x, y, 0.0, 0.02, 0.61, 0.63, 0.055)
    pad_base = lit_metal(x, y, "#6B7C8A", "#505F6B", "#8498A8", grain=g)
    gx = np.cos((x / 0.61) * 5.0 * math.pi)
    gy = np.cos(((y - 0.02) / 0.63) * 5.0 * math.pi)
    tuft = np.clip((1.0 - gx) * 0.5, 0.0, 1.0) * np.clip((1.0 - gy) * 0.5, 0.0, 1.0)
    seam_x = smoothstep(0.92, 1.0, np.abs(np.cos((x / 0.61) * 2.5 * math.pi)))
    seam_y = smoothstep(0.92, 1.0, np.abs(np.cos(((y - 0.02) / 0.63) * 2.5 * math.pi)))
    pillow = 0.90 + 0.14 * np.sqrt(np.maximum(tuft, 0.0)) - 0.10 * np.maximum(seam_x, seam_y)
    composite(c, np.clip(pad_base * pillow[..., None], 0.0, 1.0), sdf_to_alpha(d_pad))
    add_rim_shadow(c, d_pad, 0.042, 0.36)

    # Three horizontal hydraulic strut pistons per side connecting side rails to cushion cradle
    for side in (-1.0, 1.0):
        for py in (-0.42, 0.02, 0.46):
            d_st = sdf_rrect(x, y, side * 0.72, py, 0.12, 0.036, 0.01)
            composite(c, cyl_shade(y, py, 0.04, "#92989E", "#62676C", "#B4BAC2", g), sdf_to_alpha(d_st))
            add_rim_shadow(c, d_st, 0.012, 0.32)

    # Twin heavy bolted Industrial Mk II side hydraulic rail columns
    for side in (-1.0, 1.0):
        rx = side * 0.84
        d_rail = sdf_rrect(x, y, rx, 0.02, 0.105, 0.72, 0.035)
        composite(c, lit_metal(x, y, "#757C83", "#4F5459", "#939BA3", rx, 0.02, grain=g), sdf_to_alpha(d_rail))
        add_rim_shadow(c, d_rail, 0.03, 0.36)
        add_bevel_highlight(c, x, y, d_rail, 0.018, 0.22)
        draw_rivets(c, x, y, [(rx, -0.58), (rx, -0.20), (rx, 0.24), (rx, 0.62)], r=0.016, color="#3A3E42")
        # Subtle brass intake coupling collar on rail midpoint
        d_cp = sdf_rrect(x, y, side * 0.92, 0.02, 0.032, 0.11, 0.01)
        composite(c, cyl_shade(y, 0.02, 0.11, "#9B8A58", "#695C38", "#BDA970", g), sdf_to_alpha(d_cp))

    # Top industrial telemetry housing bar
    d_top = sdf_rrect(x, y, 0.0, -0.78, 0.36, 0.09, 0.025)
    composite(c, lit_metal(x, y, "#575E64", "#393E42", "#757E86", 0.0, -0.78, grain=g), sdf_to_alpha(d_top))
    add_rim_shadow(c, d_top, 0.022, 0.36)
    d_scr = sdf_rrect(x, y, 0.0, -0.78, 0.26, 0.042, 0.012)
    composite(c, rgb_hex("#4BA89E"), sdf_to_alpha(d_scr))

    # Hazard corner strips + 4 anchor rings
    for sx in (-0.54, 0.54):
        draw_hazard_bar(c, x, y, sdf_rrect(x, y, sx, 0.78, 0.12, 0.028, 0.005), stripe_w=0.065)
    for qx in (-1.0, 1.0):
        for qy in (-1.0, 1.0):
            ax, ay = qx * 0.68, qy * 0.70
            d_ring = np.abs(sdf_circle(x, y, ax, ay, 0.056)) - 0.019
            composite(c, lit_metal(x, y, "#50555B", "#313438", "#747B83", ax, ay), sdf_to_alpha(d_ring))

    img = finalize_rimworld_sprite(c, 512, 512, outline_px_final=6.0)
    save_sprite(img, "Textures/Things/Building/FatteningRig/RR_FatteningPlatform_Mk2.png")


# ---------------------------------------------------------------------------
# 11. RR_FatteningPlatform_Mk3 (3x3 -> 512x512)
# Spacer Mk III (Screenshot 3 silhouette in authentic RimWorld Biotech/Spacer style):
# Sleek plasteel-slate housing, twin integrated illuminated hydraulic columns,
# 3 titanium pistons per side, wide glowing cyan-emerald top telemetry console.
# ---------------------------------------------------------------------------
def gen_fattening_platform_mk3():
    S = 1536
    c = make_canvas(S, S)
    x, y = coords(S, S)
    g = grain_field(S, S, 1111, 0.016)

    # Rounded spacer-grade plasteel base chassis
    d_frame = sdf_rrect(x, y, 0.0, 0.02, 0.78, 0.80, 0.14)
    composite(c, lit_metal(x, y, "#5C6870", "#3D464C", "#7A8993", grain=g), sdf_to_alpha(d_frame))
    add_rim_shadow(c, d_frame, 0.042, 0.36)
    add_bevel_highlight(c, x, y, d_frame, 0.022, 0.24)

    # Clean off-white spacer inner bezel
    d_bezel = sdf_rrect(x, y, 0.0, 0.02, 0.69, 0.71, 0.11)
    composite(c, lit_metal(x, y, "#9FA7AD", "#767E84", "#BDC6CD", grain=g), sdf_to_alpha(d_bezel))
    add_rim_shadow(c, d_bezel, 0.028, 0.30)

    # Recessed dark spacer well + plush ergonomic gel-slate support mattress
    d_well = sdf_rrect(x, y, 0.0, 0.02, 0.63, 0.65, 0.095)
    composite(c, rgb_hex("#2C343A"), sdf_to_alpha(d_well))
    d_pad = sdf_rrect(x, y, 0.0, 0.02, 0.60, 0.62, 0.09)
    pad_base = lit_metal(x, y, "#7F8E98", "#5E6C75", "#9AAAB5", grain=g)
    gx = np.cos((x / 0.60) * 4.0 * math.pi)
    gy = np.cos(((y - 0.02) / 0.62) * 4.0 * math.pi)
    tuft = np.clip((1.0 - gx) * 0.5, 0.0, 1.0) * np.clip((1.0 - gy) * 0.5, 0.0, 1.0)
    pillow = 0.93 + 0.11 * np.sqrt(np.maximum(tuft, 0.0))
    composite(c, np.clip(pad_base * pillow[..., None], 0.0, 1.0), sdf_to_alpha(d_pad))
    add_rim_shadow(c, d_pad, 0.038, 0.32)

    # Three gleaming titanium hydraulic piston actuators per side
    for side in (-1.0, 1.0):
        for py in (-0.38, 0.02, 0.42):
            d_st = sdf_rrect(x, y, side * 0.71, py, 0.12, 0.038, 0.012)
            composite(c, cyl_shade(y, py, 0.04, "#B5BFC6", "#7E8890", "#D6E0E7", g), sdf_to_alpha(d_st))
            add_rim_shadow(c, d_st, 0.010, 0.28)

    # Twin integrated Spacer Mk III side hydraulic & sensor columns (matching Screenshot 3!)
    for side in (-1.0, 1.0):
        rx = side * 0.84
        d_col = sdf_rrect(x, y, rx, 0.02, 0.115, 0.74, 0.045)
        composite(c, lit_metal(x, y, "#6D838E", "#4A5C65", "#8EA6B2", rx, 0.02, grain=g), sdf_to_alpha(d_col))
        add_rim_shadow(c, d_col, 0.03, 0.34)
        add_bevel_highlight(c, x, y, d_col, 0.018, 0.25)
        # Integrated illuminated cyan-emerald status strips along both spacer columns
        d_strip = sdf_rrect(x, y, rx, 0.02, 0.022, 0.52, 0.01)
        composite(c, rgb_hex("#5CD1BE"), sdf_to_alpha(d_strip))
        # Subtle glowing node dots at top/bottom of column
        for ny in (-0.60, 0.64):
            composite(c, rgb_hex("#9EFCEB"), sdf_to_alpha(sdf_circle(x, y, rx, ny, 0.022)))

    # Wide glowing Spacer-grade top telemetry & bioscanner console module (Screenshot 3!)
    d_con = sdf_rrect(x, y, 0.0, -0.80, 0.42, 0.105, 0.045)
    composite(c, lit_metal(x, y, "#5B9E8E", "#3B6E62", "#7CC4B2", 0.0, -0.80, grain=g), sdf_to_alpha(d_con))
    add_rim_shadow(c, d_con, 0.025, 0.32)
    add_bevel_highlight(c, x, y, d_con, 0.018, 0.24)
    # Recessed illuminated screen band inside top console
    d_scr = sdf_rrect(x, y, 0.0, -0.80, 0.33, 0.045, 0.016)
    composite(c, rgb_hex("#87F0DB"), sdf_to_alpha(d_scr))

    # Sleek plasteel corner restraint anchor rings
    for qx in (-1.0, 1.0):
        for qy in (-1.0, 1.0):
            ax, ay = qx * 0.65, qy * 0.68
            d_ring = np.abs(sdf_circle(x, y, ax, ay, 0.052)) - 0.017
            composite(c, lit_metal(x, y, "#8A9AA4", "#59666E", "#B2C2CC", ax, ay), sdf_to_alpha(d_ring))

    img = finalize_rimworld_sprite(c, 512, 512, outline_px_final=6.0)
    save_sprite(img, "Textures/Things/Building/FatteningRig/RR_FatteningPlatform_Mk3.png")


# ---------------------------------------------------------------------------
# 12. UI/Memes/RR_Feeder.png (256x256)
# Matching RimRound's RR_Feedees.png Ideology meme style: crisp iconic ladle pouring
# golden nourishment over a wide bowl framed by an industrial precision gear halo.
# ---------------------------------------------------------------------------
def gen_feeder_meme_icon():
    S = 1024
    c = make_canvas(S, S)
    x, y = coords(S, S)
    g = grain_field(S, S, 1212, 0.015)

    # Background muted industrial gear ring (symbolizing caloric engineering & IFP craft)
    r = np.hypot(x, y - 0.08)
    ang = np.arctan2(y - 0.08, x)
    teeth = 0.075 * smoothstep(-0.2, 0.2, np.cos(ang * 10.0))
    d_gear_out = r - (0.64 + teeth)
    d_gear_in = -(r - 0.48)
    d_gear = np.maximum(d_gear_out, d_gear_in)
    composite(c, lit_metal(x, y, "#7B868C", "#545E64", "#9BA7AE", 0.0, 0.08, grain=g), sdf_to_alpha(d_gear))
    add_rim_shadow(c, d_gear, 0.025, 0.32)

    # Wide warm serving bowl at lower half
    d_bowl_body = np.maximum(sdf_ellipse(x, y, 0.0, 0.22, 0.62, 0.44), -(y - 0.16))
    composite(c, lit_metal(x, y, "#C27D78", "#8C524E", "#DF9D98", 0.0, 0.22, grain=g), sdf_to_alpha(d_bowl_body))
    add_rim_shadow(c, d_bowl_body, 0.035, 0.34)
    # Creamy-golden rich broth brim inside the bowl
    d_brim = sdf_ellipse(x, y, 0.0, 0.16, 0.62, 0.16)
    composite(c, lit_metal(x, y, "#DFC896", "#B39964", "#F4E3B8", 0.0, 0.16, grain=g), sdf_to_alpha(d_brim))
    add_rim_shadow(c, d_brim, 0.025, 0.28)

    # Pouring stream of rich cream/slurry from ladle into bowl
    d_stream = sdf_segment(x, y, -0.18, -0.34, 0.02, 0.16, 0.055)
    composite(c, lit_metal(x, y, "#EFE0B8", "#C8B382", "#FFF6DC", -0.08, -0.10), sdf_to_alpha(d_stream))
    composite(c, rgb_hex("#F7ECCB"), sdf_to_alpha(sdf_circle(x, y, 0.09, 0.04, 0.036)))

    # Tilted stainless ladle above-left (directly echoing RR_Feedees.png's iconic ladle motif!)
    d_handle = sdf_segment(x, y, -0.58, -0.70, -0.05, -0.52, 0.042)
    composite(c, lit_metal(x, y, "#B2B8BE", "#7B8288", "#D4DBE2", -0.3, -0.6), sdf_to_alpha(d_handle))
    d_cup = np.maximum(sdf_circle(x, y, -0.32, -0.46, 0.22), ((x + 0.32) * 0.55 - (y + 0.46) * 0.83) - 0.02)
    composite(c, lit_metal(x, y, "#BAC0C6", "#838A91", "#DCE2E8", -0.32, -0.46, grain=g), sdf_to_alpha(d_cup))
    add_rim_shadow(c, d_cup, 0.025, 0.32)

    img = finalize_rimworld_sprite(c, 256, 256, outline_px_final=6.5, outline_rgb=(32, 24, 24))
    save_sprite(img, "Textures/UI/Memes/RR_Feeder.png")


if __name__ == "__main__":
    gen_vnpe_paste_inlet()
    gen_gluttonium_fuel_rod()
    gen_gluttonium_flux_reactor()
    gen_gluttonium_decon_arch()
    gen_fattening_platform()
    gen_fattening_platform_mk2()
    gen_fattening_platform_mk3()
    gen_industrial_slurry_pump()
    gen_stabilizer_injector()
    gen_milk_extractor()
    gen_constrictor_feeding_rig()
    gen_feeder_meme_icon()
    print("All 12 vanilla-faithful sprites generated!")
