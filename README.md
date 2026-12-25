# Candy Cruisers V1.2.2

Unity rebuild in `john-thomas-gray/bass-invaders` (formerly `john-thomas-gray/color-chameleon`).
The previous version remains available at the `legacy-v1` tag and in the local
`/Users/johngray/swe/candy-cruisers-v1-archive` checkout. The active project is
`/Users/johngray/swe/bass-invaders`. See [Changelog](CHANGELOG.md).

Level progression is authored in [Assets/Resources/LevelMap.json](Assets/Resources/LevelMap.json).
Map IDs 1–4 appear as T1–T4. Map ID 5 appears as level 1, ID 6 as level 2, and so on.
After T4, the menu defaults to level 1. The progression notes below use map IDs.

Levels 1–4 retain their authored maps. From level 5, fleets use independently
shaped rows: five rows at levels 5 and 7, six at level 6 and from level 8 onward. Fleets are five wide at levels 5–6 and six wide from level 7. Existing backgrounds and soundtrack pools remain unchanged. Each fleet includes
all five non-Orange colors; Orange first appears at level 9, once per fleet. The special T levels have been removed; their row
system now advances through ordinary numbered levels. The previous mapping
system and complete spawn maps are preserved in
[the progression archive](Archive/previous-level-progression/README.md).

Edit that file and start a new run; no Unity level window or level assets are
needed. It contains each level's background, music and ordered `fleets`. Each fleet owns
`possibleColors`, optional `requiredColors`, `initialFleet` and `lineSpawns`.

Each `initialFleet` is a list of row strings from top to bottom, such as
`["rrbbrr", "rbrrbr", "bb00bb"]`. `lineSpawns` entries remain single row strings.
Spawn scripts use `r`, `b`, `g`, `p`, `y`, `o` for literal colors and `0` for a gap.
Digits `1`–`6` represent distinct random colors;
their assignments stay fixed through the fleet and all its incoming lines.
Use `*` for an independent random color per cell; each star can match or differ
from the others. Opening stars use `possibleColors`; incoming stars use the
captured opening palette and respect cleared colors and the one-Orange limit.
T1–T4 advance after their scripted fleets. The first numbered level requires
`4 × (displayed level + 1)` complete fleet clears. Starting at level 1 takes
8 clears and starting at level 10 takes 44. Every subsequent level takes
4 clears. The progress bar advances once per fleet. Incoming lines loop
within each fleet; the incoming-line cursor starts at zero for every new fleet.
Subsequent lines and Purple summons use only colors present in the resolved
opening, even when `possibleColors` contains additional candidates. Both cursors
reset on entering a level or restarting.
The row strings determine width, and each fleet's list length determines row count. See
[Level Progression](docs/LEVEL_PROGRESSION.md) for the complete format and examples.

Open this folder with Unity 6000.3.24f1, open `Assets/Scenes/Gameplay.unity`, and press Play.

The main menu opens first over a solid black background. Choose a level and click or tap Start to begin. Use P, Escape or the pause button to pause/resume; pause
and game-over menus offer Restart and Main Menu. Game over records positive
scores to a local five-entry leaderboard, which is also shown on the main menu.
Focus loss pauses the run until you resume it.
See [Menus and Pause](docs/MENUS_AND_PAUSE.md).

Character artwork lives under `Visuals` children. Firing, matching and defeat
have replaceable cue-prefab slots and animation hooks on `CharacterVisuals`.
See [Art Replacement](docs/ART_REPLACEMENT.md) for the artist-facing workflow.

The tongue has a continuous chiptune slide-whistle whose pitch follows its visible
length throughout extension and retraction, including slow deflected returns.
The reusable sound service supports shared volume/mute, pause, and replaceable tones.
Gameplay music recordings are local-only: keep full audio files in `Assets/Resources`
when playtesting, but Git ignores common music formats and their Unity metadata.
Clean clones run silently while retaining beat maps, loudness metadata and music-player code.
See [Sound Effects](docs/SOUND_EFFECTS.md) for tuning and adding cues.

Edit ability cooldowns in `Assets/Scripts/CombatBalance.cs`, in `CooldownRange`.
Each `Vector2` holds the minimum and maximum in seconds; Red uses the `default`
case. The function then multiplies both by 0.75 and adjusts the maximum by level,
with a floor of minimum + 3 seconds. Source values are authoritative when tuning.

To tune gameplay colors, open **Candy Cruisers > Palette Test** and press **Play**. The scene loads the regular game at displayed level 9 and selects [GamePaletteSettings.asset](Assets/Resources/GamePaletteSettings.asset) in the Inspector. To bring back the sliders, choose **Candy Cruisers > Palette Settings** or select **Palette Test** in the Hierarchy. The files in **Assets/Scripts** show source code. Inspector edits persist after Play mode and affect normal gameplay.

Expand **Global Palette** to adjust all colors. Each category has a separate foldout with the same three sliders and a **Reset** button. Reset affects only its own section. The neutral settings are **Hue Shift** 0°, **Saturation Multiplier** 1 and **Value Multiplier** 1.

