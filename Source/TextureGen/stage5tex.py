"""
Vanilla-faithful RimWorld sprites for RimRound Stage 5 (Complex IFP, Piped Flux Logistics,
Rimatomics Tier 2-3 Reactors, Void-Gluttonium Rods & Chain-Burst Sabot munitions).

Reuses the exact 4x supersampled SDF + outer-only crisp black outline pipeline from stage4tex.py.

Run:
    python stage5tex.py
"""
import math
import os
import numpy as np
from PIL import Image

from stage4tex import (
    ROOT, make_canvas, coords, smoothstep, sdf_to_alpha,
    sdf_rrect, sdf_oct, sdf_circle, sdf_ellipse, sdf_segment,
    composite, rgb_hex, grain_field, lit_metal, cyl_shade,
    add_rim_shadow, add_bevel_highlight, draw_rivets, draw_hazard_bar,
    finalize_rimworld_sprite,
)


def save_tex(img, rel_path):
    full = os.path.join(ROOT, rel_path)
    os.makedirs(os.path.dirname(full), exist_ok=True)
    img.save(full, "PNG")
    print(f"  [OK] {rel_path} ({img.size[0]}x{img.size[1]})")


def draw_glow_disc(canvas, x, y, cx, cy, r, core_hex, halo_hex, strength=0.85):
    d = sdf_circle(x, y, cx, cy, r)
    core = sdf_to_alpha(d, 0.008)
    halo = np.exp(-np.maximum(d, 0.0) ** 2 / (r * r * 1.6 + 1e-6)) * (1.0 - core * 0.5)
    composite(canvas, rgb_hex(halo_hex), halo * (strength * 0.35))
    composite(canvas, rgb_hex(core_hex), core * strength)


# ===========================================================================
# 1. METABOLIC CONTROL & R&D CONSOLE (5x2 Graphic_Multi: _north/_south 1024x416, _east/_west 416x1024)
# Matches Dubs Rimatomics Research Bench / Hi-Tech Research Bench footprint!
# ===========================================================================
def gen_metabolic_console_horiz(facing_south_operator=True):
    """5x2 wide console: facing_south_operator=True -> _north (operator sits bottom +y, screens top -y)."""
    out_w, out_h = 1024, 416
    w, h = out_w * 2, out_h * 2
    c = make_canvas(w, h)
    x, y = coords(w, h)
    ys = y if facing_south_operator else -y
    aspect = out_w / float(out_h)  # ~2.46
    xa = x * aspect
    g = grain_field(h, w, seed=501 if facing_south_operator else 531)

    # Heavy 5x2 laboratory workstation hull
    d_base = sdf_rrect(x, ys, 0.0, 0.02, 0.94, 0.84, 0.06)
    composite(c, lit_metal(x, y, "#6C7279", "#464B51", "#9097A0", grain=g), sdf_to_alpha(d_base, 0.003))
    add_rim_shadow(c, d_base, 0.032, 0.36)
    add_bevel_highlight(c, x, y, d_base, 0.024, 0.24)

    # Recessed work surface top-plate
    d_surface = sdf_rrect(x, ys, 0.0, 0.26, 0.88, 0.46, 0.04)
    composite(c, lit_metal(x, y, "#555B62", "#3B4046", "#6E757E", grain=g), sdf_to_alpha(d_surface, 0.003))
    add_rim_shadow(c, d_surface, 0.02, 0.30)

    # Back heavy angled monitor bulkhead along far wall (ys < -0.10)
    d_mon_bank = sdf_rrect(x, ys, 0.0, -0.36, 0.90, 0.34, 0.04)
    composite(c, lit_metal(x, y, "#4B5057", "#31353B", "#676E77", grain=g), sdf_to_alpha(d_mon_bank, 0.003))
    add_rim_shadow(c, d_mon_bank, 0.024, 0.36)

    # 4 crisp wide telemetry + R&D screens across the 5-tile span
    monitors = [
        (-0.66, 0.19, "#245C62", "#4AC6C4"),
        (-0.22, 0.21, "#1F5258", "#5AE0D4"),
        (0.22, 0.21, "#2A583E", "#60DC7E"),
        (0.66, 0.19, "#5E5026", "#D8B04A"),
    ]
    for mx, mw, bg_hex, fg_hex in monitors:
        d_scr = sdf_rrect(x, ys, mx, -0.37, mw, 0.24, 0.022)
        composite(c, lit_metal(x, ys, bg_hex, "#111D20", fg_hex, cx=mx, cy=-0.37), sdf_to_alpha(d_scr, 0.003))
        add_rim_shadow(c, d_scr, 0.022, 0.45)
        for b in range(4):
            by = -0.49 + b * 0.082
            bw = mw * (0.42 + 0.42 * ((b * 7 + int(abs(mx) * 13)) % 4) / 3.0)
            d_bar = sdf_rrect(x, ys, mx - mw * 0.84 + bw, by, bw, 0.018, 0.007)
            composite(c, rgb_hex(fg_hex), sdf_to_alpha(d_bar, 0.003) * 0.86)

    # Left wing: R&D specimen holo-pad & microscope analyzer plate (x ~ -0.62, ys ~ +0.26)
    d_lab = sdf_rrect(x, ys, -0.62, 0.26, 0.22, 0.34, 0.03)
    composite(c, lit_metal(x, y, "#434A52", "#2B3036", "#606872", grain=g), sdf_to_alpha(d_lab, 0.003))
    add_rim_shadow(c, d_lab, 0.018, 0.32)
    draw_glow_disc(c, xa, ys, -0.62 * aspect, 0.24, 0.24, "#54E0DC", "#1E787A", 0.72)
    d_lens = sdf_circle(xa, ys, -0.62 * aspect, 0.24, 0.11)
    composite(c, lit_metal(xa, ys, "#7A848E", "#4A5158", "#B2BCC6", cx=-0.62 * aspect, cy=0.24), sdf_to_alpha(d_lens, 0.005))

    # Center operator keyboard, schematic drafting pad & throttle faders (x ~ -0.02, ys ~ +0.30)
    d_kb = sdf_rrect(x, ys, -0.02, 0.44, 0.32, 0.16, 0.02)
    composite(c, lit_metal(x, y, "#343940", "#22262B", "#4B525A"), sdf_to_alpha(d_kb, 0.003))
    for kx in np.linspace(-0.28, 0.24, 10):
        for ky in (0.37, 0.45, 0.52):
            d_k = sdf_rrect(x, ys, kx, ky, 0.020, 0.024, 0.006)
            composite(c, rgb_hex("#7F8790"), sdf_to_alpha(d_k, 0.003))

    # Row of bay throttle sliders above keyboard (ys ~ +0.10)
    for sx in np.linspace(-0.30, 0.28, 8):
        d_tr = sdf_rrect(x, ys, sx, 0.10, 0.014, 0.12, 0.006)
        composite(c, rgb_hex("#262A2E"), sdf_to_alpha(d_tr, 0.003))
        ky = 0.10 + (((int((sx + 1.0) * 19)) % 5) - 2) * 0.030
        d_kn = sdf_rrect(x, ys, sx, ky, 0.026, 0.030, 0.008)
        composite(c, rgb_hex("#B4BCC4"), sdf_to_alpha(d_kn, 0.003))

    # Right wing: Armored Emergency SCRAM console pod + status LEDs (x ~ +0.66, ys ~ +0.26)
    d_spod = sdf_rrect(x, ys, 0.66, 0.26, 0.18, 0.34, 0.03)
    draw_hazard_bar(c, xa * 0.40, ys, d_spod, stripe_w=0.14)
    d_splate = sdf_rrect(x, ys, 0.66, 0.26, 0.13, 0.24, 0.02)
    composite(c, lit_metal(x, y, "#3A3E44", "#22252A", "#525860"), sdf_to_alpha(d_splate, 0.003))
    d_scram = sdf_circle(xa, ys, 0.66 * aspect, 0.28, 0.18)
    composite(c, lit_metal(xa, ys, "#C03A32", "#701C18", "#EA6258", cx=0.66 * aspect, cy=0.28), sdf_to_alpha(d_scram, 0.005))
    add_rim_shadow(c, d_scram, 0.024, 0.38)

    # Corner status LEDs & rivets
    draw_glow_disc(c, xa, ys, 0.56 * aspect, 0.08, 0.045, "#5AE678", "#228838", 0.90)
    draw_glow_disc(c, xa, ys, 0.66 * aspect, 0.08, 0.045, "#4ADCE0", "#1E7880", 0.90)
    draw_glow_disc(c, xa, ys, 0.76 * aspect, 0.08, 0.045, "#F0B64A", "#8A5E18", 0.90)
    draw_rivets(c, xa, ys, [(-2.20, -0.74), (2.20, -0.74), (-2.20, 0.76), (2.20, 0.76)], r=0.042)
    c[..., 3] *= sdf_to_alpha(d_base, 0.003)
    return finalize_rimworld_sprite(c, out_w, out_h, outline_px_final=4.2)


def gen_metabolic_console_vert(operator_on_left=True):
    """Vertical 2x5 Graphic_Multi for _east (operator left) and _west (operator right)."""
    out_w, out_h = 416, 1024
    w, h = out_w * 2, out_h * 2
    c = make_canvas(w, h)
    x, y = coords(w, h)
    xs = x if operator_on_left else -x
    aspect = out_h / float(out_w)
    ya = y * aspect
    g = grain_field(h, w, seed=532 if operator_on_left else 533)

    d_base = sdf_rrect(xs, y, 0.0, 0.0, 0.84, 0.94, 0.06)
    composite(c, lit_metal(x, y, "#6C7279", "#464B51", "#9097A0", grain=g), sdf_to_alpha(d_base, 0.003))
    add_rim_shadow(c, d_base, 0.032, 0.36)
    add_bevel_highlight(c, x, y, d_base, 0.024, 0.24)

    d_surface = sdf_rrect(xs, y, -0.24, 0.0, 0.46, 0.88, 0.04)
    composite(c, lit_metal(x, y, "#555B62", "#3B4046", "#6E757E", grain=g), sdf_to_alpha(d_surface, 0.003))
    add_rim_shadow(c, d_surface, 0.02, 0.30)

    d_mon_bank = sdf_rrect(xs, y, 0.36, 0.0, 0.34, 0.90, 0.04)
    composite(c, lit_metal(x, y, "#4B5057", "#31353B", "#676E77", grain=g), sdf_to_alpha(d_mon_bank, 0.003))
    add_rim_shadow(c, d_mon_bank, 0.024, 0.36)

    monitors = [
        (-0.66, 0.19, "#245C62", "#4AC6C4"),
        (-0.22, 0.21, "#1F5258", "#5AE0D4"),
        (0.22, 0.21, "#2A583E", "#60DC7E"),
        (0.66, 0.19, "#5E5026", "#D8B04A"),
    ]
    for my, mh, bg_hex, fg_hex in monitors:
        d_scr = sdf_rrect(xs, y, 0.37, my, 0.24, mh, 0.022)
        composite(c, lit_metal(xs, y, bg_hex, "#111D20", fg_hex, cx=0.37, cy=my), sdf_to_alpha(d_scr, 0.003))
        add_rim_shadow(c, d_scr, 0.022, 0.45)
        for b in range(4):
            bx = 0.22 + b * 0.095
            bh = mh * (0.42 + 0.42 * ((b * 5 + int(abs(my) * 13)) % 4) / 3.0)
            d_bar = sdf_rrect(xs, y, bx, my, 0.020, bh, 0.007)
            composite(c, rgb_hex(fg_hex), sdf_to_alpha(d_bar, 0.003) * 0.86)

    # Top wing: R&D specimen holo-pad
    d_lab = sdf_rrect(xs, y, -0.26, -0.62, 0.34, 0.22, 0.03)
    composite(c, lit_metal(x, y, "#434A52", "#2B3036", "#606872", grain=g), sdf_to_alpha(d_lab, 0.003))
    draw_glow_disc(c, xs, ya, -0.24, -0.62 * aspect, 0.24, "#54E0DC", "#1E787A", 0.72)
    d_lens = sdf_circle(xs, ya, -0.24, -0.62 * aspect, 0.11)
    composite(c, lit_metal(xs, ya, "#7A848E", "#4A5158", "#B2BCC6", cx=-0.24, cy=-0.62 * aspect), sdf_to_alpha(d_lens, 0.005))

    # Center keyboard & sliders
    d_kb = sdf_rrect(xs, y, -0.44, -0.02, 0.16, 0.32, 0.02)
    composite(c, lit_metal(x, y, "#343940", "#22262B", "#4B525A"), sdf_to_alpha(d_kb, 0.003))
    for sy in np.linspace(-0.30, 0.28, 8):
        d_tr = sdf_rrect(xs, y, -0.10, sy, 0.12, 0.014, 0.006)
        composite(c, rgb_hex("#262A2E"), sdf_to_alpha(d_tr, 0.003))
        kx = -0.10 + (((int((sy + 1.0) * 19)) % 5) - 2) * 0.030
        d_kn = sdf_rrect(xs, y, kx, sy, 0.030, 0.026, 0.008)
        composite(c, rgb_hex("#B4BCC4"), sdf_to_alpha(d_kn, 0.003))

    # Bottom wing: SCRAM pod
    d_spod = sdf_rrect(xs, y, -0.26, 0.66, 0.34, 0.18, 0.03)
    draw_hazard_bar(c, xs, ya * 0.40, d_spod, stripe_w=0.14)
    d_splate = sdf_rrect(xs, y, -0.26, 0.66, 0.24, 0.13, 0.02)
    composite(c, lit_metal(x, y, "#3A3E44", "#22252A", "#525860"), sdf_to_alpha(d_splate, 0.003))
    d_scram = sdf_circle(xs, ya, -0.28, 0.66 * aspect, 0.18)
    composite(c, lit_metal(xs, ya, "#C03A32", "#701C18", "#EA6258", cx=-0.28, cy=0.66 * aspect), sdf_to_alpha(d_scram, 0.005))
    add_rim_shadow(c, d_scram, 0.024, 0.38)

    draw_rivets(c, xs, ya, [(-0.74, -2.20), (0.74, -2.20), (-0.74, 2.20), (0.74, 2.20)], r=0.042)
    c[..., 3] *= sdf_to_alpha(d_base, 0.003)
    return finalize_rimworld_sprite(c, out_w, out_h, outline_px_final=4.2)


