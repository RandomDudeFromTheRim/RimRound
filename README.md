# RimRound — Community Patch + Expansion (EXPECT JANKINESS)
---
> **Note:** this build ports the complete **RimRoundFeedOther** companion from the
> community fork **`6retroforlife9-gif/RimRound`** (branch `Feed-other-and-fixes-to-1.6`)
> and adds a large amount of new content on top: the flesh dimension, the gorge
> constrictor, the sweet slime, the **Feedees** & **Feeder** memes, the modular
> **Industrial Fattening Complex (IFP)**, piped **Gluttonium Flux** logistics, full
> **Dubs Rimatomics** reactor & sabot integration, a fattening quest and a stack of mod
> integrations. See [What's New](#whats-new) and [Credits](#credits).

## What is RimRound?
A weight-gain mod for RimWorld. This community fork adds a **density-aware liquid-food
network**, a modular **Industrial Fattening Complex** (expanding platforms, dedicated R&D
console, piped hydro-gel synthesizers, 3-tier pharma manifolds and dairy plumbing), an
**Anomaly-backed flesh dimension** with its own creatures, a **gluttonium** exposure &
piped-flux system (with **Dubs Rimatomics** reactors and Punisher sabot rounds),
**meld/void bioweapons**, the **Feedees** & **Feeder** memes, touch interactions that
actually play out, and integrations with a long list of other mods — plus the
`RimRoundFeedOther` companion (feed-other socials, idle eating, Food Network v2, prisoner
fattening, reliability fixes) ported from the community fork.

Pawns that can't gain weight (androids, mechanoids and the like) don't get RimRound's
character-description and perks tabs — though immune hulls can silently accumulate hidden
**gluttonium carrier dust** to irradiate organic targets at close range.

---

## Flesh Dimension & Void Realm (Anomaly)
The **void maze** is a true pocket-map flesh dimension (Anomaly's pocket-map system,
underground, 30 °C, breathable warm-flesh floor):

- **Void Portal** (`RR_VoidPortal`) — tears open on a home map (Anomaly incident) once
  someone is Chubby or heavier. Interact to step into the maze; a warm "void warmth"
  hediff applies while you linger. Can be sealed while nobody is inside. Carry downed
  pawns back out through it.
- **The maze itself** — `RR_VoidMazeMap` biome, mapgen `RR_VoidMazeGen`, `RR_FleshFloor`
  warm-flesh terrain, a return portal at the heart.
- **Void Warmth / Saturation** — hunger is suppressed and you slowly gain weight; the
  longer you stay the more you balloon, until your excess **tears free as a bloated
  "void echo"** that hunts you.
- **Void Echoes** — carry your weight and a `RR_VoidEchoVigor` hediff, are capturable on
  holding platforms, and can be milked for **voidmilk**. A **void echo milking rig**
  (holding-platform facility) raises the yield and pipes it straight into the feeding
  network.
- **Bloatgas geysers** and **living walls** — geysers swell and erupt with fattening gas;
  flesh walls, blob walls and gluttonium veins bleed bloatgas when cut open.
- **Void Gluttonium** — harvested from the maze: ultra-tech cooking (Feast of the Void)
  and constrictor-vat mutations.
- **Void Fascination** — a ramping, weight-opinion-scaled mood while inside (dread for
  weight-haters, bliss for weight-likers).
- **Studying the void seam** (codex, Advanced) pays off in stages: longer runs, fewer
  fleshbeasts, a bigger haul home.

## Gorge Constrictor (Anomaly)
A fleshbeast like an engorged leech, arriving **swollen with 1100–1600 kg of slurry**. It
hunts the map, latches onto someone and pumps its load into them.

- **Fight it off before it latches:** every hit spills part of its load (filth and gas),
  so a colony that shoots it down to size can keep the victim from bursting.
- **Latched:** the leech rides behind its victim at the size of what it still holds and
  shrinks as it pumps; its tail wraps the belly; a proboscis feeds them. Victims burst if
  it still holds enough to take them past their limit — **tear it off** (float menu) in
  time. Muffled SpeakUp lines, and a sharper "about to burst" mood near the end.
- **Studying it** (codex entry, Advanced) unlocks **binding**: a research and ritual turn a
  lure into a **bound constrictor** that never bursts anyone and lets go when they're full.
- **Constrictor vat** — stores and **refuels** a bound constrictor with nutriment (hauled
  food, the VNPE paste net or RimRound's food network) and grows **mutations** into it
  (quicker pumping, a bigger sac, euphoric mucus, persuasive afterglow, pushing past the
  burst point...). Study levels gate the stronger mutations.
- Its monitor face is **most content when it's nearly spent**, and can be turned off in
  the settings.
- **Ghouls and void-touched pawns can't be burst by it** — they regenerate too fast, so it
  just keeps pumping until it runs dry. The coils fit each race's own body sprite.
- **Past the burst point** a victim doesn't burst outright: every pump **strains** them,
  and any one may burst them, likelier as the strain builds. Survive it (torn off or run
  dry) and their body stays stretched, pushing the burst point further out.
- **Bursting enabled** (RimRound settings) governs all of it. Off, nobody bursts: at its
  victim's limit the constrictor bursts itself and lets go, and meld aerosol settles
  harmlessly instead of detonating.

## Derelict Feedee Facility (Odyssey + Anomaly)
A new **gravcore signal**: an ancient feedee facility whose feeding reactor runs on a
gravcore. Its bound gorge constrictors got loose and bred, and the whole place is infested.

- **Feeding reactor** — the gravcore is in it: hack it, or burst it (it floods the room with
  slurry and fattening gas). Until then it leaks a **void surge** over the site.
- **Brood constrictors** — the constrictors' feral offspring: smaller, slower on their feet,
  and they pump about 40% slower than a gorge constrictor, which gives others time to tear
  them off. They carry less (700–1300 kg), but a heavy victim - or one latched onto again
  and again - can still be pumped until they burst. They stay near their nests until someone
  comes close. **Brood nests** keep hatching more; destroy them to stop the spread.
- **Coiling in, and troikas** — a constrictor that reaches someone another one already holds
  doesn't fight over them: it coils in beside the first and pumps too (more coils pump
  faster). Three coils make a **troika**, bound to its host like Stellaris' voidworms: the
  host can't struggle free, tearing it off takes much longer, and if the host bursts, a
  brood nest takes root where they stood. Three idle constrictors that find each other can
  also coil together into a free **constrictor troika** - a slow, braided mass carrying all
  three loads, whose allure draws people to walk up to it (the psychically sensitive and
  size-lovers most; drafting snaps them out of it). Broods, nests and troikas need only
  Anomaly.
- **Milk** — any constrictor (gorge, brood or bound) pumping a grown woman **starts her
  lactating** (Biotech) and pumps milk straight into her breasts as it fills her, more the
  fuller she gets — with Lactation Expansion, into its milk store, ready to be milked.
- **Meld hunter drones** guard the halls: Odyssey hunter drones that burst in meld aerosol
  instead of exploding. Researchable (hunter drones + meld aerosol) as a buildable trap.
- **Sealed pods** hold the facility's residents, still asleep and very heavy; stores hold
  void gluttonium, glut bricks, stretch serum, gluttonium meals and the odd constrictor lure.

## Ghoulish Lust (Anomaly)
Fattened ghouls develop a **lust for their own size**, growing with their weight and
peaking at Titanic: they **move faster** but **hit softer**, now and then lose
themselves **groping at their own bulk** (only when no threat is about), and female ghouls
**let down voidmilk** on their own. The **gorge gland** ghoul implant (Ghoul
enhancements research; bioferrite and void gluttonium) pumps about 18 kg a day into a
ghoul and makes the lust much stronger.

## Sweet Slime (Anomaly)
A translucent pink stalker after Lobotomy Corporation's *Melting Love* — **never lethal**.

- It hunts **invisibly** (disruptor flares reveal it), goes for sleepers and loners, and
  gives them a **smothering hug and a light puffkiss**, then bursts over them in pink
  slime (red letter). Afterwards it is spent and visible for a while.
- It never fights back: it **flees**, heals while hidden, shrugs off fists (heavy blunt
  armour), and anyone punching it gets **stuck in it** — stunned, slimed and puffed.
- It leaves a **seed**: warm and pleasant at first, then flushed and spreading to anyone
  close, until it **melts the host into a slime cocoon** (sized to the host). Break it open
  for +40 kg, or leave it two days: +160 kg and 1–2 **slime spawn**. Surgery extracts the
  seed.
- Victims are **coated in pink slime** — drawn over the pawn like firefoam, sticky and
  fireproof.

## Bottomless Bowl, Well-Fed Stranger & Lipophagy (Anomaly)
- **Bottomless bowl** — a golden-cube-style artifact: a battered bowl of void-gluttonium
  slop that is never empty. It **pulls only on people who don't mind getting bigger**
  (Neutral weight opinion and up; harder the more they like it). The drawn-in **crave** it
  (mood and consciousness penalties, and they break off to go to it; left too long the
  craving snaps into a food binge), and the obsessed now and then **drop everything to
  gorge on it**. Anyone can be told to eat from it: it stuffs them to their soft limit
  (past it for the obsessed, never to the hard limit) and soaks them in gluttonium.
  Studied, it can be **shattered with a shard** - everyone it held falls into a food
  binge, and it leaves a heap of void gluttonium. It turns up on its own now and then.
- **Well-fed stranger** — a creepjoiner: enormous, beaming, a hearth cook (cooking 14–18,
  gourmand) who loves weight. They always bring something: the **bottomless bowl**, a
  **sweet slime seed**, a **gluttonium seep** (anyone close to them picks up gluttonium
  exposure), or a **gorge constrictor** nesting in their gut that wriggles free. Their
  benefit and downsides never turn up on other creepjoiners.
- **Lipophagy** — philophagy's gluttonous cousin (unlocked with philophagy, a shard to
  cast): the invoker draws a share of the target's fat into their own body, up to 85% at
  the best quality. The target is left starving, in dark psychic shock, and hates them for it.

