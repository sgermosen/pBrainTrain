# Chispas Mentales: the game

Map, stations, results and the engine that runs them. Plain ES modules, SVG and canvas: no dependencies, no build step.

The same folder has two homes:

- the **app**, inside one `HybridWebView`. The native shell keeps the progress, vibrates, shares and sends the back button (`js/host.js` is the only door);
- the **browser**, as static files.

A whole ride happens on the phone, without signal: the engine is `js/engine/game.js`. A server is only needed for what is compared between people.

## Run it

```bash
node game/dev/serve.mjs                       # http://localhost:5180
cd game && npm test                           # every test; one file: node test/game.test.js. taps.test.js opens a Chrome (CHROME_PATH), and is skipped where there is none
node game/dev/tour.mjs <folder> 390x844 first 3 5:miss 2:last night daily rematch train week taps tabs   # plays it like a person and saves pictures
node game/dev/bank.mjs                        # packs the questions into js/engine/content.js, which git ignores, and writes the days that are missing in their calendar
node game/dev/bots.mjs 8 b12                  # what the bots get at station 8 and on board 12 of the open line; without arguments, at every yard of the map
node game/dev/boards.mjs measure              # after changing a board: writes its numbers down for test/world.test.js
```

`?test=7` fixes the random seed and saves nothing. `?mute` turns the sound off. `?map` skips the title.
With `?demo` in the address, or with the line `<meta name="demo" content="yes">` in the `index.html` of a test build, the page is a test page: «Mi tren» can send the diary of the rides (`js/ui/diary.js`), move to the next day and open the shop with a pretended store behind (`js/pretend.js`; `?demo&money` starts with it, and `?demo&money=shop` with one that sells and has no ads, as the app does). The `index.html` of this folder goes to the stores as it is, so it never has that line.
The tour accepts `TEXT=200%` (large text), `CALM=1` (reduced motion), `SCALE=3` (pictures for the stores, with 360x720) and `DEMO=1` (the page of the tests). `node game/dev/keep.mjs <file>` keeps one browser open for many tours.

## Folders

| Folder | What it holds |
|---|---|
| `js/core` | Pure rules: the yard, the memory across days, random numbers that repeat |
| `js/engine` | The game of one player: stations, questions, coins, day, rematch, daily express. `content.js` is generated |
| `js/ui` | Screens and sheets. They ask the engine and never know a right answer before the player has answered |
| `js/booth.js` | What this app can sell and show, to whom, and what is given for it. `js/pretend.js` stands for the store while there is none |
| `js/scene`, `js/art`, `js/audio` | The train on a canvas; every drawing as SVG; the band and the effects, synthesised. There are no image or audio files |
| `dev`, `test` | Not shipped |

## The rules

**The yard.** Up to three sidings with wagons; only the front one can be taken. Every question burns one coal, right or wrong. A right answer couples the wagon and fills a piece of the order. The station ends when the order is full.

- Three wagons of one topic in a row melt into a golden one and give one coal back. A double wagon counts as two. A chest travels in the wagon that carries it.
- A missed wagon leaves with a rival and returns to the front of its siding after two other questions, with the other side of its question. Getting it right fills its place if the order still needs it and, if not, burns no coal. So it always counts, and missing on purpose never pays; when a right answer fills nothing, the cheer says why.
- The wagons of other days fill whatever piece is missing: what a rival brings back, yesterday's promise and the one to warm up. All but the promise burn no coal when the answer is right.
- Stars are the coal left, and the bar of coal shows the ones that the ride is still heading for with the wagons in sight. A star that is lost falls from the bar, and when the siding cost it, and not a mistake, two words fall with it: «camino largo».
- Without coal, exactly one piece short and with something missed, there is one last chance, free: a question just missed.
- After a lost ride, the next one at that station brings the last three questions that were missed: on a wagon of their topic or, if there is none, on one more wagon. They go before a promise. What has been won back since does not come, and what another ride asks meanwhile leaves the sidings of the one that waits: that wagon asks something else, unless help was already spent on it.
- A yard that is lost four coals or fewer from its station can go on, once in a ride, with what the best way still needs and two more. Whoever missed nothing gets it for nothing; the rest pay coins or a help of the day (see «Money»). That ride is worth one star, counts once, and if it is left halfway it was lost. It is not offered at a station already won, nor where people are compared: the daily express, a challenge, the rematch.
- No lives, no waiting, no clock. Losing costs the run and nothing else. After two losses at one station of any kind it gives way a little (coal, seconds, picks, or a shorter fight): nobody is left at one for good.
- The sidings say what their wagon is good for up to station 4, after two losses and on the day of coming back. Later, choosing is the game: following the order is enough to arrive, thinking ahead is what earns the stars and, at a brave station, the way in. Bots check it (`test/world.test.js`).
- The till and the station against the clock keep a record.