# ===========================================================================
# 1B. 1x1 INLINE SLURRY BOOSTER PUMP (256x256 Graphic_Single — snaps cleanly onto ANY Food Pipe!)
# ===========================================================================
def gen_industrial_slurry_pump():
    out = 256
    s = out * 4
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=540)

    # Compact octagonal heavy steel 1x1 inline pump housing
    d_skid = sdf_oct(x, y, 0.0, 0.0, 0.78, 0.78, 0.16)
    composite(c, lit_metal(x, y, "#656C73", "#42474D", "#88919A", grain=g), sdf_to_alpha(d_skid, 0.004))
    add_rim_shadow(c, d_skid, 0.036, 0.36)
    add_bevel_highlight(c, x, y, d_skid, 0.026, 0.24)

    # 4 recessed cardinal steel pipe coupling ports (matches 1-tile Food Pipes dead-center!)
    for px, py, pw, ph in [(0.0, -0.78, 0.22, 0.10), (0.0, 0.78, 0.22, 0.10), (-0.78, 0.0, 0.10, 0.22), (0.78, 0.0, 0.10, 0.22)]:
        d_port = sdf_rrect(x, y, px, py, pw, ph, 0.025)
        composite(c, lit_metal(x, y, "#9B7C44", "#634D25", "#C4A25E", cx=px, cy=py), sdf_to_alpha(d_port, 0.004))
        add_rim_shadow(c, d_port, 0.018, 0.30)

    # Central pressurized rotary impeller drum + brass pressure collar
    d_drum = sdf_circle(x, y, 0.0, 0.0, 0.50)
    composite(c, lit_metal(x, y, "#78828B", "#4D545C", "#A4AEB8", grain=g), sdf_to_alpha(d_drum, 0.004))
    add_rim_shadow(c, d_drum, 0.034, 0.36)

    d_brass = np.abs(sdf_circle(x, y, 0.0, 0.0, 0.36)) - 0.045
    composite(c, lit_metal(x, y, "#C29A48", "#7E6024", "#E6C06C"), sdf_to_alpha(d_brass, 0.005))

    d_core = sdf_circle(x, y, 0.0, 0.0, 0.27)
    composite(c, lit_metal(x, y, "#3E444A", "#24282C", "#5B636B"), sdf_to_alpha(d_core, 0.004))

    # Impeller cross vanes inside core
    for ang in (0.0, 1.047, 2.094):
        dx, dy = math.cos(ang) * 0.22, math.sin(ang) * 0.22
        d_v = sdf_segment(x, y, -dx, -dy, dx, dy, 0.038)
        composite(c, rgb_hex("#E0B858"), sdf_to_alpha(d_v, 0.005))

    d_hub = sdf_circle(x, y, 0.0, 0.0, 0.095)
    composite(c, lit_metal(x, y, "#9EA8B2", "#626A72", "#CED8E0"), sdf_to_alpha(d_hub, 0.004))

    # Corner power/pressure LEDs & bolts
    draw_glow_disc(c, x, y, -0.50, -0.50, 0.068, "#62E474", "#268434", 0.90)
    draw_glow_disc(c, x, y, 0.50, 0.50, 0.068, "#F2BA4E", "#98681C", 0.90)
    draw_rivets(c, x, y, [(0.52, -0.52), (-0.52, 0.52)], r=0.042)
    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.2)


# ===========================================================================
# 1C. 2x2 PIPED HYDRO-GEL SYNTHESIZER (512x512 Graphic_Single)
# Clean 2x2 twin-vat stainless synthesis unit (NO protruding side stubs —
# Food/VNPE and Stabilizer IV pipes connect seamlessly from ANY edge!).
# Left vat: Medical IV Saline reservoir; Right vat: Nutri-Gel Polymer mixer;
# Center manifold bridge + analog pressure dial; dark recessed bottom bezel
# framing Building_SalineInjector.DrawAt's live gel level bar!
# ===========================================================================
def gen_saline_injector():
    out = 512
    s = out * 2
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=5442)

    # Clean 2x2 clinical stainless laboratory skid chassis (no side pipe protrusions!)
    d_base = sdf_rrect(x, y, 0.0, 0.0, 0.85, 0.85, 0.10)
    composite(c, lit_metal(x, y, "#7C8690", "#4E565E", "#A6B0BA", grain=g), sdf_to_alpha(d_base, 0.004))
    add_rim_shadow(c, d_base, 0.032, 0.34)
    add_bevel_highlight(c, x, y, d_base, 0.024, 0.24)

    # Recessed dark steel equipment deck plate
    d_deck = sdf_rrect(x, y, 0.0, -0.08, 0.72, 0.62, 0.06)
    composite(c, lit_metal(x, y, "#4D545C", "#33383E", "#666F78", grain=g), sdf_to_alpha(d_deck, 0.004))
    add_rim_shadow(c, d_deck, 0.024, 0.36)

    # Left Vat: Medical IV Saline Reservoir (vertical cylindrical glass-windowed tank, cool cyan)
    d_v1_fr = sdf_rrect(x, y, -0.36, -0.10, 0.28, 0.44, 0.16)
    composite(c, cyl_shade(x, -0.36, 0.28, "#8A95A0", "#565F68", "#B8C4D0", grain=g), sdf_to_alpha(d_v1_fr, 0.004))
    add_rim_shadow(c, d_v1_fr, 0.024, 0.34)
    d_v1_liq = sdf_rrect(x, y, -0.36, -0.10, 0.20, 0.34, 0.12)
    composite(c, cyl_shade(x, -0.36, 0.20, "#38B4D4", "#1B6E88", "#88ECFF"), sdf_to_alpha(d_v1_liq, 0.004))
    add_rim_shadow(c, d_v1_liq, 0.022, 0.34)
    # Stainless steel clamp bands across Left Vat
    for by in (-0.34, 0.14):
        d_b = sdf_rrect(x, y, -0.36, by, 0.29, 0.042, 0.015)
        composite(c, lit_metal(x, y, "#78828C", "#4B525A", "#A6B0BA", cx=-0.36, cy=by), sdf_to_alpha(d_b, 0.004))
    # Top stainless reagent filler hatch on Left Vat
    d_hatch = sdf_circle(x, y, -0.36, -0.10, 0.11)
    composite(c, lit_metal(x, y, "#A4B0BC", "#6A747E", "#D6E2EC", cx=-0.36, cy=-0.10), sdf_to_alpha(d_hatch, 0.004))
    add_rim_shadow(c, d_hatch, 0.016, 0.32)

    # Right Vat: Nutri-Gel Polymer Mixing Vessel (bio-aqua gel + visible 4-blade stainless agitator!)
    d_v2_fr = sdf_rrect(x, y, 0.36, -0.10, 0.28, 0.44, 0.16)
    composite(c, cyl_shade(x, 0.36, 0.28, "#8A95A0", "#565F68", "#B8C4D0", grain=g), sdf_to_alpha(d_v2_fr, 0.004))
    add_rim_shadow(c, d_v2_fr, 0.024, 0.34)
    d_v2_liq = sdf_rrect(x, y, 0.36, -0.10, 0.20, 0.34, 0.12)
    composite(c, cyl_shade(x, 0.36, 0.20, "#38C894", "#1B7A5A", "#88F4CC"), sdf_to_alpha(d_v2_liq, 0.004))
    add_rim_shadow(c, d_v2_liq, 0.022, 0.34)
    # 4-blade agitator impeller visible inside the polymer gel vat
    for ang in (0.4, 1.97):
        dx, dy = math.cos(ang) * 0.16, math.sin(ang) * 0.16
        d_imp = sdf_segment(x, y, 0.36 - dx, -0.10 - dy, 0.36 + dx, -0.10 + dy, 0.026)
        composite(c, rgb_hex("#D2DCE4"), sdf_to_alpha(d_imp, 0.004))
    d_hub = sdf_circle(x, y, 0.36, -0.10, 0.075)
    composite(c, lit_metal(x, y, "#9CA6B0", "#5C646E", "#CFD8E2", cx=0.36, cy=-0.10), sdf_to_alpha(d_hub, 0.004))
    for by in (-0.34, 0.14):
        d_b = sdf_rrect(x, y, 0.36, by, 0.29, 0.042, 0.015)
        composite(c, lit_metal(x, y, "#78828C", "#4B525A", "#A6B0BA", cx=0.36, cy=by), sdf_to_alpha(d_b, 0.004))

    # Central stainless steel manifold bridge & crossover pipes linking both vats
    for py in (-0.28, 0.08):
        d_xp = sdf_segment(x, y, -0.18, py, 0.18, py, 0.048)
        composite(c, lit_metal(x, y, "#949FA8", "#5A626B", "#C4CFD8", cx=0.0, cy=py), sdf_to_alpha(d_xp, 0.004))
        add_rim_shadow(c, d_xp, 0.016, 0.30)

    # Center mixing valve & white analog pressure gauge
    d_mid = sdf_rrect(x, y, 0.0, -0.10, 0.13, 0.28, 0.04)
    composite(c, lit_metal(x, y, "#646D76", "#3E444B", "#88929C", grain=g), sdf_to_alpha(d_mid, 0.004))
    add_rim_shadow(c, d_mid, 0.018, 0.34)
    d_dial = sdf_circle(x, y, 0.0, -0.10, 0.095)
    composite(c, rgb_hex("#E6F2F6"), sdf_to_alpha(d_dial, 0.004))
    d_ndl = sdf_segment(x, y, 0.0, -0.10, 0.055, -0.145, 0.016)
    composite(c, rgb_hex("#D24038"), sdf_to_alpha(d_ndl, 0.004))

    # Bottom recessed horizontal gauge bezel (world z = -0.72 on drawSize 2.15 -> sy = +0.670)
    # Intentionally dark & empty so Building_SalineInjector.DrawAt's live gel bar frames inside cleanly!
    d_bez = sdf_rrect(x, y, 0.0, 0.670, 0.58, 0.115, 0.03)
    composite(c, lit_metal(x, y, "#3E444B", "#24282D", "#58606A"), sdf_to_alpha(d_bez, 0.004))
    add_rim_shadow(c, d_bez, 0.016, 0.38)
    d_slot = sdf_rrect(x, y, 0.0, 0.670, 0.52, 0.072, 0.02)
    composite(c, rgb_hex("#14181C"), sdf_to_alpha(d_slot, 0.004))

    # Corner status LEDs & frame bolts
    draw_glow_disc(c, x, y, -0.68, 0.67, 0.048, "#56E8F5", "#1C889C", 0.90)
    draw_glow_disc(c, x, y, 0.68, 0.67, 0.048, "#4EE8A8", "#1E885C", 0.90)
    draw_rivets(c, x, y, [(-0.72, -0.70), (0.72, -0.70), (-0.72, 0.42), (0.72, 0.42)], r=0.028)
    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.6)


