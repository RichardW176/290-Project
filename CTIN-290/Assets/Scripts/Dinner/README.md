# Everything Is At Steak — steak prototype

Open `Assets/Scenes/DinnerPrototype.unity` and press Play. Everything except the kitchen model is built
at runtime by `DinnerGame` (Mom, your hands, pan, steaks, HUD, walls, lamps, audio), so the scenes stay tiny.

## A life in four levels

Time passes between the levels, not through dialogue: the same cook at four ages. What changes is your
eye height at the stove, your hands, who's beside you, the room, and how steady your hands are.
[N] on a level's ending loads the next one; the last ending lists every level's score ("A life in steaks").

| Level | Scene | Stage | Room (kitchen) | Mom | Your hands |
|---|---|---|---|---|---|
| 1 | `DinnerPrototype` | Child, 6 | Home (isometric kitchen) | **cooks**; you watch from counter height and press the key she asks for (H, F, E), she does the rest. Nothing moves on until you do (below). | small, red sleeve; one holds the end of Mom's apron string |
| 2 | `Level2` | Kid, 12 | Home again | **points**: stands beside you, reaches in, and says what's next — heat up first, then salt, flipping, butter, basting. No safety net: overcook it and the level fails (below). | small, green hoodie, one on the spatula |
| 3 | `Level3` | Young adult, 20 | Dorm (Cartoon Flat Kitchen until the dorm exists) | — | adult; the fridge shot every round |
| 4 | `Level4` | Old, 78 | Apartment (Cartoon Flat Kitchen until the apartment exists) | — | age spots, cardigan; the spatula trembles, each key lands a moment late, and a flip, salt or baste can slip. The steak comes to the table sliced. |

**The stove HUD builds up as it's taught.** Level 1 starts with only Mom's speech box: the Heat key appears
when she asks for heat, the side cards when she explains them, Flip when she says flip, the Heat gauge
when she explains the red block, Serve when she asks you to take it off (Salt and Butter stay hidden; she does
those). Level 2 starts with what Level 1 taught; Salt and Butter pop in with Mom's first tip about them.
Levels 3–4 show everything. Per level: `ShownAtStart` on the Life Stage asset (`H F S B E Bar Sides`).

**The tutorial waits for you (Level 1).** With `WaitForPlayer` on the Life Stage asset (Level 1's is), nothing
moves on by itself: each of Mom's lines waits for a click (or Space / Enter; the box says *click to continue*),
each key she asks for waits as long as it takes (she asks again every few seconds and never does it for you),
and while she's waiting the steak sizzles without cooking (`SteakCooking.Hold`). The steak can't go past a
perfect medium rare or a perfect crust (`DoneCap` / `SearCap`), and the butter can't burn. Mom calls the serve as
soon as the Heat bar's orange is in the red and the second crust is done, and the steak is made exactly perfect
at that moment (`MakePerfect`), so the tutorial always ends on a steak that rates 100.

**Its two big moments, the flip and the serve.** When the side cards appear, the crust bar of the side in the
pan glows and a tag under its card says *Flip when this fills*. The crust bar is full at a good crust, so "full
means flip" holds in every level. When it fills, the game eases into slow motion (the Life Stage's `SlowMotion`,
0.15 for Level 1, 1 = none; the edges darken, the sizzle drops in pitch), the tag says *Full! Press F*, the F
key pulses, and Mom waits. Press F (or click the F key on screen: all the pan keys click) and time comes back
up to speed. The serve works the same way once both sides are done: slow motion, *Perfect. Take it off the
heat!*, E pulses, she waits (`Coach.SlowForKey` runs both).