- **Link Hue to Global** starts enabled. Uncheck it to set an independent rotation from that category’s original hues. Relinking keeps the local value for later. Keep Enemy, Player and Player Shot linked for visual color matching.
- Saturation and value multiply the global settings. Category Reset restores the neutral settings, relinks hue and turns off **Flicker**, **Squash & Stretch** and **Shake**.
- **Enemy**, **Player**, **Missiles**, **Player Shot** and **Particles** adjust the combat visuals. Player Shot includes the tongue and tip.
- **Regular Shields** controls individual circular shields. **Special Shields** controls group perimeters, including the yellow sections of copied shields. Each section also controls its shield's tracing animation.
- **Warp** controls fleet and row arrival portals, summon portals and their dispersal. **Abilities** controls movement arrows, imitation effects and the caster's flash.
- **Border**, **Background**, **Color Bars**, **Life Indicators** and **Text** follow the same gameplay events with independent colors. Color Bars includes the level progress fill. Text includes scores, labels and menu lettering.
- **Menu** adjusts the menu artwork and controls using the original five menu colors. Open normal gameplay to preview the main menu.

When an older palette loads, Special Shields starts with the previous shield settings and Warp starts with the previous Abilities settings. This includes channel choices. Select **Independent** for any effect you want to tune separately.

#### Advanced Color

Open **Advanced Color** inside **Global Palette**, any category or an effect channel. The defaults leave the artwork unchanged. The **Advanced Color Channel** dropdown works independently of the basic **Color Channel** and the animation channels.

- **Contrast** spreads or compresses colors around middle gray. **Gamma** brightens midtones above 1 and darkens them below 1. **Vibrance** favors muted colors.
- **Temperature** moves from cool blue to warm orange. **Tint** moves from green to magenta.
- **Black Level** and **White Level** set the darkest and lightest output values. Use **Shadow Tint** and **Highlight Tint** with their strength sliders to color the dark and light ends separately. **Preserve Blacks** and **Preserve Whites** protect pure black and white palette colors.
- **Opacity** scales the existing transparency and fades. **Emission** brightens the artwork toward white. **Bloom** adds a soft halo around bright artwork. These effects leave gameplay and input areas unchanged.
- **Quantization Levels** limits the number of shades per color component. Values of 0 or 1 leave the full range available.
- Under **Individual Colors**, expand a color to adjust its hue, saturation and value or enable **Replace Color** and pick a swatch. The original hue determines the group before any adjustments. Replacements retain relative brightness. Neutral grays stay outside the six hue groups.

To change only blue enemies and shots together, edit **Effect Channels > Channel 1 > Advanced Color > Blue**. Choose that **Advanced Color Channel** in **Enemy** and **Player Shot**. To keep the player matched, select it in **Player** too. The original gameplay color still determines matches.

Global adjustments apply first, followed by the category. Opacities multiply, bloom strengths add up to a maximum of 2, and a category replacement takes precedence over a global replacement. Selecting the same channel at both levels applies it once. **Independent** restores the saved local values. **Reset Advanced Color** clears just that section and its subscription.

#### Effect channels

Open **Candy Cruisers > Palette Settings > Effect Channels** to edit **Channel 1** or press **Add Channel**. Change **Channel Name** and press Enter to rename it everywhere. Names must be unique. **Color**, **Advanced Color**, **Flicker**, **Squash & Stretch** and **Shake** each have their own channel selector. **Player Shot** also has a **Wiggle Channel**.

To pulse the fleet, background and player together, configure **Flicker** on **Channel 1**. In **Enemy**, **Background** and **Player**, select **Channel 1** under **Flicker Channel**. All three follow the same timing, phase and peak settings. Leave their **Color Channel** set to **Independent** to keep their individual colors, or choose another channel to share the color adjustments separately.

Use **Edit** beside a linked dropdown to open its channel. Choosing **Independent** brings back the local settings. A category’s **Reset** unlinks its effects and resets its own controls. A channel’s **Reset** restores its effects for every subscriber and keeps its name. New channels have all animated effects enabled and no subscribers.

**Texture Flicker** components also have a **Flicker Channel** dropdown. Events still start and stop on each object independently. A triggered subscriber joins the current pulse. If the player or enemy body already receives that channel through its category, the pulse applies just once.

#### Flicker

For continuous flicker, expand a category in **Palette Settings** and enable **Flicker**. Each color pulses from its current palette settings to a peak and back. The colors share the timing and keep their own hue and opacity.

- **Flicker Timing** lets you choose **Milliseconds** or **BPM**. Switching modes keeps both settings.
- **Milliseconds per Cycle** sets the time for a full pulse from the current color to the peak and back. A setting of 500 gives two pulses per second. Zero stops the pulse. Existing rates convert to the equivalent cycle length.
- **Beats per Cycle** aligns the peak to the song. Choose 1/32, 1/16, 1/4, 1/2, 1, 2, 4 or 8 beats. At 120 beats per minute, one beat lasts 500 milliseconds. The pulse follows tempo changes automatically. Very short cycles can fall between displayed frames and appear uneven.
- **Peak Saturation** controls how vivid each color becomes. A value of 0 gives gray, 1 keeps the current saturation and 2 doubles it up to full saturation.
- **Peak Value** controls brightness. A value of 0 gives black, 1 keeps the current brightness and 2 doubles it up to full brightness.