## Feedees & Feeder Memes & Rituals (Ideology)
- **Feedees** — **Feedee** role (Obese or heavier), a **worship** ritual at the feedee's bed
  (only weight-likers take part, offerings are fed to the feedee, quality scales with size),
  persuasion abilities to sway weight opinions, and **Calling the seam** (tears open a void
  seam instead of waiting for one).
- **Feeder** (compatible with Feedees so a colony can run both) — **Metabolic Technician**
  specialist role (`+35%` console operator factor, faster Console R&D & reactor Meld-sludge
  scrubbing, exclusive authorization for Tier III Spacer Mk III chassis retrofits and
  Stress-Test telemetry protocols), **Communal Feast** ritual, `+25%` IFP Experimental Data,
  and spectator joy for colonists watching occupied fattening platforms.

## Industrial Fattening Complex (IFP)
An industrial-scale, modular fattening wing unlocked via a single entry tech
(**Industrial fattening complex** off Auto-Feeders):

- **Industrial Fattening Platform (3×3)** — snug-expanding hydraulic restraint platform that
  scales dynamically to contain Enormous, Titanic, Gelatinous and modded giant bodies, with
  animated hoses, pistons and a dedicated **IFP** inspector tab (Overview + per-platform
  ARC-style **Modules**). Four operating protocols:
  - **Safe** (92% hard limit): zero strain, zero burst risk, runs unattended.
  - **Stretch** (98–104% hard limit): `+40%` adipose conversion, `+30%` digestion boost,
    safely conditions native `RR_StretchedBeyond` stomach resilience, never bursts.
  - **Overload** (130–144% hard limit): `+95%` adipose conversion, `+60%` digestion boost,
    `2.4x` Metabolic Data — genuine rupture risk unless stabilized and supervised.
  - **Stress-Limit** (Feeder protocol): terminal telemetry push for a once-per-tier ~40%
    Metabolic Data spike.
