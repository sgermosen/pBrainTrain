# BrainTrain: the game

Map, stations, results and the engine that runs them. Plain ES modules, SVG and canvas: no dependencies, no build step.

The same folder has two homes:

- the **app**, inside one `HybridWebView`. The native shell keeps the progress, vibrates, shares and sends the back button (`js/host.js` is the only door);
- the **browser**, as static files.

A whole ride happens on the phone, without signal: the engine is `js/engine/game.js`. A server is only needed for what is compared between people.

`PLAN.md` says what the design bets on, which decisions must not be undone by accident and what comes next.

## Run it

```bash
node game/dev/serve.mjs                       # http://localhost:5180
node --test game/test/game.test.js            # one file at a time: passing the folder does not work on Windows
node game/dev/tour.mjs <folder> 390x844 first 3 5:miss 2:last daily rematch train week tabs   # plays it like a person and saves pictures
node game/dev/bank.mjs                        # packs content/ into js/engine/content.js
```

`?test=7` fixes the random seed and saves nothing. `?mute` turns the sound off. `?map` skips the title.
The tour accepts `TEXT=200%` (large text) and `CALM=1` (reduced motion). `node game/dev/keep.mjs <file>` keeps one browser open for many tours.

## Folders

| Folder | What it holds |
|---|---|
| `js/core` | Pure rules: the yard, the memory across days, random numbers that repeat |
| `js/engine` | The game of one player: stations, questions, coins, day, rematch, daily express. `content.js` is generated |
| `js/ui` | Screens and sheets. They ask the engine and never know a right answer before the player has answered |
| `js/scene`, `js/art`, `js/audio` | The train on a canvas; every drawing as SVG; the band and the effects, synthesised. There are no image or audio files |
| `dev`, `test` | Not shipped |

## The rules

**The yard.** Up to three sidings with wagons; only the front one can be taken. Every question burns one coal, right or wrong. A right answer couples the wagon and fills a piece of the order. The station ends when the order is full.

- Three wagons of one topic in a row melt into a golden one and give one coal back. A double wagon counts as two. A chest travels in the wagon that carries it.
- A missed wagon leaves with a rival and returns to the front of its siding after two other questions, now with its answer known.
- Stars are the coal left. Without coal, exactly one piece short and with something missed, there is one last stop, free: a question just missed.
- No lives, no tickets, no clock. Losing costs the run and nothing else. After two losses at one station of any kind it gives way a little (coal, seconds, picks, or a shorter fight): nobody is left at one for good.
- The sidings say why a wagon is a good choice up to station 4 and after two losses. Later, choosing is the game: following the order is enough to arrive, thinking ahead is what earns the stars. Bots check it (`test/world.test.js`).

**One new thing for each station.** Order (3), rocks (4), scarce coal and the whistle (5), the till (6), gold on request (7), double wagons and the brake (8), against the clock (9), chests and the switch (10), all together (11), Don Embuste (12). Don Soleno, the inspector, comes from station 5 and only asks about what has just happened.

**The open line.** After the last station the line goes on: `boards.js` holds the boards that the bots chose, and `free.js` gives each one a customer who likes what it asks for. They count as stations 13, 14… and start over when they run out.

**Don Embuste** lies about the player's own questions: first the ones a rival holds, then the ones already met, then easy news. A question can be told by him if it has a `claim` in the bank. What he makes the player believe comes back in the rematch.

**Memory.**

| What happens | What it does |
|---|---|
| Right the first time | Known. It may return after 60 days, or as the warm-up of a day |
| Missed | A rival takes it: La Laguna (did not know), La Prisa (did not read), El Despiste (a trick), Don Embuste (a myth), El Olvido (knew it before) |
| Right again in the same run | «¡Arreglado!» It repairs the ride and nothing else |
| Right on another day | «¡Recuperado!» The question comes in its other form |
| Two wins on different days, the last one a week or more after the miss (three for myths) | A steel wagon. It is never lost: a later miss only covers it with a cloud |
| One steel wagon in three, 21 days later | It comes back once, by surprise |

Help (whistle, brake) saves the station and never counts for the memory: one for each question, two for each ride, bought only before getting on.

**The day.** Three rides are a good day: a new station or stretch, a rematch of five or more, or the daily express. After the fifth the game itself says that it is enough. With five or more wagons waiting, the main button offers the rematch every other ride.

**The daily express.** Five questions, the same for everybody, once a day. One of them, the player says which, counts as two.

**Coins** come only from first times and from memory: arriving 10, a new star 5, the boss 50, a steel wagon 10, Don Soleno 5. They buy paint and tools, never the way on.

**What the texts never say:** that the game makes anybody more intelligent, improves memory or helps with a condition; that something will never be forgotten; that it is addictive; that time is running out.

## The engine, for the screens

Every call returns a copy and leaves the progress saved. Of two tabs of one browser, the older one stops writing and shows the title until the player comes back to it. Sending the same answer twice returns the same reply. A ride can be left at any point and taken up again.

| Call | Does |
|---|---|
| `journey()` | World, stations with stars, the next stretch of the open line (`free`, once the stations are done), profile, daily express, shop, the ride left halfway and what the main button should offer (`suggest`) |
| `start({ kind: 'level', level })`, `start({ kind: 'rematch' })`, `start({ kind: 'daily' })` | Starts a ride or gives back the one left halfway |
| `answer(runId, { step, lane, option, elapsedMs, double })` | Right or not, the right option, the reason, what it did to the memory, the new state and, at the end, the result |
| `whistle`, `brake`, `shunt` `(runId, step, lane)` | Remove two options; forgive one; send the front wagon to the back |
| `inspect(runId, choice)` | The answer to Don Soleno |
| `judge(runId, step, choice)` | True or false to Don Embuste |
| `finish(runId, { right, wrong })` | Ends a station against the clock or a landslide |
| `abandon(runId)`, `buy({ item, paint })`, `train()` | Get off; the shop; what has been earned for good |

Errors are a `GameError` with a `code`: `level_locked`, `already_played`, `nothing_due`, `not_found`, `step_mismatch`, `not_allowed`, `no_tool`, `no_coins`. `test/game.test.js` fixes how all this behaves.

## Content

`content/` holds the questions with their sources; `content/README.md` says how to write one. `opening.js` chooses the questions of the first two stations, the same for everybody.