For example, set **Enemy** to **BPM**, **1 beat**, peak saturation of 1 and peak value of 0.5. All six colors dim to half brightness on each beat. For a pale flash instead, try peak saturation of 0.25 and peak value of 1.5. Turning off Flicker keeps the settings for later.

For an event on one object, add **Candy Cruisers > Texture Flicker** to that object. Leave **Target** empty to use the character’s body or the renderer on the object, or assign a renderer explicitly. Enable **Flicker** and set its own timing and peak multipliers. The effect waits for a trigger. Fixed cycles begin when triggered. Beat-driven cycles join the song at its current position.

1. In **Character Visuals > Fired**, press **+**, drag the object with the component into the listener field and choose `TextureFlicker.BeginFlicker`.
2. Set **Duration** in seconds. The default is one second. Each trigger restarts the timer. To specify a duration in the event itself, choose `TextureFlicker.FlickerFor` and enter the number of seconds.
3. To let another event decide when to stop, set **Duration** to zero and connect that event to `TextureFlicker.EndFlicker`. For example, **Animation Finished** can stop the pulse when the animation sends its completion event.

The object effect layers over the current category color. Both timing modes keep animating while gameplay is frozen. Beat-driven flicker previews the paused tempo and resynchronizes when playback resumes. Event duration stays in seconds in either mode. Choosing **Disable Flashing Effects** on the opening warning suppresses both flicker modes for that session.

#### Squash & Stretch

For a continuous bounce, open **Palette Settings > Enemy**, enable **Squash & Stretch** and choose **BPM** and **1 beat**. Enemies compress on each beat and stretch halfway to the next. **Squash Amount** and **Stretch Amount** control the two halves independently. At the default of 0.2 each, height ranges from 80% to 120%. The artwork widens as it compresses and narrows as it stretches. Set either amount to zero to skip that half.

- **Milliseconds** sets the duration of one full cycle. A local event starts at normal size. Zero milliseconds disables the effect.
- **BPM** follows the same beat lengths as flicker, including **1/16 beat** and **1/32 beat**. Both timing modes keep animating while gameplay is frozen. **Disable Flashing Effects** also suppresses this animation.
- To synchronize the player and fleet, choose the same **Squash & Stretch Channel** for **Player** and **Enemy**. They can keep separate colors and flicker settings. Adjust the shared amounts and timing in **Effect Channels**.

For an event, add **Candy Cruisers > Squash and Stretch** to an object. Leave **Target** empty to use its character artwork or its own transform, or assign another transform. In **Character Visuals > Fired**, add the object as a listener and select `SquashAndStretch.BeginSquashAndStretch`. Each trigger restarts **Duration** in seconds, which defaults to one. Use `SquashAndStretch.SquashAndStretchFor` to supply a duration with the event. For an indefinite effect, set **Duration** to zero and connect **Animation Finished** to `SquashAndStretch.EndSquashAndStretch`.

Linked events join the channel’s current phase. A player or enemy body already on that channel receives the effect once. The animation combines with jumps and landings and keeps hit areas fixed. Standalone object transforms change only during camera rendering. Menu buttons keep their original touch targets, and closely spaced labels and icons limit expansion to fit their slots.

#### Shake

To shake a whole category, open **Candy Cruisers > Palette Settings**, expand the category and enable **Shake**. For one object, add **Candy Cruisers > Shake** and turn on **Continuous**. Leave **Target** empty for the object's own artwork or assign a different transform. The effect moves the artwork during rendering and preserves hit areas. The existing life-loss camera shake has its own controls.

- **X Range** and **Y Range** are maximum offsets in either direction in world units. The defaults are ±0.06 horizontally and ±0.04 vertically. Set either range to zero to lock that axis.
- **Color Bars** uses these ranges at the top of each jump. Shake builds as each bar rises and fades as it falls. Idle pulses and the level progress bar stay steady.
- **Shake Timing** sets the time between random destinations. The default is 80 milliseconds per step. Smaller values move faster, and zero stops the effect. **BPM** follows the song and supports all beat subdivisions.
- **Motion Curve** sets the progress between offsets during each step. The default eases in and out. A straight diagonal gives constant speed within a step. A curve that stays at zero until the end gives abrupt jumps. The offset stays inside both ranges.
- Select the same **Shake Channel** to move elements together. When a component takes over a category's artwork, its motion replaces that category's shake for the duration of the event. The other effects keep their own settings.

For a triggered shake, leave **Continuous** off. Connect a Unity event such as **Character Visuals > Fired** to `Shake.BeginShake` to use **Duration** (0.3 seconds by default). Call `GetComponent<Shake>()?.ShakeFor(0.2f);` to specify seconds in code. Use `ShakeFor(0)` to continue until `EndShake()`. Retriggering restarts the timer. A linked event joins the current channel step. Shake continues during Palette Test freeze and respects **Disable Flashing Effects**.

#### Tongue dimensions and solo preview

Choose **Candy Cruisers > Animation Preview**, select **Tongue Loop**, turn on **Loop** and press **Play**. The player fires straight ahead, retracts the tongue and rests for 0.3 seconds before repeating. The preview leaves the rest of the playfield empty. Use the color buttons, playback speed, pause and single-frame step to inspect the shot.