- **Metabolic Control & R&D Console (5×2)** — unified command desk and dedicated Complex R&D
  bench matching Rimatomics' footprint and side-tab UX. Click the **`Complex`** tab above the
  inspect pane to open the 4-tab hub (**Bays & Control**, **R&D Bench**, **Pharma & Grids**,
  and built-in **`? Operations Guide`**) or hit **EMERGENCY SCRAM**:
  - All 8 tiered Complex R&D projects (*Hydraulics*, *Metabolism & Pharma*, *Monitoring*,
    *Adaptive Frame*, *Advanced Digestion*, *Smart Controller*, *Spacer-Grade Mk III*, and
    *Flux Logistics & Weaponry*) live exclusively in the Console's **R&D Bench** (never
    cluttering the vanilla Research tab) and progress in parallel with normal colony research
    — or unlock faster by spending live **Metabolic Data** from IFP sessions.
  - Link up to 2 **Telemetry Server Racks** (`+0.75x` Metabolic Data, `+20%` Console R&D).
- **1×1 Inline Slurry Booster Pump** — snaps onto any RimRound Food Pipe anywhere on the map
  (kitchen, corridor, vat room) and pressurizes every IFP bay sharing that pipe network.
- **2×2 Piped Hydro-Gel Synthesizer** — twin-vat fluid synthesis plant plumbed directly into
  the shared **Stabilizer & Gel IV** line (zero extra pipe types) with optional RimRound Food
  Pipe and **VNPE Nutrient Paste** pipe inputs:
  - **Medical IV Saline** (Chemfuel/Neutroamine, zero food): rapidly reverses severe
    `BloodLoss`, visibly swells body size quickly, drains over ~1.3 days.
  - **Nutri-Gel Polymer** (small Food/VNPE pipe feed): `+30%` visible fluid swell, 3× slower
    ~4-day drain, passively offsets 40–55% hunger without slowing IFP digestion, and boosts
    milk yield by `+20%` to `+40%`.
  - Intake and drain dynamically scale with pawn `BodySize`, non-fluid weight, kidney
    `BloodFiltration`, metabolic hunger rate, `RR_StretchedBeyond` level, and walking vs
    resting posture. Smart Controller auto-guards Surge at 92% against accidental blowouts.