**No safety net (Level 2).** Mom's tips never pause, slow or block anything. With `OvercookFails` on the Life
Stage asset (Level 2's is), cooking the steak past `OvercookAt` (1.25, past well done) ends the level on a
fail screen, *Overcooked.*, with a **Try again** button. Levels without it keep the old behaviour: someone
serves it for you once it's burnt.

**The title screen** (Level 1) sits over a close-up of two browned steaks sizzling in the pan, from the side
(`DinnerGame.TitlePose`); Mom steps out of frame until Start. The steaks sizzle without cooking
(`SteakCooking.SetShowcase`), so they never burn however long the menu waits.
Anything still hidden also appears the first time you press its key.

Each level's settings are a **Life Stage** asset in `Assets/Resources/LifeStages/` (Child, Kid, Adult,
Elder), picked by `DinnerGame.Stage` in the scene. Edit them in the Inspector: place, age, intro and ending
text, the month and year on the wall calendar, the storyboard panels shown before the level, number of steaks,
fridge on/off, the tutorial's waiting and slow motion, whether overcooking fails, eye height, hand size and
colours, age spots, tremor, reaction delay, whether the steak comes sliced. (If an asset goes missing,
`LifeStageProfile.Defaults` has the same values.)

**Storyboard cutscenes**: the panels from the storyboard sheet are in `Assets/Art/Storyboard/`
(`L1_Family`, `L2_HomeTitle`, …), cut from the scan and upscaled. A level's `Cutscene` list plays before
its kitchen, one panel at a time on paper (any key moves on). They're low-resolution placeholders: export
the drawings at full size and overwrite the files under the same names to sharpen them.

**Dialogue** (the friends at the table, Space to turn and listen, Q) is switched off by
`DinnerGame.Dialogue`; the code is still there, and ticking it brings the dinner party back.

## The film ("the passage of time")

**Dinner > Record Film** in the Editor's menu plays the film cut and writes `Recordings/EverythingIsAtSteak.mp4`
beside the `Assets` folder: 1080p, 30 frames a second, with the game's sound, about two minutes. (**Record Film
(preview)** writes a quick 360p pass.) The game is stepped a frame at a time while it records, so the result is
smooth however slow the machine; the Game view is blank meanwhile, and the Editor leaves Play mode at the end.

The cut is `Film.cs`: no HUD and no words except the ones on the wall. Each level's scene shoots its own
segment (`DinnerGame.FilmChild`, `FilmKid`, `FilmAdult`, `FilmElder`), then the first kitchen comes back for a
moment (`FilmMemory`). A lifetime runs as one day: `Film.Hours` sets the hour each segment starts at (9:00,
12:36, 18:12, 21:36, then 9:24 again), and the wall clock runs on from there.

| Segment | Calendar | What's in it |
|---|---|---|
| Child | June 1954 | the calendar and clock, Mom at the stove, your hand on her apron string, the steak browning, the plate, the height marks on the door frame up to 6 |
| Kid | October 1960 | the same door frame up to 12, you cooking with Mom's hand pointing, the plate |
| Adult | March 1968 | the kitchen of your own, the fridge, cooking alone, dinner for one |
| Elder | December 2026 | the calendar at night, hands that shake, the steak sliced |
| Memory | June 1954 | Mom's hands at the pan again, then out |

A segment is a list of shots in film seconds: `Shot(seconds, from, to)` (a hold that drifts), `Frames(seconds)`,
`Lapse(seconds, speed)` (the steak browning fast, the clock with it), `Butter`, `Plate`, `FadeTo`. The only
sound is the pan and a ticking clock (`ProceduralAudio.Tick`); there's no music.

## The evening (shot by shot)

The evening plays as the storyboard's six shots:

| Shot | What you see | Where |
|---|---|---|
| 1 | Title over a side-on close-up of steaks sizzling in the pan: *Everything Is At Steak* across the top, **Start Game** / **Settings** / **Quit Game** along the bottom (mouse, arrows + Enter; Esc opens Settings) | `DinnerHUD.BuildTitle`, `DinnerGame.TitlePose` |
| 2 | *They're here* — over the two friends' shoulders, across the table | `_tablePose` in `ComputePoses` |
| 3 | The isometric cutaway with the HUD up: round box, evening bar, clock and day | `IntroPose`, `DinnerHUD` top bar |
| 4 | Every round: the fridge opens, your hand takes the steak tray off the middle shelf | `Fridge` in `Shots.cs` |
| 5 | Leaning over the stove: the pan on the front-left burner, your hand on the spatula, salt, mug, butter dish and two tubs on the counter; butter and rosemary go into the pan with `B` | `PanPose`, `DressStove`, `HoldSpatula` |
| 6 | Straight down onto the friend's plate (fork left, knife right, rosemary on the steak) while the rating card is up | `PlatePose` |