Click **Edit Player Shot in Inspector** in the preview, or open **Candy Cruisers > Palette Settings > Player Shot > Tongue**. In the Gameplay scene, select **Player > Tongue** in the Hierarchy to access the same three sliders directly on the **Tongue Shot** component under **Player Shot**. Both locations edit the shared **GamePaletteSettings** asset. Changes persist after Play mode.

| Slider | Default in world units | Effect |
| --- | ---: | --- |
| Base Width | 0.075 | Shaft width at the mouth |
| End Width | 0.11 | Shaft width at the far end, also used to size the tip bulb |
| Max Length | 8.4 | Distance from the mouth to the end of the shaft. From the usual mouth position of −4.4 the tip reaches a height of 4. |

Magic shots start at twice the selected widths. Width edits leave the collision radius unchanged. Max Length updates an extending shot, and a shot already returning keeps its turning point. **Reset** in **Player Shot** restores all three defaults along with the category's other settings.

#### Tongue wiggle

Open **Candy Cruisers > Palette Settings > Player Shot > Wiggle**. Ordinary and magic shots start with two outward waves. The wave fades with distance and disappears at 90% extension. Over the last 10%, the shaft narrows and the tip stretches vertically by up to 25%. Enemy or shield contact pulls the tongue straight immediately and holds the stretch for the entire return. A piercing shot stays taut after the first contact.

- **Amplitude** sets the maximum sideways displacement in world units. **Frequency** sets the number of waves along the tongue. **Direction** selects Outward, Inward or Standing.
- **Wiggle Timing** sets the speed. The default of 250 milliseconds gives four cycles per second. **BPM** follows the song. A linked **Wiggle Channel** shares settings and phase independently of the other effects.
- **Straighten At** sets the fraction of travel at which the wave ends. **Vertical Stretch** sets the extra height. **Pin Tip** keeps the visible tip on the aiming line. Changing these settings leaves the collision path, shot speed and reach intact.
- **Wiggle on Retract** adds a brief wave after a miss. **Damping** sets how long the stretch and optional wave take to fade after a miss.

For an event override, add **Candy Cruisers > Tongue Wiggle** to the player or tongue and connect **Character Visuals > Fired** to `TongueWiggle.BeginWiggle`. Set **Duration** in seconds or call `WiggleFor(seconds)`. A duration of zero holds the override until `EndWiggle()`. When it ends, the tongue resumes the **Player Shot** settings. **Reset** on Player Shot restores the enabled default wave.

#### Palette Test controls

Palette Test gives you unlimited lives. You start with two spares. Once the last spare jumps down and lands as the player, a new spare appears in its slot. Turn on **Invincible** to prevent hits altogether.

Manual edits in Palette Test apply to the shared palette. Automated Inspector checks use a temporary palette and restore the previous selection of palette settings without changing your saved or unsaved color values.

**Freeze** stops gameplay while keeping the palette editable. **Reset Fleet** restores the current formation, even while frozen, and keeps the palette and both toggle settings. The fleet also resets automatically when an enemy lands in the bottom row. Both resets preserve score, lives and level without awarding a clear. Test runs leave saved progress and the leaderboard unchanged. The [test scene](Assets/Scenes/PaletteTest.unity) stays out of normal builds.

Use the **Loop** dropdown to repeat **Tongue Shooting** or **Enemy Warp In** while the rest of gameplay stays still. These previews use the real tongue and warp effects without collisions or changes to progress. Palette edits apply live. **Freeze** pauses the selected loop, and **Reset Fleet** restarts it. Select **Normal Gameplay** to return to the fleet, keeping the Freeze and Invincible settings.

For spawn testing, open **Candy Cruisers > Spawn Overrides**. Enable **Override level eligibility**, then check the enemy types you want. These selections replace level unlocks for the next opening fleet, future rows, refill batches, and Purple summons; they do not change existing enemies or Yellow imitation. At least one type must remain selected. Turn the override off to restore normal unlocks. Settings survive Play mode and scene restarts within the current editor session, and the control is excluded from player builds.

In **Pause > Settings**, click or tap **Player** to cycle through **Bumbus 16** (the default), **Bumbus 32**, and the smooth **Original**. The game remembers the choice across restarts and uses it for the menu character, gameplay, and spare lives. All three share the same hitbox.

Open **Settings** from the pause menu for independent **Voice metronome**, **Visual metronome**, **Round clock**, and **Tongue sound** switches. Tongue sound defaults to OFF, saves across restarts, and controls normal and magic tongue whistles without changing music or other effects. Both metronomes default to OFF and save across restarts on desktop and iPhone. Voice ON replaces music with the looping spoken count; OFF restores the regular soundtrack. The counting track is excluded from regular song selection. Visual ON shows the top-right **BEAT** counter during gameplay, highlighting 1, 2, 3, 4 from the current track's beat map and downbeat offset; one is green. F9 toggles voice mode in the Editor and development builds; F10 toggles the visual counter.

Opening fleets build on four and hit full size on one. Full-set refills count the bars into one: two colors animate on three and four, then the fleet grows during the latter half of four and lands at full size on one.