**One new thing for each station.** The joker (2), order (3), rocks (4), scarce coal (5), the till (6), gold on request (7), double wagons and the brake (8), against the clock (9), chests and the switch (10), all together (11), Don Embuste (12). Don Soleno, the inspector, comes from station 5 and only asks about what has just happened. The balloons that he will ask about cross in front of everything, are heard, and the foot of the yard says to look at the sky.

**The open line.** After the last station the line goes on: `boards.js` holds the boards that the bots chose, one brave of each five, and `free.js` gives each one a customer who likes what it asks for. They count as stations 13, 14… and start over when they run out. Every fourth stretch is something else, by turns: the cards against the clock, rocks, the till, comparing, and Don Embuste every twelve.

**The car of games.** Its door is beside the main button from the first map: whoever has only seen questions finds there every kind of challenge (memory, attention, sums, comparing, catching a lie) with nothing at stake. What is played there is always new, is no ride left halfway, moves nobody along the map, and makes the day only if nothing else has. The records are the ones of the map.

- **«Parejas»**, the memory cards, has four worlds of six levels: equal pictures, look-alikes, halves that complete each other, and a table where El Despiste changes two cards of place. A level opens with the one before it, a world with three levels of the one before, and each new star pays 5.
- A level has no clock and cannot be lost. Only the slips take stars: a pair missed with a card that had been seen already. What is turned over for the first time is luck, and luck takes nothing, so whoever forgets nothing always has the three. `test/cards.test.js` plays every level with a perfect memory, a good one and a short one.
- Whatever changes on the table changes in sight: behind the pause, or while nobody looks, nothing moves.

**Don Embuste** lies about the player's own questions: first the ones a rival holds, then the ones already met, then easy news. A question can be told by him if it has a `claim` in the bank. What he makes the player believe comes back in the rematch. He speaks ten times at most, and the screen counts them: a fight lost by the limit says so. He never gives away the question that waits for tomorrow.

**A question never comes twice in a row in the same words.** Read again, its answer would only be copied. Nearly all have a second form (`back` in the bank), and it comes in turns: later in the ride, at the last chance, after a loss or on another day. The riddles that have none come as they are.

