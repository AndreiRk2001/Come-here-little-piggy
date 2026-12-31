# Come Here Little Piggy: game design

Status: prototype. Last updated 2026-12-31. Marks: **[done]** in the game, **[decided]** decided but not built, **[open]** to discuss.

## 1. Premise
Asymmetric multiplayer survival / PvP for 4 players: one **Wolf** and three **Pigs** (Nif-Nif, Nuf-Nuf, Naf-Naf).
By day the Pigs gather resources and build shelters; the Wolf prepares in the forest. By night the Wolf comes out to destroy the shelters and hunt.
The Pigs are not forced to cooperate: they can ally for a while, compete, or even sabotage each other for fun.

Feelings to aim for
- **Wolf:** adrenaline, fear of starving, the thrill of the chase.
- **Pig:** pressure and ingenuity: build well, hide well, run at the right moment. [open: needs confirming]
- Tone: dark fairy tale, friendly forest by day and threatening by night. A simple game for friends ("friendslop"): keep the scope small.

## 2. Match
- 4 players (1 Wolf + 3 Pigs), lobby with character choice and a start vote. If everybody picks a Pig, one is drawn as the Wolf. [done]
- Day 300 s + night 180 s (3 min), repeating; sunset in the last 15 s, fog gone in the last 5 s. [done]
- A match lasts about 3 days/nights (~30 min) when the Wolf starves. [done, by the rules below]
- Ending: result screen, play again / leave. [done]

## 3. Victory (individual) [done, except the sabotage]
- **Pigs:** if the Wolf dies, every Pig that is **alive** wins. A dead Pig does not win ("its on him").
- **Wolf:** wins when every Pig is dead.
- The only clock is the Wolf's hunger: 3 segments, one lost at the end of each night unless it ate a Pig; at 0 it dies. Only eating **Pigs** feeds it (no other animal).
- Pigs can also hurt the Wolf with thrown stones (see 5).
- Dead Pigs can SPECTATE: a free camera that flies through walls and trees but not out of the playable area. [done]

## 4. Pigs
- Resources: hay, wood, stone (gather times 0.6 : 1 : 1.5), apples for hunger. [done]
- Building on the plain only: foundation, wall, wall with a real door (opens and closes with E; the Wolf cannot work it, it has to break it), roof, and a **ladder** (wood only, leans on a wall; W climbs up, S down, at the top W steps onto the roof). [done]
- (older line) - Building on the plain only: foundation, wall, door wall, wall with opening, roof. Materials differ in cost and HP (hay 80, wood 150, stone 300). Repair costs half. No limit on pieces. [done]
- Resource layout test: hay 85% on the plain / 15% in the forest, wood 45% / 55%, stone 25% / 75%. [done]
- Hotbar: **1 BUILD** (hammer), **2 DEMOLISH** (sledgehammer: own pieces and scenery), **3 STONES**. The same key again puts the tool away. [done]
- **Stones:** hold left mouse to charge (farther throw), right mouse zooms; 3 stones per throw (lost on a miss); 5 damage, Wolf slowed 40% for 1 s and stunned 0.5 s (only from a nearly full throw); 5 s cooldown; the Pig moves 35% slower while aiming. [done]
- Hide in bushes (E), only the ears show. [done]
- Stones can also knock hanging apples down (ripe or not); only a ripe apple can be eaten, an unripe one is lost. Apples fall by themselves every 45-90 s. [done]
- Hunger: 100 / 750 s, apples +25%; at 0 it drains HP over 30 s. [done]
- Healing: a Pig eats a rare healing flower (hold E): 10 HP, 1 per second, not at once. At most 3 flowers on the map, first ones in the last minute of day 1, then they grow back at random times anywhere on the plain or in the forest (never in the cave). The Wolf heals 1 HP per squirrel eaten. [done]
- Apple buff: 10% faster wood gathering for 15 s (before: stone). [done]
- Squirrels: only 3 perk offers per day, the others only heal; they stay out of the fog band. [done]
- Sabotage between Pigs (a wooden lasso that stuns, a trap hidden under hay): to explore. [open]
- **Golden apples**
  - **Decided and implemented [done, to be playtested]:** a golden apple grows on an apple tree. It uses extra branch spots, so the number of normal apples is not reduced. It is rare (about 2 a day at most). It can fall by itself or a stone can knock it down, like any apple. A Pig eats it on the ground with E (held) and gets augment cards (below).
  - **Implemented but PROVISIONAL (chosen by Claude, not confirmed):** the chances of 0 / 1 / 2 apples a day (20 / 40 / 40%, about 1.2 a day, probably too many); it appears between 10% and 70% of the day; it falls by itself 12-30% of a day after it appears; only by day; every golden apple (hanging or fallen) is gone when the night starts; it gives no hunger and no wood buff. All values are in the Inspector (`GoldenApples`, `AppleTrees`).
  - **Fallen golden apples:** a fallen golden apple has no timer of its own: it stays on the ground only until the end of the day (eaten, or removed when the night starts). A golden apple that appears or falls late in the day therefore may exist for only a short time. No minimum lifetime is guaranteed.