The gameplay scene starts empty against a solid black background. The opening has ten enemies in two rows of five, using Red/Blue unless a development override is active. Opening fleets grow in over one beat. After a full clear, bars wait four beats before jumping two beats apart until Orange is introduced, then 1.5 beats apart, with each bar brightening throughout the four beats before its own jump. These buildups overlap. The next fleet grows during the final half beat without waiting for a measure downbeat. Ordinary new rows use a 0.8-second grow-in; Purple summons materialize a purple electric rift at an empty destination over three soundtrack beats, then appear fully on the fourth beat, with their color chosen from the currently spawnable colors. A fluorescent line traces each shield over four soundtrack beats. Ordinary shields trace a circle, and special shields trace the entire group along right-angle turns. The finished shields keep their original size and become protective when the trace closes. The formation reverses and descends only when its leading occupied column touches the playfield border. Empty edge columns allow more travel. Select **Enemy Grid** to adjust **Speed**; fixed Travel Distance is no longer used. The logical grid tracks sixty-six cells, unique enemy identities, occupied neighbors, and available colors.

Move with Left/Right arrows or A/D; fire with Space. On touch screens, drag horizontally to move and release a short tap to fire. Mouse dragging/clicking provides the same gesture controls for desktop testing. Movement wraps at the playfield edges; pointer movement takes the shortest wrapped route. The player's body shows the shot color. One tongue can be active at a time, and it follows the player while extending and retracting. The next color is chosen from eligible colors, weighted by all on-screen enemies of each color and their row depth, with lower enemies contributing more. Connected lines of special shield enemies include Blues and shield-bearing special Yellows, with horizontal, vertical, and diagonal connections. Only hittable colors remain eligible: targets behind shields in a column are excluded, while targets in open columns or in front of shields remain available. Each hittable shield enemy receives a weight multiplier of one plus its connected line's enemy count, so longer lines favor their Blue and Yellow colors. An empty grid disables firing.

The extending tongue passes through mismatched enemies. Its first matching hit clears that enemy and its connected same-color group through horizontal and vertical neighbors; diagonal neighbors do not connect. It then retracts from the hit position, without clearing more enemies on return. Hit detection checks the tip's full vertical travel each frame against current sprite bounds.

When retraction starts, the tongue previews the player's next color. The player adopts that reserved color on return. An earned magic charge immediately gives the returning tongue a fully rendered rainbow preview; spending magic without earning another charge restores a single-color return. The preview also follows reserved next-wave colors and rechecks colors that become unreachable during the return.

Level appears above Score on the left. The extra lives match the height of both lines together, and the leftmost spare jumps down when the player takes a hit. The COMBO box to the right of the lives shows the current multiplier, starting at `x1`. Shot feedback displays the score calculation, such as `20 x3 = +60`, and carries already-awarded points forward when later hits use a higher multiplier, such as `30 + 10 x4 = +70`. Fleet bonuses are added separately. A missed shot or player hit sends the lost multiplier to screen center, where it cracks into two halves and fades. The box immediately returns to `x1`. Pausing the game freezes the break animation.

At each occupied-column edge contact, survivors descend one cell and random level-eligible enemies spawn in the top row: five enemies through level 6, then six enemies from level 7 onward. With one Green, all five early-row columns occupied, and level-one speed, the first contact occurs after 50 seconds and subsequent contacts every 75 seconds. More ordinary Greens increase speed proportionally; zero ordinary Greens stop horizontal movement entirely. Level-one fleets therefore stay still until Green unlocks and actually spawns. Clearing outer columns delays contact. Columns and the grid origin are relabeled together when necessary so survivors do not jump sideways and a full new row stays inside the border. An occupied bottom row prevents additional descent and spawning, but the fleet keeps sweeping. The eleventh row reaches player height; only actual enemy-body contact in that row ends the run. Both player and fleet movement check the whole traveled segment, including fast moves, while wrapping does not count as crossing the middle of the field. Movement, retreat, player input, enemy abilities, and missiles stop, and a Game Over overlay offers Restart. Press R to restart at any time, or use the button after game over. Restart resets player state and timers, repeats the empty opening pause, then phases in the 10-enemy formation.

See [Occupied-column movement](docs/OCCUPIED_COLUMN_MOVEMENT.md) for the geometry, update sequence, row-placement strategy, and verification details.

Clearing the entire fleet pauses the fleet for one second, preserves fired missiles, resets the fleet's position and sweep timer, and spawns a fresh batch: 10 enemies at levels 1-2, 15 at level 3, 25 at levels 4-6, and 36 thereafter. Player movement and edge wrapping continue throughout this pause, including an ongoing touch or mouse drag. Firing waits for enemies to return. Select **Enemy Grid > Game Session** to adjust the refill delay.

