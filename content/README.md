# Questions

**The questions are not here.** They live in a private repository, so that the game can be open and still leave something to guess. Here are the rules to write one, their checks, and the made-up ones that take their place wherever the real ones are not: with them the game, its tests and the app work the same.

Whoever has the private repository puts it next to this one, as `_braintrain-private`, or says in `BRAINTRAIN_CONTENT` where its folder `content/` is. It holds one file per flavour in `questions/<flavour>.es.json`, the `tables/` and the calendar of the daily express (`daily.es.json`).

```
node game/dev/bank.mjs                 # packs them for the game, in game/js/engine/content.js. Run it after any change
node game/dev/bank.mjs --made-up       # the made-up ones instead (content/made-up.mjs)
node content/check.mjs                 # format, lengths, repeats, giveaways (all files)
node content/check.mjs musica sabor    # only some
node content/blind.mjs sheet musica    # the questions as a player sees them, without the answer
node content/blind.mjs grade musica answers.txt   # compares "key: B" lines with the right answers
```

## One question

```json
{
  "key": "mundo-capital-nueva-zelanda",
  "difficulty": 4,
  "text": "¿Cuál es la capital de Nueva Zelanda?",
  "options": ["Wellington", "Auckland", "Christchurch", "Queenstown"],
  "why": "Auckland era la capital, pero quedaba lejos de la isla del Sur. En 1865 la mudaron al centro del país.",
  "back": { "text": "Wellington es la capital de…", "options": ["Nueva Zelanda", "Australia", "Irlanda", "Escocia"] },
  "trap": "myth",
  "claim": { "truth": "La capital de Nueva Zelanda es Wellington.", "lie": "La capital de Nueva Zelanda es Auckland." },
  "countries": [],
  "sources": ["https://…", "https://…"],
  "validUntil": null
}
```

| Field | Meaning |
|---|---|
| `key` | `<flavour>-<two to five words>`, lower case ASCII. It never changes, even if the text does: progress of the players hangs from it |
| `difficulty` | Share of adults in Latin America expected to know it. 1: 85 % or more, 2: 70 to 85, 3: 50 to 70, 4: 30 to 50, 5: 15 to 30 |
| `text` | The question. 90 characters or fewer (120 at most; 160 in `ingenio`) |
| `options` | Four. **The right one goes first**; the server shuffles them. 28 characters or fewer (34 at most) |
| `why` | The punchline shown after answering. 30 words or fewer (190 characters at most) |
| `back` | The same fact asked another way. A missed question returns later in this form, so that the player remembers the fact and not the place of the answer. `null` when there is no honest second form (most riddles) |
| `trap` | What makes people miss it, if it is not plain ignorance. `"myth"`: the usual wrong answer is something that people repeat as true. `"trick"`: the text leads a hurried reader to a wrong answer. `null`: neither. It decides which rival takes the wagon |
| `claim` | The fact as Don Embuste, the liar of the last station, would say it: the player hears `truth` or `lie` and says which it was. 62 characters or fewer each. `null` when the fact does not fit in one honest sentence |
| `countries` | ISO codes of the countries where the subject is local (`["DO"]`, `["MX", "GT"]`); `[]` if it belongs to everybody |
| `sources` | Pages that were really opened and say it. Two from different sites; `[]` only for riddles that prove themselves |
| `validUntil` | Date when it must be checked again (records, "el que más…"), or `null` |

## Tables

`tables/*.es.json` hold what the other challenges need: `pairs` (which is bigger, which came first), `rocks` (what to break and what to leave) and `halves` (two texts that complete each other on the memory cards). Each one has its `key` and its `sources`. In `halves`, both texts go on a small card: up to 30 characters and no word longer than 12, and nothing in a set may go with two others.

## Flavours

| Flavour | What goes in |
|---|---|
| `musica` | Merengue, bachata, salsa, dembow and reguetón, bolero, ranchera, vallenato, cumbia, tango, samba; instruments; where each came from; artists' real names; world classics |
| `sabor` | One dish, five names; mangú, mofongo, arepas, tamales, mole; what America gave the world; spices; kitchen science; food of the world |
| `mundo` | Extremes and borders of the Dominican Republic and Latin America; flags; capitals that fool; "¿qué está más al sur?"; islands, rivers, wonders |
| `historia` | "¿Cuál es más viejo?"; independence; Taínos, Maya, Aztecs, Incas; inventions; explorers; daily life in other times |
| `deporte` | Baseball (Dominicans in the Major Leagues, winter league, jargon, feats), football (World Cups, Copa América, Libertadores, nicknames), basketball, volleyball, athletics, boxing, Olympics |
| `pantalla` | Chespirito, telenovelas, dubbing, anime, Disney and Pixar with a Latin flavour, films, series, classic video games |
| `ciencia` | Animals, the body, space, inventions, health myths, physics of every day, what things are for |
| `palabras` | One word in five countries; proverbs, also of other languages; where words come from; spelling that fools |
| `ingenio` | Riddles, tricks, logic, everyday numbers (discounts, clocks, money), patterns, intuition that fails |

## Style

1. **The family-group test.** Would you forward it to the family group? It must cause "¡no puede ser!", "¡me caí!" or "eso lo sabe mi tía".
2. **One defensible answer.** For each wrong option you can say in one line why it is false. If a careful reader can defend a second one, the question is not ready.
3. **No giveaways.** The four options have the same shape and weight; the right one is not the longest or the most precise. The reason goes in `why`.
4. **Wrong options are real mistakes**: what people actually believe. No jokes that nobody would choose, no "Depende", "Ninguna de las anteriores", "No se sabe".
5. **`why` is the punchline.** One surprise, told like a friend. It does not repeat the question, does not begin with "Correcto", and gives no study advice.
6. **Every number, date, "first", "only" and "most" has a source that says exactly that.** Popular myths are the usual trap: check them twice, or make the myth the wrong option.
7. **Latin American Spanish with "tú"**, natural for anybody from Mexico to Argentina. Words that insult somewhere stay out: coger, concha, bicho, zorra, cuero, pija, polla, cajeta, pendejo, and pico for the tool. Nobody knows who is playing: no «tú mismo» and no «dormido».
8. **Numbers**: comma for thousands from five digits (12,000) and none with four (1840, 3098 m); decimal point. Titles between « ».
9. **No homework.** Sums, antonyms, syllables and "¿en qué año…?" are not fun. Ask what came first, how, why, who, where.
10. **Safe for a child and an aunt.** No politics of today, religion as opinion, tragedies, bodies, alcohol as a virtue, or jokes about a people. Care with Dominican and Haitian matters.
11. **One fact, one question.** No question gives another one away.
12. **Own words.** Nothing is copied from another trivia game, and songs or films are never quoted beyond their title.
13. **Claims stand alone.** Nobody sees the question next to them. `lie` is `truth` with the mistake that people really make, in the same words and length, so that the form gives nothing away; it is false beyond argument, also for a pedant. No lies about health, safety or the private life of a person: somebody may remember only the lie.
14. **Told sideways.** The line that the players like most: something that everybody knows, looked at from the side that nobody looks at («¿Quién entra sin permiso, se come la sopa y se duerme en cama ajena?», by Ricitos de Oro). Whoever reads it smiles before answering, and nobody needs to have studied. In doubt, write one of these before another date or another record.
15. **It lasts.** Prefer facts that will not change. If it can, say the year in the text ("Hasta 2025…") and set `validUntil`.
