## Settings (NML mod settings, two groups: 10 + 24 items)

**The main entry point is the NML mod settings screen** (main menu -> Manage Mods -> the gear on this mod).
It has two groups: `economy_general` (10 everyday items, table below) and `economy_advanced`
(24 advanced items, next section). The mod's own settings window stays as a **mirror / fallback**
(it is the only entry point without NML); both write the same fields.

The other ~140 values are still **internal tuning**: the defaults are the tuned recommended values, applied in groups
by the two presets below, and can still be overridden by hand in the game folder's `config.json`.

| Setting | Meaning |
|---|---|
| `econ_rework_enabled` | Master switch for the economic rework (treasury / market / specialty / control / estates / debt / monopoly / enforcement) |
| `nation_play_enabled` | Play a nation: Cabinet (treasury / policies / laws / records) and claiming |
| `market_takeover` | Market takeover: vanilla eating/refund uses this mod's market price (off by default) |
| `pace_preset` | **Pace presets**: phase caps 70 (relaxed) / 50 (standard) / 15 (fast) years, floors 20 / 10 / 4 years (a floor only means "never shorter") |
| `difficulty_preset` | **Difficulty presets**: 0=easy / 1=standard / 2=harsh (Gini 0.95/0.90/0.85, grace 12/8/5 years, wealth tax 20/30/40%, debt rate 4/6/9%, monopoly cut 10/15/20%, pressure decay 4/2/1) |
| `perf_preset` | Performance preset: 0=low / 1=standard / 2=high |
| `ui_scale` | UI scale |
| `hoi4_label_scale` | 1.0 | 0.5-3.0 | Country / alliance name size multiplier |
| `hoi4_label_city_scale` | 0.42 | 0.2-2.0 | City name size multiplier |
| `nation_claim_hotkey` | Hotkey to claim a nation (default G) |
| `pause_on_panel_open` | Pause the game while a panel is open |
| `log_worldlog` | World log (diagnostics) |

### Advanced settings (NML `economy_advanced`, 24 items)

The same NML mod settings screen has a second group holding every knob you normally should not touch
(the old bubble sizes and phase lengths live there). Every item writes the same config singleton and is mirrored by
the in-game page, which stays the only entry point when NML is not installed.

| Setting | Meaning |
|---|---|
| `hoi4_label_scale` | Country / alliance name size multiplier (0.5-8.0, default 1.0) |
| `hoi4_label_city_scale` | City name size multiplier (0.2-4.0, default 0.42) |
| `army_map_label` | Army map labels: names and strength (default on) |
| `gdp_nameplate` | Append GDP to kingdom/city nameplates (default on) |
| `smooth_border_over_steelatlas` | Keep this mod smooth borders when Steel Atlas is installed (default on) |
| `caravan_visible` | Draw caravan routes and markers (dispatch unaffected, default on) |
| `caravan_enabled` | Spawn and dispatch caravans (default on) |
| `caravan_per_kingdom` | Caravans dispatched per kingdom each round (0-40, default 9) |
| `caravan_max_inflight` | Worldwide cap of caravans in transit (0 = unlimited, default 200) |
| `sea_trade_enabled` | Sea trade (default on) |
| `boom_bubble_factor` | Bubble accumulated per gold of boom stimulus (0.05-0.5, default 0.15) |
| `bubble_threshold` | Bubble burst threshold; the larger of it and annual bubble x boom years is used (default 40000) |
| `inflation_bubble_boost` | Extra bubble while CPI is above 1 (0-0.5, default 0.1) |
| `boom_years` | **Boom years**: maximum boom length before a recession (2-5000, default 50) |
| `bust_years` | **Recession years**: maximum recession length before a depression (1-5000, default 50) |
| `cycle_enabled` | Economic cycle state machine master switch (default on) |
| `price_level_enabled` | Price level (price revolution, default on) |
| `estates_recompute_years` | Recompute the four estates every N years (1-10, default 3) |
| `market_recompute_years` | Recompute market prices and demand every N years (1-10, default 3) |
| `royal_trust_enabled` | Royal trust system (default on) |
| `royal_trust_difficulty` | Royal trust difficulty 0 = lenient / 1 = standard / 2 = harsh (default 1) |
| `equip_premium` | Equipment premium: price multiplier when equipping for gold (1.0-4.0, default 1.5) |
| `mobilize_salary_mult` | Mobilization pay multiplier (1.0-3.0, default 1.3; 1.0 = no uplift) |
| `log_verbosity` | runtime.log level: 0 = off, 1 = errors, 2 = important, 3 = all (default 2) |