- **2×2 Central Pharma Manifold** — 3-tier real-drug IV compounding hub (Tier I Comfort
  Sedative: Ambrosia/Tea/Smokeleaf/Beer; Tier II Gastric Relaxant: Yayo/Flake/Go-Juice/
  Gluttonium; Tier III Hyper-Stretch: Luciferium/Void Gluttonium) piped to all IFP bays via
  **Stabilizer & Gel IV Lines**.
- **Integrated Dairy Plumbing** — install the **Integrated Dairy Vacuum Extractor** module on
  individual IFP bays (Biotech + Lactation Expansion) to route milk through **Sanitary Dairy
  Pipes** into **Refrigerated Dairy Tanks** (Closed-Loop FoodNet feed or bottle Milk / Weird
  Milk).
- **Constrictor Bio-Feeding Rig (Anomaly)** — bioferrite-harvester-style siphon routing raw
  slurry from a captured Gorge Constrictor on a Holding Platform straight into an IFP.
- **Weight Conditioning & Gorging Spree** — extended IFP sessions and prisoner fattening can
  gradually shift a pawn's weight opinion (including a **Gorging Spree** minor mental break).

## Gluttonium, Piped Flux Logistics & Dubs Rimatomics
- **Gluttonium ore** radiates weight gain (`RR_GluttoniumExposure`); **glut bricks**,
  a **hazmat suit**, leaking gluttonium buildings, ToxicResistance-scaled resistance,
  **Gluttonium Decon Arches** (scrubbing exposure & android carrier dust), and an extra
  generation pass. Weight-immune androids/mechs hide the trait while silently carrying dust.