The score and level display includes a nine-pixel-tall level-progress bar (three times its original height) and brief score/unlock feedback. Enemies award 10 base points in T1–T4 and 10 times the displayed level thereafter. Fleet clears award 1,200 in tutorials and 1,200 times the displayed level plus one in numbered play. Every distinct color destroyed by a shot immediately adds one combo streak point after that contact scores. Magic shots use the increased multiplier on their next contact, without awarding the same color twice in one shot. Host-colored hits on regular mimics count both destroyed colors; rainbow hits on regular mimics clear and score both groups. Returning adds no extra point; a miss or player hit resets the streak. Authored levels determine their fleet colors: levels 5–8 include Red, Blue, Green, Purple and Yellow, and Orange joins at level 9. Rows, refills and summons retain each fleet’s captured palette. Procedural overrides keep their separate unlock gates. The HUD, game over and leaderboard use one cumulative score. Level changes preserve points and combo streaks. Restarting resets both. The background remains solid black across wave and level changes. See [Level Progression](docs/LEVEL_PROGRESSION.md) for the dedicated level-by-level design reference.

The fleet steps on every beat: each live Green, including upgraded Greens, contributes 0.024 world units per second before level scaling. Each tick travels 80% of its former distance at the original cadence, so full sweeps take more ticks and the fleet moves 20% slower. The selected Green flashes a large, white-rimmed green rhythm-game arrow in the fleet's current direction. The arrow pops, slides, fades, and follows reversals while staying inside the playfield edges. Removing or converting the last Green stops the fleet. Purple preserves the original fleet-wide gap spawning. Its caster flashes with a violet halo throughout the three-beat portal buildup; the enemy appears on beat four, when its color is selected from the colors still allowed to spawn. Destroying the caster or moving an enemy into the destination cancels the spawn and disperses the portal. Regular Yellow copies an adjacent host color after two soundtrack beats and gains its regular ability, independently of the host's tier. It colors each host-facing half, allowing three-quarter coverage; opposite matching neighbors permanently convert it into a real enemy of that color. Yellow shots destroy the connected Yellow group, host-colored shots on a regular mimic destroy it and its host group while preserving other Yellows, and rainbow shots destroy both groups. Mimics promote host groups of two or more without changing their own tier. Surviving unsupported host groups demote when a mimic dies or detaches. See [Progression and abilities](docs/PROGRESSION_AND_ABILITIES.md) for exact timing and replacement contracts.

A minimalist arcade-style frame marks the playfield: a stronger inner boundary, chamfered outer outline, and bright corner brackets. Every line follows the player's displayed color, including magic flashing. The inner edges still mark the same wrap and fleet-turn boundaries; all decorations fit portrait and landscape screens.

Descent checks cover sparse formations, identity and color preservation, exactly one row per turnaround, long-frame boundary crossings, and full-grid blocking. The full suite also checks exactly-once fleet clears, batch sizing, fresh sweep timing, and a complete Play mode sequence through refill, game over, and scene restart.

Matching checks cover cyclic groups, isolated and diagonal enemies, full-fleet clears, nearest matching hits behind mismatched enemies, moving formations, and frame-rate independence. Play mode also verifies a matching chain clear and subsequent firing.

Red enemies fire straight downward missiles on independent beat-aligned cooldowns, with a bright flash in the beat immediately before firing. Missiles survive their shooter and fleet clears, keep moving and can hit the player during refill. They fly offscreen without wrapping, and their proximity-based flight audio follows their actual position. The descending slide and air sound becomes steeply louder nearby, drops significantly after passing the player, and is silent beyond the configured hearing range; side, bottom and lifetime cleanup allow missiles to become inaudible before disappearing. Straight and aimed missiles pass through the player during invincibility frames. A damaging hit removes the missile immediately. Pause and game over suspend them; restarting or returning to the main menu clears them with the scene. The player starts each run with three spare lives in addition to the active player, so four deaths end the run without a refill. Three miniature players replace the Lives readout and follow the player's color and beat. After each recoverable death, one miniature starts its loss animation on the next beat after the hit, then explodes before respawn. A normal hit hides and disables the player for 1.5 seconds, cancels the tongue, then respawns with another 1.5 seconds of flashing protection. The final hit plays the player death cue and opens game over, showing survival time and run totals for enemies and fleets cleared. Filling every bottom color-clear bar grants one extra life, capped at three spares.

Ordinary Blue enemies start without shields. Their initial cooldown begins at spawn, using a 2.25-7.5-second reference range at level 9, adjusted for level and converted to whole beats. The four-beat shield trace begins after that cooldown. Yellows that become ordinary Blues also start on cooldown. A mismatched tongue is absorbed by the nearest active ordinary shield and retracts, breaking the shield permanently. A Blue tongue bypasses the shield and can clear the Blue enemy normally. While the shield is down, mismatched tongues pass through. Upgraded Blue group shields start tracing after arrival or promotion, whichever comes later. New rows receive the same abilities, and defeated enemies stop using them.