# ===========================================================================
# 2. BIOSCANNER ARRAY (1x1 -> 256x256)
# ===========================================================================
def gen_bioscanner_array():
    out = 256
    s = out * 4
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=502)

    # Octagonal pedestal base
    d_base = sdf_oct(x, y, 0.0, 0.05, 0.72, 0.72, 0.22)
    composite(c, lit_metal(x, y, "#6D737A", "#4A4E54", "#9098A0", grain=g), sdf_to_alpha(d_base, 0.005))
    add_rim_shadow(c, d_base, 0.04, 0.34)
    add_bevel_highlight(c, x, y, d_base, 0.03, 0.24)

    # Twin forward curved emitter pincer arms
    for side in (-1.0, 1.0):
        d_arm = sdf_rrect(x, y, side * 0.44, -0.26, 0.14, 0.46, 0.06)
        composite(c, lit_metal(x, y, "#879099", "#5C636B", "#AEB7C0", grain=g), sdf_to_alpha(d_arm, 0.005))
        add_rim_shadow(c, d_arm, 0.03, 0.28)
        d_tip = sdf_rrect(x, y, side * 0.44, -0.60, 0.09, 0.07, 0.02)
        composite(c, rgb_hex("#4AD4CC"), sdf_to_alpha(d_tip, 0.005))

    # Central scanner dome & cyan optical aperture
    d_ring = sdf_circle(x, y, 0.0, 0.06, 0.42)
    composite(c, lit_metal(x, y, "#50565E", "#33383E", "#707882", grain=g), sdf_to_alpha(d_ring, 0.005))
    add_rim_shadow(c, d_ring, 0.03, 0.35)
    draw_glow_disc(c, x, y, 0.0, 0.06, 0.25, "#5CE0D8", "#2B9A94", 0.92)
    d_inner = sdf_circle(x, y, -0.06, 0.0, 0.08)
    composite(c, rgb_hex("#D2FBF8"), sdf_to_alpha(d_inner, 0.008) * 0.55)

    draw_rivets(c, x, y, [(-0.52, 0.52), (0.52, 0.52), (-0.52, -0.42), (0.52, -0.42)], r=0.035)
    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.2)


# ===========================================================================
# 3. TELEMETRY SERVER RACK (1x2 -> 256x512)
# ===========================================================================
def gen_telemetry_server_rack():
    out_w, out_h = 256, 512
    w, h = out_w * 2, out_h * 2
    c = make_canvas(w, h)
    x, y = coords(w, h)
    ya = y * 2.0
    g = grain_field(h, w, seed=503)

    # Tall dark gunmetal server enclosure
    d_cab = sdf_rrect(x, y, 0.0, 0.0, 0.78, 0.88, 0.07)
    composite(c, lit_metal(x, y, "#4D5259", "#30343A", "#6A7078", grain=g), sdf_to_alpha(d_cab, 0.005))
    add_rim_shadow(c, d_cab, 0.035, 0.36)
    add_bevel_highlight(c, x, y, d_cab, 0.025, 0.22)

    # 4 stacked compute blade chassis trays
    for i, cy in enumerate([-0.58, -0.20, 0.18, 0.56]):
        d_tray = sdf_rrect(x, y, 0.0, cy, 0.64, 0.14, 0.025)
        composite(c, lit_metal(x, y, "#646B73", "#464C52", "#828A94", cx=0.0, cy=cy, grain=g), sdf_to_alpha(d_tray, 0.004))
        add_rim_shadow(c, d_tray, 0.02, 0.30)
        # Louver vents
        for vx in [-0.46, -0.32, -0.18, -0.04]:
            d_v = sdf_rrect(x, y, vx, cy, 0.04, 0.08, 0.01)
            composite(c, rgb_hex("#2A2E33"), sdf_to_alpha(d_v, 0.004))
        # Status LED indicators on right side of blade
        led_col = "#4AD8CF" if i % 2 == 0 else "#5AC872"
        d_l1 = sdf_rrect(x, y, 0.24, cy, 0.14, 0.025, 0.008)
        composite(c, rgb_hex(led_col), sdf_to_alpha(d_l1, 0.004) * 0.90)
        d_l2 = sdf_circle(x, ya, 0.48, cy * 2.0, 0.05)
        composite(c, rgb_hex("#D6AE42" if i == 1 else "#4AD8CF"), sdf_to_alpha(d_l2, 0.006))

    draw_rivets(c, x, ya, [(-0.62, -1.62), (0.62, -1.62), (-0.62, 1.62), (0.62, 1.62)], r=0.045)
    return finalize_rimworld_sprite(c, out_w, out_h, outline_px_final=4.2)


# ===========================================================================
# 4 & 5. FLUX ACCUMULATOR & BIOFERRITE VOID-FLUX ACCUMULATOR (2x2 -> 512x512)
# ZERO fake painted fill slits! Features an exact recessed horizontal bezel
# at sy = +0.6727 (world z = -0.74 on drawSize 2.2) framing PipeSystem's live bar!
# ===========================================================================
def gen_flux_accumulator(is_void=False):
    out = 512
    s = out * 2
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=504 if not is_void else 505)

    frame_mid = "#4A3C44" if is_void else "#62686E"
    frame_dk = "#2C2228" if is_void else "#3E4247"
    frame_hi = "#6A5662" if is_void else "#838A92"
    tank_mid = "#594854" if is_void else "#7A828A"
    tank_dk = "#362A32" if is_void else "#4C5258"
    tank_hi = "#7C6776" if is_void else "#A1AAB3"
    glow_core = "#C858E0" if is_void else "#5EE068"
    glow_halo = "#782496" if is_void else "#2E9A38"

    # Heavy reinforced 2x2 base skid
    d_skid = sdf_oct(x, y, 0.0, 0.02, 0.86, 0.86, 0.14)
    composite(c, lit_metal(x, y, frame_mid, frame_dk, frame_hi, grain=g), sdf_to_alpha(d_skid, 0.004))
    add_rim_shadow(c, d_skid, 0.03, 0.35)
    add_bevel_highlight(c, x, y, d_skid, 0.025, 0.22)

    # Twin vertical pressurized containment cylinders (solid armored hulls — NO fake painted bars!)
    for cx in (-0.38, 0.38):
        d_cyl = sdf_rrect(x, y, cx, -0.14, 0.32, 0.56, 0.18)
        composite(c, cyl_shade(x, cx, 0.32, tank_mid, tank_dk, tank_hi, grain=g), sdf_to_alpha(d_cyl, 0.004))
        add_rim_shadow(c, d_cyl, 0.028, 0.34)
        # Magnetic containment bands
        for ry in (-0.42, -0.14, 0.14):
            d_band = sdf_rrect(x, y, cx, ry, 0.34, 0.050, 0.02)
            composite(c, lit_metal(x, y, frame_mid, frame_dk, frame_hi, cx=cx, cy=ry), sdf_to_alpha(d_band, 0.004))
            add_rim_shadow(c, d_band, 0.015, 0.28)
        # Small circular bolted pressure cap on each tank top
        d_cap = sdf_circle(x, y, cx, -0.50, 0.12)
        composite(c, lit_metal(x, y, frame_hi, frame_dk, "#AEB6BE", cx=cx, cy=-0.50), sdf_to_alpha(d_cap, 0.004))
        add_rim_shadow(c, d_cap, 0.018, 0.30)

    # Top collector bridge connecting both cylinders
    d_bridge = sdf_rrect(x, y, 0.0, -0.60, 0.56, 0.12, 0.04)
    composite(c, lit_metal(x, y, frame_hi, frame_mid, "#9FA6AE", grain=g), sdf_to_alpha(d_bridge, 0.004))
    add_rim_shadow(c, d_bridge, 0.02, 0.32)
    draw_glow_disc(c, x, y, 0.0, -0.60, 0.075, glow_core, glow_halo, 0.92)

    # Exact recessed horizontal gauge housing at sy = +0.6727 (matches PipeSystem centerPositionOffset (0,0,-0.74) on 2.2 drawSize!)
    d_bezel = sdf_rrect(x, y, 0.0, 0.6727, 0.60, 0.145, 0.03)
    composite(c, lit_metal(x, y, frame_dk, "#1B1E22", frame_mid, cy=0.6727), sdf_to_alpha(d_bezel, 0.004))
    add_rim_shadow(c, d_bezel, 0.02, 0.42)
    d_slot = sdf_rrect(x, y, 0.0, 0.6727, 0.545, 0.105, 0.015)
    composite(c, rgb_hex("#1B1E22"), sdf_to_alpha(d_slot, 0.004))

    draw_rivets(c, x, y, [(-0.74, -0.66), (0.74, -0.66), (-0.74, 0.67), (0.74, 0.67)], r=0.026)
    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.5)


# ===========================================================================
# 6. EMERGENCY EXHAUST STACK (1x1 -> 256x256)
# ===========================================================================
def gen_emergency_exhaust_stack():
    out = 256
    s = out * 4
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=506)

    # Square flange base
    d_base = sdf_rrect(x, y, 0.0, 0.04, 0.74, 0.74, 0.10)
    composite(c, lit_metal(x, y, "#5B6066", "#3D4146", "#787E86", grain=g), sdf_to_alpha(d_base, 0.005))
    add_rim_shadow(c, d_base, 0.035, 0.35)

    # 4 radial strut ribs
    for ang in (0.785, 2.356):
        dx, dy = math.cos(ang) * 0.68, math.sin(ang) * 0.68
        d_st = sdf_segment(x, y, -dx, -dy, dx, dy, 0.08)
        composite(c, lit_metal(x, y, "#757C84", "#4E535A", "#959DA6"), sdf_to_alpha(d_st, 0.005))

    # Yellow safety collar ring
    d_col = sdf_circle(x, y, 0.0, 0.0, 0.56)
    draw_hazard_bar(c, x, y, d_col, stripe_w=0.16)

    # Inner heavy steel chimney lip & deep dark exhaust bore
    d_rim = sdf_circle(x, y, 0.0, 0.0, 0.46)
    composite(c, lit_metal(x, y, "#7C838B", "#4F555C", "#A4ACB5", grain=g), sdf_to_alpha(d_rim, 0.005))
    add_rim_shadow(c, d_rim, 0.03, 0.35)
    d_bore = sdf_circle(x, y, 0.0, 0.0, 0.30)
    composite(c, lit_metal(x, y, "#222528", "#111315", "#353A3F"), sdf_to_alpha(d_bore, 0.006))
    # Inner baffle cross
    for d_b in [sdf_segment(x, y, -0.26, 0.0, 0.26, 0.0, 0.035), sdf_segment(x, y, 0.0, -0.26, 0.0, 0.26, 0.035)]:
        composite(c, rgb_hex("#484D52"), sdf_to_alpha(d_b, 0.005))

    draw_rivets(c, x, y, [(-0.58, -0.56), (0.58, -0.56), (-0.58, 0.62), (0.58, 0.62)], r=0.04)
    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.2)