- **Gluttonium diffuser** — a fuelled security building that vents fattening gas: always
  on, or **ambush** mode when hostiles come into view.
- **Stretch serum** (drug lab) — raises the soft fullness limit and stomach elasticity,
  stacking up to five doses.
- **Piped Gluttonium & Void-Flux Logistics** (unlocked via Console R&D):
  - **Lead-Lined Flux Conduits** & **Bioferrite Void-Flux Conduits** (Anomaly), shutoff
    valves, **1×1 Flux Siphons** (5.5-cell radius around reactors, cutting ambient room
    radiation by 65%), **2×2 Flux Accumulators** (with exterior **Emergency Exhaust Stacks**
    preventing blackout leaks, plus right-click android hull saturation up to 500% carrier
    dust), **Flux Food Irradiators** (dense Irradiated Rations + inline dairy → Weird Milk),
    **Killbox Flux Vents**, and **2×2 Flux Beam Emitters**.
- **Dubs Rimatomics Integration** (optional, `1.6/ExternalMods/Rimatomics`):
  - Full Rimatomics Research Bench progression with bespoke preview schematics —
    **Gluttonium Power** (3×3 Tier I Isotope Flux Core, 5 slots, immediately available on the
    Rimatomics bench), **Gluttonium Breeder** (5×5 Tier II Breeder Core, 13 slots, transmutes
    spent Gluttonium rods into Void-Gluttonium + mortar shells), **Maw-Core Reactor**
    (5×5 Tier III living Type X Anomaly reactor, 21 slots, passive Dark Research, Meld-sludge
    scrubbing, 3-tier meltdowns up to a Fleshmass Heart), and **Void-Gluttonium Sabot**
    (strictly gated behind both **Punisher Railgun** and **Gluttonium Breeder**, craftable at
    the Rimatomics Machining Table; triggers Gen 0–3 chain-burst fleshmass detonations).
  - Without Rimatomics installed, a standalone **Gluttonium Flux Reactor** remains available.

