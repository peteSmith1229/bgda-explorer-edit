# WorldExplorer

WorldExplorer browses and edits the game data of Snowblind-engine PS2 games: Baldur's Gate: Dark Alliance and
Dark Alliance II, Champions: Return to Arms, Justice League Heroes and Fallout: Brotherhood of Steel. Pick the
game from the toolbar (or Settings): it decides how files are decoded and which tools are offered. Dark
Alliance II files are read with the Dark Alliance formats for now.

- **Open** a `.GOB`, `.LMP`, `.CLP`, `.DDF`, `.SDB`, `.YAK` or `.HDR` file (Ctrl+O, the start page's recent
  files, or drag and drop). Files load in the background.
- **Explore** the archive in the left panel. Type in the filter box (Ctrl+F) to find entries by name or
  extension, e.g. `.tex` or `tavern`. Right-click an entry for its actions (export, replace, delete…).
- **View** the selection: only the views that apply to it are offered, e.g. a `.world` opens in the Level
  editor, a `.vif` offers Model, Texture and Details, an archive shows an Overview. Switch with the buttons
  above the content or Ctrl+1…6; the app remembers which view you prefer for each kind of item.
- **Animations**: an `.anm` plays on the model it is for, found among the models of its own archive (the Skeleton
  view has its bones alone). To see it on another of them, select that `.vif` first.
- **Overview**: a GOB's or archive's Overview has its Contents beside the facts at the top: the files as a tree,
  grouped by kind (Animation, Texture, Model…) with how many and their size. Open a group to see its files (on a
  GOB, each with the archive it is in) and click one to open it, just as clicking it in the explorer does. A level's GOB
  has Open Level, which goes straight to its level. A level's Details lists its elements: where each stands, its size,
  triangles and texture, and its water.
- **More info**: explanations are one short line with a More info link. Point at it to read the rest, or click it to keep
  the text open. View › Always Show More Info (also in Settings) opens them all, in every window.
- **Edit levels**: Ctrl+click an object or element, then drag the gizmo or type values in the properties panel
  (Enter applies). Its arrows and its ring take the left or the right mouse button, and Gizmo size in Settings makes
  them larger or smaller. What stands in a trigger's yellow box is picked and dragged through it; Ctrl+click the
  same place again for the box, and again for the floor or wall behind. Copy, paste, duplicate, delete, undo and
  redo are in the Edit menu, and all but the last two in the right-click menu, for elements as for objects. A copy
  is pasted where the mouse is; an element's only in the level it is from. The box at the bottom right has the X, Y
  and Z of the point under the mouse and of the selection, in the units objects use. The wheel (or PgUp and PgDn)
  moves the camera towards what is in the middle of the view, and on through it: there is no point where zooming in
  stops. An object or element whose position is far outside the level (more than 100,000 units from its middle:
  damaged data, or a typing mistake) isn't drawn, as it would stop the view finding anything under the mouse. A note
  at the top left says so and selects it, to be given a place or deleted; saved untouched, it stays as it is in the
  file. To turn something, drag the gold ring round with the left or right mouse button: it follows the cursor round
  its centre from any view, zoomed in or out. An object faces one of 16 directions, 22.5° apart: the properties
  panel's Facing box picks one (or its two buttons turn it a step either way), and the object turns straight away.
  Dark Alliance's models are shown the way round the game draws them: 0° looks along +x, 90° along +y (most are made a quarter turn off, which is
  only a matter of drawing: the facing, and what is saved, is the object's own).
- **Collision** (Dark Alliance): a level's collision is height maps inside its `.world`, not its meshes. In a
  level built from pieces (most dungeons, e.g. Cellar 1) each piece that can be bumped into has its own collision
  record, and it now follows the piece: move, turn, duplicate or delete a wall, pillar or crate pile and what the
  heroes bump into moves, turns, doubles or goes with it when you save. A duplicated element is also drawn by the
  game wherever you put it. Where one map holds the whole level's collision (the Tavern) element edits are still
  visual only, and monsters still find their way by the level's original path grid. Right-click a `.world` and choose
  Log World Structure to list its collision records, which elements own them, and its kd-tree.
- **Water** (Dark Alliance): the Level view draws a level's water as see-through sheets, in the colour its calm water has in
  the game (without the ripples). All of it is flat squares, each at one height; the ground around them makes the shore, so
  water shows only where the ground is lower than it. They are in the explorer's list with the elements, as Water.
  - Ctrl+click water to select it. The properties panel says how many squares the pool has, how large it is and how deep. Move
    it with the arrows, or type its middle and height; copy, paste, duplicate and delete it as any element. **The whole pool**
    goes together (all the water that touches at that height), or **This square only**. Ctrl+click the same place again for the
    ground under it; what stands in water is picked through it.
  - Duplicate lays the copy right beside the water copied, on the first side with none, so copying a square makes the pool larger.
    Paste lays it around the mouse: level with the water there, or 2 units above the ground. Squares of one size that meet
    side to side at one height are joined on saving, so that ripples cross from one to the next.
  - Water stops no one. Whether heroes can wade in or walk past is up to the floor under it, and that stays as it is: see
    the collision map. New water over flat ground looks like the square it is; a pool needs a dip.
  - The colour is one for the whole level: the picture in its `waterenv.lmp`, tinted by the level's settings in the executable
    (the one last opened or saved in Executable Tuning, or the one next to the game's data; else the game's own).
  - Turn off Show a level's water in Settings to see the ground without it.