- **Pig augments**
  - **Decided [confirmed]:** after eating a golden apple the Pig gets 3 random cards (not owned yet), after the same short delay as the Wolf's squirrel cards, with a GIVE UP button and no timeout. The augments are permanent. **BIGGER ROCK:** bigger stone and hitbox, +2 s stun; the throw cooldown stays NORMAL (5 s, no penalty). **SMALLER:** -25% body size and hitbox. **FASTER GATHERING:** +10% gathering speed for everything: the gather speed is multiplied by 1.10, so a gather time is divided by 1.10 (not reduced by 10%). With the pickaxe (stone +40% speed) and the apple (wood +10% speed) the speed multipliers multiply: wood with apple = 1.10 x 1.10 = 1.21x, stone with pickaxe = 1.10 x 1.40 = 1.54x.
  - **Implemented [done, tested by numbers on the host]:** the cards, GIVE UP, permanent augments, SMALLER (-25%), BIGGER ROCK (bigger stone and hitbox, +2 s stun, normal 5 s cooldown) and FASTER GATHERING. **All gathering bonuses now use the same logic:** each is a speed multiplier and the gather time is the base time divided by the product of the multipliers. Pickaxe (stone) 1.40, Apple buff (wood) 1.10, augment (everything) 1.10. Tested: log 7.00 s to 6.36 s (augment), 5.79 s (augment + apple, 1.21x); stone 10.50 s to 7.50 s (pickaxe, 1.40x), 6.82 s (pickaxe + augment, 1.54x). **Change to an old rule:** the pickaxe was coded as 0.6 of the time (about 1.67x speed); it is now exactly +40% speed (1.4x), as the rule "stone gathers 40% faster" says. Not yet tested in the game with hands and mouse.
  - **PROVISIONAL (not confirmed):** the stone size factor (1.7x); that the bonuses multiply each other (multiplication is used for now; adding them is the alternative); the extra augments SLOW HUNGER (-15% hunger drain), QUICK REPAIR (repair cooldown 3 s instead of 5) and LIGHT FEET (+6% speed); the Pig standing still while it chooses; 3 cards a time.
- Repair: half of the build cost, 5 s cooldown between repairs. [done, confirmed; not yet verified in a game]
- **[open] PROVISIONAL / OPEN about golden apples and upgrades:** how a Pig tells a golden apple from a red one that is still ripening (the playtest showed players knocking it down unripe, and nobody found one on the ground); how often they appear (0.6 a day was only a proposal); whether it should also feed; a simple skill tree with 5 points per night survived, instead of or next to the apples; balance (the Wolf gets 3 upgrades a day, the Pigs almost none).
- Pig upgrades (unlock traps, speed, faster or cheaper building). [decided, not built]
- **Pig skill tree [decided in chat on 2026-12-31, mostly not built; every number PROVISIONAL / OPEN]:** three masteries (Hay: mobility/stealth, Wood: construction/traps, Stone: combat/defense), each with two columns of four slots joined by lines (a slot needs the one above), a "+" on every slot as in World of Warcraft, passive bonuses included, the first slot of each mastery being that resource's gathering speed. About 9 points per normal match (3 nights x 3 points, **OPEN**); a skill costs 1 at first, active skills about 3, tiers open after N points in a column (to be tested), so a Pig cannot take half the tree. Ideas still open: a backpack (carry limit) as a Hay/other skill, more HP and regen in Stone. **Hay teleport (decided design, not built):** only between your own hay piles, F opens a targeting mode (screen darkens like Deadlock's Slowing Hex, only usable piles stay bright with the key shown, range circle about 20 m), crosshair + F selects, 0.75 s wind-up with sound at the origin only, any damage interrupts it (no cooldown if cancelled), reduced movement during the wind-up, cooldown and a teleport are not one-way; piles: max about 6, build cooldown, not inside houses, a bit more HP, the Wolf sees them but not who owns them. **[done, placeholder]** the Y screen (`SkillTreeUI`): three panels of 2x4 slots with lines, greyed "+", hover text; no points, no effects.