**A miss tells the answer**, because that is what teaches: after a wrong answer, being told only that it was wrong helps no more than being told nothing ([Pashler and others, 2005](https://www.yorku.ca/ncepeda/publications/PCWR2005.html)). Trying again until finding it works as well ([Butler, Karpicke and Roediger, 2007](https://pcllab.github.io/downloads/2007/2007_Butler_Karpicke_Roediger_JEPA.pdf)), so whoever prefers to think has a switch in the pause, offered in the first three misses: the wagon then brings the same question without what they tried, and the platform tells what is left.

**Memory.**

| What happens | What it does |
|---|---|
| Right the first time | Known. It may return after 60 days, or as the warm-up of a day |
| Missed | A rival takes it: La Laguna (did not know), La Prisa (did not read), El Despiste (a trick), Don Embuste (a myth), El Olvido (knew it before) |
| Right again in the same run | «¡Arreglado!» It repairs the ride and nothing else |
| Right on another day | «¡Recuperado!» |
| Two wins on different days, the last one a week or more after the miss (three for myths) | A steel wagon. It is never lost: a later miss only covers it with a cloud |
| One steel wagon in three, 21 days later | It comes back once, by surprise |

Help (joker, brake) saves the station and never counts for the memory: three for each ride, one kind for each question, bought only before getting on. A joker removes one wrong option, and another one can follow it until two are left. The code and the saved progress call it `whistle`, after the tool that was there before. Help stays with its question when the ride is left halfway, and goes with the miss.

**The day.** One ride, won or lost, and the day is done: the week counts days and never what is missing. Three rides make it a great one.

- **The promise.** Every day leaves one question for tomorrow, without its answer. The next day it comes first, alone, and leads to the next station; whoever goes straight to a station finds it there.
- **The goodbye.** After the fifth ride (the tenth on the very first day), once, the game says what was new today and that the player can go on as long as they like. Its main button leads to the next station; «Hasta mañana» puts the map to sleep until the next ride, and closes nothing.
- **The rematch.** With five or more wagons waiting, the main button offers it once a day, after the first ride. «Ahora no» puts it away until tomorrow.
- **Coming back.** After three days away nobody hears what was lost. For that day the sidings give advice and every station gives way a little.

**The daily express.** Five questions, the same for everybody, once a day. One of them, the player says which, counts as two. The days are written down a year ahead (`daily.es.json`, next to the questions), so two versions of the bank ask the same, and a link of another day still finds its five.

**The link.** What is shared ends with a link, so that whoever gets it finds the game. A page with `<meta name="share-link" content="https://…">` puts one to itself, whose tail holds the whole challenge (`js/engine/dare.js`), so it needs no server. Without that line it is the page of the game in Google Play. A challenge that was left halfway waits on the map until the day ends, in the place of the rematch.

**The copy.** «Mi tren» has «Guardar una copia» and «Traer una copia»: the whole progress in a file that the player keeps wherever they like. It is what changes of phone when the backup of Android does not. Bringing one says before what it has and what it erases. Of what was on the phone only the age stays, and what had been bought is in the copy: selling something will need an answer to whoever hands the file to a friend.

**Coins** come only from first times and from memory: arriving 10, a new star 5, the boss 50, a steel wagon 10, Don Soleno 5, once at each station. Where the app sells something, also from a help of the day and from the store. They buy paint, tools and the coal of a lost ride, never the way on.

**Money.** The app of the stores sells and has no ads. A build without either answers nothing, and then the game shows nothing for sale. «Mi tren» says in every version what the game lives on that day, by what the app told when it greeted, and nothing of what may come: the money of its creator, or else ads, purchases or both, the same for everybody. There are also the doors to the privacy policy and to the page that says how to help the game, each one in an app that knows where it is. «Ajustes» leads to «Acerca del juego», with the version, who makes it and the door to this code. No version for Google Play has the second one: that page leads to a payment that is not of the store.

- **The helps of a day**, three of them. The player asks for one and watches a video: 25 coins, the coins of an arrival again, or coal for a lost ride. No video ever starts by itself, and none cuts a ride: the one for the coal comes when that ride has already ended.
- **The store** sells 300 and 1,000 coins, and the golden ticket: paid once, it gives the helps without the videos, and the golden paint.
- **The age** (month and year) is asked before anything is offered: by itself once, on the map (after the third ride of the first day, or the first one of another), or whenever somebody opens the purse without having said it. It hints at nothing and cannot be changed. Whoever has not said it is offered nothing, so nobody can tell what the answer changes. Under 13 there are neither videos nor purchases, and the purse opens the train.
- **What leaves the page about the age.** The ads and the store hear «teen» or «adult», and about a child not even that. The date is in the saved progress, which the app keeps in the phone and sends to nobody; the phone may copy it with the rest of its owner's backup.
- **Nobody pays twice nor is left without it.** What the store has charged is told until the game answers `granted`, and that goes out only after the progress is saved; the receipts are kept, so the same purchase is given once. The page asks for nothing until it is sure to run on the good copy of the progress. What a video is for is written down before the video: if the page dies behind it, the next one gives it.
- **While the app looks for a video or the store answers** the page is covered, so that nothing opens over a question. If it takes more than twelve seconds there is a way out, and what was paid for comes all the same. A purchase that comes days later, paid in cash, is told on the map.
- **What is never done:** countdowns, prices crossed out, «last chance», chests with a surprise for money, selling at the moment of losing anything but the coal of that ride, asking to watch ads «to support us».

**What the texts never say:** that the game makes anybody more intelligent, improves memory or helps with a condition; that something will never be forgotten; that it is addictive; that time is running out.

## How the screen answers

**Nothing on the screen is dead.** Whatever is touched answers at the finger, by moving, and shows what can be done. It never says what should have been done. Words are the last resort: a few, beside what was touched, and never a sentence of reproach at the bottom of the screen. The same «no» is never given twice in a row: the second tap does the useful thing, or makes it hop. And nothing gets slower: what is right costs no extra tap and no wait. `test/taps.test.js` touches it like a finger.

- **A wagon that is behind another**, where the sidings give advice, rolls forward and knocks the front one, which says «¡Yo primero!», and each one shows its turn. The next tap on that siding takes the front wagon; after two of these in a ride, any tap does.
- **What cannot be used now rests.** It is `aria-disabled`, never `disabled`, and its small line says why. `refuse` (`js/ui/dom.js`) shakes it and lights that line; asked again, what can be touched instead hops. `disabled` is for what is over, and for the moment in which the game itself is answering.
- **A closed station** grows a sign: who waits there, how far it is and the way to the open one. It goes away by itself, with a scroll or with another tap, and never covers the main button.
- **A paint is tried on** before it is paid: the tap that looks at it buys nothing. When the coins do not reach, the screen says how many are missing and where they come from, and never offers to sell them there.
- **The rest**, which is only drawn or read, answers too: a drawing hops (`lively`), and a tap on anything that is no button makes what can be touched hop (`ready()` in the screens of a ride, the main button in the sheets, the train and the main button in the map).

## The engine, for the screens

Every call returns a copy and leaves the progress saved. Of two tabs of one browser, the older one stops writing and shows the title until the player comes back to it. Sending the same answer twice returns the same reply. A ride can be left at any point and taken up again.

| Call | Does |
|---|---|
| `journey()` | World, stations with stars, the next stretch of the open line (`free`, once the stations are done), profile, daily express, shop, the ride left halfway and what the main button should offer (`suggest`: the promise, the rematch or the next station) |
| `start({ kind: 'level', level })`, `start({ kind: 'rematch' })`, `start({ kind: 'promise' })`, `start({ kind: 'daily' })` | Starts a ride or gives back the one left halfway |
| `games()`, `start({ kind: 'game', game, world, level })` | What the car of games shows: the worlds of the cards with their stars, and the records. Starts one: `cards` (with `world` and `level`, or against the clock without them), `rocks`, `till`, `pairs` or `boss` |
| `later()`, `rest()` | «Ahora no» to the rematch; «Hasta mañana» |
| `answer(runId, { step, lane, option, elapsedMs, double })` | Right or not, the right option and the reason (`told`: a miss keeps them back from whoever prefers to think), what it did to the memory, the new state and, at the end, the result |
| `settings()`, `set({ music, effects, answers })` | How the player likes it: the switches of the pause and of «Ajustes», on the map. It is part of the progress |
| `copy()`, `sums()`, `readCopy(text)`, `bringCopy(text)` | The whole progress as text, and what it adds up to. The third says that of a copy and changes nothing: `null` if it is not one. The last one puts the copy in the place of the progress, and the page has to start again |
| `whistle`, `brake`, `shunt` `(runId, step, lane)` | Remove one wrong option (the joker); forgive one; send the front wagon to the back |
| `inspect(runId, choice)` | The answer to Don Soleno |
| `judge(runId, step, choice)` | True or false to Don Embuste |
| `finish(runId, { right, wrong })` | Ends a station against the clock or a landslide |
| `abandon(runId)`, `buy({ item, paint })`, `train()` | Get off; the shop; what has been earned for good |
| `diary()` | The rides of each day, for «Enviar mi prueba» |
| `refuel(runId)` | The coal of a lost ride, for coins or for nothing (`result.rescue` says how much and at what price). The ride is active again: `start()` gives it back |
| `want({ what, runId })`, `claim()` | Writes down what a help of the day is for (`coal`, `double`, `coins`); gives it. If that ride is gone it is worth coins |
| `grant({ product, receipt })` | What the store has charged. The same receipt counts once |
| `tellAge({ year, month })`, `askedAge()` | Keeps the first answer: `profile.age` is `unknown`, `child`, `teen` or `adult`. Writes down that the question has already come by itself |

Errors are a `GameError` with a `code`: `level_locked`, `already_played`, `nothing_due`, `not_found`, `step_mismatch`, `not_allowed`, `no_tool`, `no_coins`, `no_helps`, `bad_date`, `bad_copy`. `test/game.test.js` and `test/money.test.js` fix how all this behaves.

## Content

The questions, with their sources, live in a private repository; `content/README.md` says where it goes and how to write one. Without it the game is packed with made-up ones, and works the same. `opening.js` chooses the questions of the first two stations, the same for everybody. The `tables/` next to them hold what is not a question: what is compared (`pairs`), what falls on the track (`rocks`) and what goes on the cards with words (`halves`).