Connected same-color groups of three or more promote to tier two for all five colors, shown as downward-pointing equilateral triangles. Upgraded Blues wrap their connected Blue group in a rigid perimeter shield: a mismatched ordinary shot turns the player grey and stuns movement until the tongue returns. Blue and magic shots bypass it. Upgraded Reds turn toward the player during their warning, fire a straight aimed missile, then turn back. Upgraded Greens retain their normal fleet movement contribution and beat rotation. Each raises game and music tempo by 3% only when its ability activates, once per special, leaving an upward green dance-pad arrow centered on it. Clearing special Greens animates down arrows and eases lost boosts out over one beat. Ordinary Greens retain count-based movement. Upgraded Purples can summon into one row below the lowest occupied row, including the bottom game-ending row, but never outside the grid. Special Yellows immediately display their copied color and gain its special ability while remaining logically Yellow. Yellow and rainbow shots destroy their Yellow group; ordinary host-color hits flash and detach them. Special Blue mimics have Yellow shields: Yellow and rainbow shots pass, while Blue and other ordinary colors cause shield shock and stun. Adjacent plain Yellows are excluded from copying targets; active mimics can supply their copied color. Enemy deaths cascade into colored digits by connection distance: an unlabeled first enemy, `2` at direct neighbors, `3` at the next ring. Each enemy's points are multiplied by its digit (the hidden first digit still means x1). Only chains of three or more earn multipliers. Magic shots add the preceding chain peak to local connection depths, so equally distant branches share multipliers and the next chain begins above the previous peak. Chains of one or two award base points and use unnumbered singleton pops without advancing or resetting the magic peak. Defeat counts and fleet-clear bonuses are unchanged. The replaceable presentation preserves immediate combat removal and scoring.

At level 9, regular Purple cooldowns use a 6-9-second reference range and regular Yellow uses 2.25-9 seconds, converted to whole soundtrack beats. Special Greens use a staggered beat-based cooldown and one-beat windup before their one-time tempo boost. All scheduled colors share the same one-beat warning window. Disconnected enemies retreat one space per soundtrack beat. Every level adds 3% of the initial fleet speed (up to twice that speed). Ability cooldowns preserve the former level-one ranges at level 9 and shorten both endpoints by 10% per level, down to a one-beat minimum. Levels 1-8 are progressively more forgiving; levels after 9 continue the same ramp. Whole-beat rounding can leave adjacent levels with the same endpoint. Existing countdowns are not shortened mid-cycle.

Clearing the last enemy of a color grants a magic shot, with up to two charges stored. The player changes color every 0.1 seconds when magic is ready or firing; the level-progress fill follows the player's displayed color. The next shot is a rainbow piercing tongue that hits any color, bypasses shields, and clears each hit enemy's same-color chain. It continues to full reach unless it clears the fleet, then visibly retracts. Misses spend the charge; blocked fire commands do not. Getting hit, clearing the fleet, or restarting resets magic, as in the original. The original color-wheel visual direction is intentionally replaced by the bottom color-clear blocks.

Cleared colors cannot appear in new rows or Purple summons while their color bars are powered. Colored segments at the bottom track consecutive color-clearing shots. A shot that clears no entire color releases all segments when it returns (or is canceled), playing the same bar power-down animation and sound as a partial fleet clear. Those colors' spawn locks release immediately without removing magic rewards. Returning colors can be cleared again to earn their bars and rewards anew. Each slot occupies 1/N of the full progress-track width, where N is the number of colors participating in the current fleet, including its cleared colors. Colors and counts come from `EnemyGrid.Fleet`. Slots stay fixed during the clear celebration and switch to the reserved palette when the next batch spawns. Override changes cannot bypass active color locks. If only locked colors are selected while enemies remain, the fleet still descends but adds no new row.

Magic shots fire immediately after accepted input and extend/retract four times as fast as normal shots (56/80 world units per second). Their artwork remains twice as wide, while both shots share a 0.20-world-unit collision width that bridges the gap between adjacent enemies. Magic directly targets at most one enemy per row and continues piercing later rows; same-color chains still clear normally. Equal-height contacts choose the nearer enemy, with matching color preferred when exactly centered. The wind-up and charge animation are no longer used. The player can move during the shot, repeated fire is blocked, and a hit or game over cancels the active shot. On the final enemy hit, both kinds of tongue visibly retract instead of disappearing. The refill waits for the tongue to return. Ordinary refills reserve a color from the already-planned next batch, preferring a different color when available. Full celebrations retain their final bar color as the next loaded shot. Bar jumps are two beats apart until Orange first appears in the run, then 1.5 beats apart. During a full-set celebration, the player, playfield edges and border match the next bar to jump. While the bars wait to start, the first bar glows and supplies that shared color. The final celebration color stays loaded when the next fleet arrives. Override edits during the pause affect later spawns, not that reserved batch.

Missile art is replaceable in `Assets/Prefabs/Red Missile.prefab`; shield art is assigned on **Enemy Grid**. The full checks cover shield hit ordering, recharge, matching bypass, projectile cleanup, swept player hits, cancelled shots, respawning, and protection expiry, including live Play mode behavior.

Disconnected enemies retreat upward as groups, one cell every 0.15 seconds, until they reconnect to the fleet anchored at the top row. Horizontal and vertical links count across all colors; diagonals do not. Groups keep their shape and are not destroyed by retreat. If the top row is empty, survivors rise to it. Adjust **Retreat Step Seconds** on **Enemy Grid** to change the pace. Logical cells and visuals move together, so matching and descent use the updated positions. Automated checks cover connectivity, shape preservation, color counts, timing, and reconnection after a connecting enemy is cleared in Play mode.