## 5. Wolf
- **Slash** (slot 1): 25 damage (a Pig dies in 4 hits); after a hit on a Pig the Wolf is slowed to half for 1.5 s. [done]
- **Blow** (slot 2): hold left mouse to fill the bar, release to blow for 3 s while the Wolf stands still (reach 18 m, wide cone; charging walks at 10% speed; not in the super sprint). A faint cone from the mouth pushes Pigs (no damage, no ragdoll; a Pig hiding in a bush is thrown out and the bush is blown away) and damages pieces: hay 100%, wood 40%, stone 0. Cooldown 6 s. [done]
- **Day:** held in the forest. **Super sprint** (double Shift, forest and day only): 12 m/s, bar 7 s, refill 20 s, runs on four legs, cannot be stopped once started; at dusk it drains in 1 s. [done]
- **Squirrels** (caught only with a slash): each gives 3 random perk cards after the squirrel flashes white and vanishes (0.5 s); the Wolf stands still while it chooses. Perks stack: permanent small ones (+2.5% damage, +2.5% speed, +10% jump) and strong ones for the next night only (+15% damage, +12% sprint, +40% jump). Squirrels also add +5% damage to buildings per squirrel eaten (max 3, until next day). [done]
- Stunned Wolf: cannot move or attack; dizzy birds circle its head. [done]
- Ideas for the Wolf's day: tracks and scent of Pigs, patrol points, more forest resources so Pigs must come in, the cave. [open]

## 6. World
- 142 x 142 m: a round irregular plain inside a forest. Border: fences, trees and stones, four trails ending at closed gates, hills beyond. Props (carts, camps, barrels, rocks) are placed by hand in the scene. [done]
- Day/night lighting, ambience, heartbeat toward dusk. [done]
- **Cave** [done, first version]: the cave mouth stands on the first trail in the forest; walking into it teleports you to a closed room far outside the playable area (bed with the **wolf fur**, table with the **pickaxe**, rocks to hide behind, bones and chains); a glowing doorway takes you back out. Pigs and the Wolf can enter at any moment (one entrance). The fur: one per day (first Pig to take it), 60 s of wear as a cape that is put on and off with slot 4 (the time only runs while worn); the Wolf sees its wearer see-through, hardly at 3 m and clearer the closer it gets. The pickaxe: one per match, its owner gathers stone 40% faster. Drop with G / pick up with E, and what the Wolf gains there, are still open.

## 7. Open questions
- Win condition when Pigs compete: today the Pigs only win together (by the Wolf dying).
- What a Pig needs to feel hunted besides the Wolf (healing, traps, sabotage).
- What the Wolf does by day beyond squirrels and the super sprint.
- Balance of everything: the first playtest showed the Wolf winning almost always and the Pigs dying every time. [open]
- What happens when a player leaves (a Pig, the Wolf).

## 8. Scope
Core mechanics without which it is not this game: **building against destruction, the day/night timer with the Wolf's hunger, survival (hiding and running).**
Postponed until a real playtest: the cave and fur, trap/lasso, Pig upgrades, spectator, Q/E training minigame (cut), claw sharpening for stone.
MVP: 4 real players online (lobby, days and nights, a winner, play again), Pigs can hurt the Wolf, dead Pigs spectate, the Wolf has something to do by day, tested once with four people.