## Overfilling
With **Bursting enabled**, a stomach stuffed past its hard limit no longer ruptures on the
spot: it **strains** (the same strain a constrictor's pumping causes), faster the further
past the limit it is, and may rupture the longer it stays there - certain at full strain.
Digest back under the limit in time and the strain eases off over a few days.

## Meld, Bloat & Void Bioweapons (Anomaly)
- **Meld disease**, **meld aerosol** shells and grenades (a pawn at full progression
  detonates into blob walls and void gluttonium), **Biological Warfare** integration.
- **Bloated unnatural corpses** — an awoken corpse swells and bursts instead of killing;
  its victim survives, heavier.
- **Obelisk mutations** add weight and gluttonium exposure.

## Events & Quests
- **Fattening commission** — a friendly faction sends a guest who wants to go home
  bigger. The target runs from Obese to Gelatinous I; days and rewards scale with it, and
  the Empire pays in **honor**. Miss it and goodwill drops; lose the guest and it drops
  hard. Guests too big to walk are collected by transport.
- **Void surge** — RimRound's toxic fallout: a pink haze over the whole map, and anyone
  outdoors builds **void exposure** that fattens them gradually and fades under a roof.
- **The gorger horde** — a hostile raider faction of mostly obese **Swellkin** (with
  Biotech) who follow the **Feedees** meme (with Ideology) and come to make everyone as
  big as they are. Gluttons (Obese–Morbidly Obese), enbiggunners and flab grenadiers,
  slurry slingers, Lardy brutes and an Enormous **glutton-king**. Their gear, all
  craftable:
  - **Bloatpop pack** — a belt that pops a cloud of fattening gas (mostly wears off);
    gorgers pop it when you get close.
  - **Slurry launcher** — lobs slime-foam globs that coat, slow and puff; harmless.
  - **Tenderizer** — a stuff-made mace whose blows often puff the target up.
  New worlds only: existing saves won't gain the faction.

## Touch Interactions
Pawns start weight-opinion-scaled touch interactions (each grants staged thoughts and
adjusts `SEX_Intimacy`), and each one **plays out as what it is** while the other pawn is
held in place (never pulled out of a drafted, player-ordered or sleeping state):

- **Fondling** — they lean in and knead; hearts if it's welcome.
- **Smothering** — the heavier pawn **backs the other into the nearest wall** and leans
  their whole bulk in (or pins them where they stand).
- **Exploring** — the smaller pawn circles a larger one, feeling each side.
- **Wet Smothering** — a lactating pawn holds someone to their chest (babies get a real
  breastfeeding job).
- **Tail Groping** — only on pawns that actually have a tail (tail body part, tail gene
  or a HAR tail).
- **Shared Feeding** — two pawns eat side by side at a feeding machine.

## Feeding Tube System (density-aware liquid food)
- Pipes/vats/processors/distillery/faucets/auto-feeders carry **liquid food with per-batch
  nutrition density** (nutrition + fullness + ingredients preserved per FIFO batch).
- **Food Processor**, **Nutrient Distillery**, **Food Converter** (VNPE paste → liters),
  **Food Network v2** (conserved FIFO batches, secure transactions, per-tank state).
- **Auto-feeders** hose up to 9 cells and say why they can't reach a pawn.
- Feed buildings live under the **Network** build tab; pipes are drag-constructable.

## RimRoundFeedOther companion (ported — see Credits)
- **Feed Other / Share Meal**, **idle underweight eating**, **prisoner fattening**,
  bed-linked auto-feeders, reliability fixes, and a **7-page settings window**
  (`RimRound Patch` main button).

## RimRound Extra Events (RREE)
Separate DLL (`1.6/ExternalMods/RimRoundExtraEvents`), always loaded:

- **Enbiggener gas weapons** — enbiggener mortar shells (Mortars research), an enbiggener
  smoke launcher, and IED enbiggener smoke traps (built from enbiggener shells). The gas
  builds **mutagenic enbiggener buildup**, which now actually fattens (up to 2 kg/hour at
  full, fading over days) and can seed **fattening growths** that keep adding weight until
  a doctor excises them.
- **Fattening raiders** — flab grenadiers and pirate/mercenary enbiggunners now fight for
  the **gorger horde** (see Events & Quests).
- **Experimental appetite stimulant** — a drug (drug lab, after gluttonium drugs research)
  that stacks hunger, eating speed and digestion; enough doses and the user starts
  binging on anything edible.
- **Compressor suits** — fat-storage apparel (Metabolic Textiles research) that can hold
  and release stored weight.
- **Weight-gain totems** — small art pieces from quest rewards that raise weight gain
  nearby.
- **Fat comms console** — a buildable console that can summon a Diabolus threat (Biotech).
- *Retired:* the **Mutagenic Enbiggener Fallout** event no longer fires — void surge fills
  that role (and the old condition never cleared itself). *Unfinished and not in game:*
  the scale trap, the archo fat statue and mobility mechanites.

## Mod Integrations
- **SpeakUp** — dialogue for every touch interaction, muffled lines while constricted,
  and chitchat (with replies) about getting slimed, carrying a seed, feedee worship,
  seeing someone burst and commission guests.
- **Intimacy series** — gluttonium ↔ `SEX_Intimacy`, shared feeding.
- **Lactation Expansion** — milk capacity grows with weight (the same milk-by-weight
  settings vanilla lactation and RJW milking use), opinion moods, spiked milk.
- **Biological Warfare** — meld aerosol as a chemical-weapon family.
- **Fur genes** (Biotech furskin, **Erin's Experiments** expies and other fur mods) — the
  fur coat now follows every RimRound body instead of vanishing: each body is redrawn as a
  coat (`Source/TextureGen/furgen.py`), in the expies' own style for expies and the
  vanilla furskin style for everything else.
- **Alpha Animals** (with Biotech) — the **mime** is reworked. The wanderer who's secretly
  a mime passes for a Fanatical weight-lover (it's really **Animalistic**, a new opinion tier
  above Fanatical) and soon eats like three people.
  - **Fed to Gelatinous I**, it stops hiding: it becomes the **mime xenotype** (tough, fast,
    pain-resistant, psychically gifted) and stays a happy colonist.
  - **Starved while hiding, or shrunk back below Gelatinous I** after showing itself, it turns
    **feral**: a superpowered, permanently hostile mime instead of Alpha Animals' creature.
  - With **Alpha Genes**, the mime gets its cut skin and skull face back, fitted to every
    RimRound body.
- **Alpha Genes** — its body genes (cancerous, scaly, rocky, slug, slimy, mime, gaunt,
  silver, nereid, robotic, forsaken...) get their own coats on every RimRound body, built
  from their own sprites (`furgen.py alphagenes`; loaded only with Alpha Genes).
- **Vanilla Nutrient Paste Expanded** (required) and **Reimagined Progression** — food
  network bridge, research-tree compat.
- **SwellGlow** (bundled) — adipose genes (hardy adipose, buoyant frame, gluttonium
  tolerance) and the **Swellkin** xenotype, which turns up now and then in mixed factions.
- **Odyssey** unique weapons — **gluttonium rounds / pellets** traits (puff targets up;
  mostly wears off). With **Unique Weapons Unbound**, fitting one costs gluttonium.
- **Royalty / Vanilla Persona Weapons** — the **gorging** persona trait feeds its wielder
  whenever it kills or downs someone.
- **Vanilla Weapons Expanded – Non-Lethal** — **gluttonium dart gun** (sedates and
  swells) and **sweet-slime foam grenades** (put out fires, coat everyone in slime).
- **Dubs Rimatomics** — dedicated Rimatomics Research Bench tree (**Gluttonium Power**,
  **Gluttonium Breeder**, **Maw-Core Reactor**, **Void-Gluttonium Sabot**), 3 tiers of
  steam/loom/cooling-wired Gluttonium reactor cores, Plutonium Processor / Storage Pool fuel
  rod support, and Punisher Railgun chain-burst sabot rounds.
- **Vehicle Framework** — caravan diet and fullness handling.

## Dependencies
- **Required:** Harmony, Humanoid Alien Races, Vanilla Expanded Framework,
  **Vanilla Nutrient Paste Expanded**
- **Required for the flesh dimension, constrictor, sweet slime and meld content:** Anomaly
- **Required for the Feedees rituals:** Ideology
- **Recommended:** SpeakUp, Intimacy series, Lactation Expansion
- **Optional:** Royalty, Biotech, Odyssey, and the integrations above

---

## What's New
- **Industrial Fattening Complex (IFP) & Feeder Meme**: snug-expanding 3×3 IFP bays with
  ARC-style Mk I → Mk II → Mk III modules, Safe/Stretch/Overload/Stress-Limit modes, weight
  conditioning & Gorging Spree break, the **Feeder** meme (**Metabolic Technician** role &
  **Communal Feast** ritual), 1×1 **Inline Slurry Booster Pump**, 2×2 piped **Hydro-Gel
  Synthesizer** (Medical IV Saline BloodLoss reversal + Nutri-Gel Polymer Food/VNPE synthesis
  with kidney/metabolic/activity-scaled drain), 2×2 **Central Pharma Manifold**, integrated
  **Dairy** plumbing, **Constrictor Bio-Feeding Rig**, and the unified 5×2 **Metabolic
  Control & R&D Console** (Rimatomics-style `Complex` side tab, parallel Console-only R&D
  bench with zero vanilla Research tab clutter, and built-in `? Operations Guide`).
- **Piped Flux Logistics & Dubs Rimatomics**: Lead-Lined & Bioferrite Void-Flux conduits,
  5.5-cell **Flux Siphons**, **Flux Accumulators** (with exterior Exhaust Stacks & immune
  android carrier-dust saturation), **Flux Food Irradiators**, **Killbox Flux Vents**,
  **Flux Beam Emitters**, **Gluttonium Decon Arches**, and full **Dubs Rimatomics**
  integration (**Gluttonium Power** T1, **Gluttonium Breeder** T2, **Maw-Core Reactor** T3,
  and Punisher-gated **Void-Gluttonium Sabot** rounds with custom preview schematics).
- **The DeBloat update**: one strain mechanic for overfilling (stomach and constrictor),
  one bursting switch for every burst, constrictor milk through lactation, the Feedee's
  persuasion abilities, and dead code, non-functional settings and the core patches
  FeedOther used to strip out at startup all removed.
- **Gorge constrictor**: load-based fight-off, bursting, tearing off, binding research and
  ritual, the **constrictor vat** with mutations, study payoffs, codex entries; latched
  look redone (rides behind its victim, sized by what it holds; coils fit ratkin and
  other custom bodies); ghouls and the void-touched can't be burst.
- **Ghoulish lust** for fattened ghouls, and the **gorge gland** ghoul implant.
- Fur (furskin, expies) is drawn on RimRound bodies instead of being hidden.
- Gene tails (expies, Biotech) stick out of the rump on RimRound bodies instead of being
  buried inside them, and grow more gently with the body.
- **Sweet slime**: invisible non-lethal stalker, seed, spread, slime cocoons, slime spawn,
  pink slime coat, extraction surgery.
- **Feedees** meme: worship ritual, seam-calling ritual, feedee role.
- **Fattening commission** quest; **void surge** event (void exposure).
- **Gluttonium diffuser**, **stretch serum**, **void echo milking rig**, SwellGlow
  **adipose genes** and **Swellkin**.
- Touch interactions **act themselves out** (wall pin, kneading, circling, nursing,
  tail stroking); shared feeding shows eating.
- Integrations: SpeakUp chitchat, VNPE Reimagined, Odyssey/UWU weapon traits, gorging
  persona trait, VWE Non-Lethal weapons.
- **RREE made to work**: enbiggener gas and fattening growths now fatten, the IED uses
  enbiggener shells, the appetite stimulant is craftable (and keeps its bonus through
  saves); the fallout event is retired in favour of void surge.
- The **gorger horde** faction, with bloatpop packs, slurry launchers and tenderizers.
- Tail groping only targets pawns that actually have a tail.
- Fixes: auto-feeder disconnects and hose range, void-portal lifecycle, stale constrictor
  state through save/load, the pump animation freezing when zoomed out, character tabs
  hidden for non-weight pawns, several Player.log errors.

Earlier: flesh dimension / void maze, void echoes, meld content, gluttonium exposure,
the density-aware food network, and the ported `RimRoundFeedOther` companion.

## Credits
- **Ported companion (`RimRoundFeedOther`)** from the community fork
  **`6retroforlife9-gif/RimRound`** (branch `Feed-other-and-fixes-to-1.6`, build v1.0.69.22):
  https://github.com/6retroforlife9-gif/RimRound — builds on the original by **Niwatori401**.
- The **sweet slime** is inspired by *Melting Love* from Project Moon's *Lobotomy
  Corporation* ([wiki](https://lobotomycorporation.wiki.gg/wiki/Melting_Love)).
- **Sound/asset credits:** see **ATTRIBUTION** (CC-BY voice/SFX).
- Community-contributed content: SwellGlow (Galactase/Bun), meatslop clothing (Gosuke),
  various fixes (digifox_, Toggle, prototype99).

## License
Unlicense unless otherwise specified; some assets CC-BY (see ATTRIBUTION). The ported
`RimRoundFeedOther` content follows the upstream repository's terms.