# ===========================================================================
# 7. REFRIGERATED DAIRY TANK (2x2 -> 512x512)
# ZERO fake painted volume bar! Features a single recessed horizontal gauge
# bezel at sy = +0.6727 (world z = -0.74 on drawSize 2.2) below the tank!
# ===========================================================================
def gen_dairy_tank():
    out = 512
    s = out * 2
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=507)

    # Chilled steel base pad
    d_base = sdf_rrect(x, y, 0.0, 0.02, 0.85, 0.85, 0.12)
    composite(c, lit_metal(x, y, "#6E7780", "#4B525A", "#8E98A2", grain=g), sdf_to_alpha(d_base, 0.004))
    add_rim_shadow(c, d_base, 0.03, 0.34)
    add_bevel_highlight(c, x, y, d_base, 0.025, 0.22)

    # Subtle cold-blue chiller louver vents along upper left & right shoulders
    for side in (-1.0, 1.0):
        for fy in (-0.58, -0.44, -0.30):
            d_fin = sdf_rrect(x, y, side * 0.68, fy, 0.09, 0.036, 0.012)
            composite(c, lit_metal(x, y, "#5B788E", "#3A5061", "#7E9FB8", cx=side * 0.68, cy=fy), sdf_to_alpha(d_fin, 0.004))

    # Main stainless cylindrical silo vat shifted slightly up (cy = -0.14) to give clean room for front gauge
    d_vat = sdf_circle(x, y, 0.0, -0.14, 0.60)
    composite(c, cyl_shade(x, 0.0, 0.60, "#C2C8CE", "#8B939B", "#E4E9EE", grain=g), sdf_to_alpha(d_vat, 0.004))
    add_rim_shadow(c, d_vat, 0.04, 0.34)
    add_bevel_highlight(c, x, y, d_vat, 0.03, 0.25)

    # Stainless circular bolted top hatch & chill-coil ring (NO fake painted milk bar!)
    d_ring = np.abs(sdf_circle(x, y, 0.0, -0.14, 0.42)) - 0.022
    composite(c, rgb_hex("#7C8690"), sdf_to_alpha(d_ring, 0.005) * 0.70)
    d_hatch = sdf_circle(x, y, -0.14, -0.22, 0.22)
    composite(c, lit_metal(x, y, "#9CA4AC", "#707880", "#C5CDD5", cx=-0.14, cy=-0.22), sdf_to_alpha(d_hatch, 0.004))
    add_rim_shadow(c, d_hatch, 0.024, 0.32)
    # Small rotary temperature pressure dial on top-right of vat
    d_dial = sdf_circle(x, y, 0.26, -0.24, 0.11)
    composite(c, lit_metal(x, y, "#525A62", "#333940", "#76808A", cx=0.26, cy=-0.24), sdf_to_alpha(d_dial, 0.004))
    d_face = sdf_circle(x, y, 0.26, -0.24, 0.072)
    composite(c, rgb_hex("#DCE6EE"), sdf_to_alpha(d_face, 0.004))
    d_ndl = sdf_segment(x, y, 0.26, -0.24, 0.30, -0.28, 0.015)
    composite(c, rgb_hex("#B83E3A"), sdf_to_alpha(d_ndl, 0.004))

    # Exact recessed horizontal live volume gauge bezel at sy = +0.6727 (world z = -0.74 on 2.2 drawSize!)
    d_bezel = sdf_rrect(x, y, 0.0, 0.6727, 0.60, 0.145, 0.03)
    composite(c, lit_metal(x, y, "#4B525A", "#2C3036", "#6D7680", cy=0.6727), sdf_to_alpha(d_bezel, 0.004))
    add_rim_shadow(c, d_bezel, 0.02, 0.42)
    d_slot = sdf_rrect(x, y, 0.0, 0.6727, 0.545, 0.105, 0.015)
    composite(c, rgb_hex("#1D2024"), sdf_to_alpha(d_slot, 0.004))

    draw_rivets(c, x, y, [(-0.72, -0.70), (0.72, -0.70), (-0.72, 0.67), (0.72, 0.67)], r=0.025)
    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.5)


# ===========================================================================
# 8. CENTRAL PHARMA MANIFOLD (2x2 -> 512x512)
# 3 recessed EMPTY dark glass sight-chambers at vx = (-0.50, -0.26, -0.02)
# with top tier-colored caps (T1 Amber, T2 Cyan, T3 Crimson) so live FillableBars
# render cleanly inside each glass chamber with zero double-fill!
# ===========================================================================
def gen_pharma_manifold():
    out = 512
    s = out * 2
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=508)

    # Sterile off-white/grey medical housing
    d_base = sdf_rrect(x, y, 0.0, 0.02, 0.84, 0.84, 0.10)
    composite(c, lit_metal(x, y, "#B9C0C4", "#868E94", "#DCE2E6", grain=g), sdf_to_alpha(d_base, 0.004))
    add_rim_shadow(c, d_base, 0.032, 0.34)
    add_bevel_highlight(c, x, y, d_base, 0.025, 0.24)

    # Dark recessed bay for 3 real-time reagent sight-chambers (T1 / T2 / T3)
    d_rec = sdf_rrect(x, y, -0.26, -0.04, 0.44, 0.64, 0.05)
    composite(c, lit_metal(x, y, "#4B5258", "#32373C", "#656D75"), sdf_to_alpha(d_rec, 0.004))
    add_rim_shadow(c, d_rec, 0.024, 0.36)

    vials = [(-0.50, "#D49E3E"), (-0.26, "#46B8C8"), (-0.02, "#C84A4A")]
    for vx, cap_hex in vials:
        # Empty dark glass tube housing framed for Building_PharmaManifold.DrawAt() live bars
        d_v = sdf_rrect(x, y, vx, -0.04, 0.085, 0.44, 0.03)
        composite(c, rgb_hex("#1D2126"), sdf_to_alpha(d_v, 0.004))
        # Colored tier cap badge above each tube
        d_cap = sdf_rrect(x, y, vx, -0.54, 0.088, 0.065, 0.02)
        composite(c, lit_metal(x, y, cap_hex, "#3A3434", "#FFFFFF", cx=vx, cy=-0.54), sdf_to_alpha(d_cap, 0.004))
        # Bottom brass valve collar
        d_bot = sdf_rrect(x, y, vx, 0.46, 0.088, 0.055, 0.02)
        composite(c, lit_metal(x, y, "#8F7C4C", "#584B2C", "#BFA96E", cx=vx, cy=0.46), sdf_to_alpha(d_bot, 0.004))

    # Right-side stainless mixing centrifuge drum + medical cross status LED
    d_drum = sdf_circle(x, y, 0.44, -0.18, 0.28)
    composite(c, lit_metal(x, y, "#7F8992", "#555D64", "#A6B0B9", cx=0.44, cy=-0.18, grain=g), sdf_to_alpha(d_drum, 0.004))
    add_rim_shadow(c, d_drum, 0.025, 0.32)
    draw_glow_disc(c, x, y, 0.44, -0.18, 0.11, "#52DCE6", "#2B8E98", 0.90)

    # Lower IV output valve bar
    d_bar = sdf_rrect(x, y, 0.44, 0.38, 0.26, 0.22, 0.04)
    composite(c, lit_metal(x, y, "#656D74", "#454B51", "#858E96"), sdf_to_alpha(d_bar, 0.004))
    for kx in (0.30, 0.44, 0.58):
        d_k = sdf_circle(x, y, kx, 0.38, 0.055)
        composite(c, rgb_hex("#B89852"), sdf_to_alpha(d_k, 0.004))

    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.5)


# ===========================================================================
# 9. FLUX SIPHON (1x1 -> 256x256)
# ===========================================================================
def gen_flux_siphon():
    out = 256
    s = out * 4
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=509)

    d_base = sdf_rrect(x, y, 0.0, 0.04, 0.72, 0.72, 0.12)
    composite(c, lit_metal(x, y, "#5B6268", "#3B4045", "#7B848C", grain=g), sdf_to_alpha(d_base, 0.005))
    add_rim_shadow(c, d_base, 0.035, 0.34)

    # Ribbed radiation collector scoop fins on top half
    for fy in (-0.42, -0.24, -0.06):
        d_fin = sdf_rrect(x, y, 0.0, fy, 0.54, 0.055, 0.02)
        composite(c, lit_metal(x, y, "#88919A", "#5D656D", "#AEB7C0"), sdf_to_alpha(d_fin, 0.005))

    # Central turbine intake dome + glowing green intake core
    d_hub = sdf_circle(x, y, 0.0, 0.26, 0.34)
    composite(c, lit_metal(x, y, "#6C737B", "#464B52", "#9098A2", grain=g), sdf_to_alpha(d_hub, 0.005))
    add_rim_shadow(c, d_hub, 0.025, 0.34)
    draw_glow_disc(c, x, y, 0.0, 0.26, 0.16, "#5CE06A", "#2A8F34", 0.92)

    draw_rivets(c, x, y, [(-0.56, -0.56), (0.56, -0.56), (-0.56, 0.60), (0.56, 0.60)], r=0.038)
    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.2)


# ===========================================================================
# 10 & 11. BATCH & INLINE FOOD IRRADIATORS (2x1 -> 512x256)
# ===========================================================================
def gen_food_irradiator(inline=False):
    out_w, out_h = 512, 256
    w, h = out_w * 2, out_h * 2
    c = make_canvas(w, h)
    x, y = coords(w, h)
    xa = x * 2.0
    g = grain_field(h, w, seed=510 if not inline else 511)

    d_base = sdf_rrect(x, y, 0.0, 0.04, 0.88, 0.72, 0.08)
    composite(c, lit_metal(x, y, "#7A828A", "#545B62", "#9EA6AE", grain=g), sdf_to_alpha(d_base, 0.004))
    add_rim_shadow(c, d_base, 0.03, 0.34)
    add_bevel_highlight(c, x, y, d_base, 0.025, 0.22)

    if not inline:
        # Batch Kitchen Cabinet: recessed lead-glass chamber on left + control dial on right
        d_ch = sdf_rrect(x, y, -0.22, 0.02, 0.50, 0.52, 0.05)
        composite(c, lit_metal(x, y, "#2D4234", "#18261D", "#4D7856"), sdf_to_alpha(d_ch, 0.004))
        add_rim_shadow(c, d_ch, 0.03, 0.42)
        # Glowing tray inside chamber
        d_tray = sdf_rrect(x, y, -0.22, 0.04, 0.32, 0.28, 0.03)
        composite(c, lit_metal(x, y, "#64CC72", "#3A8244", "#98EA9F"), sdf_to_alpha(d_tray, 0.005) * 0.75)
        # Right control panel
        d_pan = sdf_rrect(x, y, 0.58, 0.02, 0.20, 0.52, 0.03)
        composite(c, lit_metal(x, y, "#50565D", "#363B40", "#6D747D"), sdf_to_alpha(d_pan, 0.004))
        d_dial = sdf_circle(xa, y, 1.16, -0.18, 0.16)
        composite(c, rgb_hex("#9DA5AE"), sdf_to_alpha(d_dial, 0.005))
        draw_glow_disc(c, xa, y, 1.16, 0.24, 0.09, "#5EE068", "#2B8A35", 0.90)
    else:
        # Inline Pipe Barrel: left & right pipe flanges + horizontal ribbed sleeve + cream-green window
        for sx in (-0.80, 0.80):
            d_fl = sdf_rrect(x, y, sx, 0.04, 0.10, 0.48, 0.03)
            composite(c, lit_metal(x, y, "#5A6068", "#3B4046", "#7A828C", cx=sx), sdf_to_alpha(d_fl, 0.004))
        d_bar = sdf_rrect(x, y, 0.0, 0.04, 0.68, 0.46, 0.10)
        composite(c, cyl_shade(y, 0.04, 0.46, "#889199", "#5B636B", "#B0B9C2", grain=g), sdf_to_alpha(d_bar, 0.004))
        add_rim_shadow(c, d_bar, 0.025, 0.34)
        for rx in (-0.42, 0.42):
            d_rib = sdf_rrect(x, y, rx, 0.04, 0.05, 0.50, 0.02)
            composite(c, rgb_hex("#4B5158"), sdf_to_alpha(d_rib, 0.004))
        d_win = sdf_rrect(x, y, 0.0, 0.04, 0.30, 0.18, 0.05)
        composite(c, lit_metal(x, y, "#9FE48E", "#58A652", "#DDF7CE"), sdf_to_alpha(d_win, 0.005))

    return finalize_rimworld_sprite(c, out_w, out_h, outline_px_final=4.0)