- **Collision map** (Dark Alliance): click the collision button on the Level view's toolbar (or View › Level
  Collision Map…) to see the level's collision from above, in a window beside the Level view.
  - **Where the heroes can go**: green is where they can walk from their start points (the Player1 objects, yellow
    circles), with every door open. Magenta is a place they can fall or drop into but not get out of: from there
    they can't reach a start point or a PushTrigger (orange squares) again. Each one is listed on the right with
    its size and depth: Show picks it and zooms onto it, Show in 3D points the Level view's camera at it, and Fill
    it in raises its floor to the floor round it. Grey is floor they can't get to, dark is walls and floor too
    steep or too near a wall to stand on. Red stripes are floor that blocks everyone by its flags (an invisible
    wall); yellow stripes block monsters only, and heroes walk through. It follows the game's own rule: a hero
    stands on the highest floor under its body and can step up less than 12 units, so a gap narrower than a hero
    or a slope near that steepness can come out a little differently.
  - **Floor height**: the other colouring, from blue (low) to sand (high), with the heights at the top left.
  - **Change the collision**: drag on the map to pick cells (Shift+drag adds to the pick), then Raise or Lower
    them by the amount beside the buttons, Set them to a height (Alt+click the map to take the height under the
    mouse), Flatten them to the height most of them have, or Block or Unblock them. The box at the bottom left
    of the map says what is under the mouse: its floor, whether the heroes can get there, and which collision
    record it belongs to. Wheel zooms, right-drag pans, and right-click has Show this spot in the 3D view.
  - **What changes**: only what heroes and monsters walk on and bump into. The floor the game draws stays where
    it is, and monsters still find their way by the level's path grid. Most dungeon pieces share their collision
    shape with every other copy of the same piece (one is used 1,779 times), so a piece you change gets a copy of
    its own, added to the end of the `.world` (about 2 KB for a room piece), and only it changes; the panel says
    how many pieces got one. The changes follow their piece when it is moved, and go with it when it is deleted.
  - Each change is one undo step of the level (Ctrl+Z and Ctrl+Y work in the collision window too), and is saved
    with the GOB (Ctrl+S). Remove every collision change, at the bottom of the panel, takes them all out again.
  - **Add monsters** (a horde): pick a monster, how many, any properties for all of them (`type=1`) and, for a
    kill counter, a callName, then Add monsters. They go on floor the heroes can walk to, away from walls and (unless
    you untick it) 280 units from the start points, each a little above the floor the game finds there and facing
    the nearest start point: spread over the level in groups of about four at its most open places, or anywhere in
    the cells you picked. It is one undo step. The panel says how many of the level's 384 monster slots are used,
    whether the monster's archive is in the GOB or loaded from the disc (see the GOB's Overview for the memory), and
    warns when more than 64 objects have a callName (the game keeps no more). Count them with the Kill counter
    template in the level script's Code view. For Shadows, pick `GhostMale` and type `shadow=1` in the properties
    (an ordinary ghost ignores its callName). For white dragon wyrmlings, pick `Dragon` and type `scale=33`: each
    takes five monster slots (its own and its four hit zones'), and they suit open places.
  - **Check the level**: lists what would go wrong in the game, problems first, each with Show (on the map) and
    Show in 3D where it has a place. Problems: a script function an object (dialogScript=, deathScript=, action=,
    key=, exclamationSc=), a conversation or the level script (callScript) runs that the level script doesn't have;
    a cutscene (=name) the GOB has no `.cut` for; a level (+level, newWorld) that isn't in the game's data folder;
    a dialogue file startDialog starts that isn't in the archive; an archive an object needs that is neither in the
    GOB nor on the disc; a model, texture or animation a model prop names that isn't in its archive; no Player1; more than
    64 callNames. Warnings: a monster or animal whose own archive in the GOB lacks animations the disc's has (the game stops for
    good the first time it plays one: put the whole archive in; for someone who only stands and talks it's a note); flags that aren't among the game's 115 story
    flags, text keys the level's text and GTEXT don't have, callNames nobody has, class names the game makes
    nothing of, objects far outside the level (a damaged position), ambient sounds that are heard only once or whose clips the level doesn't have, places the heroes can fall into and not get out of, prompts (`message=`, `lockMessage=`) whose English
    text is too long for its line, a `deathScript=` on a Lizardman or Bulette (which never run it), one that several
    thieves share, and a monster with `wait=` that nothing wakes. Notes: dialogue files nothing starts, prompts too long only in other languages, thieves with a
    `deathScript=` of their own, and chests, save crystals, PushTriggers and characters out of the heroes' reach. Only
    the lines of a conversation reachable from where the script starts it are checked, as a shared tree (Ethon's) has
    lines for other levels.
    The shipped levels have a few of these themselves: the Tavern starts Keaira's talk as "Kaeira", some
    shipped conversations set flags the game has no room for, and some translated prompts are cut off.
  - **Prompts** are measured in the game's own font. Each hero has one line for them, 550 pixels wide, with the button
    and (with several heroes) "P1" before a `message=`; the EU game cuts a longer text off with "...", and the US one, which
    doesn't cut it, has 640 to the edges of the screen. The note under an object's properties (in the properties panel and in
    Add Object) shows the text a prompt names, its width and what the game would show of it.
  - **A thief's deathScript** runs on every frame of his fall, over a hundred times; other monsters' run once. So one that counts
    or shows something must do its work the first time only, in a function of his own (a script can't ask who called it), or use
    the Kill counter template. Setting a flag (`deathScript=#flag`) does no harm. The note under the properties says so.
  - **A monster with `wait=1`** stands and never fights until a cutscene wakes it. A cutscene takes the nearest object within 12
    units of each cast member's place as it starts, and wakes the monsters it took when it ends, so a waiting monster needs a cast
    row at its own place (Cutscene view: copy a row, then set the copy's X, Y and Z). `wait=2` wakes at the end of any cutscene
    or conversation, so it suits a boss's companion: a giant rat beside Karne stands there until he has finished talking.
    Sessth, Karne, Eldrith, Ilivarra and Xantam wake when a trigger pokes them instead, so the check leaves them out.
  - "Every door open" leaves out the world parts that have a door object (DoorSwing, RollDoor, DoorSecret, VineDoor)
    on them. Other world parts (Thieves 2 has 89, its bridges and trap floors) stay as the level has them.
- **Stale shadows** (Dark Alliance): a level's light and shade are painted into each element's own texture, so
  when you move or delete something the shadow it cast stays on the floor and walls behind it. Select that floor
  or wall piece and pick another copy's texture in the properties panel's TEXTURE box: it is shown straight away,
  nearest copies first, and Undo puts it back. Only copies of the same piece whose texture the game has loaded at
  the same time are offered, so some pieces have none; the borrowed texture has the light of the spot it came from,
  which the Level view shows, so pick the copy whose light sits best with its neighbours. To paint the
  shadow out instead, see Repaint a level texture below.
- **Repaint a level texture** (Dark Alliance): select a floor, wall or other piece in the Level view and use
  Export picture… under TEXTURE in the properties panel. You get two PNG files: `name.png` with the texture's
  colours and `name.light.png` with its light as a grey picture (white is fully lit, black is black; on
  see-through pieces white is solid). Paint on either in any paint program, keep the size, and bring it back
  with Import picture… (pick `name.png`; the light picture beside it is read if it is there, otherwise the
  light stays as it was). Painting a shadow out is painting that part of the light picture as light as the
  floor round it. The new picture is shown at once on every element that uses the texture, Undo puts the old
  one back, and saving the GOB writes the level's `.TEX` beside it. Things to know:
  - The GOB and the `.TEX` are then a pair: the level points into the rewritten `.TEX`, so put both in the
    game together. Saving in place overwrites the `.TEX` you opened; keep a copy of the stock one.
  - The town's east wall (`TOWN`) and three pieces of the burnt town (`CUTTOWN`) have their textures past the last column
    of the level's texture table. Until 31 December 2026 WorldExplorer left those out when Build Area or an imported
    picture wrote the `.TEX` again: in a level saved then, they show as a chequerboard. Take the level from a copy saved before.
  - A texture has 256 colours. A picture that its own colours draw about as well as any 256 could keeps
    them, and then only the 16 × 16 blocks you changed are written anew; otherwise the picture gets colours
    of its own. The message after importing says which, and how far off the result is.
  - Parts of the picture shown clear in `name.png` aren't part of the texture and are ignored.
  - The game holds textures in 128 KB blocks and a level sets aside exactly as many as it needs. If a
    change pushes a texture cell over a 128 KB line the level asks for another block; WorldExplorer says so
    when it happens, and whether the game has the memory to spare is untested.
- **Edit the title text** (Dark Alliance): select `langmenu.tex` in `LANGMENU.LMP` (the PAL language menu) or
  `title.tex` in `FRONTEND.LMP` and click Edit Title Text… in the texture view (or right-click it). Type new
  words for "Baldur's Gate", for "Dark Alliance", or for a new line under the title (e.g. the name of a mod),
  and they are drawn in the title's own lettering: the gold faces, dark bevels, red rim and shadow are learned
  from the original letters in the picture, and a line you change is taken off first, with the map behind it
  painted back. Lower-case letters become small capitals, as in DARK ALLIANCE, and a text starting with D keeps
  the crescent moon as its D. Font, size, width, spacing, weight, grain and place can be changed per line; three
  open-licence fonts come with WorldExplorer (MedievalSharp, Uncial Antiqua, Cinzel Decorative) and any
  installed font can be picked. Apply puts the picture in the archive (Apply and Save .LMP… saves it too); it is
  written with the texture's own palette, so every pixel you didn't change keeps its exact bytes. Opening the
  tool again starts from the picture as it was, with your last settings. The language menu is stored as two
  interlaced fields; the tool shows and edits it woven and writes both fields.
  - **A background of your own** (language menu): under Background pick "A picture of your own" and choose a
    picture (PNG, JPG…; best 640 x 512 or larger). It is fitted to the screen (fill, show it all, or stretch),
    darkened towards the bottom where the languages are listed (adjustable), and the title, with your new words
    if any, is put over it. The language menu's title is a copy of the main menu's (`title.tex` in
    `FRONTEND.LMP`, stretched from 480 to 512 lines), which has the title on transparency as its artists made it,
    so that is what goes over your picture, blended as the game blends it over the menu video; WorldExplorer finds
    `FRONTEND.LMP` next to `LANGMENU.LMP` (or asks). New words are lifted off the map with their own shading and
    the same soft edge. The texture gets a new set of 256 colours made for the picture, dithered the same on both
    lines of each pair so it doesn't flicker on a TV. If `langmenu.tex` already has a new background, the tool
    asks for the disc's own `LANGMENU.LMP` once, to learn the letters from.
- **Menu Videos** (Dark Alliance; Tools › Menu Videos, or right-click `PMAINMNU.LMP`): new moving pictures
  behind the main menu and character select. Each of the nine videos (main menu, the camera moves to and from
  the scene, the scene without heroes, character select, the heroes appearing and leaving, the hero-picked
  flashes) can be played, exported as numbered PNGs, MP4 or ProRes in the order the game plays it, and replaced
  with any video, numbered pictures or a single picture. A clip of another length is fitted (repeated, played
  back and forth, or made faster or slower). Save to Folder… encodes everything as MPEG-2 the way the game plays
  it and writes `PMAINMNU.LMP` and the stream files that changed. The three menu loops are split: the game plays
  60 pictures held in `PMAINMNU.LMP`, then streams the rest from `PWATER.SMG`, `PTRIO.SMG` or `PEMPTY.SMG`
  (125, 300 and 300 pictures in all), with tables in the archive saying where each 60-picture chunk lies; the
  tool cuts the new pictures the same way, keeps the stream files' size and chunk places, and keeps every clip
  and chunk within the room the disc gives it. Needs ffmpeg (ffmpeg.org, or `winget install ffmpeg`), which
  WorldExplorer finds on the PATH or asks for.
- **Add archives to a GOB**: right-click the GOB and choose Add Archive (.lmp)…, or use File › Import › Add
  Archive (.LMP) to GOB…, then pick one or more `.lmp` files, e.g. `TMAN2.LMP` into `TAVERN.GOB`. A Dark
  Alliance level loads every archive in its GOB when it starts, so their models, textures and animations can
  be used by the level's objects. New archives go before `env.lmp`, like the game's own. A GOB holds at most
  51 archives. The GOB's Overview shows how much memory is left once they are loaded. Until you save, you can
  right-click an added archive and choose Remove Added Archive.
- **Add entries to an archive**: right-click the archive and choose Add Entry…, or use File › Import › Add New
  Entry to Archive…. The entry appears in the explorer straight away. It is saved in name order, because the
  game looks entries up by name: the order the game uses, in which a region's pictures (`ntsc_back.tex`,
  `pal_back.tex` in `shop.lmp`, the columns in `INVENTRY.LMP`) sort without their `ntsc_` or `pal_`. An archive
  whose entries are out of that order keeps its order and gets the new entry at the end. The game never looks
  for an archive inside another archive, so adding a `.lmp` file to an archive in a GOB offers to add it to the
  GOB instead.
- **Add objects to a level** (Dark Alliance): in the Level view, click + on its toolbar or right-click and
  choose Add Object…. You can also right-click an archive in the GOB and choose Place in Level…. There are two
  kinds of object:
  - **A character or object** is one of the classes the game creates: NPCs, monsters, chests and so on.
    **Show** picks a group, e.g. Containers (chests, barrels, crates, pots, jars and urns), Monsters or Lights
    and fire, or Everything; the window remembers it. The list has a heading for each group, and each class a
    line saying what it is, the archive its model comes from (in the GOB, added to it, loaded from the disc or
    not found) and how many of the game's levels have one. The search box also finds descriptions, groups and
    level names (`barrel`, `tavern`). The note under the list says how many the game's levels hold, where, and
    the properties they usually have. **Mini Beholder** is a `Beholder` with `scale=50`: with Mini
    Beholders in the executable (Executable Tuning's Enhancements tab) it is Xantam at half his size, an ordinary
    monster (see below); `scale=` can be 10 to 300, a percentage of his size. A `Beholder` without `scale=` is
    Xantam himself, the boss. The note under the properties (here and in the properties panel) says which it is,
    with its health, checked against the executable last opened or saved in Executable Tuning. The level view draws a
    `Beholder` with Xantam's model (`beholder.lmp` from the GOB, else the game's data folder) at his size, and a mini
    beholder at its own.
    **Sword Spider** and **Phase Spider** are a `SmallSpider` with `sword=1` or `phase=1`, and **Giant Sword Spider**
    and **Giant Phase Spider** a `Spider` (the giant one) with them: with Sword, Phase & Broodmother Spiders in the
    executable (Executable Tuning's Enhancements tab, see below) a Sword Spider is twice as fast and tougher, and a
    Phase Spider blinks behind the hero it chases; both properties together are allowed. **Broodmother** is a `Spider`
    with `brood=1` (small spiders come out of her as she is hurt and when she dies), and **Sword Broodmother** one with
    `brood=1` and `sword=1`. The note under the properties (here and in the properties panel, for any spider) says
    which it is and what it does, and what is wrong: the spiders not in the executable, or an earlier test version of
    them without Broodmothers, `Sword=1` (the game wants `sword=` exactly), `brood=1` on a `SmallSpider` (only a giant
    can be a Broodmother) or `phase=1` on a Broodmother (she doesn't blink).
    **Champion Kobold**, **Champion Ogre** and the like (one for each of the 29 ordinary kinds that read their
    properties) are that monster with `champion=1`: with Champion Monsters in the executable (Executable Tuning's
    Enhancements tab, see below) it is always a Champion, bigger, tougher and glowing in its power's colour, its power
    picked at random each time the level loads. `champion=2` to `9` picks the power instead (2 Fiery, 3 Frost,
    4 Shocking, 5 Venomous, 6 Swift, 7 Vampiric, 8 Regenerating, 9 Stoneskin), `champion=-1` makes it never a Champion,
    and without `champion=` it is one by chance. The note under the properties (here and in the properties panel) says
    what `champion=` makes it and what that power does, for any of the 31 kinds when it has a `champion=` or the
    Champions are in the executable, and what is wrong: the Champions not in the executable, `Champion=2` (the game
    wants `champion=` exactly), `champion=` on a slime or gelatinous cube (the game gives them no properties, so they
    are Champions by chance only) or on something that is never one (a boss, a townsperson, a ghost, a gas spore, a
    wisp or an object). A spider's note says both what its spider properties and its `champion=` make it.
    **Shadow** is a `GhostMale` (the crypt ghost) with `shadow=1`: with Shadows in the executable (Executable Tuning's
    Enhancements tab, see below) it is a dark, see-through ghost that fights, drains health by touch to heal itself
    and blinks behind the hero it chases. Any number above 0 makes one; `0` or less, or no `shadow=`, leaves the
    game's harmless ghost. Unlike an ordinary ghost (the game never gives one its properties), a Shadow gets its
    properties, so a callName lets the Kill counter template count it and a deathScript runs when it dies. Its model
    is the ghost's `gtman1.lmp`, which CRYPT1, CRYPT2 and TOWERH have; elsewhere the game loads it from the disc
    (444 KB more of the level's memory). The note under the properties (here and in the properties panel, for any
    ghost) says whether it is a Shadow and what it does, and what is wrong: the Shadows not in the executable,
    `Shadow=1` (the game wants `shadow=` exactly), properties on a ghost that isn't a Shadow (the game ignores them)
    or `shadow=` on anything but a `GhostMale`.
    **White Dragon Wyrmling** is a `Dragon` with `scale=33`: with White Dragon Wyrmlings in the executable (Executable
    Tuning's Enhancements tab, see below) it is Ciraxis at a third of his size, fighting as an ordinary monster;
    `scale=` can be 10 to 300, a percentage of his size. A `Dragon` without `scale=` (or with 0, less, or 100) is
    Ciraxis himself, the boss. A wyrmling gets its properties, so a callName lets the Kill counter template count it
    (don't wake one by name: that shows the boss bar and starts his music). It needs the dragon's `dragon.lmp`, which
    ICECAVE3 and SNOWPEAK have; elsewhere the game loads it from the disc (about 2.1 MB more of the level's memory).
    A `Dragon` takes five monster slots, its own and its four hit zones'. The note under the properties (here and in
    the properties panel) says which it is, with its health, XP, claw and breath, and what is wrong: the wyrmlings
    not in the executable, `Scale=33` (the game wants `scale=` exactly), or a value without a number.
    A **Cat** wanders: it stands, walks, gallops and sits down by itself. **Sitting Cat** is a `Cat` with `type=1`:
    it sits for good, now and then playing another sitting idle (a cat by the fire). `color=1` to `9` picks a
    cat's coat (`cata` to `cati` in `CAT.LMP`); without it the coat is random. The game's Cat stops the heroes
    talking to anyone within 180 units of it ("Cannot talk when monsters are near"). So adding a cat (or pasting,
    duplicating, or applying changes to one) puts **Friendly Cats** into the executable: the one last opened or
    saved in Executable Tuning, or `SLES_506.72` next to the game's data. With it in, cats don't block talking,
    `color=` is read, and a sitting cat stays seated through cutscenes and conversations (without it, they make
    the cat stand up and wander). An executable with the first version of Friendly Cats is updated the same way.
    A notification says when it's been written, and the note under a cat's properties says whether the
    executable has it.
    **spittingFish** is the jet of water Town's stone fish spout: thin and smooth, with rings on the water where it
    lands. The game's own Town and CutTown each place four, but the game never had the class, so its fountain is
    dry. Adding one (or pasting, duplicating, or applying changes to one) puts **Spitting Fish** into the executable,
    as for cats, and then the game's own four work too. Place the object at the mouth: the statue is part of the
    level. `drop=` is how far below the mouth the water is (41 without it, as in Town) and `distance=` how far out the
    jet lands (50 without it), both whole numbers in the level's units. It spouts 135° on from its facing, as the
    game's own are turned: to spout towards 0°, face it 225°. The note under its properties says where it lands, and
    what is wrong: the patch not in the executable, `Drop=41` (the game wants `drop=` exactly), or a value that isn't
    above 0. The sewers' `WaterSpout` stays as it was, except in Town: there one becomes a fish, so that saved games in
    which Town was stored with WaterSpouts come right. EU version only.
  - **A model from an archive** shows any model in one of the GOB's archives with a texture and an animation
    that loops, e.g. `barpatron.vif`, `bp_costume3.tex` and `bp_drinking1.anm` from `tman2.lmp`. This is a
    `UserParamProp` object. It can't talk, walk or fight; that needs a class (e.g. `TownMale1`, whose model
    is in `tman1.lmp`).
    Many models have **parts** the game draws only when asked: the bar patron's tankard, four hats and four sets
    of hair and beard, monsters' weapons, chests' states. Without them the game draws only the model's default
    parts (a bar patron: the body and a bald head). When the model has parts, PARTS lists them: tick the ones to
    add and they go into the object's `animMask=` property, which the game adds up from their values (the
    tankard is 1 and the wide-brimmed hat 16384, so both are `animMask=16385`). A later hat takes an earlier one
    off, and so does a later hair set; PARTS says when that happens. The level view draws a model prop with the
    parts its `animMask=` gives, as the game does, and the note under its properties (in the properties panel)
    says which parts it has and lists the values to add up.

  Set the position, the facing (one of 16 directions) and any `name=value` properties, e.g.
  `callName=Patron1`. Undo works as for other edits, and Ctrl+S saves the object into the level's `objects.ob`.
  Each new object takes a slot in one of the level's object pools: a chest takes a small slot, and a character
  or a `UserParamProp` takes a monster slot (a `Dragon` five: its own and its four hit zones'). The level budget shows
  how many are left.
- **Edit scripts**: select a level script (`script.scr`) to open the Script view, which lists every call the
  script makes to the engine (quests, dialogs, rewards, variables, monsters…) by function, with its values.
  Change a number or a piece of text and press Enter; Ctrl+Z undoes it, and Ctrl+S saves it into the GOB with
  your other changes. Text longer than the original is added to the end of the script's data, and the code
  itself never moves, so jumps and labels stay valid. The disassembly is still in Details.
- **Write script code** (Dark Alliance): the Code view of a level script (`script.scr`) is for writing new
  functions, or new versions of the level's own, in a small C-like language, and compiling them into the script.
  A level whose `script.scr` is empty (25 of the game's 53 are) opens in it. For example:

  ```c
  // A dialogue reply's action: the reward, once.
  int giveReward() {
      if (getv("mine2Clear")) return 0;            // given already
      setv("mine2Clear", 1);
      soundSequence("fx.lmp", "game_quest_complet.anm");
      givePlayerExp(3000);
      addHelpMessage("Reward", "ShellsReward");
      return 1;
  }
  ```

  - **The language.** Everything is a 32-bit `int`: variables (`int count;`, `int shown = 1000;`), constants
    (`const int DEAD = 9;`), parameters and results. Functions are `int name(int a, int b) { … }`, or `void` when
    they give no result. Statements are `if`/`else`, `while`, `do … while`, `for`, `switch` with `case` and
    `default`, `break`, `continue` and `return`, assignments (`=`, `+=`, `-=`, … `<<=`), `x++` and `x--`.
    Expressions have C's operators and precedence: `+ - * / % & | ^ << >> == != < <= > >= && || ! ~ ?:`
    (`/` rounds down and `%` takes the divisor's sign, as the game works them out). `"text"` is text for the
    engine functions, `'a'` a character, `true` and `false` 1 and 0; `//` and `/* */` are comments.
  - **Calls.** The 83 engine functions are listed under Engine, by group, with what each takes and does
    (double-click one to insert a call); the compiler checks each call's arguments. Your functions can call each
    other (and themselves) and the level's own, listed under Functions. `replace int start() { … }` replaces one of
    the level's functions: the game then runs yours wherever it runs that name, and `original()` inside it runs
    the game's own.
  - **How the game runs them.** By name: a character's `dialogScript`, a monster's `initScript` or
    `deathScript`, a dialogue reply's condition or action, a trigger's `key`, and `start`, which the game runs
    when the level is up. A function run as a task (`start`, `dialogScript`, `callScript(name, 1)`) runs every
    frame: `getScriptState()` is what it returned the frame before (-1 at first), `checkNewState()` is 1 on a
    state's first frame, and returning -1 ends it. A function runs to its end before the game goes on, so a
    loop that never ends freezes the game: to wait for something, return and look again next frame. Your variables start again whenever the level loads; the 115
    story flags (`getv`, `setv`, `addv`, listed under Flags, the free ones first) are saved with the game.
  - **Compile** (Ctrl+Shift+B) puts the code after the script's own and the functions in its table; compiling
    again replaces it there. The toolbar's Undo takes a compile back (Ctrl+Z in the code box undoes typing), and
    Ctrl+S saves it into the GOB. Check (F7) looks for mistakes without compiling. Take out… takes the compiled
    code out again, the level's own functions back as they were. The Script view shows the compiled calls but
    leaves them to the Code view. If something else changed the script after a compile (a longer text in the
    Script view, a reward), compiling asks first: it can leave the old compiled code in the script, unused.
  - **Mistakes** are listed under the code with their line and column; double-click one to go there. Besides
    the language's own, the compiler warns about a flag that isn't one of the game's, a text key that isn't in
    the level's text or GTEXT (the game would show `NF:`), and refuses a dialogue file that isn't in the level's
    archive (the game doesn't check, and would crash), a monster slot outside 0–49, and a function name longer
    than 19 characters (the game's table keeps 19).
  - **Templates** write code for common quest jobs from a few fields, to read and change before compiling:
    a talking character (the camera turns to them, a dialogue tree runs, starting at another line once a flag is
    set), a Quest Log entry, a kill counter (counts the living monsters with a `callName` every frame, shows how
    many are left, sets a flag when they're all dead, with a safety net for the last stragglers; it works for
    Lizardmen and Bulettes, which don't run `deathScript`, and starts from the level's `start`), a reward and a
    level change. They are Lortimer's quest's own code, made general.
  - **Talking prop**: the heroes can only talk to the game's talking characters (Lortimer's `Drunk`, the
    `Bartender`, `Torrgeir`…); a model placed as a `UserParamProp` (a seated bar patron, say) ignores `dialogName`
    and `dialogScript`. Give the model a `callName` in the Level view, then add this template: it writes the talk and
    a function that starts it, and adds a `PushTrigger` 25 units in front of the model (`message=TalkTo
    action=patron_talk`) whose prompt the heroes use to talk. The callName field offers the level's callNames; a
    class name typed there, a name in the wrong capitals, or a character that can talk by itself is pointed out.
    `TalkTo` reads "Talk to"; for "Talk to Patron", add a key of your own to GTEXT and name it in Prompt text.
    The Talking character template says so when its callName belongs to a prop, and Check the level warns about
    `dialogName`/`dialogScript` on an object that can't talk.
  - **The source** is kept in the level's archive as `ntsc_script.bgs`. The game drops entries named `ntsc_…`
    when it loads a level (they are the NTSC version's pictures), so it costs no memory in the game. In a level for
    the US game, which drops `pal_…` instead, it is `pal_script.bgs`. Code typed but not compiled is kept there too
    when you save, marked as not compiled.
- **Edit cutscenes**: select a cutscene (`.cut`, e.g. `intro.cut` in `CUTTOWN.GOB`, which plays when a New
  Game starts) to open the Cutscene view. Settings has its subtitles, narration, music and position; Cast has
  each character's name, starting position and facing; the keyframes, listed for the camera, the scene and
  each character, say what happens and when. Change a time or a value and press Enter, or copy or delete a
  keyframe: keyframes stay in time order, and undo and save work as for scripts. Actions whose meaning isn't
  known yet show their stored numbers and can still be moved, copied or deleted. "Play animation" keyframes
  have two lists: the animation, from the archive of the character that plays it (found in the GOB and the
  `.lmp` files in its folder; a player's list has what all three characters share first), and the play mode
  (play once, hold, loop, gesture…). Cast members can be copied or removed too: keyframes refer to them by
  number, so a copy (with copies of its keyframes, 48 units to one side, the next copy 48 to the other) goes
  at the end of the cast, and removing one renumbers the keyframes of those after it. A copy of `Player` is
  `Player2`, then `Player3`; a copy of anyone else keeps the name, and the name's list picks another
  character. `Player` and `Player2` stand in for players 1 and 2; with the ADRIANNA23 executable, `Player3`
  does for player 3 in three-player games. Each member is created by the scene and gone when it is over (any class of object, if its
  archive is in the level: a ghost, a tube of light), or is an object that already stands in the level, within 12 units of the start
  position. Settings also says whether the camera sets out from the game's own camera and goes back to it, and whether everybody who
  isn't in the cast is put away until the end.
  - **Preview** (the button at the top right of the Cutscene view) plays the scene above its keyframes, in its level, through the
    game's camera, with its black bars and subtitles. Play and pause it (Space, after a click in the picture), or drag the slider. It follows every change as you make it
    and keeps its place; a click on a keyframe goes to the moment that keyframe is done, and stays with it while you change it.
    - The camera, the walks and the way one animation goes over into another are the game's own sums, checked against its code. The
      scene waits for voice lines as the game does (their lengths are in the level's `dialog.bin`), so it has two times: how long it
      has played, and the time the keyframes go by.
    - The characters come from the GOB, or from the `.lmp` files in its folder or in the game's data folder (Settings: Files). Players
      1, 2 and 3 are the human, the elf and the dwarf in a new hero's clothes.
    - Changes to the level that aren't saved yet are in it when the Level view has the level open.
    - **Fly the camera** and store what it shows: drag in the picture to look round, or press the camera button beside Play. W A S D fly,
      E and Q go up and down, the wheel goes ahead and back, a middle drag slides, and Shift is faster. A panel shows where the camera is, in
      the keyframes' own numbers.
      - **Store** (or Enter) puts the view in the camera's Position, Turn and Tilt at that moment: the keyframes that are there are changed,
        and missing ones are added. Click a camera keyframe first to change that one's view. Ctrl+Z undoes it in one step.
      - New keyframes in the middle of a shot make the camera go over to the view from the one before. Tick **Jump to it (a cut)** to have
        it jump, or use **Change the view at … s instead**, which changes the last keyframes before that moment: for a shot in which the
        camera stands still, that moves the whole shot.
      - The shots before and after stay as they are. Where one has no Turn, Tilt or Position of its own, it is given one with what it had.
      - While a Look at turns the camera to somebody, only its place can be stored; the panel says so.
      - The camera stays where you flew it while you play the scene or drag the slider, so you can look for the moment to store it at. Esc, or
        a click on a keyframe, goes back to the scene's own camera.
    - **Sound**: voices, the scene's music or the level's ambience, the level's own background, and what each movement sounds like
      (steps on the level's own floor, blows, a fall), from where it happens. The loudspeaker beside the slider turns it off and the
      small slider sets how loud it is. It is read from the game's data folder (Settings: Files): the level's `.VAT` and `.VA1`, and
      `FX.LMP`; the files beside the GOB come first. Voice lines you have brought in but not yet saved are heard too.
    - **Light**: people take the level's light as the game gives it to them (`charAmbient`, `charDirectional` and its direction,
      the shadows that lie on the floor, and the three nearest fires). The scene's own brightness for them is a setting of the scene:
      **Light on people**, 100 per cent in most and 170 in the intro.
    - **Fires** burn as they do in the game, with its own pictures when its executable is found (Item Properties finds it too).
      People and things in the level that aren't in the cast go on with their movements, a RollDoor in the cast rolls away, and a
      keyframe's view distance cuts off what lies beyond it.
    - Not in it yet: spells and other effects, doors and things that the level's script moves, the shadows under people, the heat above
      a fire, and the sky. A scene that sets out from the game's own camera begins at its first keyframes instead. What isn't shown or
      heard in a scene is listed under the notes sign beside the time.
- **Edit dialogue** (Dark Alliance): select a dialogue tree (`.dbin`, e.g. `drunk.dbin` in `TAVERN.GOB`'s
  `tavern.lmp`, Lortimer's) to open the Dialogue view. The tree is a graph: each line is a box (its number, text
  key and text), each reply a row in its box, and an arrow joins a reply to the line it leads to (dashed for an
  autolink, which isn't shown but followed at once). A line the level's script starts with
  `startDialog("callName", "file.dbin", line)` is marked START; one nothing starts or leads to has a warning.
  - Click a line to edit its text in all five languages (the level's own `.uni` files: new texts go into the one
    named after the level, else the first), its text key, voice clip (`.vag`) and face animation (`.anm`). A text
    several lines share changes for all of them, and the panel says so.
  - Click a reply for its text, whether it goes on by itself (autolink), the condition that shows it (always, a
    story flag set or clear, or a function of the level's script), the action it runs when chosen (set or clear a
    story flag, run a script function, go to a level, play a cutscene, switch objects on or off, show a message
    box) and the line it leads to. The flag list has the game's 115 story flags, the free ones first: only
    `BART_TheifComment` and `mine3Clear` are left that nothing in the game (or Lortimer's quest) uses.
  - Drag a box by its header to move it, and a reply's dot onto a line to link it there, or onto empty space for a new
    line it leads to. Double-click empty space for a new line; Del deletes the selected reply or line (the replies
    that led to a deleted line end the conversation instead); Arrange lays the lines out again; Drag empty space, or
    anywhere with the middle button, to move about the tree; Ctrl+wheel zooms. Where the boxes are is kept in the
    settings, per tree: the game doesn't use it.
  - Preview plays the conversation as the game does, from any line: tick the story flags and script functions
    to try each branch, and an action's flags tick themselves as it runs.
  - Changes go into the tree and the level's text files together, as one step: Ctrl+Z undoes both and Ctrl+S
    saves both. "Things to check" lists keys missing from the level's text (the game shows `NF:`), flags that
    aren't in the game's table, functions the level's script hasn't, autolinks that go round in a circle and
    lines nothing reaches.
  - Right-click a level's archive and choose New Dialogue Tree… for a new tree of one line, with its text in all
    five languages, editable at once.
  - **Copy a conversation to another level**: right-click the level's archive and choose Copy a Conversation from Another
    Level… to move someone who talks. Pick the level he comes from and tick his conversations: they come with their
    texts in all five languages and, for each line, the voice clip and the talking animation. Those two are in the
    level's voice banks beside the GOB (`TAVERN.VAT` in English, `.VBF`, `.VBG`, `.VBI` and `.VBS` in French, German, Italian and
    Spanish), so the new level's banks are written too when you save, with the clips at the end and the lists of them in the
    level's archive; a level without banks gets them. Names the level uses already for something else are renamed. What a
    conversation needs besides is listed (script functions, the character's own archive). New bank files have to go into
    the ISO beside the GOB.
- **Ambient sounds** (Dark Alliance): what is heard in a level by itself, such as the Tavern's chatter, the elfsong lady or the Town's
  cats. Right-click the level's archive and choose Ambient Sounds… to see them, change how many seconds pass between two, or take them out.
  From Another Level… shows another level's, to take from; their clips come along in all five languages, in the level's voice banks beside
  the GOB when you save, as with a conversation. Listen plays the selected sounds' clips, one each time, when the level's `.VAT` is beside
  its GOB. A group with a single clip is heard once and never again in the level, so the window and Check the Level say when there is one.
- **Edit the game's text: the Quest Log and messages** (Dark Alliance): open `GTEXT.LMP` (in the game's data
  folder) and select `gtext.uni` (or any of its languages) for the Text view: every key with its text in English,
  French, German, Italian and Spanish side by side. GTEXT holds the texts every level has: the Quest Log's
  (`addQuest`'s title and description), the message boxes' (`addHelpMessage`), the counters' (`setInfo`, where
  `%d` is the number), item names and the interface. A quest's texts belong here, so the Quest Log can show them
  in every level. A level's own `.uni` files (its dialogue) open in the same view.
  - Type in a box and press Enter (or leave it) to change a text; Esc puts it back. `\n` is a line break, as in
    the rewards list of `GarikReward`. Texts the game's font can't draw are refused.
  - Find (Ctrl+F) searches the keys and texts. **Missing** shows the keys a language lacks (the game shows
    `NF:` there), and **Fill missing** gives that language the English text to translate. **Changed** shows what
    changed since the file was saved. **Remove** takes a key out of every language.
  - **Add a text**: a new key gets its English text in every language, to translate.
  - **A quest's texts**: name the quest (e.g. `Shells`) and its six texts are added in every language, to write:
    `ShellsQuestTitle` and `ShellsQuestBody` (the Quest Log), `ShellsLeftMany` (the counter), `ShellsDoneTitle`
    and `ShellsDoneInfo` (the done message) and `ShellsReward`. These are the keys the Code view's templates use.
  - **Preview** shows the selected text as a message box shows it, in any language: a title with its text
    (`RatQuestTitle` with `RatQuestBody`, `ShellsDoneTitle` with `ShellsDoneInfo`), and 12 where `%d` is.
  - Every change to the five files is one step for Undo, and Ctrl+S saves `GTEXT.LMP`. Files that didn't change
    are written back as they were. The Code view warns about a key that neither the level's text nor GTEXT has.
- **Edit worn armour** (Dark Alliance): open `ARMOR.YAK`. Each entry is a piece of armour (an item's model picks
  it, and the next entry is its enchanted look), named in the explorer, with one child per character (human, elf,
  dwarf, and a fourth the game fills with copies of the dwarf's). Right-click a child to export its texture as PNG
  and import an edited one (same size, any colours), export its shape as OBJ and import it after moving vertices in
  Blender (same vertices, same order), export its model as glTF, on its own or on the character wearing it (her body
  parts as "body: …" objects, all on the game's 64 bones), and import any new model from glTF (made in Blender: new
  objects, weighted to the bones, UVs on the piece's texture; the game's VIF model is written anew and checked
  against the piece's buffer, and the character in the file is checked against the game's, so armour on a rig that
  was moved, turned or scaled is put back onto her), recolour it part by part (below), reshape it (scale, bulk
  out, with a live 3D preview you can turn), choose which of the character's own body parts it hides (face, arms,
  legs…) or make it glow when enchanted. The model view and Reshape's preview draw the piece on its wearer: the
  character's own body and hair (HUMAN.LMP, ELF.LMP or DWARF.LMP next to ARMOR.YAK or in the data folder of the
  settings), without the parts it hides. Right-click an entry to do the same for all its children, or Copy as a New
  Look: the game reads up to 85 entries, so 26 more fit, and the Items tab can point an item at them. Details shows
  the piece's slot, size and buffer: the game reads a piece into a fixed buffer (body 210 KB, boots and gloves 40
  KB, helmet 26 KB) without checking, so Save warns about one that doesn't fit. Saving keeps every piece where it
  was when it still fits; a file that grew must be rebuilt into the ISO. **Who May Wear It…** (right-click an entry
  or a child) ticks the heroes who may equip each item that wears the entry (Archer, Sorceress, Fighter, Drizzt:
  the human, elf, dwarf and fourth looks), as the Items page does. That setting is the item's, kept in the
  executable (the one last opened or saved in Executable Tuning, or `SLES_506.72` next to the game's data; the
  dialog shows which and can pick another), so it is saved there and then, with the refusal's texts in `GTEXT.LMP`;
  Details says who may wear the entry, and when a look's hero can't wear it, that the look isn't seen in the game.
  - **Recolour…** (right-click an entry or a child): pick a part of the piece, in the list or by clicking it on the 3D
    preview (it lights up; Ctrl-click for several, or **Pick Similar Parts Too** for all of about the same colour), and
    give it any exact colour (picker, RGB or hex), or a ready-made metal, cloth or leather. The part's average becomes
    that colour; its shading, folds and shine stay. Characters whose pieces show the same picture (all of them in plate,
    chain and the like) change together; one with a design of its own (the elf's leather) has its own parts, and **Give
    … Matching Colours** starts it off from what you chose for the other. Tick who gets the new colours at the bottom.
    Where a piece shows the character's own skin, face and hair, they stay exactly as they are (this needs HUMAN.LMP,
    ELF.LMP or DWARF.LMP next to ARMOR.YAK or in the data folder).
- **Edit held equipment** (Dark Alliance): open `EQUIPMNT.LMP`, the weapons, shields, bows and the shop, ground and
  inventory models (the game keeps it in memory in every level). Selecting a model, Details says where a hero holds
  it (its mount: right hand, two-handed grip, shield arm, bow hand, staff grip; each hero's own body model places it)
  and its effect points: where Flaming flames and Shock arcs appear, kept in every weapon and bow before its mesh (a
  weapon without any can't be Flaming or Shock: the game would crash, and the Items tab warns about such an item).
  Right-click a model to export it as glTF on its own (the grip at the origin, the blade along +Y in Blender) or in
  Vahn's, Adrianna's or Kromlech's hand in the bind pose (with the hero as "body: …" objects); its effect points come
  as the object "effect points", one diamond per point, which you can move, scale, duplicate or delete. Import Model
  from glTF reads any new shape back into the model's own space (a file with a hero is matched against each hero to
  know whose hand it was in), with the file's effect points, or the old ones fitted to the new shape's size. Reshape
  scales it from the grip, or only beyond the grip's end (a longer, broader blade on the same hilt), with its effect
  points following and a live 3D preview on its own or in a hero's hand. Copy as a New Model adds a copy with its own
  texture; add it to the model table in Executable Tuning › Items › Models and point an item at it.
  - **Recolour…** (right-click a model or its texture) works as it does for worn armour: pick a part (the blade, the
    grip, a shield's emblem) in the list or by clicking it on the 3D preview, and give it any exact colour or a
    ready-made metal, cloth or leather. Change the item's own texture, or add the colours as a new one
    (`long_sword1_2.tex`): paired with the same model in the model table, that is another item's look for about 1.6 KB.
    These textures hold only 16 colours for everything on them, so when a part changes the nearest shades share, and
    the window says how far any of the others moved.
- **Edit a character's appearance** (Dark Alliance): right-click a character's model or texture (`drunk.vif`,
  `bartender.tex`, a costume such as `bp_costume2.tex`) and pick Edit Appearance. WorldExplorer finds the colour areas of
  the texture itself (skin, hair or hat, each piece of clothing), and three numbered steps go from there. 1: pick a part in
  the list, or click it on the character or the texture (Ctrl-click for several, or Pick Similar Parts Too for all of
  about the same colour); a slider asks for more or fewer parts.
  2: choose its colour. The part is named, with its colours before and now, and the ready-made colours that suit it are
  offered (hair colours for hair, skin tones for skin, cloth, leather and metal for the rest; the others are under Other
  colours). Any Colour makes shadows and highlights to match one colour, and Fine-tune has the shadows, middle and
  highlights apart, hue, vividness, brightness and how much of the part's own pattern stays. 3: change this costume, or add
  a new one. Folds, strands and shine stay where they were, and the parts that aren't picked keep their colours
  (when the texture's 256 colours run out, the nearest ones share, and the window says how far any of the others moved).
  The live 3D preview is what will be written. A character with a low copy, which the game draws from further away
  (`lowdrunk`), gets the same colours on that too. The new look goes in place of the old one, or in the archive as a new
  costume for model props. Monsters work the same way, and the files stay the same size.
- **New shapes for characters** (Dark Alliance): right-click the model of a character or a monster (`barpatron.vif` in
  `tman2.lmp`) and choose Export Model with Its Bones as glTF. Each part of the model (the body, hair, hats, a tankard) is an
  object, `part 00 body`, `part 19 tankard`, on the game's 64 bones, with the texture on it. In Blender give it any shape: more
  triangles, new objects joined to a part. Keep the number in each part's name, its weights and its UVs on the texture, and
  export as glTF; Import Model from glTF writes the game's model anew. A part the file doesn't have stays byte for byte as
  it was, and vertices without weights take the nearest old one's. The options that show and hide parts stay too.
  - **A bigger texture**: Import PNG takes a picture of another size (up to 1,024 pixels each way, and 1,024 x 496, 720 x 720 or
    512 x 1,008 in all; textures of 16 colours keep their size). A model places its texture by the pixel, so WorldExplorer
    offers to change the model's texture coordinates with it, once, and lists the other costumes drawn on that model: they
    must be the same size. Most characters' textures leave out the parts of the picture nothing uses; paint there and the
    whole picture is kept.
  - **Movements** (Dark Alliance): the exported model has the skeleton and the movements of the archive's animations that are its own, as
    Blender actions. For one movement, right-click an animation (`drunk_sleeping.anm`): Export Movement with Its Model as glTF,
    and Import Movement from glTF to bring back a changed or a new one of any length. Set Blender to 60 frames a second, as the game
    has, and keep the numbers at the end of the bones' names. When the file has several movements, the one called as the `.anm` is
    taken. A file from Blender can have a skeleton of its own (up to 64 bones, numbered from the root outwards, a bone and all that
    hangs on it before the next), so a new character can have both its model and its movements made there: Add Entry for the files,
    then import into them. The old animation's sounds stay at their frames.
  - **Its sounds**: Sounds… on an animation's right-click menu lists what is heard while it plays: the frame, the sound's file (`.vag`), how loud,
    how high, and a group, of which the game picks one each time. Change them, add some, or take them out; the movement stays as it is.
    The game finds a sound in the animation's own archive or in `fx.lmp`. A script can play the sounds alone: `soundSequence("ARCHIVE.lmp",
    "NAME.anm");`. That goes on to the last sound, however short the movement is.
  - **Near and far**: the game draws the people you can talk to from a simpler model beyond 240 units from the camera, with
    `low` in front of its name (`lowdrunk.vif`, `lowdrunk.tex`). Copy as the Far One, on a model's or texture's right-click menu, makes
    that copy from the file as it is, so do it before you put in a detailed one. For model props it takes Detailed Background
    Characters, on Executable Tuning's Enhancements tab.
  - **Two names for one file**: Second Name…, on any entry's right-click menu, lets the game find the file under another name too, without a
    second copy in the archive or in memory (the game's own archives do so). For a character of your own who has to walk in a cutscene: the
    townspeople's classes can, and each asks for files of its own names. `Thief1` wants `thief_1.vif`, `thief_1.tex`, both with `low` in
    front, `thv1_idle1.anm` and `walk.anm` from `thief1.lmp`. Replace either of the two later, and they are two files again.
- **Tools** for the selected game are in the Tools menu, the Tools drop-down on the toolbar and the start page. For
  Dark Alliance: Executable Tuning (the XP each of the 40 levels needs, starting stats, feats and spells, items,
  monster HP, three-player co-op and difficulty scaling, enhancements, settings and saved state for new levels,
  saved to a copy of `SLES_506.72`, or `SLUS_200.35` for the US version) and the Save
  Game Editor (memory-card exports, `.psu`, of either version). For Dark Alliance II: Executable Tuning, which makes the PCSX2 cheat
  file of the three-player mod, and Build Three-Player ISO. Games without tools yet say so. Edit Script Rewards and
  Insert Reward at Call Site work on one level script, so they are where a script is: right-click a `.scr` in the
  explorer, or use the Rewards… and Insert Reward… buttons of its Script view (for both games: Dark Alliance II's
  level scripts have Dark Alliance's format and reward commands).
- **Work on the US version's engine file** (Dark Alliance, `SLUS_200.35`): open it in Executable Tuning as you would
  `SLES_506.72`. XP per level, starting stats, items, shops and loot, monster HP, difficulty, new areas and story flags
  work on it (room taken from Act 1's or 2's own levels for a new one hasn't been played on it yet), and so do friendly
  cats (put in when you add a cat to a level), the ItemProp fix, the Sword Spiders, Phase Spiders and Broodmother, and
  Shadows. The new monsters' times are the same in seconds as in the EU game. Feats and spells, three players, the other
  Enhancements and the Items tab's other patches are for the EU version so far: on a US file they are switched off and
  say so. Open the file from the disc, or one WorldExplorer saved. A saved US file holds a small record of its changes
  after the game's own bytes, which WorldExplorer reads them back from, so nothing else should change the file. It
  also lets every level remember as much as in the EU version; 26 levels have less room for it in the US game, too
  little for some levels made for the EU one. Two of the three kinds of Bugbear have less health in the US game, and
  their health can't be changed there.
- **Work on the US version's levels** (Dark Alliance): open a GOB from the US disc's `BG/DATA` as you would the EU one's.
  WorldExplorer tells the two apart by the executable in the disc's folder (`SLUS_200.35` or `SLES_506.72`, up to two
  folders above the GOB), and shows which as Game version on the GOB's Overview. For the US version:
  - the level budget uses the US game's memory, two players and the archives on its disc;
  - the Code view keeps a script's source under the name the US game drops, and doesn't let code call `getScaledTime`,
    which the US game lacks: it runs 60 frames a second, not 50, so its scripts don't convert times;
  - objects are checked against the US executable, even when an EU one was last open in Executable Tuning.

  The level files of the two discs are nearly the same, so an EU level should work in the US game unless it needs an
  engine patch that isn't converted yet. Four don't as they are: the scripts of BURNFRST, MINECAMP, SIGTOWER and TOWERT
  call `getScaledTime`, which crashes the US game. Overview and Check the level say so; start from the US disc's copy of
  those. A script source brought over from an EU level is read, and gets its US name when you next compile.
- **Patch notes**: tick Generate Patch Notes in Settings (Executable Tuning) and, once Dark Alliance's Executable
  Tuning has saved the executable (and any names or icons with it), you are asked where to save its patch notes: a
  Markdown file with the title, date, the executable's size and SHA-256, the optional features on (three players,
  glow styles, enhancements…), every value changed (XP, stats, feats, items with their property bits, models,
  shops, glow, loot, monster HP, three-player settings, HUD, difficulty, borrowed spells), the other files saved
  and how to install them. Changes are counted from the executable as it was opened, and the notes say whether
  that was the original game's.
- **Edit items** in Executable Tuning's Items tab: every weapon, armour piece, potion, ring and amulet (damage,
  armour, price, weight, slot, stance, models and the 64 property bits, with the game's own damage and price
  formulas previewed), the item models, what each shop sells, material multipliers, the enchant glow and the
  random-loot lists. The eight spell-scroll records the game never uses can become new items, and on a
  three-player executable Add item puts about 90 more after the game's 81 (the three-player patch frees the room
  after the item table). The names the game shows come from `GTEXT.LMP` (found next to the executable or in the
  data folder of Settings) and are saved to it after the executable.
- **Sell more in the shops** on the Items tab's Shops page (More items). A shop's weapons, armour and other lists each
  hold 64 items, but the game fills far fewer (Bartley 17, 17 and 5). Give each shop (Bartley in the tavern, Branoch
  in the mine camp, Sleyvas everywhere else, and every shop on Extreme) extra items, as item text, and a number of
  random items for each list, which the game's random loot picks over the price range of that shop's Extreme stock,
  the same every time or (New random items every visit) picked anew. The page says how many more each list has room
  for. The patch goes in the executable when it is saved with any of them, in the fourth pool, and a full inventory
  tab then refuses to buy instead of taking the gold; with none left it comes out again. Every player's panel sells
  the same, with or without three players.
- **Give items their own enchant glow** on the Items tab's Glow tab. Glow styles replace the game's glow
  function: 16 styles (a halo and a core colour, each with a strength), up to 16 rules that give items with
  some modifiers a style or no glow (Frost icy blue, Keen silver, of Defence none …), and a setting for each item
  (automatic, its own style, or never), also for a whole group at once (every axe, every helmet …). The set tried
  in the game is ready-made, and "Back to the game's own glow" takes them out again. With nothing changed, glow
  styles glow exactly as the game does; without them the tab edits the game's own glow colours.
- **Make Corrosive weapons** on the Items tab's Corrosive tab: two weapon modifiers with acid damage, on
  property bits the game leaves unused. Corrosive (item text `+acid`) adds acid to every hit, as Flaming adds
  fire; Corrosive Burst (`+acidburst`) also does more acid, a splash and poison on a critical hit, as Flaming
  Burst sets the target alight. Tick them on an item, sell them in a shop or put them in a random-loot list, and
  the Corrosive patch goes in the executable when it is saved (its dice and poison can be set); their names
  (in all five languages) go in `GTEXT.LMP` and the item card's acid drop in `INVENTRY.LMP`, each saved after the
  executable. "Take Corrosive out" takes all three out again, and the acid glow is one click away.
- **Keep an item to some heroes** with the Items page's "Who may use it" ticks (Archer, Sorceress, Fighter,
  Drizzt), such as a robe only the Sorceress can wear. A hero left unticked is refused the item with the game's
  own "Cannot Equip" box ("The Archer cannot use this item."), and it shows red in their inventory and the shops,
  as the Sorceress's big weapons do. The record's unused padding byte holds the ticks; the patch that makes the
  game read them goes in the executable when it is saved with such an item, and its texts (five languages) go in
  `GTEXT.LMP`. With every item back to all four, both come out again.
- **Add enhancements** on Executable Tuning's Enhancements tab: additions to the game that work with or without
  three players, each turned on or off by itself. Eight spells borrowed from the game's monsters, the game's own
  unused vines, three feats the game has but never offers and three new ones, each a feat on its hero's level-up screen (5 ranks,
  Dimension Door 3; price, mana and the values of each rank can be set; Sorcerer's Blood has a price and 1 to 5
  ranks). The tab
  groups them by hero (Adrianna's, Kromlech's, Vahn's, each in alphabetical order); each card shows its tick box and
  opens to its settings. The Enable all toggle at the top of the tab ticks every card at once, the Enemy AI cards,
  Mini Beholders, Sword, Phase & Broodmother Spiders, Champion Monsters, Shadows and White Dragon Wyrmlings below included (each keeps its settings); once every card is ticked it reads
  Disable all and
  unticks them all:
  - Xantam's Fire for Adrianna: the beholder Xantam's fire trails, which burn the monsters in their path;
  - Power Attack for Kromlech: the game's own cut feat, finished: casting it readies his weapon, and his next
    melee hits (one to five, by rank) within 10 seconds do double damage. Its icon, HUD line and texts are the
    game's, and its mana is its record's on the Feats & Spells tab;
  - Blade Barrier for Kromlech: Ilivarra's whirling axes, which hit every monster in reach once a second;
  - Antimagic Field for Kromlech: fire, cold, electricity and magic do him no harm while it lasts;
  - Righteous Might for Kromlech: he grows, his melee hits do more damage and physical hits on him less;
  - Phase Axe for Kromlech: a new feat, a magic axe he hurls at the nearest monster in front of him (straight ahead
    when there is none). Spinning flat and trailing lilac sparks, it passes through every monster in its path,
    hitting each one once for the rank's damage (8-12 at rank 1 up to 16-24 at rank 5; 0 to 255 can be set; his
    kills give him the experience), and breaks the barrels, crates and pots it meets, until a wall stops it or it
    has flown 400. It never hurts a player;
  - Sorcerer's Blood for Adrianna: the game's own cut passive feat, finished: once she has it, every level she
    gains gives her 1 more mana for each rank (1 rank, as the game's description says, unless set otherwise; not
    retroactive). Its texts are the game's; it takes no mana and has no icon;
  - Xantam's Orbs for Adrianna: the beholder's glowing orbs, one at rank 1 up to five at rank 5 (1 to 10 can be
    set), hurled in a fan 12 degrees apart, the middle of the fan at the nearest monster in front of her
    (straight ahead when there is none); each bursts on the first thing it touches: a monster takes 8-12 damage
    (her kills give her the experience), and barrels, crates, pots and the like break. They never hurt a player;
  - Dimension Door for Adrianna: Ilivarra's teleport. She vanishes in a burst of Ilivarra's purple and gold sparks
    and reappears ahead of her, the way she faces, in another burst: 100, 150 or 200 at ranks 1 to 3 (20 to 400 can
    be set). Walls, closed doors and anything too high to walk up stop her a little short, a ledge, a pit or the
    end of the level brings her down nearer, and she never goes past the edge of the screen; with no room that way
    she stays where she is. Its HUD line shows the rank's distance;
  - Shatter for Adrianna: a new feat, a ring of frost that bursts out all round her with the sound of ice
    breaking. Every monster within its reach (60 at rank 1 up to 100 at rank 5) takes a little cold damage (1-3 up
    to 5-8; her kills give her the experience) and is frozen solid, standing still and tinted blue, for 1 to 3
    seconds by rank; one that resists cold or magic is frozen half as long, one immune to them not at all. Barrels,
    crates and pots in reach break, and a monster killed while frozen breaks into ice. Her spells then wait 2 to 4
    seconds by rank, as after the game's own Knockback. Each rank's damage, reach (10 to 255), freeze (0.1 to 25.5
    seconds) and cooldown (0 to 25.5 seconds) can be set. It never touches a player; its HUD line shows the reach
    and the freeze;
  - Inferno Arrow for Vahn: the game's own cut feat ("This feat will enchant an arrow so that it erupts into
    flames on impact."), made to work: an arrow that flies like a Flaming Arrow and bursts where it strikes.
    Every monster within the blast's reach takes up to the arrow's damage (less towards the edge) and catches
    fire; barrels and crates break; then flames run out along the ground all round and burn there for a few
    seconds, burning the monsters in them. Each rank's arrow damage, blast reach, spread, burning time and flame
    damage can be set. Its texts are the game's; its icon goes in `ICONS.LMP`. It never hurts a player;
  - Entangle for Vahn: the game's own vines, which nothing in it ever casts. Thorny vines crawl along the ground
    from his feet, each to a different monster near him, the nearest first: one at rank 1 up to five at rank 5
    (1 to 10 can be set). A vine wraps its monster for a few seconds: it walks slower, and every second the
    thorns hurt it (his kills give him the experience); the vine falls away when its monster dies. Each rank's
    vines, thorn damage, slow (2 to 98 percent) and time can be set. It never touches a player;
  - Insect Plague for Vahn: the kobold shaman's insect swarm. Swarms gather in front of him for half a second,
    one at rank 1 up to five at rank 5 (1 to 10 can be set), each flies to a different monster near him, the
    nearest one no swarm is on first, and follows it. Every second a swarm is on its monster it stings it (piercing
    damage a shield can't block; his kills give him the experience) and poisons it with the game's own poison,
    whose bites count as his too. When its monster dies, the swarm moves on to the nearest other monster until its
    time is up. Each rank's swarms, sting damage and time can be set. It never touches a player;
  - Poison Gas Arrow for Vahn: the monsters' poison gas (the kobold shamans', the lizardmen's, the zombies'), on an
    arrow shot from his bow. The arrow trails a thin wisp of dark green gas and sounds like Melf's Acid Arrow; where
    it strikes, the game's own cloud of poison gas bursts, and once a second every monster in it is hurt (his kills
    give him the experience) and poisoned with the game's own poison, whose bites count as his too. Each rank's
    arrow damage, cloud reach, time and gas damage can be set. Unlike the monsters' clouds, it never touches a
    player;
  - Expert Focus for Vahn: a new feat, Power Attack for his bow, as a timed boost. Casting it focuses him for 5,
    7.5, 10, 12.5 or 15 seconds by rank, and every arrow he looses meanwhile (a multishot's and his arrow feats'
    included) does 50% more damage and trails Ilivarra's purple and gold sparks; casting it again starts the time
    again. Each rank's percentage (1 to 200) and time (0.1 to 25.5 seconds) can be set. Its HUD line shows them.

  Below them, after a separator, the **Enemy AI** part has three cards, each a tick box of its own (with or
  without any of the feats, and with or without the other cards). **Smarter Enemies**:
  - Smarter targeting: a monster goes for the nearest hero it may chase (the game picks one by the monster's
    number, wherever the others are), turns on a hero who hurt it in the last 2 seconds if that hero isn't much
    further off, and switches to a hero who comes much nearer than the one it is after. With one player this part
    changes nothing;
  - Surround the hero: monsters closing in on a hero spread out round him, each to one of eight places just beyond
    arm's reach (the free one nearest its own side, with no wall in the way), instead of queuing up behind one
    another; with all eight taken the next comes straight at him, as before;
  - Raise the alarm: a monster chasing a hero shouts, and every monster within 400 of it that is idle or wandering
    comes for the hero nearest the noise; a monster that is hit is heard the same way. A monster shouts or answers
    at most once in 10 seconds;
  - Wounded ones regroup: a kobold, kobold shaman, gnoll, bugbear, lizardman, ogre, thief or wolf left with 40% or
    less of its health (remembered from its first hit) falls back behind its nearest friend within 400, turns to
    face the hero and waits there about 4 seconds (shamans cast and ogres throw from there), then comes back to
    fight. One struck on the way, or with no friend near, fights on.

  **Enemies Use Feats**:
  - Casters cast more: kobold shamans, lizardman shamans and drow priestesses wait half as long between spells, and
    fire elementals throw fireballs twice as often;
  - Brutes knock you back: a plain melee blow from an ogre, minotaur, frost giant, yeti, umber hulk, bulette or
    golem that lands on a hero knocks him back with the game's own knock-back (a block facing the blow still stops
    it);
  - Drow blink: a drow warrior chasing a hero from afar vanishes in Ilivarra's sparkle and reappears at his side,
    behind him if there is room; a drow archer or priestess with a hero close by blinks away from him. At most one
    drow blinks every 4 seconds, and never through a wall or off a ledge;
  - Archers use Vahn's arrows: one shot in four from a skeleton, drow archer, lizardman or kobold is one of Vahn's
    bow feats, picked from its own list: skeletons Flaming Arrow; drow archers Flaming Arrow, Ice Arrow or Hail of
    Arrows; lizardmen a Flaming, Ice, Shocking or Exploding spear, still thrown in the spear's arc; kobolds a Flaming
    or Ice spear. Each hits as hard as the shooter's own shot and looks and sounds as Vahn's does (the game's own
    trails, lights and impacts): Flaming sets a hero alight, Ice slows him, Shocking sparks on him, Hail is three
    arrows in a fan, and Exploding bursts and hurts everyone near it, monsters too. The lizardmen's firebombs stay
    the game's own.

  **Aggressive Bosses**:
  - Xantam attacks twice as often; from the start of the fight his fire beams are green and his fire trails home in
    on the heroes (the game's only once he is below 450 health); and his volleys are bigger: ten Magic Missiles in a
    wider fan (the game's five), four Ball Lightnings (two) and five orbs (three);
  - Karne throws a fan of three knives (Hail's spread), and one throw in two is one of Vahn's: Flaming, Ice or Shock,
    with the archers' damage kinds (his extra knife when he is badly hurt stays single);
  - Ilivarra casts twice as often, and raises her skeletons two at a time while 8 or fewer creatures are near her,
    the heroes and she among them (the game's one at a time, while 4 or fewer);
  - Sessth casts the lizardman shaman's spells while he chases a hero, one every 3 to 6 seconds (Otiluke's bolt, a
    fireball, Melf's acid arrow or three Magic Missiles, with the shaman's damage), and every 5 to 10 seconds of the
    fight puts the monsters' poison gas on his target (radius 40, 5 seconds; it spares him and his lizardmen);
  - the dragon's buffets that knock the heroes back, and the falling ice after them, come twice as often, and every
    6 to 12 seconds, with a hero within 110 of its head, a ring of frost (Shatter's) bursts from it: 3 to 6 cold
    damage, and every hero in it chilled (blue and slower for about 3 seconds). White dragon wyrmlings get none of
    this;
  - Eldrith gets her thrown weapon back 5 seconds after a throw (a bolt, or her last form's rain of them), once in
    each of her forms, so she throws it twice as often (it reappears in her hand, as it does when she changes form);
    every 15 to 25 seconds of the fight she casts Antimagic Field (fire, cold, lightning and magic don't hurt her for
    6 seconds), and every 12 to 20 seconds, with a hero close to her, Blade Barrier (spinning axes round her for 10
    seconds that hurt whoever is next to her), with Kromlech's sounds (Ilivarra's aren't loaded in her level).

  Smarter Enemies and Enemies Use Feats change the game's 32 ordinary kinds of monster, and Aggressive Bosses the
  six bosses; gas spores, ghosts, guards, cats, rats and the town's people are left as they are, and no monster's
  health or damage changes. Ticked, each card goes in with its parts (four, four and one); a file featpatch.py gave
  fewer keeps them, and an executable with an earlier version of Improved Enemy AI (its first three parts, the
  casters', brutes', drow's or archers' test, the single seven-part card, the two cards before the bosses, or the
  three cards with four of the bosses) is brought up to date when it is saved, with Smarter Enemies and Enemies Use
  Feats (all eight older parts) when it had all of its own, and Aggressive Bosses when it had the bosses; before
  them, Aggressive Bosses goes in only when it is ticked.

  Below them, the **New Enemies** part has **Mini Beholders**, a tick box of its own: a `Beholder` in a level with
  a `scale=` property (Add Object's Mini Beholder) is a mini beholder, Xantam at that percentage of his size (10 to
  300; `scale=50` is half). It has his model, eye beams, Magic Missiles, Ball Lightning, orbs, fire trails and bite,
  and fights as he does; its health and XP go by the square of its size (at half his size 225 health on Normal with
  one player, a quarter of his 900, and a quarter of his XP) and its bite by its size. It is an ordinary monster: no
  boss bar, spells hurt it (Xantam shrugs off magic), its death doesn't stop the music, end the Thieves' quest or
  start Garik's cutscene, and its eye stalks blow off as its health falls, as his do. A beholder's Magic Missiles,
  orbs and fire trails never hurt a monster (Xantam's too), as the heroes' spells never hurt a hero, so a group of
  them doesn't kill itself. A `Beholder` without `scale=` (as in Xantam's throne room) is Xantam himself, as before.
  Its model comes from `beholder.lmp`, which the game loads from the disc when the level's GOB doesn't hold it
  (about 2.1 MB of the level's memory: the level budget shows whether there is room). Mini Beholders is a patch of
  its own in six of the stretches below that the feats leave free, so it goes in and out by itself; a file saved
  with its first test version (whose beholders hurt each other) is brought up to date when saved.

  **Sword, Phase & Broodmother Spiders**, another tick box of its own, makes new monsters of the game's spiders, with
  their model and skins (Add Object's Sword Spider, Phase Spider, their giant kinds, Broodmother and Sword
  Broodmother). A `SmallSpider` or `Spider` with
  `sword=1` is a Sword Spider: twice as fast (it walks and runs at twice the speed, every animation, its bite too,
  plays twice as fast, and it pauses half as long after a bite), with 1.5 times the health and XP, tinted dark red.
  With `phase=1` it is a Phase Spider: while chasing a hero 150 to 450 away (and no more than 64 above or below), it
  vanishes in Ilivarra's sparkle and appears behind him, facing him, with Otiluke's shimmer; 45 or 90 degrees round
  him when a wall or a drop is in the way, not at all when there's no room (as the drow warriors' blink); then it
  waits 4 to 6 seconds before it can blink again. It is otherwise an ordinary spider, tinted violet. Both together
  make a fast, blinking spider, tinted crimson. A `Spider` with `brood=1` is a Broodmother: each time she loses a
  quarter of her starting health (at 75%, 50% and 25% left) two small spiders come out round her, and four more when
  she dies (10 at most). They are ordinary small spiders, built as the game builds the Wisps its bosses summon, where
  the game's own wall and floor checks find room round her (fewer, or none, in a tight spot). She has twice the
  health and XP (with `sword=1` a Sword Spider's on top), is drawn a quarter bigger than a giant spider, tinted sickly
  green, doesn't blink, and releases nothing while frozen solid. A chill, poison or a hit's flash still shows over the
  tint, a chill still slows them and Shatter's freeze still stops them; spiders without these properties are as the
  game has them. It goes into a third pool of game code nothing runs (87 stretches, 7,204 bytes, which no other patch
  uses; it takes 2,768 bytes of it), in and out by itself; a file saved with an earlier test version (Sword Spiders
  only, a brighter red; or Sword and Phase Spiders without Broodmothers) is brought up to date when saved.

  **Champion Monsters**, another tick box of its own, makes rarer, stronger copies of the game's ordinary monsters:
  the 31 kinds from kobolds to golems, both spiders, the drow, slimes and gelatinous cubes among them (never bosses,
  townsfolk, ghosts, gas spores or wisps). Each one a level makes may be a Champion by chance, picked again each time
  the level loads: Easy 3%, Normal 5%, Hard 8%, Extreme 12%, with one of the eight powers at random. In a level,
  `champion=1` makes one always (a power at random), `champion=2` to `9` with that power, and `champion=-1` never;
  the game gives slimes and gelatinous cubes no properties, so they are Champions by chance only. A Champion is drawn
  1.3 times as big and has 3 times the health and XP, 1.25 times the armour class and 1.5 times the damage (its
  arrows and spells too), and when it dies it drops a second, richer loot as well as its own: gold for sure, a potion
  (now and then arrows) and usually an item, picked with twice the usual budget. It glows in its power's colour,
  pulsing gently: **Fiery** (orange) sets heroes alight with half its blows and is immune to fire; **Frost** (ice
  blue) chills and slows them with every blow and is immune to cold; **Shocking** (yellow) stuns them with a quarter
  of its blows and is immune to lightning; **Venomous** (green) poisons them with half its blows and is immune to acid;
  **Swift** (bright white) moves and attacks twice as fast; **Vampiric** (crimson) heals by half the damage it deals;
  **Regenerating** (teal) heals 3% of its full health every 1.3 seconds when it hasn't been hit for 3 seconds;
  **Stoneskin** (dull stone) takes half damage from swords, maces, axes and arrows. A hero who resists an element takes
  half of such a blow, an immune one none; a chill, poison or a hit's flash still shows over the colour. A Champion
  spider can be a Sword, Phase or Broodmother spider too, and the bonuses stack (a Swift Sword Spider is four times as
  fast). It goes into the third pool, in stretches the spiders don't use (it takes 2,108 bytes, leaving 2,328 with
  both in, 1,060 with the wyrmlings too), in and out by itself, with or without the spiders, the other cards and three
  players. It was played in the game as Champion test 1.

  **Shadows**, another tick box of its own, makes the crypt ghost a monster. In a level, a `GhostMale` with `shadow=1`
  is a Shadow; ghosts without it stay the game's harmless ones, byte for byte. A Shadow is drawn dark and
  see-through. Within 400 of a hero, with a clear line, it walks to him (round walls, not through them) and touches
  him every 0.8 to 1.6 seconds, with no swing (the ghost has no attack animation); what the touch takes from him heals
  it, up to its full health, with a violet flash and a crackle. From 150 to 450 away it blinks behind him, as the
  Phase Spiders do (every 4 to 6 seconds at most). It doesn't bleed, it is undead (a disruption weapon slays it at a
  blow), and when it dies it sparkles and fades away. Against a skeleton of the same level it has 1.25 times the
  health, the same damage and 1.9 times the XP. The game never gives a ghost its properties (its constructor looks
  for them where the game doesn't put them); a Shadow gets them, so its callName and deathScript work. It goes into
  the fourth pool (17 of its stretches, 3,220 bytes), in and out by itself, with or without three players and the
  other cards. More shop items' item names go round it; names already where it goes are moved round it when it goes
  in, if there is room for them there (the card says so; if there isn't, it says to take some extra items out first).
  It was played in the game as Shadows test 1, in CRYPT1.

  **White Dragon Wyrmlings**, another tick box of its own, makes Ciraxis a monster. In a level, a `Dragon` with
  `scale=` is a wyrmling at that percentage of his size (10 to 300; `scale=33` is a third); Dragons without it stay
  Ciraxis, byte for byte in what he does. A wyrmling has his model and his moves: it stays where it is, claws a hero
  at its head, breathes ice boulders at one in front of it, jumps round with a stomp at one behind it, and now and
  then takes off with a wing gust and lands somewhere else near a hero (or back where it was, if it finds no room).
  Its ice-armour plates break off as it weakens. Everything scales with its size: its drawn size, its hit zones, its
  claw and wing gust (10 times the size, rounded), its breath boulders (2 to 3 times that, drawn to its size, and they
  spare other monsters), its stomp and its shakes; its health and XP go by the square of its size (at a third, 163
  health on Normal with one player against his 1,500, and 10.9% of his XP). It has none of his boss ways: no boss bar,
  no boss music or its stop, no `ciraxisDead` (killing wyrmlings never opens ICECAVE3's exit), no camera pull-back
  and no ice from the ceiling, and Aggressive Bosses leaves it alone (its frost ring and faster flights are his). It
  goes into the third pool (22 of its stretches, 1,268 bytes, none the spiders' or the Champions'), in and out by
  itself, with or without the other cards and three players; a file with wyrmlings test 1's version is left alone.
  It was played in the game as wyrmlings test 2, four of them on the way to Ciraxis in ICECAVE3.

  **Background Characters** has two tick boxes for the models placed in a level from an archive (Add Object's A model from an
  archive), such as the patrons of a tavern. **Background Characters Keep Moving**: the game plays such a model's animation at full
  speed only near a spot 600 units in front of the camera, which a conversation's close camera can leave behind someone it
  shows, who then moves about one frame a second; with this everyone the camera can see keeps moving (one number in the
  game's code). **Detailed Background Characters**: up to 240 units from the camera such a model is drawn as it is and beyond that
  from its low copy, as the game does with the people you can talk to, when its archive has one (see New shapes for characters
  above); without a low copy nothing changes. It goes into three stretches of the fourth pool and two of the third (280 bytes); level
  settings, act lists and extra shop items' names already there are moved round it, and the card says so. Both were played in the
  game in a Tavern full of people, and they write the same bytes as `propawake.py` and `propswitch2.py` ("props2"). On a US
  file only the first can be ticked so far, and it hasn't been played there.

  **Armour Softens Blows**, under **Armour**, makes armour class count for more. In the original game it only decides how often a
  hero is hit: the chance is the attacker's to-hit divided by the armour class, and the monsters' to-hit grows so fast that late in
  the game, and on Extreme, nearly every attack lands whatever he wears. With this a blunt, ranged or bladed blow that lands also
  costs less the higher his armour class: damage × 200 / (200 + armour class), rounded up, so an armour class of 50 takes off a
  fifth, 100 a third and 200 half, and a blow always costs at least 1. The card has a box for that number (50 to 2,000; lower makes
  armour stronger) and shows what a blow of 50 would cost. Fire, cold, lightning, magic and poison, the roll to hit and the monsters
  are as they were; a shield's block and Righteous Might work with it. It is written over part of the game's own function for a
  hero taking damage, made shorter to fit, and takes no room from the other additions. The EU version only, so far.

  They go into game code nothing ever runs (about 40 KB of it in 99 stretches, the same in the stock executable and
  every three-player build, so three players can still be turned on or off), the borrowed spells' names and
  descriptions (in all five languages) into `GTEXT.LMP` and their HUD icons into `ICONS.LMP`, each saved after
  the executable. Unticking one puts the game's own code back exactly. A file with an earlier test version
  (Kromlech's spells, Power Attack, Sorcerer's Blood, either Xantam's Orbs, Inferno Arrow, Entangle, Insect Plague, Poison
  Gas Arrow, Dimension Door, Expert Focus, Phase Axe, Shatter, or Improved Enemy AI's) is brought up to date when it is
  saved, every spell keeping its settings.

  With any of the new feats in, the level-up screen's "Next Level" line says what each one's next rank gives, from the
  tab's own settings (the damage, how many orbs, vines or swarms, the seconds, the distance); it was blank for them. The
  game's own feats read as before. A file saved before this gets the text the next time it is saved.

  A fourth pool of unused game code and data (33 stretches, 5,652 bytes, the largest 792; the leftovers of three
  classes the game never builds, among them a cut shop restocker, and functions nothing calls) is kept for the next new
  enemies and features. It was played through in the game with a tripwire in every stretch (room test 3). The
  Shadows and the Shops page's More items use it; the tab's room text counts what they take.
- **Build a new level** with Tools › Build Area (Dark Alliance). A level is its two files, `NAME.GOB` and `NAME.TEX`,
  which the game finds by name; Build Area makes them and builds on them in a 3D view of the level. Levels are picked from
  a list of the ones in your levels folder and in the game's (which is only read). Pick the level you're building at the
  top and a tool at the left; nothing is saved until you press the tool's blue button, and Undo puts the files of the last
  step back. Open in Level View goes on to the level when it is built.
  - **New Area**: a level starts as a copy of another under a new name (the building only: its pieces, collision,
    textures, lights, torches, doors and blockers, with no characters, script or text; or everything), or as an empty
    floor of one tile laid again and again. Click a tile of any level, or pick one from its plain ones, the most evenly
    lit first, set the size, and look at the new floor before it is made.
  - **Add Pieces**: click pieces of any level to pick them (Include What's on Them adds the bedding to a bed), then click
    where they go in yours. They stand there as they will, to be moved and turned, until Add puts them in. Their meshes
    and textures come along bit for bit, a collision record is made for them (their own shape, or a box round them), or
    they bring what stops the heroes in their own level: for whole rooms, with their floor, steps, walls and heaps as the game
    has them. Water is picked and set down like any piece; Shift+click picks what is under it. Their colours can be matched to the new level's light. The Level view then moves and turns them as it does any piece.
  - **Pieces of your own** (under Add Pieces): Export the Picked Pieces writes them as a glTF file for Blender, where you can
    cut them, leave parts out, bend them or model something new, one unit there being one of the level's (a hero is about 60
    tall). Bring Pieces from a File reads a `.glb` or `.gltf` and lists it under From, like a level: each object is a piece, to pick
    and set down as any other. Read the file again after changing it and its pieces are replaced. A material that keeps its name
    (`tavern #42`) and its picture keeps the game's own texture, bit for bit; any other brings its picture, an image as its Base
    Color, with light and shadow painted in as the game's are. A level's texture can only have a size the levels have, so the
    picture is fitted to the nearest of those, 255 x 511 at most; clear parts of it make the piece see-through. What no piece shows of it is
    left out, as in the game's own levels: the game unpacks all of a picture before it draws the piece.
  - **Remove Pieces**: click the ones to take out; the floor under them can be made walkable. Or let the level's script take them
    away while the game runs, all of them in one frame (`callScript("*NAME", 0);`): glass that breaks, a wall that falls. The game has
    nothing for that but doors, so the pieces are hung on a hinge 7,000 units away: one frame after the call they are about 400 units off,
    and they never come back into the picture. What is to be left behind has to stand inside them from the start, or be a prop that the
    script shows. Run in the game's own code, outside the game; not tried in the game yet.
  - **Cut a Hole**: drag a box over the floor. The triangles that will go are red: only those wholly inside it, so Grow to
    the Floor's Lines makes the box big enough for all it touches. The floor there is closed to walking (a stairwell).
    Where the level uses the same mesh in other places (a stretch of the Town's wall stands in twelve), those stay whole: only the strips
    the hole touches become pieces of their own, which takes a few KB of the level's memory instead of a copy of the whole piece.
  - **Swinging Door**: click a piece and the edge its hinge is on. That hangs it as the game's doors are hung (an entry in the level's
    door list, a collision record that is there only while it is shut, and the `DoorSwing` object that turns it). Heroes open it, or only
    the level's script (`callScript("*NAME", 0);`); it opens away from player 1, or towards him, for a bookcase or a panel in a
    room's wall. It turns 122 degrees and stays there.
  - **Connect Levels**: in each of two levels, click where the door is and where the heroes arrive, and write its prompt.
    That makes a `PushTrigger`, an arrival point and the prompt's text in both. It says when a prompt is too long for its line.
  - **Floor Shadows**: a level's light is painted into its textures, so a table taken out leaves its shadow
    and a piece brought in has none. This paints the old shadows out with clean floor from a flagstone repeat
    away, lays floor where the level had none under a piece that is gone, and paints shadows in for new
    pieces. It works from the pictures of the level the floor came from, so it can be run again.
  - **Automap**, on the same page: draws the map (L1) from the floor the heroes can walk to from the level's start points. A
    copied level keeps the map of the one it came from until this is done.
  - **Pictures**, on the same page: *Leave Out What Nobody Sees* takes the parts of the level's pictures that no piece shows out of
    the `.TEX`. The game unpacks a level's pictures while you play and draws a piece only when all of its picture is there, so
    such parts make pieces appear late. The game's own levels have none. What can be seen stays the same to the bit.
    *Lay Pictures Closer* gives the level more memory for people and things. The game keeps the pictures round the heroes in pieces
    of 128 KB, each cell of the level in pieces of its own, and the last piece of each is mostly half empty. At the level's edges
    pictures can be kept with those of the next cell inwards, which is always in memory when they are needed. The mining camp
    gains 512 KB, the Tavern 256 KB. Do it last, when the pieces are finished.

  A new level's two files must also be added to the disc image's folder listing. The Tavern's upper floor (`tavern2`) and the
  shipping docks (`docks1`) were built with the steps above, by the scripts they come from, and played in the game; a name with
  `tavern` in it takes the Tavern's settings.
- **Give a new level its settings and saved state** on Executable Tuning's New Areas tab, for a level added to the disc
  (a GOB the game doesn't know). The tab has two groups, each a patch of its own, put in, changed or taken out here (the
  level settings in the third pool of game code nothing runs, the act lists in the fourth and in the game's own places for
  them), with or without the other tabs' patches. Nothing is written until you save; a row with a mistake stops the save with a message naming the row and
  the reason.
  - **Level settings**: the game looks a level's name up in a table of settings, and a name that contains none of the game's
    row names gets the last row, hostile and Act 3. Each level added here (up to six) has a name (its file name without `.GOB`, in lower case, 1
    to 8 characters of `a-z 0-9 _`) and either a row of its own, copied from the default row or from one of the game's,
    or the same as one of the game's rows (which costs no room). A row's settings are Friendly area (no attacking, no
    feats), its act (Act 1, 2 or 3: a Recall potion takes the heroes to the Tavern, the Mine Camp or `swamp1`), its area level
    (1 to 30: with the act, what the monsters' health, damage and experience are worked out from; Crypt 1 is 4, the Thieves'
    Guild 6 to 8) and No Recall; the boxes and the whole flags word in hex stay in step, and the word can be typed. A note says what the
    game would give the level without it, and warns when its name is a game row's or a level's on the disc.
  - **Saved state**: a level in one of the four act lists keeps its state (dead monsters, broken pots, opened chests, the
    explored automap) between visits and in the save; a level in none starts fresh every time. A level has an act and a
    block in bytes (a multiple of 128, at least 2,176); the blocks of an act's levels add up to at most 202,112 and an
    act holds 20 levels. A table of the four acts (levels, sum of
    blocks, room left, slots left) follows your edits. Acts 1 and 2 are full, so a level there takes its room from the act's own
    levels: lower their blocks in the table below, or press Find the room, which takes what is missing from those with the most
    room for what they used in a quick playthrough with three heroes, and leaves each well more than that (Act 1 can give about
    24,000 bytes, Act 2 about 8,800). In a game that is saved already the levels it has stored keep their old blocks, and while
    it has one of those the new level starts fresh on every visit. The tab warns when a later change (taking the new level out, or
    making it smaller) would let a game that has been in it write past the end of the saved area. The block must hold everything the level stores. When a level's
    state doesn't fit its block, the game does one of these: it drops some of the loot, debris and bodies lying about
    (harmless); or it stores a bad block, and entering that level again then crashes, and a save made afterwards keeps
    the bad block until an act change clears it; or, with nothing it can drop, it writes past the block into the next
    stored level's. Entering a level that is in another act's list changes the current act and clears the state stored
    for the act the heroes came from, so a level should be in the list of the act the heroes reach it in. An optional
    box gives a level the game has no name for its own name on the save/load screen. Once a game has stored a level, it
    is rebuilt from the save, so later changes to its objects don't show in that game.
  - The same level name can be in both groups; twice in one is refused. If a file's level settings or act lists aren't
    the game's or this patch's, the tab says so, doesn't let you edit that group and leaves those bytes alone. The patch
    notes name both patches and every level in them.

  They are WorldExplorer's version of `levelrows.py` ("rows2") and `actlists.py` ("acts2"; files with "rows1" and "acts1" are
  read the same), both played in the game (the dwarf house: no attacking or feats, Recall to the Mine Camp; `shells1` in Act 3
  with 6,656 bytes: the bodies, loot and kill counter were as left after a save and a reload; the shipping docks in Act 1 with
  18,432 bytes from four of its levels, and area level 6); they write the same bytes as those tools, byte for byte, on the
  stock executable and on three-player builds.
- **Add story flags of your own** on Executable Tuning's Story Flags tab. The game remembers a story's progress in 115
  flags, saved with the game, and only two of them are free for a new quest (`BART_TheifComment` and `mine3Clear`;
  Lortimer's quest uses four others). More story flags adds up to 45 with names you choose (letters, digits and `_`, not
  starting with a digit, up to 31 characters), kept in the save like the game's own: tick the box (it fills in `quest01`
  to `quest45`, the names the more-flags-2 builds have) and edit the list, one name a line (45 names of up to 12
  characters always fit, longer ones while there is room: the tab counts it). Dialogue (`#name`, `@name`),
  an object's `action=`, `key=` and `exclamation=`, and scripts' `getv`, `setv` and `addv` use them as they use the game's.
  The tab says when saving takes a name out (a renamed flag is a new one): a save that has it set loses it when it loads.
  The save keeps every flag in room it already has; 45 more is all it holds without changing its size, three-player builds
  included. An executable with the first version (flags1, up to 20 flags) shows its flags and is left as it is until you
  change them, which writes the new version; saves made with it keep their flags. It goes into eight stretches of unused game code the feats leave free (1,408 bytes), which the feats patch
  now leaves alone while the flags are in, so taking every spell out on the Enhancements tab no longer wipes them.
  The level check, the dialogue editor and the Code view (its Story flags list, the compiler's warnings and the
  templates) read the new names from the executable last opened or saved in Executable Tuning, or `SLES_506.72` next to
  the game's data, and say when a name differs from a flag only in capitals (the game compares names exactly). The level
  check also notes a level that reads `karneDead`, which never survives a save and load (the game's table has it twice).

  It is WorldExplorer's version of `moreflags.py` ("flags2", played in the game with the shipping docks' quest, whose stages are in `quest02`; the first version was
  played in the game: Crypt 1's levers set `quest01`, which opens the door, stays set through a save at a crystal, quitting
  and loading, and is cleared by a new game), and writes the same bytes, byte for byte, on the stock executable and on
  three-player builds.
- **Any player in a free panel** with three players (the three-player patch's ADRIANNA28 build), as in Champions of
  Norrath: any player can take a free panel of the inventory or a shop. A player's panel is drawn on his own side
  (at first player 1 left, players 2 and 3 right); when a side is free, whichever player is out presses the button and
  takes it, so player 3 can shop or sort his belongings beside player 1 or player 2, and player 1 can end up on the
  right. The player who talks to a shopkeeper goes into the shop: when it is player 3, he shops on the right beside
  player 1 and player 2 waits. The join prompt says "Enter Inventory" without a player number: the Three Players tab
  puts its text (in the game's five languages) in the Items tab's GTEXT.LMP when you save. The inventory's quest log
  now shows on the right side too (the game drew it off screen there; even in two-player games, player 2's was off
  screen whenever player 1 had been through the level-up screen more recently than he had). An executable with the earlier ADRIANNA27 (or 26 to 19) is brought up to date when
  saved, its settings kept.
- **Place each player's HUD** on Executable Tuning's Three Players tab (Custom HUD layout): for every player, move
  and resize the health / mana / XP bars, the potion and ammo symbols (with the status icons), the gold total and
  the skill bar in three-player games. X and Y move a part from where the game draws it, in the game's
  640 × 448 screen units. The game puts player 3 in the middle and player 2 on the right; the defaults (player 2's
  X −219 and player 3's 219, their gold −266 and 266) put player 2 in the middle and player 3 on the right, and
  0, 0, 100 everywhere gives the game's places back. Size (25 to 300 %) scales a part towards its player's place
  (player 1 the left edge, player 2 the centre, player 3 the right edge; the skill bars from the bottom, the rest
  from the top). Mirrored turns a player's skill bar round (its text on the left of the boxes and the row running
  left, as the game draws player 2's); by default none is, so all three skill bars are an L with the text on the
  right. With the box ticked, player 3's potion, ammo and status icons, which the game draws off screen, sit under
  his panel. Clearing the box, or turning three players off, puts the game's own code back. A file saved with the
  first version of the HUD layout opens with its layout and is brought up to date when saved.
- **Pick colours** by clicking a colour box: a glow style's halo or core on the Glow tab, or a player's automap
  marker on the Three Players tab. Drag in the square and the hue bar, type red, green and blue or a `#RRGGBB`
  value, or click a ready-made colour; OK puts the colour in the red, green and blue boxes.
- **Tune Dark Alliance II and its three-player mod** with Dark Alliance II's Executable Tuning: open
  `SLUS_206.75` (USA v1.03, PCSX2 CRC B0859096) or the game's disc image. It has Dark Alliance's tabs, in the same
  order and layout, and two more. It saves the PCSX2 cheat file `SLUS-20675_B0859096.pnach` (in PCSX2's cheats
  folder, e.g. `Documents\PCSX2\cheats`). PCSX2 finds a cheat file by the executable's CRC, so the executable is
  never changed: the edits to the game's tables become one more group of the cheat file, `[WorldExplorer -
  executable tuning]`, written once when the game boots. The cheat file of the last session (or the one in PCSX2's
  cheats folder) is opened with it; saving over a file keeps a `.bak` copy of it as it was, and groups that aren't
  the mod's are kept as they are. Tick the groups in PCSX2's cheat list.
  - **XP per Level**: the XP table, how a kill's XP is shared out (exponent, share, each player's part, and the
    own rules of Lyran, trolls and owlbears) with a worked example for one to three players, and the XP bonuses
    (Vahn and Adrianna, Drizzt and Artemis, the equipment's XP bonus).
  - **Starting Stats**: the ability scores of the ten classes, the DA1 heroes' rows included.
  - **Feats & Spells**: the ability templates (energy, damage, colours), the class feat tables (ranks, base cost
    and the DA1 spells' price tables), and the feat prices of the mod's feat group.
  - **Items**: the base items (weight, value, armour); the mod's shops group (the random stock of every visit);
    and **Loot**: every creature's drop values (gold scale, pile chance, quality, drop chance — editable where the
    game's code holds the value on its own, with the item and potion chance per kill), how a drop is rolled, the
    quality table, the gold and item value of a level by act (with an example for any level and difficulty),
    potions and Borador's Ransack.
  - **Monster HP**: each creature's HP, armour, damage, attack and XP multipliers with the HP they give on every
    difficulty in a chosen level (one player, or two and three), its damage and XP rating, and the fixed HP of the
    bosses. Most of these values keep only the upper half of a float in the code: the boxes show the value as
    written when you save.
  - **Three Players**: the mod's groups — `[3 Player mod]` itself, the HUD sizes (any from 25 to 100 %), the
    `[P3 character - …]` groups, the DA1 heroes' shouts in sound memory, the test helpers (feat points, gold, the
    Trade Way goblins with player spells) — the two-player factors three-player games use (the mod keeps the
    game's player count at 2: monster HP, damage, XP rating and boss HP, and the loot factors) and the difficulty
    scaling. With the default settings the file is build 51 of the mod byte for byte; a file of an older build (16,
    17 or 20 to 50) is recognised, its settings are read, and it is saved as build 51.
  - **Creatures**: creatures placed in a level when it first loads, one group each: build 51's DA1 bosses in
    Trollbark Forest, or others (up to 24: level, creature type, position, facing and placement properties such as
    `hpscale=2`), with the creature slots the level then uses at load. Any set other than build 51's bosses moves
    the spawn table; that layout has been checked in an emulator, not yet in the game.
  - **Levels**: the monster level of every level, and what each level uses when it loads in the stock game: its
    creatures, the 256 creature-sized object slots and the room left for more creatures, the 1,280 small objects,
    the free memory with the heaviest party and the lumps loaded (read from the game's level files).
- **Build the [3P] disc image** of Dark Alliance II with Build Three-Player ISO: it copies the original image (or
  updates the copy made before) and adds to its `BG\0MOD` folder the multitap driver `MTAPMAN.IRX` from Champions of
  Norrath and the Dark Alliance 1 files of the DA1 heroes and bosses (`HUMAN.LMP`, `DWARF.LMP`, `MOUTH.VAT` as
  `DA1MOUTH.VAT`, `LILVARRA.LMP`, `MINOTAUR.LMP`). The files are found in folders of extracted disc files or picked
  by hand; the original image is only read.
- **Save** with Ctrl+S. Edited items are marked with a dot in the explorer and the title bar shows `●` until
  the file is saved; you are asked before unsaved changes would be lost.
- Level textures for a GOB come from the `.TEX` file with the same name next to it (e.g. `TAVERN.TEX`). They
  are drawn opaque by default; turn off Force opaque in Settings to see their transparency.
- **A Dark Alliance level's light and shadow** are drawn in the Level view as the game draws them. They are
  painted into the level's textures: a texel's colour is the surface and its alpha is how dark it is, so a
  shadow is as deep there as in the game. Pieces the game draws with a sheen (ice, polished stone) show
  their colour without the sheen, and the game's moving lights (torches, spells) aren't drawn, so a level
  can look a little dimmer than it plays. With Force opaque off, see-through pieces and cut-outs (leaves,
  grass) are see-through here too. Turn off Show a level's painted light and shadow in Settings to see
  every surface evenly lit instead, which is easier to work in for a dark level. Other games' levels are
  drawn as before.
- **How the Level view draws a level's objects** is set by Render models/objects in Settings:
  - **Rendered** (the default) draws each Dark Alliance object with the model the game uses. The class's archive,
    model and texture come from the executable (`BgdaObjectModels.cs`): Lizardmen, townsfolk, Onyx crates and every
    other class draw their own model, not a guess from the archive. The archive comes from the level's GOB, or
    else from the game's data folder (next to the GOB, or the one in Settings), as the game loads it from the disc.
  - **Colour-coded markers** draws every object as a marker coloured by what it is: monster, character, animal,
    player start, prop, item, effect (flames, lamps, steam), trap, door or mechanism, or game logic. No models
    are loaded.
  - **Yellow cubes** draws every object as a plain yellow cube.

  In Rendered mode, objects with no model of their own get their marker: player starts, flames, doors, traps and
  game logic such as blockers and timers. Lights and triggers keep their own shapes in every mode. A yellow cube
  is a name the game's object factory doesn't create (e.g. `Zap`), and a red cube a model that couldn't
  be loaded. Settings shows the colours; changing the mode redraws the open level's objects without reloading it.
- Entries without a decoder, or that fail to decode, are shown in Details as a hex dump of their first 256
  bytes. Change Hex dump length in Settings (16 to 1,048,576 bytes) to see more or less of them.

Press F1 in the app for every keyboard shortcut. Dark and light themes are available (Ctrl+Shift+T).

## Building

Requires Windows and the .NET 10 SDK. Open `WorldExplorer/WorldExplorer.sln` in Visual Studio or Rider, or run
`dotnet build WorldExplorer/WorldExplorer.sln`.

`dotnet test WorldExplorer/WorldExplorer.sln` runs the library tests. The executable, item, script, cutscene,
archive and text tests use the game files in `Test_files` (`SLES_506.72`, `TAVERN.GOB`, `TEST.GOB`,
`CUTTOWN.GOB`, `GTEXT.LMP`, `TMAN2.LMP`) and are skipped if those are missing. The Dark Alliance II tests use
`Test_files/SLUS_206.75` (USA v1.03), `Test_files/Da2Builds` (older builds of the mod's cheat file,
`da2_3p_build16.pnach` …) and `Test_files/Da2Data` (level files of the game, `BG/DATA/*.gob`); they aren't
included, and those tests are skipped without them. So are the tests of the US version, which use
`Test_files/SLUS_200.35` and `Test_files/US` (the files of the US disc's `BG/DATA`).

`tools/make_object_usage.py` remakes `BgdaObjectUsage.cs` (how the game's levels use each object class, shown in
Add Object) from the stock disc's data folder: `python tools/make_object_usage.py "<game>/BG/DATA"`. It needs
Python 3.8 or later.

## Credits:

- [bigianb](https://github.com/bigianb) (Ian Brown) - Author and progenitor of the bgda-explorer tool.

- [Claude](https://www.claude.ai) (Anthropic AI) - Contributor to the reverse-engineering of the bgda-explorer tool converting the original viewer into a World editor.

- [hughmcg786-spec](https://github.com/hughmcg786-spec) (hughmcg786) - Instigator for Baldur's Gate Dark Alliance 2.

- [adyboi786](https://github.com/adyboi786) (adyboi786) - Reviewer and tester of the new WorldExplorer tool.

- [peteSmith1229](https://github.com/peteSmith1229) (Pete Smith) - Instigator for Baldur's Gate Dark Alliance 1.