**A recession is not just one crash**: recession/depression phases now apply continuous pressure — wages are scaled by
the phase multiplier (boom 1.10 / recovery 0.90 / recession 0.80 / depression 0.55) and coins are deflated every year
(recession 0.5%/yr, depression 2%/yr, proportional, applied to all civilized actors); boom and recovery never drain.
Without this, wealth just crashed once and regrew at full speed, which did not look like a recession.
**Why phases no longer flip in under 2 years**: cycle phases now have a **floor of 10 years and a cap of 50 years** on the standard preset, so every phase lasts 10–51 years (a 12-year Gini trend can end it early)
standard preset) — until it elapses no Gini trend or cap can switch the phase (a bubble burst, being a crisis, is not
blocked); and a Gini trend needs 5 consecutive years to count. So every phase lasts 4–10 years.
# Classical Economics

> WorldBox macroeconomics & nation-governance simulation mod ｜ Current version *2.3.0beta* ｜ Requires NeoModLoader (NML)

## Feature Overview

**Macroeconomics**
- Wealth tracking for every race (demons, aliens...): GDP, average wealth, Gini coefficient, CPI per kingdom
- Business cycle: Boom → Recession → Depression → Recovery; bubble bursts, famine and inflation
- Labor wages, banking credit & default contagion (spreading to weaker kingdoms), disaster shocks, inheritance with damage-based split
- Social unrest: rebellion → uprising → revolution; war plunder and dynasty monitoring

**Playable Government · Central Banker**
- **"Choose nation" button on the tab (flag icon)**: opens the nation list (sorted by GDP, up to 60 rows with GDP/population); **clicking a row claims that nation** and opens the Cabinet. The nation you play is marked ★ with a one-click "Open cabinet". Unclaimed / cooldown states are stated explicitly. It shares one rule set with the other two entries (hover + **G** on the map, or the ledger button in the vanilla kingdom window): 10-year switch cooldown, conserved founding funds
- Hover a kingdom on the map and press **G** (rebindable): claim / open the Cabinet
- Royal treasury: founding grant + periodic levies; policies, decrees, buildings and diplomacy spend real gold
- 6 ongoing policies x 3 tiers with slots (coinage / state monopoly / propaganda / poor relief...), one-shot decrees (relief / festival), **vanilla building placement** (10 kinds, click the map to build)
- Track record + nation GDP trend chart (last 40 cycles); **the Central Banker fully persists** (treasury, claim, policies, buildings, records, diplomacy and GDP chart history all save and restore)
- Diplomacy: war / peace (ransom when weaker) / alliances / gifts / bilateral economic pacts - two-level style (list → detail: three-layer crest + nation stats)

**National Law Law**
- **Every kingdom (AI included): 28 laws x 5 tiers + 16 policies x 3 tiers**, evolving yearly from national situation and 6 national natures
- Mutex law pairs, paid upgrades / free downgrades; effects genuinely wired into 9 engines (production/price/Gini/unrest/consumption/disaster/build cost/wages/military)
- Law bonuses visible on **citizen traits** (Scholar State, Militarized, etc.); codex persisted in saves
- Live aggregate-effect summary + semantic tier names (e.g. Commercial Policy: Laissez-faire → Command economy)

**Ruler Personality**
- Reads the **vanilla mechanic**: the reigning king's traits (greedy/deceitful/honest/content/ambitious/wise) and personality stats
- Greedy kings raise taxes, neglect schooling & healthcare, **skim the treasury into their pockets**, and avoid costly options; honest kings push anti-corruption, justice and fair taxes, and never skim
- Policy success swings ±25% by personality; **parliament law ≥2 halves every bias** (institutional check); the finance page shows the reigning king and traits

**Banking & Commerce**
- Real per-city ledgers: residents deposit, banks lend by rate/quota to low-income citizens, loans repay with interest, defaults write off — gold conserved end to end
- **Central-bank panel**: a new "Bank & Trade" cabinet tab with base rate / lending quota / reserve ratio tiers, Stimulus-Neutral-Restrain presets, and a three-light bank-run risk lamp
- **Real monetary policy**: net loan growth feeds the money supply (tunable factor), driving inflation and bubbles
- Commerce: markets yield yearly commerce tax; franchise / fair-price mutually exclusive policies; 5 new events incl. caravan ambush and bank run (**346 events** total)