# ===========================================================================
# 12. KILLBOX FLUX VENT (1x1 -> 256x256)
# ===========================================================================
def gen_killbox_flux_vent():
    out = 256
    s = out * 4
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=512)

    d_frame = sdf_rrect(x, y, 0.0, 0.0, 0.80, 0.80, 0.08)
    composite(c, lit_metal(x, y, "#5A5F66", "#3D4146", "#787F88", grain=g), sdf_to_alpha(d_frame, 0.005))
    add_rim_shadow(c, d_frame, 0.035, 0.35)

    # Dark glowing interior vent pit
    d_pit = sdf_rrect(x, y, 0.0, 0.0, 0.62, 0.62, 0.05)
    composite(c, lit_metal(x, y, "#244A2D", "#122416", "#3E8C4A"), sdf_to_alpha(d_pit, 0.005))

    # 5 heavy horizontal louver slats
    for ly in (-0.44, -0.22, 0.0, 0.22, 0.44):
        d_sl = sdf_rrect(x, y, 0.0, ly, 0.60, 0.055, 0.015)
        composite(c, lit_metal(x, y, "#757C84", "#4D535A", "#98A0AA", cy=ly), sdf_to_alpha(d_sl, 0.004))

    draw_rivets(c, x, y, [(-0.68, -0.68), (0.68, -0.68), (-0.68, 0.68), (0.68, 0.68)], r=0.04)
    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.0)


# ===========================================================================
# 13. FLUX BEAM EMITTER TURRET (2x2 -> 512x512)
# ===========================================================================
def gen_flux_beam_emitter():
    out = 512
    s = out * 2
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=513)

    # Octagonal armored turret mount
    d_base = sdf_oct(x, y, 0.0, 0.06, 0.84, 0.82, 0.24)
    composite(c, lit_metal(x, y, "#575D64", "#393E44", "#767E87", grain=g), sdf_to_alpha(d_base, 0.004))
    add_rim_shadow(c, d_base, 0.035, 0.36)

    # Circular turret ring
    d_ring = sdf_circle(x, y, 0.0, 0.04, 0.62)
    composite(c, lit_metal(x, y, "#6D757D", "#4A5057", "#9098A2", grain=g), sdf_to_alpha(d_ring, 0.004))
    add_rim_shadow(c, d_ring, 0.03, 0.34)

    # Twin side capacitor pods
    for sx in (-0.42, 0.42):
        d_pod = sdf_rrect(x, y, sx, 0.14, 0.16, 0.38, 0.06)
        composite(c, cyl_shade(x, sx, 0.16, "#7A848E", "#525A62", "#A2ACB6", grain=g), sdf_to_alpha(d_pod, 0.004))
        add_rim_shadow(c, d_pod, 0.02, 0.32)

    # Forward focusing emitter barrel & copper coil rings
    d_bar = sdf_rrect(x, y, 0.0, -0.26, 0.22, 0.50, 0.06)
    composite(c, cyl_shade(x, 0.0, 0.22, "#636B73", "#40464C", "#88919B", grain=g), sdf_to_alpha(d_bar, 0.004))
    for cy in (-0.48, -0.28, -0.08):
        d_coil = sdf_rrect(x, y, 0.0, cy, 0.26, 0.045, 0.015)
        composite(c, lit_metal(x, y, "#A67C52", "#6E4F32", "#CCA276", cy=cy), sdf_to_alpha(d_coil, 0.004))

    # Glowing green emitter aperture lens
    draw_glow_disc(c, x, y, 0.0, -0.68, 0.14, "#6CF078", "#2B9A38", 0.96)
    draw_rivets(c, x, y, [(-0.62, -0.50), (0.62, -0.50), (-0.62, 0.62), (0.62, 0.62)], r=0.028)
    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.5)


# ===========================================================================
# 14. ANDROID HULL-SATURATION BOOTH (2x2 -> 512x512)
# ===========================================================================
def gen_carrier_booth():
    out = 512
    s = out * 2
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=514)

    # Outer 2x2 chamber shell
    d_out = sdf_rrect(x, y, 0.0, 0.0, 0.86, 0.86, 0.08)
    composite(c, lit_metal(x, y, "#5B6168", "#3B4046", "#7A828B", grain=g), sdf_to_alpha(d_out, 0.004))
    add_rim_shadow(c, d_out, 0.032, 0.35)

    # Recessed grated standing pad open toward bottom (interaction cell)
    d_pad = sdf_rrect(x, y, 0.0, 0.10, 0.56, 0.64, 0.05)
    composite(c, lit_metal(x, y, "#363B40", "#22262A", "#4C535A"), sdf_to_alpha(d_pad, 0.004))
    add_rim_shadow(c, d_pad, 0.028, 0.42)
    for gy in np.linspace(-0.40, 0.58, 7):
        d_gr = sdf_rrect(x, y, 0.0, gy, 0.50, 0.025, 0.008)
        composite(c, rgb_hex("#4E555D"), sdf_to_alpha(d_gr, 0.004))

    # Left & right glowing emitter nozzle rails spraying the hull
    for sx in (-0.68, 0.68):
        d_rail = sdf_rrect(x, y, sx, 0.04, 0.10, 0.56, 0.03)
        composite(c, lit_metal(x, y, "#757D86", "#4F565E", "#99A2AC", cx=sx), sdf_to_alpha(d_rail, 0.004))
        for ny in (-0.30, 0.04, 0.38):
            draw_glow_disc(c, x, y, sx - np.sign(sx) * 0.07, ny, 0.06, "#62E672", "#2C9638", 0.90)

    # Top hazard header + beacon
    d_top = sdf_rrect(x, y, 0.0, -0.68, 0.72, 0.10, 0.025)
    draw_hazard_bar(c, x, y, d_top, stripe_w=0.14)
    draw_glow_disc(c, x, y, 0.0, -0.68, 0.07, "#6CF078", "#2B9A38", 0.95)

    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.5)


# ===========================================================================
# 15. FLUX GROW LAMP (1x1 -> 256x256)
# ===========================================================================
def gen_flux_grow_lamp():
    out = 256
    s = out * 4
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=515)

    # 3 subtle tripod feet
    for ang in (math.pi / 2, math.pi / 2 + 2.094, math.pi / 2 + 4.188):
        d_leg = sdf_segment(x, y, 0.0, 0.0, math.cos(ang) * 0.74, math.sin(ang) * 0.74, 0.08)
        composite(c, lit_metal(x, y, "#5B6066", "#3A3E44", "#7C828B"), sdf_to_alpha(d_leg, 0.005))

    # Brushed aluminum reflector dome
    d_dome = sdf_circle(x, y, 0.0, 0.0, 0.62)
    composite(c, lit_metal(x, y, "#9FA7B0", "#6C737C", "#CDD5DE", grain=g), sdf_to_alpha(d_dome, 0.005))
    add_rim_shadow(c, d_dome, 0.035, 0.35)

    # Emerald Gluttonium flux halo ring around warm-white sunlamp bulb
    d_halo = np.abs(sdf_circle(x, y, 0.0, 0.0, 0.40)) - 0.06
    composite(c, rgb_hex("#5EE06C"), sdf_to_alpha(d_halo, 0.008) * 0.92)
    draw_glow_disc(c, x, y, 0.0, 0.0, 0.24, "#FFF8D8", "#E6DC9C", 0.98)

    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.2)


# ===========================================================================
# 16. 4x4 LINKED PIPE ATLASES + MENU ICONS + VALVES
# Matches RimWorld exact bitmask: row = 3 - (mask // 4), col = mask % 4
# Bits: N=1 (up, y<0), E=2 (right, x>0), S=4 (down, y>0), W=8 (left, x<0)
# ===========================================================================
def render_pipe_tile(tile_px, mask, base_hex, dark_hex, hi_hex, stripe_hex):
    s = tile_px * 2
    c = make_canvas(s, s)
    x, y = coords(s, s)
    pr = 0.24  # pipe half-width in [-1, 1]

    has_n = bool(mask & 1)
    has_e = bool(mask & 2)
    has_s = bool(mask & 4)
    has_w = bool(mask & 8)
    deg = int(has_n) + int(has_e) + int(has_s) + int(has_w)

    # Union SDF of connected pipe segments
    d = np.full_like(x, 10.0)
    if deg == 0:
        d = np.minimum(d, sdf_rrect(x, y, 0.0, 0.0, 0.56, pr, 0.06))
    else:
        if has_n:
            d = np.minimum(d, sdf_segment(x, y, 0.0, 0.0, 0.0, -1.05, pr))
        if has_s:
            d = np.minimum(d, sdf_segment(x, y, 0.0, 0.0, 0.0, 1.05, pr))
        if has_e:
            d = np.minimum(d, sdf_segment(x, y, 0.0, 0.0, 1.05, 0.0, pr))
        if has_w:
            d = np.minimum(d, sdf_segment(x, y, 0.0, 0.0, -1.05, 0.0, pr))

    # Cylindrical shading along dominant direction
    horiz_col = cyl_shade(y, 0.0, pr, base_hex, dark_hex, hi_hex)
    vert_col = cyl_shade(x, 0.0, pr, base_hex, dark_hex, hi_hex)
    # Blend cleanly: vertical where |y| > |x|
    is_vert = smoothstep(-0.08, 0.08, np.abs(y) - np.abs(x))[..., None]
    pipe_col = horiz_col * (1.0 - is_vert) + vert_col * is_vert

    composite(c, pipe_col, sdf_to_alpha(d, 0.008))
    add_rim_shadow(c, d, 0.05, 0.42)

    # Subtle colored stripe along centerline of pipe
    d_st = np.full_like(x, 10.0)
    sr = 0.055
    if deg == 0:
        d_st = np.minimum(d_st, sdf_rrect(x, y, 0.0, 0.0, 0.44, sr, 0.02))
    else:
        if has_n: d_st = np.minimum(d_st, sdf_segment(x, y, 0.0, 0.0, 0.0, -1.05, sr))
        if has_s: d_st = np.minimum(d_st, sdf_segment(x, y, 0.0, 0.0, 0.0, 1.05, sr))
        if has_e: d_st = np.minimum(d_st, sdf_segment(x, y, 0.0, 0.0, 1.05, 0.0, sr))
        if has_w: d_st = np.minimum(d_st, sdf_segment(x, y, 0.0, 0.0, -1.05, 0.0, sr))
    composite(c, rgb_hex(stripe_hex), sdf_to_alpha(d_st, 0.008) * 0.85)

    # Bolted collar hub on T-junctions & 4-way crosses (just like FoodPipe_Atlas!)
    if deg >= 3:
        d_hub = sdf_rrect(x, y, 0.0, 0.0, 0.34, 0.34, 0.06)
        composite(c, lit_metal(x, y, base_hex, dark_hex, hi_hex), sdf_to_alpha(d_hub, 0.008))
        add_rim_shadow(c, d_hub, 0.04, 0.38)
        d_dot = sdf_circle(x, y, 0.0, 0.0, 0.11)
        composite(c, rgb_hex(stripe_hex), sdf_to_alpha(d_dot, 0.008))

    # Crisp dark border on pipe edges
    out_u8 = np.clip(c * 255.0, 0, 255).astype(np.uint8)
    return Image.fromarray(out_u8, mode="RGBA").resize((tile_px, tile_px), Image.LANCZOS)