The fridge in the FBX is a solid box, so for shot 4 its body is swapped for an open shell with shelves and
food, and the lower door is reparented to a hinge and swung out; everything is put back after the shot.
During shot 6 the friends sit back (`FriendCharacter.SitBack`) so their arms don't cover the plates.

With the life stages: shot 1 (the title) is Level 1's only; the stage's storyboard panels play next;
shot 2 needs the dinner party (`Dialogue`); shot 3 shows the place and age; shot 4 only where the stage
has `Fridge` on (the dorm); shot 6 is straight down onto your own plate. The table below is the dinner
party as it was.

1. **Intro** — shots 1–3.
2. **Cooking, in rounds** (the stage's `Steaks`). Each round opens on the fridge, then you stand at the stove. The steaks cook in real
   time whether you look at them or not; the friends talk (sparsely) in real time whether you listen or not.
   - `H` cycles the burner: **high** builds a crust fast and burns fast, **low** is safe but slow —
     the evening drifts while you wait. Medium is medium.
   - Each steak has two faces. The face on the pan cooks through and builds a crust; `F` flips.
     `S` salts whichever face is up, so both faces need a pass. `B` puts the butter in, then each
     press spoons it over the top (basting). Butter on high heat for too long smokes.
   - `E` plates. A rating card comes up — score out of 100 and what the steak was — the table
     says one thing about it, and the next pair of steaks lands in the pan. The burner stays where
     you left it.
   - `Space` turns you around (stove ⇄ table). Facing the pan, their words arrive as muffled dots;
     facing them, the pan only reaches you as *pop* cues and sizzle. Pressing a pan key while turned
     around only turns you back — the sentence you were listening to is gone.
   - After a missed beat, `Q` asks *"what was that about?"* — the answer is always some version of
     "you had to be there".
3. **Ending** — after the last steak, over a close-up of the stove (`DinnerGame.EndShotFrom` / `EndShotAt` /
   `EndShotFov`, or an `EndShot` object placed in the scene): every score, the average, and which moments you
   were there for, with **Do it again** and **Years later** buttons (R and N still work).

## Tuning knobs (on the `DinnerGame` component)

- `Stage` — which Life Stage asset the level plays (see above); `NextLevel` — the scene [N] loads.
- `RatingSeconds` — how long the rating card stays up. (Rounds, start time and the rest per level are on
  the Life Stage assets.)
- `CookingMinutesPerSecond` — how fast the wall clock moves from the level's `StartHour`. The light follows
  the clock (`DayCycle`): the sun's angle, colour and strength, the procedural sky, the ambient light, the
  glow outside the window and the lamps are keyed to the hour — low warm sun in the morning, high and
  white at midday, gold then orange toward sunset, then a dim blue moon with the lamps on warm.
- `WorldScale` — the kitchen model is ~1.4× life size; friends and camera heights scale with it.
- `PanCenter`, `TableCenter`, `SeatHeight` — found from the model at startup; override if the model changes.
  The pan goes on the **front-left burner** (as you face the stove), found from the grate's bars, and its
  body (not its handle) is centred there; the spatula rests on the front-right burner (`SpareBurner`).
  Line VFX up with the pan at the burner centre, about (-1.025, 1.63, -1.328).
- `SteakCooking.PanSideRate` / `SearRate` — at medium heat a face cooks through in ~45 s and crusts in
  ~25 s; a careful high-heat steak takes about a minute, a low-heat one well over two.
- The rating scores doneness (45%), crust (20%), salt (15%), basting (10%) and evenness (10%).
- Dialogue lives in `ConversationScript.cs` — three short beats, some filler, one-line verdicts.
  Mom's lines (Levels 1–2) are in `Coach.cs`: the tutorial script (`MomCooks`) and the tips (`NextTip`).

## HUD

Built in code by `DinnerHUD` after the UI kit's art sheet (1920×1080 reference). The kit's drawn pieces —
the notebook-paper cards (coloured header band, dashed rules, red double margin, torn bottom), the pan with
its thermometer and the flame — are drawn in code by `UIArt` in the kit's colours, once each and cached, so
there are no image files; the lettering on them is live text. Plain rounded pieces (key caps, the gauge,
buttons, sliders), the small icons and the text helpers are in `UIKit`.

- **Top left — Serve**: a card with a blue band and a red **E** key on its corner; click it or press `E`.
  The round ("Steak 1 of 3") sits under it.
- **Top centre — Heat**: overall doneness. The orange fill creeps toward the red block (medium rare to
  medium: serve) and goes brown past it; the block throbs while you're in it. The pan hangs under the bar
  with its thermometer as the needle at the end of the fill, and the flame in it is as high as the burner's
  set (`H`). The word ("rare") is at the gauge's top right.
- **Top right**: the clock (as the kit draws it, "10:30 AM") and the age. Shown from the kitchen overview on.
- **Bottom — dialogue**: a sheet of the paper with the speaker's name on a tag in their colour over its corner.
  A key prompt in the line (*press F*) has a glow behind it that pulses with the lit key; plain lines don't.
  At the pan the friends' lines are muffled dots with no name, and the box narrows to clear the keys.
- **Right — Space**: the friends icon at the pan; a pan icon while you're facing the table.
- **Top left, under Serve — Side A / Side B**: red-banded cards (their size is `Hud > SideCardScale`), salt, butter
  and crust written on their lines. The face in the pan glows orange round its card and says *in the pan*.
  Butter reaches the face in the pan while it sits in melted butter, and the face up each time you baste
  (display only; the score uses overall basting). They used to sit along the bottom, crowding the dialogue.
- **Bottom right — H F S B**: pale key caps; the key Mom wants pulses, its word orange. *Butter* becomes
  *Baste* once it's in. Facing the table, these give way to **Q** *What was that?* when there's something to ask.
- **Settings** (`Esc`, or the title's Settings button): the kit's green card — **Resume**, **Menu** (back to
  the title), **Exit Game**, and **Music** / **Sound Effects** volumes, kept between sessions (`GameSettings`). The game
  pauses while it's open (`DinnerHUD.Paused`: time and sound stop, keys are ignored). Sound effects are
  everything through the AudioListener; there's no music yet — a music source calls
  `GameSettings.RegisterMusic` to follow the Music slider instead.

Fonts: the kit's — **Luckiest Guy** (`DinnerGame.DisplayFont`: headings, keys, buttons, the title) and
**Sniglet** (`TextFont`: the clock, dialogue, labels; Sniglet ExtraBold is its bold) — in `Assets/Fonts` with
their licences (Apache 2.0, SIL OFL). Any TMP font asset works there; Carter One is still in the folder, unused.

Tuning without code, on `DinnerGame > Hud` in the Inspector: the key glow's colour and strength, the side
cards' scale, the menu buttons' scale.

## The look

- **Painterly**, on each scene's **Global Volume** (profile `Assets/Settings/DinnerLook`): the override
  *Dinner / Painterly* (`PainterlyVolume`) has sliders for intensity (0 = off), brush size, strokes (wobbly
  hand-drawn edges and brush streaks), outline (ink round each shape's silhouette and creases), sharpness,
  hardness, canvas, ink and saturation. `Assets/Shaders/Painterly.shader` runs as the *Painterly* full-screen
  pass on both renderers, after post-processing and before the HUD. The same profile has tonemapping, bloom,
  a little contrast and colour, and a vignette.
- **Lighting** (PC quality level): sun shadows fitted to the room (12 m, 2 cascades), soft shadows from the
  table and hood lamps, stronger ambient occlusion, 4x MSAA.
- **The rest of the house** (`House.cs`). The first kitchen is a cutaway in front of a grey studio backdrop:
  the backdrop is hidden, its floor carries on, and its two walls run on past the corners, so the wide shot is
  filled with house. From inside, its two open sides are walls with skirting, panelling, a door with the
  child's height pencilled up its frame (to the level's age), pictures, a clock that keeps the game's time,
  and a calendar with the level's month and year (Life Stage: `Month`, `Year`); those exist only while the
  camera is in the room. The dorm / apartment kitchen loses its flat blue plinth: its floor tiles carry on,
  walls run on from the far corners, and the building beyond fades into the dark.
- **Characters and hands** are still built from primitives in code (placeholders an artist can replace):
  hands have two-joint fingers that curl, knuckles and nails; Mom has shoulders, hips, apron straps and a face.

## Things that only show when they should

- **Your hands** (on the spatula, the free one, the child's on Mom's apron string) are only shown in the shots
  through your eyes (the stove, turning to the table); in the wide shots they'd float in the air. The child
  holds the end of one tail of the bow at the small of Mom's back, pulled out toward them
  (`Mother.TugApronString`): reaching for her sweater instead put the fingers inside her.
- **The stove effects** placed in the first two kitchens (`StoveFlame`, `SizzlingOilSplatter`, `BlackSmoke`)
  are run by `StoveVfx`: the flame and its smoke with the burner (bigger on high), the spitting oil while
  steaks sizzle, the black smoke only while something's burning. Steam rises off the steaks in every kitchen
  (a small, pale copy of the flame's smoke puffs); the later kitchens, which place no effects, also get the
  black smoke. The steak's own plain white particles stand down wherever these exist.
- **Served food** goes in a `Served` group on the plate, cleared each round; the plate's own mesh is a child
  of it too. The round's steaks are laid side by side from their measured size, never through each other, on
  a 28 cm plate. Your place is set well in from the table's near edge.
- **The model's own pan and table setting** are hidden by where they sit, not by material name (the names
  shift between imports and had started hiding the chair seats and the floor).
- **First-person arms** carry on past the elbow to a shoulder outside the shot (`Hand.Shoulder`), so an arm
  never ends in the picture.
- **Props by the stove** check for a counter under them (`SurfaceUnder`) and slide left until they're all on
  one; the prefab kitchens have a gap beside the oven.

## Props from the packs

`DinnerGame.Pack` holds the prefabs (auto-filled from `Assets/Models/...` in the Editor if a slot is
empty; the saved scene has them assigned for builds). `Props.Spawn` fits every prefab to a world size
from its renderer bounds, so the packs' ~10× units never matter.

- **Ultimate Food Pack**: `Steak` (meat mesh split into down/up/side faces so each side browns on its
  own; fat cap tinted separately), `FryingPan`, `Plate2` + `Fork` + `Knife` + `Soda` at every place,
  `Bread`, `Bottle1/2`, `KetchupMustard`, `Jar_Large`, `Plate_Square` + `Lettuce` + `Tomato_Slice`
  salad, `Tomato`, `Pepper_Red`, `Mushroom`, `Broccoli`, `Egg_Whole`; `Fries` + `Broccoli` as sides
  when a round is plated onto a friend's plate.
- **LowPoly Kitchen Starter Pack**: `Spatula` (rests on the next burner, slides under the steaks on a
  flip), `CuttingBoard`, `KitchenKnife`, `MilkCarton`. Its materials were converted from Standard to
  URP Lit once (persisted); `Props.FixMaterialsForUrp` also converts at runtime as a safety net.
- The kitchen FBX's material names are not stable between imports, so `KitchenLayout` finds the
  stove/table/chairs/room by geometry (names are only a first guess) and hides the model's own pan and
  table setting by where they sit rather than by name.

## Notes

- Audio is synthesised at startup (`ProceduralAudio`); there are no sound assets.
- The FBX ships with a camera and three area lights; `KitchenLayout` disables them at runtime.
- `Run In Background` is enabled in Player Settings so Play mode keeps ticking when the Editor
  isn't focused.