**Decision Events**
- **346 events** across 6 families (finance/disaster/court/military/civil/diplomacy); condition-filtered yearly draw, max one per kingdom per year; **per-run event pool**: ~68% of events activate per world seed (chains / variant groups stay whole), **variant mutex groups** (same storyline, several flavors, only some per run) and **family-bias rotation** (per-run weights 0.65~1.4 — one run is disaster-heavy, another court-heavy); every run tells a different story; **expanded effect library**: declare war / form alliance / move capital / upgrade buildings / citizen rise & ruin / world war (rare, ~1/12 probability)
- **Chained storylines**: choices bear fruit across years (foreign loan → debt comes due; the heir's plot → loose ends; a defector → his ambition); **king-name immersion**: event text embeds the reigning monarch's name; court-intrigue events are exclusive to the player's kingdom
- Player kingdom: non-modal choice window + Cabinet to-do; the cautious option runs on timeout; AI kingdoms decide by national character and land in the event feed
- Event window rebuilt: filter chips (all/decisions/states & wars/economy) + fold by year + single-column timeline; **an always-open event window rebuilds only once per year**

**UI & Performance**
- The Cabinet **auto-refreshes after each yearly settlement**; **adjustable UI scale for fonts and buttons (0.8-1.6x, applies instantly from settings)**
- Frame-budgeted yearly settlement (4 ms/frame; taxes never reduced); automatic memory cleanup; background-thread statistics with no main-thread pathfinding
- 48 automated gates (38 behaviour contracts + 5 cross-file consistency + 5 build tooling) + performance audit; every gold transfer conserved. See `docs/门禁分层说明.md`
- Six-language UI (简体 / 繁體 / English / Русский), **always following the game's own language setting** (no separate option); slate-and-gold 9-slice UI

## Installation

1. Install [NeoModLoader](https://github.com/neoModLoader) (NML)
2. Put the `EconomyMod` folder into `WorldBox/Mods/`
3. Enable "Classical Economics" in the mod list



### Performance group (annual closeout)

The NML settings window adds a **Performance** group. Every key below is synchronized across `default_config.json`, `UnrestConfig`, `ConfigCallbacks` (AllConfigIds + bounded ParseInt + callback), and all four locales (zh / zh_tw / en / ru), verified by the fail-closed `tools/Test-ConfigDocs.ps1` consistency gate:

| Config key | Default | Range | Description |
|------------|--------:|-------|-------------|
| `real_time_refresh_threshold` | 2000 | 100-100000 | Refresh breaker: skip recompute when alive units reach this (UI-only refresh) |
| `real_time_refresh_budget` | 2000 | 100-100000 | Max alive units processed per lightweight refresh |
| `spending_cap_per_year` | 5000 | 1-100000 | Max wealthy actors processed per year |
| `banking_default_cap_per_year` | 500 | 1-100000 | Max kingdoms processed for credit/defaults per year |
| `banking_contagion_cap_per_year` | 500 | 1-100000 | Max contagion partners evaluated per year |
| `inheritance_scan_per_frame` | 2000 | 1-100000 | Max alive units scanned per frame in the 3-second inheritance window |
| `frame_budget_ms` | 4 | 1-100 | Max ms the annual closeout state machine advances per frame (snapshot/UI only after all stages) |
| `cycle_window_ms` | 2000 | 100-10000 | Total ms allowed for the whole annual closeout; on timeout extend to 5000ms first, then reduce spending → banking → other; tax is never reduced |
| `perf_diagnostics_enabled` | false | switch | Records closeout stage times (Stopwatch) and managed-memory deltas; logs only over-budget stages. OFF = zero overhead (default) |
| `cycle_alloc_budget` | 4096 | 1-1048576 | Per-cycle managed-allocation budget in KB (default 4096 = 4MB); the yearly summary flags cycles exceeding it |
| `memory_cleanup_enabled` | true | switch | Auto memory cleanup: when ON, trims static scratch/cache collections (TrimExcess) at intervals while the game is idle (default ON) |
| `memory_cleanup_force_gc` | false | switch | Whether to run one System.GC.Collect when the cleanup interval fires (the only GC entry point in the mod, allowed by the performance gate on this single line only; default OFF) |
| `memory_cleanup_interval_seconds` | 30 | 5-300 | Auto memory cleanup interval (s): minimum seconds between two automatic memory cleanups |
| `memory_cleanup_notify_enabled` | true | switch | Shows a top-banner toast when a cleanup frees a meaningful amount (estimated ≥0.5 MB or forced GC ran); the HUD memory status line and logs are unaffected |
| `nation_play_enabled` | true | switch | Central banker gameplay: nation claiming, royal treasury, ongoing policies and one-shot decrees (default ON) |
| `treasury_income_ratio` | 5 | 1-20 | Royal treasury income ratio: percent of city warehouse gold levied each cycle |
| `policy_slots` | 3 | 1-5 | Ongoing policy slot cap: maximum simultaneous ongoing policies |
| `nation_claim_hotkey` | G | text | Hover a kingdom on the map and press this key to claim/open the cabinet (Unity KeyCode name; blank disables) |
| `ruler_personality_enabled` | true | switch | Ruler personality: reads vanilla king traits/personality stats to sway AI laws, policy success, treasury skim, event choices (parliament dampens) |
| `bank_enabled` | true | switch | Master switch for banking & commerce (ledgers, central-bank panel, commerce tax) |
| `bank_money_supply_factor` | 0.15 | 0-0.5 | Share of net loan growth added to money supply (drives inflation/bubbles) |
| `bank_max_loans_per_city` | 20 | 1-100 | Cap on active loans per city |
| `bank_deposit_ratio_default` | 10 | 0-30 | Default yearly deposit share of resident wealth |
| `event_chance_player` | 0.35 | 0-1 | Yearly chance of a decision event for your claimed kingdom (0 disables) |
| `event_chance_ai` | 0.15 | 0-1 | Yearly chance for AI kingdoms (they decide by national character) |
| `event_cooldown_years` | 3 | 1-10 | Minimum years between any two kingdom events |
| `ui_scale` | 1.2 | 0.8-1.6 | Overall scale of the cabinet panel font and buttons; applies immediately |
| `pause_on_panel_open` | off | switch | Pause the game while a mod panel (cabinet / event feed / choice window) is open; time resumes when the last panel closes. **Default off.** It only takes over while the game is running and never overrides a pause you pressed yourself |


The economy panel overview shows a memory status line: last cleanup time, freed amount, managed heap and Unity used/reserved memory (`hud_mem_cleanup` / `hud_mem_cleanup_pending` / `hud_mem_usage`; the toast text is `memory_cleanup_toast`; all are locale strings in four languages, not config keys). The managed heap is the Mono GC view shared by the mod and the game; Unity used/reserved is the native-asset view — if the managed heap stays flat while Unity used keeps rising, the growth comes from the game itself, not the mod.

While the annual settlement runs, the HUD shows a settling marker (`settling_marker` / `settling_hint`) and manual collection / phase switching are disabled. The markers are pure locale strings (all four locales), not config keys.

### Economy rework group (R0 skeleton & data layer)

The mod settings page gains 6 switches (one master switch plus five layer switches), all **on** by default. The keys are kept consistent in five places (`default_config.json` / `UnrestConfig` / `ConfigCallbacks` / the six locales / this document) and are checked by `tools/Test-EconReworkSchema.ps1` (structure) and `tools/Test-EconMirror.ps1` (mirror):

| Key | Default | Range | Meaning |
|-----|--------:|-------|---------|
| `econ_rework_enabled` | on | switch | Master switch of the economy rework. **Off = pure vanilla behaviour (mirror)**: the annual hook returns on its first line, the kingdom treasury refuses writes and no flow is recorded |
| `treasury_enabled` | on | switch | Treasury layer: city / kingdom treasuries, redirected taxes, city-lord salaries and the king's privy purse (from R1) |
| `market_enabled` | on | switch | Local market: city supply/demand pricing and consumption settled at the local price (from R3) |
| `specialty_enabled` | on | switch | Specialties and the national market (from R4) |
| `control_enabled` | on | switch | City control: distance from the capital scales tribute and tax efficiency (from R2) |
| `estates_enabled` | on | switch | Biological estates: four wealth/occupation classes (from R2) |

R0 only lays the skeleton and data layer (a **read-only mirror**): the 6 switches, the `SaveSchema` additions (`rb_king_treasury` / `rb_city_specialty`, with `rb_schema_ver` raised from 1 to 2), the kingdom-treasury read/write wrapper, per-city extension data (a runtime table that dies with the city plus persisted fields), the point-to-point flow ledger (bounded ring buffer), and an annual read-only snapshot hooked onto `MapBox.updateObjectAge` (**exactly once per year**). With `log_worldlog` on, one `[经济] 年度只读快照 …` line is printed each year; with the master switch off that line never appears.

### Economy rework · treasury & flows group (R1)

The same group gains 7 numeric keys (the defaults are the signed-off design values); they follow the same five-place sync (`default_config.json` / `UnrestConfig` / `ConfigCallbacks` / the six locales / this document) and are checked by three new gates (`Test-TreasuryConservation` / `Test-TaxFlowReroute` / `Test-Inheritance`):

| Key | Default | Range | Meaning |
|-----|--------:|-------|---------|
| `leader_cut` | 0.2 | 0-1 | City lord's cut (seigniorage): share of the citizen tax kept by the lord; the rest enters the city treasury |
| `privy_purse_rate` | 0.10 | 0-1 | Royal privy purse: share of the treasury's **yearly inflow** going to the king personally (based on inflow, not the balance, so the vault is never drained) |
| `inherit_family_rate` | 0.7 | 0-1 | Share of a natural-death estate going to the family; the rest enters the city treasury (no family = all to the treasury) |
| `salary_village` | 30 | 0-100000 | City-lord salary, village tier (population < 50) |
| `salary_town` | 100 | 0-100000 | City-lord salary, town tier (population 50-200) |
| `salary_city` | 300 | 0-100000 | City-lord salary, city tier (population > 200) |
| `market_leak_rate` | 0 | 0-1 | Consumption refund leak: share of food / repair / crafting / fireworks payments truly destroyed instead of flowing back into the city treasury (0 = full refund) |

R1 implements 8 flows: citizen tax **80 % into the city treasury / 20 % to the city lord** (F3), lords no longer pay tribute from personal loot (F5 becomes an annual transfer from the city treasury), consumption payments flow back to the city treasury (F7/F8 across all four destruction sites: food / repair / crafting / fireworks), natural-death estates split **70 % family + 30 % treasury** (F13), city-lord stipends (F4, three population tiers) and the royal privy purse (F6, 10 % of the treasury's yearly inflow). **After this milestone every money-destruction path is closed** (`market_leak_rate` remains as a tunable sink valve). With `log_worldlog` on you can see `[经济] 金库结算 …` and `[经济] 遗产结算 …` detail lines each year; with either switch off everything falls back to vanilla behaviour (mirror).

---

## Controls

- **G** (rebindable): hover a kingdom → claim / open Cabinet (or the ledger button in nation/city windows)
- Cabinet tabs: Finance / Policies / Decrees & Build / Diplomacy / Law

## Links

- Full changelog (0.13.0 → 1.3.0): docs/更新总览_0.13.0_至今_简体中文.md
- [GitHub Releases](https://github.com/Gear-jake/ClassicalEconomics/releases)

---

Author: Jake ｜ Repo: github.com/Gear-jake/ClassicalEconomics

## R5 cabinet economy config (2026-10-16)

Tunables for national debt, monopoly, policy enforcement and the royal venture. All default to on; turning one off restores the pre-R5 behaviour.

- `nation_debt_enabled` — National debt (crown borrows from its own city treasuries)（默认 true）
- `nation_debt_rate` — Annual interest on national debt（默认 0.06）
- `nation_debt_issue_min` — Minimum debt issue size（默认 50）
- `nation_debt_city_cap` — Per-city subscription cap (share of city treasury)（默认 0.30）
- `nation_debt_default_years` — Years of arrears before default（默认 3）
- `nation_debt_haircut` — Haircut applied on default（默认 0.5）
- `monopoly_enabled` — Royal monopoly (tax a specialty trade into the treasury)（默认 true）
- `monopoly_rate` — Monopoly cut rate（默认 0.15）
- `monopoly_pressure` — Unrest pressure per city per year from monopoly（默认 1.5）
- `policy_enforcement_enabled` — Policy enforcement (codex multipliers scaled by control)（默认 true）
- `enforce_min` — Enforcement floor（默认 0.35）
- `enforce_control_w` — Enforcement weight of control（默认 0.65）
- `enforce_stability_w` — Enforcement weight of stability（默认 0.35）
- `royal_venture_enabled` — Royal venture (crown trades specialty stock)（默认 true）
- `royal_venture_share` — Share of treasury invested in the royal shop（默认 0.25）
- `royal_venture_pressure` — Unrest pressure from the royal shop（默认 2.0）
- `pressure_decay` — Yearly pressure decay（默认 2）
- `pressure_full` — Pressure value that counts as full（默认 100）