def gen_pipe_set(prefix, base_hex, dark_hex, hi_hex, stripe_hex, make_valve=False):
    tile_px = 128
    atlas = Image.new("RGBA", (tile_px * 4, tile_px * 4), (0, 0, 0, 0))
    for mask in range(16):
        tile = render_pipe_tile(tile_px, mask, base_hex, dark_hex, hi_hex, stripe_hex)
        row = 3 - (mask // 4)
        col = mask % 4
        atlas.paste(tile, (col * tile_px, row * tile_px))
    save_tex(atlas, f"1.6/Textures/Things/Building/Complex/Pipes/{prefix}_Atlas.png")

    # Menu icon (clean diagonal elbow + flange)
    out = 256
    s = out * 2
    c = make_canvas(s, s)
    x, y = coords(s, s)
    d_p = np.minimum(sdf_segment(x, y, -0.70, 0.15, 0.10, 0.15, 0.22), sdf_segment(x, y, 0.10, 0.15, 0.10, -0.68, 0.22))
    composite(c, lit_metal(x, y, base_hex, dark_hex, hi_hex), sdf_to_alpha(d_p, 0.006))
    add_rim_shadow(c, d_p, 0.04, 0.35)
    d_s = np.minimum(sdf_segment(x, y, -0.68, 0.15, 0.10, 0.15, 0.06), sdf_segment(x, y, 0.10, 0.15, 0.10, -0.66, 0.06))
    composite(c, rgb_hex(stripe_hex), sdf_to_alpha(d_s, 0.006) * 0.90)
    d_hub = sdf_rrect(x, y, 0.10, 0.15, 0.30, 0.30, 0.06)
    composite(c, lit_metal(x, y, hi_hex, base_hex, "#C8D0D8", cx=0.10, cy=0.15), sdf_to_alpha(d_hub, 0.006))
    save_tex(finalize_rimworld_sprite(c, out, out, outline_px_final=4.2), f"1.6/Textures/Things/Building/Complex/Pipes/{prefix}_MenuIcon.png")

    if make_valve:
        vc = make_canvas(s, s)
        d_body = sdf_rrect(x, y, 0.0, 0.0, 0.56, 0.56, 0.12)
        composite(vc, lit_metal(x, y, base_hex, dark_hex, hi_hex), sdf_to_alpha(d_body, 0.006))
        add_rim_shadow(vc, d_body, 0.04, 0.35)
        # Round valve handwheel
        d_whl = np.abs(sdf_circle(x, y, 0.0, 0.0, 0.38)) - 0.075
        composite(vc, lit_metal(x, y, stripe_hex, dark_hex, "#FFFFFF"), sdf_to_alpha(d_whl, 0.006))
        for ang in (0.0, 1.5708):
            dx, dy = math.cos(ang) * 0.36, math.sin(ang) * 0.36
            d_sp = sdf_segment(x, y, -dx, -dy, dx, dy, 0.05)
            composite(vc, rgb_hex(stripe_hex), sdf_to_alpha(d_sp, 0.006))
        d_nut = sdf_circle(x, y, 0.0, 0.0, 0.12)
        composite(vc, rgb_hex("#383C42"), sdf_to_alpha(d_nut, 0.006))
        vname = prefix.replace("Pipe", "Valve")
        save_tex(finalize_rimworld_sprite(vc, out, out, outline_px_final=4.2), f"1.6/Textures/Things/Building/Complex/Pipes/{vname}.png")


# ===========================================================================
# 17. IRRADIATED RATION ITEM (256x256)
# ===========================================================================
def gen_irradiated_ration():
    out = 256
    s = out * 4
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=517)

    # RimWorld-style metal ration tray
    d_tray = sdf_rrect(x, y, 0.0, 0.04, 0.68, 0.52, 0.10)
    composite(c, lit_metal(x, y, "#889199", "#5D646B", "#B2BAC2", grain=g), sdf_to_alpha(d_tray, 0.005))
    add_rim_shadow(c, d_tray, 0.04, 0.34)

    # Glowing dense nutrient block + side gelatin cup
    d_m1 = sdf_rrect(x, y, -0.20, 0.04, 0.30, 0.32, 0.06)
    composite(c, lit_metal(x, y, "#96C46A", "#5C853C", "#C5EA9A", cx=-0.20), sdf_to_alpha(d_m1, 0.005))
    add_rim_shadow(c, d_m1, 0.025, 0.30)

    d_m2 = sdf_circle(x, y, 0.34, 0.04, 0.22)
    composite(c, lit_metal(x, y, "#D4BA62", "#9A8036", "#F0DC8A", cx=0.34), sdf_to_alpha(d_m2, 0.005))
    add_rim_shadow(c, d_m2, 0.025, 0.30)
    draw_glow_disc(c, x, y, -0.20, 0.04, 0.11, "#72F084", "#329A42", 0.55)

    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.2)


# ===========================================================================
# 18. RIMATOMICS TIER 1, TIER 2 & TIER 3 REACTORS (MATHEMATICALLY ALIGNED!)
# Exact formula: sx = (ox * drawScale) / (drawSize / 2), sy = -(oz * drawScale) / (drawSize / 2)
# with drawOffset = 0f on ALL three cores!
# ===========================================================================
def gen_rima_tier1_reactor():
    """Tier 1 Isotope Flux Core (3x3, drawSize=3.15 -> half=1.575, drawScale=0.50, 5 slots)."""
    out = 512
    s = out * 2
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=5171)

    step = 0.50 / 1.575  # = 0.31746 exact normalized pixel spacing!

    # Heavy 3x3 octagonal Rimatomics steel containment base
    d_deck = sdf_oct(x, y, 0.0, 0.0, 0.90, 0.90, 0.16)
    composite(c, lit_metal(x, y, "#5E656C", "#3E4348", "#808890", grain=g), sdf_to_alpha(d_deck, 0.004))
    add_rim_shadow(c, d_deck, 0.035, 0.36)
    add_bevel_highlight(c, x, y, d_deck, 0.025, 0.22)

    # Top-right & bottom-right hazard warning plates (leaving top-left for IDlabel & bottom-left for LEDs!)
    for sx, sy in [(0.64, -0.64), (0.64, 0.64)]:
        d_hp = sdf_rrect(x, y, sx, sy, 0.13, 0.13, 0.02)
        draw_hazard_bar(c, x, y, d_hp, stripe_w=0.10)

    # Bottom-left recessed Rimatomics status LED bezel (ledbig at (-1.18/1.575, +1.18/1.575) = (-0.749, +0.749))
    d_lpad = sdf_circle(x, y, -1.18 / 1.575, 1.18 / 1.575, 0.125)
    composite(c, lit_metal(x, y, "#34393E", "#1C1F22", "#4E555C"), sdf_to_alpha(d_lpad, 0.005))
    add_rim_shadow(c, d_lpad, 0.018, 0.40)

    # Circular heavy reactor pressure collar & dark recessed 5-slot well
    d_fl = sdf_circle(x, y, 0.0, 0.0, 0.72)
    composite(c, lit_metal(x, y, "#757E87", "#4D535B", "#9AA4AE", grain=g), sdf_to_alpha(d_fl, 0.004))
    add_rim_shadow(c, d_fl, 0.032, 0.35)

    d_well = sdf_circle(x, y, 0.0, 0.0, 0.56)
    composite(c, lit_metal(x, y, "#233630", "#111E1A", "#38564B"), sdf_to_alpha(d_well, 0.004))
    add_rim_shadow(c, d_well, 0.035, 0.45)

    # Subtle glowing emerald ring linking the 4 outer channels
    d_cring = np.abs(sdf_circle(x, y, 0.0, 0.0, step)) - 0.024
    composite(c, rgb_hex("#4CE088"), sdf_to_alpha(d_cring, 0.008) * 0.72)

    # EXACT 5 Rimatomics fuel channel sockets (ox^2 + oz^2 <= 1)
    for ox, oz in [(0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)]:
        cx, cy = ox * step, -oz * step
        d_ring = sdf_circle(x, y, cx, cy, 0.095)
        composite(c, lit_metal(x, y, "#505860", "#2F343A", "#727C86", cx=cx, cy=cy), sdf_to_alpha(d_ring, 0.005))
        draw_glow_disc(c, x, y, cx, cy, 0.068, "#5AF09A", "#268C52", 0.78)
        d_bore = sdf_circle(x, y, cx, cy, 0.044)
        composite(c, rgb_hex("#1A2220"), sdf_to_alpha(d_bore, 0.005))

    pts = [(math.cos(a) * 0.64, math.sin(a) * 0.64) for a in np.linspace(0, 2 * math.pi, 12, endpoint=False)]
    draw_rivets(c, x, y, pts, r=0.026)
    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.8)


def gen_breeder_reactor():
    """Tier 2 Breeder Flux Core (5x5, drawSize=5.1 -> half=2.55, drawScale=0.58, 13 slots)."""
    out = 512
    s = out * 2
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=518)

    step = 0.58 / 2.55  # = 0.22745 exact normalized pixel spacing!

    # Heavy concrete-and-steel 5x5 Rimatomics base deck
    d_deck = sdf_oct(x, y, 0.0, 0.0, 0.90, 0.90, 0.16)
    composite(c, lit_metal(x, y, "#5B6066", "#3C4045", "#7B828A", grain=g), sdf_to_alpha(d_deck, 0.004))
    add_rim_shadow(c, d_deck, 0.035, 0.36)
    add_bevel_highlight(c, x, y, d_deck, 0.025, 0.22)

    # Corner hazard plates on right side ONLY (leaving top-left for IDlabel & bottom-left for LEDs!)
    for sx, sy in [(0.65, -0.65), (0.65, 0.65)]:
        d_hp = sdf_rrect(x, y, sx, sy, 0.12, 0.12, 0.02)
        draw_hazard_bar(c, x, y, d_hp, stripe_w=0.10)

    # Bottom-left recessed status LED bezel matching ledbig (-1.90/2.55, +1.90/2.55)
    d_lpad = sdf_circle(x, y, -1.90 / 2.55, 1.90 / 2.55, 0.105)
    composite(c, lit_metal(x, y, "#34393E", "#1C1F22", "#4E555C"), sdf_to_alpha(d_lpad, 0.005))
    add_rim_shadow(c, d_lpad, 0.018, 0.40)

    # Outer heavy breeder pressure flange ring
    d_fl = sdf_circle(x, y, 0.0, 0.0, 0.74)
    composite(c, lit_metal(x, y, "#757D85", "#4D535A", "#9BA4AD", grain=g), sdf_to_alpha(d_fl, 0.004))
    add_rim_shadow(c, d_fl, 0.032, 0.35)

    # Recessed dark reactor core well (radius 0.60 encloses all 13 sockets cleanly!)
    d_well = sdf_circle(x, y, 0.0, 0.0, 0.60)
    composite(c, lit_metal(x, y, "#293430", "#161E1B", "#3E524A"), sdf_to_alpha(d_well, 0.004))
    add_rim_shadow(c, d_well, 0.035, 0.45)

    # Outer breeder violet halo ring (radius 2*step) & inner green ring (radius step)
    d_bring = np.abs(sdf_circle(x, y, 0.0, 0.0, 2.0 * step)) - 0.026
    composite(c, rgb_hex("#9E4AC8"), sdf_to_alpha(d_bring, 0.008) * 0.68)
    d_cring = np.abs(sdf_circle(x, y, 0.0, 0.0, step)) - 0.022
    composite(c, rgb_hex("#52DC6C"), sdf_to_alpha(d_cring, 0.008) * 0.75)

    # EXACT 13 Rimatomics fuel channel sockets (ox^2 + oz^2 <= 4)
    for ox in range(-2, 3):
        for oz in range(-2, 3):
            if ox * ox + oz * oz > 4:
                continue
            cx, cy = ox * step, -oz * step
            is_outer = (ox * ox + oz * oz) >= 2
            d_s = sdf_circle(x, y, cx, cy, 0.072)
            composite(c, lit_metal(x, y, "#4B525A", "#2B3036", "#6D7680", cx=cx, cy=cy), sdf_to_alpha(d_s, 0.005))
            draw_glow_disc(c, x, y, cx, cy, 0.052, "#C462EC" if is_outer else "#62EB78", "#6B248A" if is_outer else "#2A8C38", 0.80)
            d_b = sdf_circle(x, y, cx, cy, 0.033)
            composite(c, rgb_hex("#1A1E22"), sdf_to_alpha(d_b, 0.005))

    pts = [(math.cos(a) * 0.67, math.sin(a) * 0.67) for a in np.linspace(0, 2 * math.pi, 16, endpoint=False)]
    draw_rivets(c, x, y, pts, r=0.022)
    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.8)