Art is reused from the original color-chameleon project. Replace Sprite Renderer sprites on the five color-named enemy prefabs in `Assets/Prefabs` to update enemy art independently of movement. Ability cues are isolated in `EnemyPresentation`. Camera framing keeps the background solid black and preserves the formation on portrait and landscape screens.

Run the editor checks from **Candy Cruisers > Run Checks** with Play mode stopped and scene changes saved. From the command line, launch Unity with `-batchmode -projectPath <project-folder> -executeMethod CandyCruisers.Editor.GameplayChecks.Run -quit -logFile <log-path>`. These checks cover grid occupancy, neighbors, color changes, wrapping, gesture classification, tongue locking/reset, movement timing, scene references, and camera framing. They render portrait, landscape, tall-phone, and tongue previews into `TestResults`.

The full suite also includes a separate Play mode check: launch Unity with `-batchmode -projectPath <project-folder> -executeMethod CandyCruisers.Editor.RuntimeGameplayChecks.Run -logFile <log-path>` (without `-quit`; it exits after testing). This verifies scene startup, enemy disable/enable registration, moving fleet, and tongue extension/return/refire during actual frame updates. Close the editor before running either batch command. Touch logic is covered by automated checks; physical-device feel still needs a phone playtest.

Choose **Shield Spawn** in **Candy Cruisers > Animation Preview** to play the six labeled shield scenarios in sequence. The preview uses the live mimic, retreat, and summon mechanics and takes about 42 seconds at 120 beats per minute and 1x speed.

For live inspection of the completed performance fixes, open **Candy Cruisers > Animation Preview**, select **Performance > All fixed issues** in the Animation dropdown, and press Play. The combined sequence takes about two minutes at the default tempo and 1x speed. Each issue also has an individual entry. Disable Loop to retain the final per-issue peaks; pause, step, slow motion and replay use the existing preview controls. Enable Sound effects for the audio sequence.

| Performance scenario | Scripted workload |
| --- | --- |
| Shield mesh reuse | Hold a dense shield, fire four real deflected tongues, move shield cells to open holes, then restore the formation. |
| Prepared sounds and key changes | Play 240 cue requests across all twelve keys and six built-in combo/bar pitches; report any newly generated clips. |
| Pooled death effects | Clear an ordinary chain, then perform two 65-enemy color clears in the same world; report extra burst objects and returns to the pool. |
| Mimic connectivity | Start fifteen regular mimics, hold their connections, disconnect and restore hosts, then convert ten copying junctions. |
| Player-color reachability | Hold a dense fleet, move the fleet and player, close/open movement lanes, promote a shielding group and expose the blocked color again. |

The panel shows the current phase, a rolling unscaled frame-time graph, the worst frame per issue, and reuse counters. World loading and fixture creation have separate timings; the first two frames after fixture setup are excluded from the live-play peak. Timed gameplay events remain included. These workloads make remaining spikes visible rather than declaring a frame-rate pass. Animation Preview is editor-only and excluded from player builds; automated preview checks capture desktop and tall-phone views under `TestResults/PerformancePreviews`. Run them with **Candy Cruisers > Run Performance Preview Checks**, or run the complete preview/transport regression set with **Run Animation Preview Checks**.

Before the first interactive frame, the game prepares a shared bank of built-in sound cues for all musical keys and prewarms 66 ordinary death bursts plus 66 color-clear bursts. This trades startup work and retained memory for fewer combat-time allocations; effects still animate every grain individually. Mimic resolution runs once per model revision, with shared copied-color connectivity results. Enemy promotion scans run only when the grid revision changes. If promoting a Yellow completes an imitation, the next refresh rechecks its host group. Shield updates and tutorial timers run independently of these scans. Player-color decisions reuse reachable intervals and weights until model state, collision bounds, reachable columns or special-shield eligibility changes; interval subtraction sorts only once. Shield meshes reuse an exact formation/ability-state snapshot, and contour tracing indexes outgoing edges instead of scanning the entire perimeter for each step. The full checks include repeated-query cache invalidation, all prepared sound variants, overlapping effect ownership, and repeated full-formation clears. Custom sound pitches outside the built-in set retain on-demand generation, and effect overlap beyond the prewarmed capacity can grow the pool.

For an isolated native performance probe, run `CandyCruisers.Editor.PerformancePlatformChecks.Build` with `PERFORMANCE_BUILD_PATH` set to an output app path. Set `PERFORMANCE_PLATFORM=ios` to export an ARM64 simulator project instead. The probe verifies that 100 unchanged refreshes skip promotion scans. It also checks mimic connectivity and player-color cache invalidation, shield caching and 66-enemy clears at 30, 60, and 120 frames per second, then exercises a live clear. It writes `performance-result.txt`, `performance-shields.png`, and `performance-dust.png` under the player's persistent data directory. These probes complement the editor and Play mode suites; they do not measure physical-device thermal behavior or touch feel.

For recorded human baselines, calibrated autonomous players and repeated difficulty experiments, open **Candy Cruisers > Difficulty Playtesting**. See [Difficulty Playtesting](docs/DIFFICULTY_PLAYTESTING.md) for recording, calibration, stage normalization, scenario batches and interpretation limits.
