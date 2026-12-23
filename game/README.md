# BrainTrain game client

The game itself: map, rides, results. Plain ES modules, SVG and canvas. No dependencies and no build step.

The same folder has two consumers:

- the **app**, inside one `HybridWebView` (MAUI is the native shell: account, purchases, ads, push);
- the **browser**, served by the backend, for links shared in a chat.

## Run it

```bash
node game/dev/serve.mjs            # http://localhost:5180
node --test game/test/             # unit tests, about 5 seconds
node game/dev/tour.mjs <folder> 390x844 first 3 daily empty train   # plays it in headless Chrome and saves screenshots
```

`?test=7` fixes the random seed and does not save anything. `?mute` turns the sound off. `?map` skips the title.
The tour accepts `TEXT=200%` (big text) and `CALM=1` (reduced motion).

## Folders

| Folder | What it holds |
|---|---|
| `js/core` | Rules of a ride. Pure functions. The server has the same rules and wins every argument |
| `js/api` | `demo.js` plays the part of the server without a network |
| `js/scene` | The train on a canvas |
| `js/audio` | Sound effects and the merengue band, synthesised: there are no audio files |
| `js/art` | Every drawing, as SVG written in code |
| `js/ui` | Screens and sheets |
| `dev`, `test` | Not shipped |

## Rules of a ride

- 100 points per right answer, ×1.5 from the third in a row, ×2 from the fifth; up to 50 more for speed, over 20 seconds. Being slow never costs points.
- One star for arriving, two from 60 % and three from 90 % of the points of a perfect ride without speed bonus. A perfect ride always earns three, however slow the reader is.
- A ride costs one ticket. Arriving gives it back. Tickets come back every 30 minutes, up to 5.
- A missed question becomes a **lost wagon**: it returns in the next rides until it is answered right. Rescuing three in the workshop earns a ticket, so going over your own mistakes is the free refill.
- Any finished ride keeps the streak, won or lost. Days are the player's local days.

## Contract with the server

The client never receives the right option, or anything that depends on it, before the answer is locked.

| Call | Does |
|---|---|
| `journey()` | World, stations with stars, profile, daily express, shop, and the ride left halfway if there is one |
| `start({ kind: 'level', level })`, `start({ kind: 'rescue' })`, `start({ kind: 'daily' })` | Starts a ride, or gives back the one that was left halfway |
| `choose(runId, step, track)` | Track switch. Only now is the question of that track sent |
| `answer(runId, step, option, elapsedMs)` | Right or wrong, the right option, the reason, the new state, and the result if the ride ends. Sending the same step again returns the same feedback |
| `whistle(runId, step)`, `brake(runId, step)` | Removes two options; forgives one wrong option |
| `inspect(runId, choice)` | The inspector's question about what crossed the window |
| `finish(runId)` | Time is over in an express |
| `abandon(runId)` | The player gets off |
| `buy({ item, paint? })` | Ticket, whistle, brake or paint, with coins |

Errors carry a `code`: `no_tickets`, `level_locked`, `step_mismatch`, `not_found`, `already_played`, `nothing_lost`, `no_coins`, `no_booster`, `not_allowed`.
An error without a code is the network: the ride waits in the tunnel and tries again.

The exact shapes are the ones `js/api/demo.js` returns, and `test/demo.test.js` fixes how they behave.