def gen_maw_core_reactor():
    """Tier 3 Maw-Core Void Reactor (5x5, drawSize=5.2 -> half=2.60, drawScale=0.58, 21 slots)."""
    out = 512
    s = out * 2
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=519)

    step = 0.58 / 2.60  # = 0.22308 exact normalized pixel spacing! (outermost r=sqrt(5)*step=0.4988!)

    # Dark Bioferrite octagonal containment armor (5x5 Anomaly titan)
    d_deck = sdf_oct(x, y, 0.0, 0.0, 0.90, 0.90, 0.18)
    composite(c, lit_metal(x, y, "#3D3239", "#241C21", "#5C4C56", grain=g), sdf_to_alpha(d_deck, 0.004))
    add_rim_shadow(c, d_deck, 0.035, 0.40)
    add_bevel_highlight(c, x, y, d_deck, 0.025, 0.22)

    # Bottom-left recessed Bioferrite status LED bezel matching ledbig (-1.94/2.60, +1.94/2.60)
    d_lpad = sdf_circle(x, y, -1.94 / 2.60, 1.94 / 2.60, 0.105)
    composite(c, lit_metal(x, y, "#2E252B", "#181216", "#4B3C46"), sdf_to_alpha(d_lpad, 0.005))
    add_rim_shadow(c, d_lpad, 0.018, 0.40)

    # 8 heavy clamped bioferrite ribs radiating cleanly around cavity
    for ang in np.linspace(0, 2 * math.pi, 8, endpoint=False):
        d_rib = sdf_segment(x, y, math.cos(ang) * 0.62, math.sin(ang) * 0.62, math.cos(ang) * 0.80, math.sin(ang) * 0.80, 0.056)
        composite(c, lit_metal(x, y, "#6D5B66", "#463942", "#907A88"), sdf_to_alpha(d_rib, 0.004))

    # Deep organic-void core cavity (radius 0.66 encloses ALL 21 sockets cleanly with room to spare!)
    d_cav = sdf_circle(x, y, 0.0, 0.0, 0.66)
    composite(c, lit_metal(x, y, "#4D1E3B", "#260D1D", "#78325C"), sdf_to_alpha(d_cav, 0.005))
    add_rim_shadow(c, d_cav, 0.045, 0.50)

    # Luminous crimson-violet maw inner glow + structural bioferrite collar OUTSIDE all 21 sockets (r=0.59)
    draw_glow_disc(c, x, y, 0.0, 0.0, 0.48, "#B83EC8", "#68186E", 0.52)
    d_ring = np.abs(sdf_circle(x, y, 0.0, 0.0, 0.595)) - 0.028
    composite(c, rgb_hex("#5A4954"), sdf_to_alpha(d_ring, 0.006))

    # EXACT 21 Rimatomics fuel channel sockets (ox^2 + oz^2 <= 5) at (ox*step, -oz*step)!
    for ox in range(-2, 3):
        for oz in range(-2, 3):
            if ox * ox + oz * oz > 5:
                continue
            cx, cy = ox * step, -oz * step
            d_s = sdf_circle(x, y, cx, cy, 0.068)
            composite(c, lit_metal(x, y, "#4A3A44", "#281E24", "#6B5563", cx=cx, cy=cy), sdf_to_alpha(d_s, 0.005))
            draw_glow_disc(c, x, y, cx, cy, 0.049, "#E46AF4", "#86229A", 0.82)
            d_b = sdf_circle(x, y, cx, cy, 0.032)
            composite(c, rgb_hex("#1A1218"), sdf_to_alpha(d_b, 0.005))

    # Clip any faint Gaussian glow tail strictly inside the Bioferrite octagon deck!
    c[..., 3] *= sdf_to_alpha(d_deck, 0.004)
    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.8)


# ===========================================================================
# 19. VOID-GLUTTONIUM FUEL ROD, PUNISHER SABOT, MORTAR SHELL & PROJECTILES
# ===========================================================================
def gen_void_fuel_rod():
    out = 256
    s = out * 4
    c = make_canvas(s, s)
    x, y = coords(s, s)
    # Rotate coordinates 45 deg for classic Rimatomics diagonal rod presentation
    u = (x - y) * 0.7071
    v = (x + y) * 0.7071
    g = grain_field(s, s, seed=520)

    # 3 bundled fuel tubes inside dark bioferrite cladding
    for off in (-0.16, 0.0, 0.16):
        d_t = sdf_rrect(u, v, off, 0.0, 0.068, 0.72, 0.03)
        composite(c, cyl_shade(u, off, 0.068, "#9E46BC", "#4A1C5E", "#DF84FA", grain=g), sdf_to_alpha(d_t, 0.005))

    # End caps & middle bioferrite clamping bands
    for cy, hh in [(-0.68, 0.10), (-0.22, 0.055), (0.22, 0.055), (0.68, 0.10)]:
        d_cap = sdf_rrect(u, v, 0.0, cy, 0.26, hh, 0.025)
        composite(c, lit_metal(u, v, "#4B424A", "#2C252B", "#6D626C", grain=g), sdf_to_alpha(d_cap, 0.005))
        add_rim_shadow(c, d_cap, 0.02, 0.35)

    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.2)


def gen_punisher_sabot():
    out = 256
    s = out * 4
    c = make_canvas(s, s)
    x, y = coords(s, s)
    # Diagonal hyper-velocity sabot dart
    u = (x + y) * 0.7071
    v = (y - x) * 0.7071
    g = grain_field(s, s, seed=521)

    # Rear stabilizing fins
    d_fins = sdf_rrect(u, v, 0.0, 0.56, 0.34, 0.16, 0.03)
    composite(c, lit_metal(u, v, "#525860", "#33383E", "#757D88"), sdf_to_alpha(d_fins, 0.005))

    # Main dart body + sabot discarding petals
    d_body = sdf_rrect(u, v, 0.0, 0.04, 0.18, 0.62, 0.08)
    composite(c, cyl_shade(u, 0.0, 0.18, "#6A727B", "#42484F", "#939CA6", grain=g), sdf_to_alpha(d_body, 0.005))

    # Pointed penetrator nose cone
    nose_w = np.clip((v + 0.84) * 0.52, 0.0, 0.18)
    d_nose = np.maximum(np.abs(u) - nose_w, np.maximum(-v - 0.84, v + 0.42))
    composite(c, cyl_shade(u, 0.0, 0.16, "#4A3A4A", "#291E29", "#745E74"), sdf_to_alpha(d_nose, 0.006))

    # Glowing Void-Gluttonium core containment slots
    d_core = sdf_rrect(u, v, 0.0, -0.06, 0.085, 0.34, 0.035)
    composite(c, lit_metal(u, v, "#C454E0", "#6B2284", "#F29CFF"), sdf_to_alpha(d_core, 0.005))

    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.2)


def gen_void_mortar_shell():
    out = 256
    s = out * 4
    c = make_canvas(s, s)
    x, y = coords(s, s)
    g = grain_field(s, s, seed=522)

    # Classic RimWorld vertical artillery shell
    d_fin = sdf_rrect(x, y, 0.0, 0.60, 0.32, 0.16, 0.04)
    composite(c, lit_metal(x, y, "#545A62", "#343940", "#767E88"), sdf_to_alpha(d_fin, 0.005))

    d_cyl = sdf_rrect(x, y, 0.0, 0.08, 0.27, 0.56, 0.12)
    composite(c, cyl_shade(x, 0.0, 0.27, "#6C727A", "#444A52", "#959CA6", grain=g), sdf_to_alpha(d_cyl, 0.005))
    add_rim_shadow(c, d_cyl, 0.03, 0.34)

    # Brass nose fuze
    d_fuze = sdf_ellipse(x, y, 0.0, -0.52, 0.19, 0.26)
    composite(c, cyl_shade(x, 0.0, 0.19, "#B69652", "#785F2D", "#DEC07C"), sdf_to_alpha(d_fuze, 0.005))

    # Glowing Void-Gluttonium hazard band around shell waist
    d_band = sdf_rrect(x, y, 0.0, -0.04, 0.275, 0.15, 0.02)
    composite(c, cyl_shade(x, 0.0, 0.275, "#B84AD4", "#631E78", "#EB8CF8"), sdf_to_alpha(d_band, 0.005))

    return finalize_rimworld_sprite(c, out, out, outline_px_final=4.2)


def gen_projectile_sabot():
    out = 256
    s = out * 2
    c = make_canvas(s, s)
    x, y = coords(s, s)
    # Vertical flying glowing sabot bolt pointing UP (-y)
    d_trail = sdf_ellipse(x, y, 0.0, 0.24, 0.16, 0.58)
    composite(c, rgb_hex("#9E38BE"), sdf_to_alpha(d_trail, 0.04) * 0.55)
    d_bolt = sdf_rrect(x, y, 0.0, -0.10, 0.10, 0.52, 0.07)
    composite(c, lit_metal(x, y, "#E078F8", "#882AA6", "#FFFFFF"), sdf_to_alpha(d_bolt, 0.015))
    out_u8 = np.clip(c * 255.0, 0, 255).astype(np.uint8)
    return Image.fromarray(out_u8, mode="RGBA").resize((out, out), Image.LANCZOS)


def gen_projectile_shard():
    out = 128
    s = out * 2
    c = make_canvas(s, s)
    x, y = coords(s, s)
    d_halo = sdf_circle(x, y, 0.0, 0.0, 0.48)
    composite(c, rgb_hex("#A230C4"), sdf_to_alpha(d_halo, 0.08) * 0.55)
    d_core = sdf_ellipse(x, y, 0.0, -0.06, 0.18, 0.34)
    composite(c, rgb_hex("#F4A2FF"), sdf_to_alpha(d_core, 0.02) * 0.96)
    out_u8 = np.clip(c * 255.0, 0, 255).astype(np.uint8)
    return Image.fromarray(out_u8, mode="RGBA").resize((out, out), Image.LANCZOS)


def gen_rimatomics_previews():
    """Generate 4 authentic 280x280 Rimatomics-style top-down diorama <Screenshot> previews."""
    from PIL import ImageDraw

    def make_room_bg(wall_col=(36, 38, 42), floor_col=(86, 90, 96), tile=28):
        img = Image.new("RGBA", (280, 280), floor_col + (255,))
        dr = ImageDraw.Draw(img)
        # Subtle paved metal tile grid matching Dubs Rimatomics reactor.png
        for gx in range(0, 280, tile):
            dr.line([(gx, 0), (gx, 280)], fill=(floor_col[0] - 12, floor_col[1] - 12, floor_col[2] - 12, 255), width=1)
        for gy in range(0, 280, tile):
            dr.line([(0, gy), (280, gy)], fill=(floor_col[0] - 12, floor_col[1] - 12, floor_col[2] - 12, 255), width=1)
        # Outer containment walls (top, bottom, left, right)
        w = 14
        dr.rectangle([0, 0, 280, w], fill=wall_col)
        dr.rectangle([0, 280 - w, 280, 280], fill=wall_col)
        dr.rectangle([0, 0, w, 280], fill=wall_col)
        dr.rectangle([280 - w, 0, 280, 280], fill=wall_col)
        # Crisp dark inner edge line on walls
        dr.rectangle([w, w, 280 - w, 280 - w], outline=(16, 18, 20, 255), width=2)
        return img, dr

    def paste_tex(bg, rel_path, center_xy, size_wh):
        full = os.path.join(ROOT, rel_path)
        if not os.path.exists(full):
            return
        sp = Image.open(full).convert("RGBA").resize(size_wh, Image.LANCZOS)
        bg.alpha_composite(sp, (int(center_xy[0] - size_wh[0] // 2), int(center_xy[1] - size_wh[1] // 2)))

    def draw_pipe(dr, p1, p2, col, width=8):
        dr.line([p1, p2], fill=(22, 24, 28, 255), width=width + 4)
        dr.line([p1, p2], fill=col, width=width)

    # 1. Gluttonium Power (Tier I 3x3 Isotope Core + Steam/ColdWater + Flux Siphon + Accumulator)
    bg1, dr1 = make_room_bg(wall_col=(34, 38, 42), floor_col=(82, 86, 92))
    # Inner partition wall separating reactor vault from flux gallery
    dr1.rectangle([156, 14, 170, 200], fill=(34, 38, 42), outline=(16, 18, 20), width=2)
    # Rimatomics Steam (red) & ColdWater (blue) loops + Loom (blue hatched) + Lead Flux (green)
    draw_pipe(dr1, (86, 78), (222, 78), (168, 48, 44), width=7)
    draw_pipe(dr1, (86, 132), (222, 132), (48, 96, 168), width=7)
    draw_pipe(dr1, (86, 148), (86, 226), (48, 134, 182), width=6)
    draw_pipe(dr1, (198, 178), (226, 178), (74, 206, 94), width=7)
    draw_pipe(dr1, (226, 178), (226, 218), (74, 206, 94), width=7)
    paste_tex(bg1, "1.6/ExternalMods/Rimatomics/Textures/Things/Building/Complex/RR_GluttoniumFluxReactor_Rima.png", (86, 108), (112, 112))
    paste_tex(bg1, "1.6/Textures/Things/Building/Complex/RR_FluxSiphon.png", (196, 176), (42, 42))
    paste_tex(bg1, "1.6/Textures/Things/Building/Complex/RR_FluxAccumulator.png", (226, 224), (64, 64))
    paste_tex(bg1, "1.6/Textures/Things/Building/Complex/RR_MetabolicConsole_north.png", (88, 232), (110, 44))
    save_tex(bg1, "1.6/ExternalMods/Rimatomics/Textures/RimRound/Research/RR_RimaPreview_IsotopeCore.png")

    # 2. Gluttonium Breeder (Tier II 5x5 Breeder Core inside Bioferrite walls + Siphon + Void Rods)
    bg2, dr2 = make_room_bg(wall_col=(52, 34, 46), floor_col=(78, 74, 82))
    dr2.rectangle([186, 14, 200, 214], fill=(52, 34, 46), outline=(22, 14, 20), width=2)
    draw_pipe(dr2, (100, 82), (256, 82), (168, 48, 44), width=7)
    draw_pipe(dr2, (100, 152), (256, 152), (48, 96, 168), width=7)
    draw_pipe(dr2, (228, 120), (228, 224), (186, 78, 214), width=7)
    paste_tex(bg2, "1.6/ExternalMods/Rimatomics/Textures/Things/Building/Complex/RR_BreederFluxReactor.png", (100, 118), (144, 144))
    paste_tex(bg2, "1.6/Textures/Things/Building/Complex/RR_FluxSiphon.png", (228, 118), (44, 44))
    paste_tex(bg2, "1.6/Textures/Things/Building/Complex/RR_VoidFluxAccumulator.png", (228, 222), (62, 62))
    paste_tex(bg2, "1.6/ExternalMods/Rimatomics/Textures/Things/Item/Resource/RR_VoidGluttoniumFuelRod.png", (62, 234), (44, 44))
    paste_tex(bg2, "1.6/ExternalMods/Rimatomics/Textures/Things/Item/Resource/RR_Shell_VoidGluttonium.png", (118, 234), (44, 44))
    save_tex(bg2, "1.6/ExternalMods/Rimatomics/Textures/RimRound/Research/RR_RimaPreview_BreederCore.png")

    # 3. Maw-Core Reactor (Tier III 5x5 living Type X core in heavy Bioferrite chamber)
    bg3, dr3 = make_room_bg(wall_col=(58, 28, 48), floor_col=(68, 52, 64))
    # Subtle fleshy anomaly floor tint near core
    dr3.ellipse([26, 26, 206, 206], fill=(82, 46, 70, 255))
    draw_pipe(dr3, (116, 70), (256, 70), (176, 48, 46), width=7)
    draw_pipe(dr3, (116, 164), (256, 164), (48, 96, 168), width=7)
    draw_pipe(dr3, (228, 118), (228, 226), (196, 82, 228), width=8)
    paste_tex(bg3, "1.6/ExternalMods/Rimatomics/Textures/Things/Building/Complex/RR_MawCoreReactor.png", (116, 118), (156, 156))
    paste_tex(bg3, "1.6/Textures/Things/Building/Complex/RR_FluxSiphon.png", (228, 118), (44, 44))
    paste_tex(bg3, "1.6/Textures/Things/Building/Complex/RR_VoidFluxAccumulator.png", (228, 222), (64, 64))
    paste_tex(bg3, "1.6/Textures/Things/Building/Complex/RR_EmergencyExhaustStack.png", (52, 232), (42, 46))
    save_tex(bg3, "1.6/ExternalMods/Rimatomics/Textures/RimRound/Research/RR_RimaPreview_MawCore.png")

    # 4. Void-Gluttonium Sabot (Composite Rimatomics-style concrete pad + chamfered railgun + Void Sabot showcase!)
    bg4, dr4 = make_room_bg(wall_col=(44, 46, 50), floor_col=(118, 116, 112))
    # Subtle drop shadow & concrete emplacement slab
    dr4.rectangle([34, 108, 152, 206], fill=(96, 94, 90), outline=(56, 56, 54), width=2)
    # Segmented sandbag parapet matching RimWorld sandbags
    for bx in range(30, 146, 18):
        dr4.rounded_rectangle([bx, 184, bx + 16, 204], radius=5, fill=(142, 118, 78), outline=(34, 28, 20), width=2)
    for by in range(114, 186, 18):
        dr4.rounded_rectangle([28, by, 48, by + 16], radius=5, fill=(142, 118, 78), outline=(34, 28, 20), width=2)
        dr4.rounded_rectangle([134, by, 154, by + 16], radius=5, fill=(142, 118, 78), outline=(34, 28, 20), width=2)
    # Chamfered twin-rail Punisher turret housing
    dr4.rounded_rectangle([58, 118, 124, 178], radius=6, fill=(78, 84, 92), outline=(22, 24, 28), width=3)
    dr4.polygon([(64, 126), (112, 118), (122, 156), (76, 172)], fill=(116, 122, 128), outline=(22, 24, 28))
    # Twin parallel railgun barrels with violet induction glow between rails
    dr4.line([(86, 144), (156, 92)], fill=(22, 24, 28), width=20)
    dr4.line([(84, 141), (154, 89)], fill=(138, 144, 152), width=5)
    dr4.line([(89, 148), (159, 96)], fill=(118, 124, 132), width=5)
    dr4.line([(86, 144), (168, 84)], fill=(214, 102, 244), width=3)
    # Chain-burst blast rings & Gen 1 shard sparks around impact zone
    for r, col in [(56, (148, 52, 180)), (36, (192, 82, 224)), (16, (236, 148, 252))]:
        dr4.ellipse([204 - r, 76 - r, 204 + r, 76 + r], outline=col, width=3)
    paste_tex(bg4, "1.6/ExternalMods/Rimatomics/Textures/Things/Projectile/RR_VoidGluttoniumSabotProj.png", (198, 78), (44, 44))
    paste_tex(bg4, "1.6/ExternalMods/Rimatomics/Textures/Things/Projectile/RR_VoidFleshShard.png", (238, 54), (26, 26))
    paste_tex(bg4, "1.6/ExternalMods/Rimatomics/Textures/Things/Projectile/RR_VoidFleshShard.png", (246, 104), (24, 24))
    paste_tex(bg4, "1.6/ExternalMods/Rimatomics/Textures/Things/Projectile/RR_VoidFleshShard.png", (174, 42), (24, 24))
    # Highlighted Void-Gluttonium Sabot round card in lower-right corner
    dr4.rounded_rectangle([168, 168, 262, 262], radius=8, fill=(52, 46, 58), outline=(176, 86, 206), width=2)
    paste_tex(bg4, "1.6/ExternalMods/Rimatomics/Textures/Things/Item/Resource/RR_PunisherVoidGluttoniumShell.png", (215, 215), (84, 84))
    save_tex(bg4, "1.6/ExternalMods/Rimatomics/Textures/RimRound/Research/RR_RimaPreview_VoidSabot.png")


def main():
    print("=== Generating RimRound Stage 5 Vanilla-Faithful Sprites ===")
    # 4-directional Metabolic Control Console (Graphic_Multi)
    save_tex(gen_metabolic_console_horiz(facing_south_operator=True), "1.6/Textures/Things/Building/Complex/RR_MetabolicConsole_north.png")
    save_tex(gen_metabolic_console_horiz(facing_south_operator=False), "1.6/Textures/Things/Building/Complex/RR_MetabolicConsole_south.png")
    save_tex(gen_metabolic_console_vert(operator_on_left=True), "1.6/Textures/Things/Building/Complex/RR_MetabolicConsole_east.png")
    save_tex(gen_metabolic_console_vert(operator_on_left=False), "1.6/Textures/Things/Building/Complex/RR_MetabolicConsole_west.png")
    save_tex(gen_metabolic_console_horiz(facing_south_operator=True), "1.6/Textures/Things/Building/Complex/RR_MetabolicConsole.png")

    # 1x1 Inline Slurry Booster Pump & 2x2 Piped Hydro-Gel Synthesizer (Graphic_Single)
    save_tex(gen_industrial_slurry_pump(), "1.6/Textures/Things/Building/FatteningRig/RR_IndustrialSlurryPump.png")
    save_tex(gen_saline_injector(), "1.6/Textures/Things/Building/FatteningRig/RR_SalineInjector.png")

    save_tex(gen_telemetry_server_rack(), "1.6/Textures/Things/Building/Complex/RR_TelemetryServerRack.png")
    save_tex(gen_flux_accumulator(is_void=False), "1.6/Textures/Things/Building/Complex/RR_FluxAccumulator.png")
    save_tex(gen_flux_accumulator(is_void=True), "1.6/Textures/Things/Building/Complex/RR_VoidFluxAccumulator.png")
    save_tex(gen_emergency_exhaust_stack(), "1.6/Textures/Things/Building/Complex/RR_EmergencyExhaustStack.png")
    save_tex(gen_dairy_tank(), "1.6/Textures/Things/Building/Complex/RR_DairyTank.png")
    save_tex(gen_pharma_manifold(), "1.6/Textures/Things/Building/Complex/RR_PharmaManifold.png")
    save_tex(gen_flux_siphon(), "1.6/Textures/Things/Building/Complex/RR_FluxSiphon.png")
    save_tex(gen_food_irradiator(inline=False), "1.6/Textures/Things/Building/Complex/RR_BatchFoodIrradiator.png")
    save_tex(gen_killbox_flux_vent(), "1.6/Textures/Things/Building/Complex/RR_KillboxFluxVent.png")
    save_tex(gen_flux_beam_emitter(), "1.6/Textures/Things/Building/Complex/RR_FluxBeamEmitter.png")

    # 4 Pipe Networks (Atlases + MenuIcons + Valves)
    gen_pipe_set("RR_LeadFluxPipe", "#666E76", "#3E434A", "#8E969E", "#52D862", make_valve=True)
    gen_pipe_set("RR_BioferriteVoidPipe", "#52424E", "#2D232B", "#786274", "#C858E0", make_valve=True)
    gen_pipe_set("RR_DairyPipe", "#B4BCC4", "#7D858E", "#DDE4EC", "#F2ECD8", make_valve=False)
    gen_pipe_set("RR_StabilizerPipe", "#8C98A2", "#5D6770", "#B4C0CA", "#4AD8E4", make_valve=False)

    # Items
    save_tex(gen_irradiated_ration(), "1.6/Textures/Things/Item/Resource/RR_IrradiatedRation.png")

    # Rimatomics Compat Textures (ALL 3 Reactors pixel-aligned with drawOffset=0f!)
    save_tex(gen_rima_tier1_reactor(), "1.6/ExternalMods/Rimatomics/Textures/Things/Building/Complex/RR_GluttoniumFluxReactor_Rima.png")
    save_tex(gen_breeder_reactor(), "1.6/ExternalMods/Rimatomics/Textures/Things/Building/Complex/RR_BreederFluxReactor.png")
    save_tex(gen_maw_core_reactor(), "1.6/ExternalMods/Rimatomics/Textures/Things/Building/Complex/RR_MawCoreReactor.png")
    save_tex(gen_void_fuel_rod(), "1.6/ExternalMods/Rimatomics/Textures/Things/Item/Resource/RR_VoidGluttoniumFuelRod.png")
    save_tex(gen_punisher_sabot(), "1.6/ExternalMods/Rimatomics/Textures/Things/Item/Resource/RR_PunisherVoidGluttoniumShell.png")
    save_tex(gen_void_mortar_shell(), "1.6/ExternalMods/Rimatomics/Textures/Things/Item/Resource/RR_Shell_VoidGluttonium.png")
    save_tex(gen_projectile_sabot(), "1.6/ExternalMods/Rimatomics/Textures/Things/Projectile/RR_VoidGluttoniumSabotProj.png")
    save_tex(gen_projectile_shard(), "1.6/ExternalMods/Rimatomics/Textures/Things/Projectile/RR_VoidFleshShard.png")
    gen_rimatomics_previews()
    print("=== Done! ===")


if __name__ == "__main__":
    main()
