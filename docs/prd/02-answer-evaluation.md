# PRD 02 — Answer evaluation

**Status:** Spec of record · **Owner:** `Models/BrainTeaser.cs`

## In plain terms

People type answers freely, and the same answer arrives in many shapes — a word, a number, a
number with a unit, a spelled-out number, a formula. The author can't list every phrasing, so the
site is generous about *how* an answer is written, without ever accepting a wrong one:

- `A Keyboard!` matches `a keyboard` — case and punctuation ignored
- `forty-eight` matches `48` — spelled-out numbers count as their value
- `9.0` matches `9`, and `1,000` matches `1000`
- But `12+12` does **not** solve "make 24 from 5, 5, 5 and 1" — right total, wrong numbers

Telling someone who *is* right that they're wrong would destroy trust fastest, so the rules lean
generous — never so far that a wrong answer gets through.

Some right answers are still too far from anything the author listed: "second place" when the
answer is "second", or "right behind the leader". So an answer the checker turns down can get a
**second opinion from Jev**, a yes/no decision model, where the question allows one *(author's
decision, 2026-10-27)*. See [The second opinion](#the-second-opinion-jev).

## Requirements

### Writing an answer

One line of text. **Alternative accepted answers are separated by `;`** — e.g.
`48; 48 mph; forty-eight miles per hour` — and each is checked under every rule below.

### Matching rules

1. **Text** ignores case, spaces and punctuation.
2. **Numbers compare by value:** `9` = `9.0` = ` 9 `, `1,000` = `1000`, `-5` = `-5.0`. Stripping
   punctuation must never be how numbers match — `9.0` must **not** become `90`.
   - **Values compare to three decimal places.** Both sides are rounded to 3 decimals (halves
     away from zero), because puzzle arithmetic rarely divides evenly: a stored `0.333` accepts
     `1/3` and `0.3333333`, while `0.334` is still wrong.
   - **The hundredths, as the page asks** *(author's decision, 2026-12-08)*. The answer box asks
     for an answer that isn't whole to be rounded to two decimal places
     ([PRD 01](01-daily-challenge.md#answering)), so the hundredths decide where they come into
     it. A stored number written to exactly two places takes the solver's rounded to two: a stored
     `2.67` accepts `2.667`, `2.6667` and `8/3`. One written to more places, before the rule, is
     rounded to two for a solver who typed two places or fewer: a stored `0.333` accepts `0.33`,
     and a stored `2.698` accepts `2.7` (2.70 with its last 0 left off). `2.7` is
     still wrong for `2.67` and `2.667` (the tenths weren't asked for), and `2.675` rounds to
     `2.68`. Only to the hundredths: rounded to fewer places, a stored `37` would take
     `37.4` and `37.3` would take `37.25`, so neither does, and a stored `2.670` is compared at
     three places. The places are the number's as written; a formula's worked-out value has none
     that mean anything, so a stored formula keeps three places. The same rule holds for a number
     with a unit (rule 4), the author's rulings, which numbers let Jev be asked ("roughly 2.667
     metres" names a stored `2.67 metres`' number), and the closeness meter's "That number's
     right". `Arithmetic.GivesStoredNumber` is the one check.
   - Only the final value is rounded; steps inside a formula keep full precision, so errors don't
     pile up.
3. **Spelled-out numbers count as their value**, both ways round: `eighty` = `80`, `forty-eight` =
   `forty eight` = `48`, `five thousand` = `5000`, `nine hundred and one` = `901`. The common
   misspelling `fourty` is accepted. `and` joins number words only after a scale word (`hundred`,
   `thousand`, `million`, `billion`): `two thousand and five` is `2005`, but `twelve and nineteen`
   is two numbers, not `31`. So it can be a right answer for `12 and 19`, and it names that
   answer's numbers, so Jev can be asked about it *(read as one number, the sum, until
   2026-12-16)*.
4. **Number + unit** compare separately: `eighty degrees` matches `80 degrees`; `eighty radians`
   doesn't. A different number with the same unit is wrong outright, never handed to the text
   check, which strips points and spaces: `4.8 mph` and `4 8 mph` would read as `48 mph` there.
   *(Both were accepted until the review of 2026-11-03.)* A unit stuck to its number is split the
   same way, on either side: `48mph`, `48-mph`, `50%`, `10kg`, `-3°C`, `3rd floor`, or a currency
   sign before it, `$5`. So `48mph` and `48.0mph` match `48 mph`, `2.667%` matches `2.67%` (rule 2's
   hundredths), and `4.8mph`, `$4.8` for `$48` and `3°C` for `-3°C` are wrong *(the stuck form
   reached the text check until 2026-12-08)*. A different number is wrong too with a unit on one
   side only, or a space in the typed number: `3.5%` or `3.5 %` for `35`, `3.5` for `35%`, `6.5`
   for `65°`, `7 0` for `70`, while `35`, `35 %` and `35%` all match `35%` *(these reached the
   text check until 2026-12-13)*. Only for matching: on whether Jev may be asked, `50%` is still
   a word answer, so `half` can be.
   - **A percent sign is the word "percent" and a degree sign "degrees"**, so they tell units
     apart instead of vanishing as punctuation: `26%` matches `26 percent` and `26 per cent`,
     `26% cyclists` matches `26 percent cyclists`, and `34°` matches `34 degrees`. A sign stuck
     to a number in words is its unit too: `three hundred and forty°` is `340°`. The other
     characters people type for them are the same signs: `˚` (a Mac's Option-K), `º`, `％`, `℃` and
     `℉`. So a percent isn't degrees, `34%` for `34°` or `26°` for `26%`, and a percent sign
     before words changes them: `26% cyclists` isn't `26 cyclists`, either way round *(all of
     these were read without their signs until 2026-12-16, so `34 %` passed for `34°` and
     `26% cyclists` matched a ruled-out `26 cyclists`)*. A degree sign rarely changes the
     meaning, so it may be left off or added anywhere: `34 tilt` matches `34° tilt`, `a 34 bend`
     matches `a 34° bend` and `-12 C` matches `-12°C` (not on a question whose answers give a
     percent).
   - **A sign on one side only.** The same number bare on one side and with `%`, `°` or a
     currency sign on the other still matches, as above. Not a `%` typed on a question whose
     accepted answers give the number in degrees, a temperature included (`34°C`), nor a `°`
     where they give a percent: on one answered `34; 34°`, `34%` is wrong though `34` is
     accepted. And the author's ruling beats it, as it does a degree sign left off: on one
     answered `31` with `31 percent` ruled wrong, `31%` is wrong.
   - **Digit groups split by spaces** are one number, as many countries write big numbers:
     `2 750 000` and `2 750 000 litres` match `2,750,000` and `2750000 litres`, and `38 500`
     matches `38500` *(refused outright from 2026-12-13 to 2026-12-16)*. The non-breaking and
     narrow spaces of French typing and pasted text count too, and
     a wrong grouping with one is as wrong as with a plain space: `7 34` isn't `734`. That's 1 to 3 digits,
     then groups of exactly three: `7 34` isn't `734`, `3 1` isn't `31`, `1234 567` isn't
     `1234567`, and `7 340,5` isn't `73405` (with spaces between groups, the comma is the decimal
     point). Only where it gives the accepted answer's number, so a list keeps its spaces:
     `160 320 480` still matches `160, 320, 480`. Store such answers with commas or none: a stored
     `2 750 000` reads as `2` and a unit, and isn't one amount for Jev's bar or the meter.
5. **One pair of brackets creates alternatives:** storing `12 (a dozen)` accepts `12`, `a dozen`,
   or `12 (a dozen)`. Not in a method written out (10 words or more, as on an explanation
   question): an aside in one is part of the method, not an answer on its own.
6. **Formulas are matched whole.** An answer with several or nested brackets — `5*(5-(1/5))` —
   is **not** split by rule 5, so a fragment such as `5` is rejected. Nor is a formula with one
   pair: `2*(3+9)` doesn't accept `3+9` or a bare `2` *(both passed until 2026-12-12, when no
   formula in the bank had exactly one pair)*. A number with its working beside it is still two
   answers: `24 (2*12)` accepts `24` and `2*12`, because the two come to the same number.
7. **Formulas compare by what they work out to — but must use exactly the numbers given.** The
   site does the arithmetic (`+ - * /`, brackets, decimals, minus signs, `×` `÷`, the letter `x`
   or `X` for times, and implied multiplication like `5(5-1/5)`) and accepts a formula only when it
   **both** reaches the author's value **and** uses exactly the same numbers, each as many times.
   The total may be written after it, `= 24`.

   For `5*(5-(1/5))`, the answer to "make 24 from 5, 5, 5, 1":

   | Submission | | Why |
   |---|---|---|
   | `5*(5-1/5)`, `(5-1/5)*5`, `5(5-1/5)`, `5 × (5 − 1/5)`, `5 x (5 - 1/5)` | ✅ | same value, same numbers |
   | `5*(5-1/5) = 24` | ✅ | the total is what the formula comes to |
   | `5*(5-1/5) = 25` | ❌ | the formula is right, the total isn't |
   | `24`, `24 = 24` | ❌ | not a formula |
   | `12+12`, `8*3`, `25-1`, `8 x 3 = 24` | ❌ | right value, **wrong numbers** |
   | `5 * (5 - 0.2)`, `5*4.8` | ❌ | turns `1/5` into a number that wasn't given |
   | `5*5-(5/5)` | ❌ | uses `5` four times; only three were given |
   | `5+5+1+5`, `5515` | ❌ | the formula's digits in order, but they don't make 24 |

   - The same-numbers check is a **hard requirement**: reaching the total any other way doesn't
     solve the puzzle. The total after `=` isn't one of the numbers used: it's no extra number on a
     right formula, and can't stand in for one left out.
   - **The letter x and a written total** were marked wrong until 2026-12-12, with nothing to rescue
     them, since a formula never goes to Jev. The total has to be one number, the formula's value to
     three places (rule 2), in digits or words: `= 24.0` and `= twenty-four` pass, `= 12+12`, a
     second `=` or a bare `=` don't. Both are read **only against a stored formula**: on any other
     question `x` is still a letter, so a stored `4x4` stays a word, and `6 x 8` or `6*8 = 48` for
     `48` is graded as before.
   - **A formula is judged by this rule alone.** Rules 1 and 4 compare text with its symbols
     stripped, so reaching them would pass any string of the formula's digits in order: until the
     test audit of 2026-09-28, `5+5+1+5` (16) and a bare `5515` were accepted for the puzzle above,
     and both make-24 teasers in the bank had the hole.
   - Rounding (rule 2) is what lets a formula still count when its division doesn't come out
     even — the same reason a stored `0.333` accepts `1/3`.
   - A **plain-number** answer skips the check, so someone showing their working (`500*10` for
     `5000`) is still credited.
   - Broken input (`5*(5-`, `((((`, `1/0`, or a ratio part too big to read like `2:` and thirty
     nines) is rejected, never crashes.
8. **Blank answers are always rejected.**
9. **A ratio or a time is matched part by part:** `2:1` accepts `2 : 1`, but not `1:2`, and `3:15`
   doesn't accept `1:5`. Left to rule 1 it lost its colon, so `2:1` read as `21` and accepted a
   typed `21` *(found 2026-10-27, on the train-in-the-tunnel question)*. The other way round too:
   a stored number isn't matched by a sum or ratio that comes to something else, so `21` doesn't
   accept `2:1`, `2-1` or `2+1`, nor `2.5` a `2/5` *(PR 74 review)*.
10. **A lead-in before the answer is looked past.** If what was typed doesn't match, it's tried
    again without a lead-in at its start, one at a time: "the answer is", "my answer is",
    "answer:", "I think (that)", "I believe (that)", "I'd say", "it's", "it is", the sure ones,
    "I'm sure (that)", "I'm pretty sure (that)", "I'm fairly sure (that)", "pretty sure (that)",
    "I'm certain (that)", the guesses, "maybe", "probably", "perhaps", "possibly", "I guess
    (that)", "(it) could be", "(it) might be", "(it) may be", "I'm not sure (that)", the questions,
    "is it", "are they", "is the answer", "could it be", "would it be", "might it be", "what
    about", "what is", "what's", and thinking aloud, "hmm", "um", "so", "wait". So
    `I think it's 9`, `I'm pretty sure it's 9`, `is it 9?` and `maybe 9` all pass
    for `9`, with a straight, curly or no apostrophe. How sure an answer sounds doesn't change it:
    a bare `9` is as much a guess as `maybe 9`. The rest still has to be an accepted answer on its
    own, so a lead-in never makes a wrong answer right (`maybe not a teapot`, `probably 9 or 10`
    stay wrong), and the author's *Ruled wrong* list looks past it the same way. Only whole words
    come off, so `itself` keeps its `its` and `surefire` its `sure`, and only at the start, so
    `a teapot, I'm sure` is left as typed. The sure ones and the guesses were added when right
    answers starting "I'm pretty sure it's" went to Jev, who read them as guesses and scored them
    0.66 to 0.73, either side of the 0.70 bar *(found 2026-12-10; guesses added at the author's
    word, 2026-12-11)*. The questions and the rest were added when the author's own right answer,
    typed as `is it ...?`, was marked wrong: Jev failed 28 of 72 right answers typed that way, as
    guesses *(found 2026-12-19)*. A clearer instruction for Jev was tried the same day and left
    out: it passed every "is it ...?", but failed more hedged right answers ("I'm guessing ...").
    **Punctuation at the end comes off first** (`?`, `!`, `.`, `…`, `,`), with any spaces or line
    break after it, and so does punctuation after a lead-in (`hmm... 9`), but never the point of
    `.5` or a minus. Left on, `2:1?` was refused for `2:1`, and `8.3?` passed for `83`, as the
    number went unread and the text check drops its point. So the text check now also refuses a
    submission whose numbers aren't the stored answer's: `8.3)` isn't `83` *(found 2026-12-19,
    the last two by cold review)*. Up to four lead-ins come off, one at a time.

> **Authoring guidance.** Store a **formula** only when the formula *is* the puzzle ("make 24 from
> these numbers"). When the answer is a value, store the **number** — `0.333`, not `1/3` — or
> solvers must rebuild a formula from the same numbers instead of just giving the value. Write a
> stored formula with `*` or `×` and no total: one stored with the letter `x`, or ending `= 24`,
> isn't read as a formula, so a right one in other words is wrong and a piece of it can pass. A value
> that isn't whole goes to **two decimal places**, as solvers are asked: `2.67` for 8/3 *(from
> 2026-12-08)*. Three places still match a solver's two, but two is what the page tells them.

### The second opinion: Jev

Jev is [TypeSafe's](https://openrouter.ai/blog/insights/what-is-jev/) decision model, reached
through OpenRouter. Asked a yes/no question, it answers with the chance of yes and nothing else,
so there's no text to parse and nothing it can be talked into saying.

**An answer is judged in this order** (`AnswerGrader`):

1. **The checker** (the rules above). If it says right, Jev is never asked.
2. **The author's rulings.** Each teaser has a *Ruled wrong* list, `;`-separated like its
   answers. An answer on it is wrong, whatever Jev said before. A ruling is read under the rules
   above with the number's signs counting (`34 percent` rules out `34%`), and also as before they
   did, so it never catches less than it used to (`26 walkers` still rules out `26% walkers`),
   except an answer the checker accepts (`26 cyclists` doesn't rule out `26% cyclists` where
   `26 percent cyclists` is accepted).
3. **Whether Jev may be asked at all.** If not, the answer is wrong, and an earlier verdict on it
   isn't used either:
   - **It's switched on and has a key** (`Jev:Enabled`, and the secret `Jev:ApiKey`). Removing the
     key is the emergency switch, so it stops Jev's earlier yeses too, not just new questions.
   - **The question isn't a formula question.** The checker works formulas out (rule 7), so it's
     right by definition, and the make-24 puzzles stay as hard as they are.
   - **Where the accepted answers include a number, every number typed must be one accepted
     answer's, in its order.** Numbers inside an answer count: the 3 of `3rd floor`, both parts
     of `2:1` or `3:15`. "It's 48" can go to Jev; "50" and "50 or 48" can't. For `2:1`, "2 to 1"
     can, but "21" and "1:2" can't. Where every accepted answer is a number, the answer must give
     one. So a wrong number rarely reaches Jev. One way remains: where an accepted answer names
     two numbers ("6 red and 4 blue"), a bare "4" is one of its numbers and goes to Jev, so the
     likely wrong one belongs under Not accepted (review of 2026-11-03). A lone "one" counts only
     where an accepted answer has a 1 in it: elsewhere it's far likelier "the one on the left".
     The cost: a right answer worded with another number ("48 mph over 2 hours") stays wrong
     without Jev being asked. On a question whose answers are all words, there's no number to
     hold a typed one to, so "1st place" is asked about, and Jev says no (0.04 to 0.06 in the
     trial). *(At first only whole-number answers were read, and one right number let wrong ones
     through beside it. PR 74 review.)*
   - **Except on an explanation question.** Where every accepted answer is a method written out,
     10 words or more ("How can you find the heavy pill with one reading?"), the number rule
     doesn't apply: the numbers in a method describe it rather than give the answer. "Every 0.1g
     over 325g is one heavy pill" names numbers no accepted wording has, so under the number rule
     5 of 7 right methods were wrong before Jev saw them. Jev turned down all 7 wrong methods,
     at 0.12 or less (trial of 2026-11-03). One short answer beside the methods, a "325g" say,
     and the number rule holds. The longest answer in the bank before this was 6 words, so no
     earlier question changed.
     **The answer box takes 600 characters on these questions, not 300** ([PRD 01](01-daily-challenge.md);
     author's decision, 2026-11-12). A whole method didn't fit: a visitor's right one stopped
     mid-step at 298 characters, and Jev scored it 0.46. Jev's request and the verdicts file
     grow a little and stay far inside their limits.
   - **The answer has a letter or a digit.** "?", "..." or an emoji alone is wrong without asking.
4. **An earlier verdict.** Every answer Jev judges is kept, so the same answer to the same
   question, however it's typed, gets the same verdict without asking again. "However it's typed"
   means case, spacing and punctuation, but never the symbols or spaces inside a number: `2-1`,
   `2 1` and `21` are three answers, as are `2.5` and `25`. (Kept as one, Jev's yes to `2-1` once
   made a typed `21` right. PR 74 review.) Nor a percent or degree sign, which the checker reads
   (rule 4): `34%`, `34°` and `34` are three answers, and so are `34 tilt` and `34% tilt`, or a
   yes to one would pass the other (cold review, 2026-12-16). What's kept is Jev's chance, not a yes or no, and it's
   held against its question's bar today (step 6): moving a bar regrades every kept answer on that
   kind of question at once, without asking Jev again. A verdict also records the question and accepted answers Jev saw, and the
   instructions it was given (below). **Change any of them and that question's verdicts no
   longer count**: each answer is asked about again the next time it's typed, and the new
   verdict replaces the old. So rewording Jev's instructions regrades every answer they apply to,
   with no file to clear. The original wording, the only one before 2026-12-10, is left out of
   the record, so word and number questions, still asked that way, kept their verdicts and the
   author's agreements with them. Explanation questions, asked a new way from that day, had
   theirs asked again, once each, and those come back to admin for review (cold review,
   2026-12-10: putting the wording in everywhere would have retired every verdict and agreement
   on every question). Editing the picture, the solution, the date or the rulings changes nothing.
5. **Jev**, if there's room in today's caps, counted whether Jev answers or not and restarted with
   the app:
   - **1,000 questions a Pacific day** for the whole site, the ceiling on the bill: about 50
     cents for a full month. Up from 300, so a busy day doesn't run out by the afternoon
     (author's decision, 2026-10-28).
   - **30 a day for each visitor address**, so one script can't spend everyone's. Thirty, not
     fewer, because a home or office network is one address (author's decision, 2026-10-28). An
     earlier verdict reused costs nothing, so a player typing normally uses one or two. Visitors
     whose address is unknown share one share of 30: a page connected by polling instead of a
     WebSocket has no address when it asks, and a script can connect that way on purpose, so
     letting them past the share let one machine spend the whole day (PR 74 review).

   Past either, the checker alone decides until midnight Pacific. At 10,000 kept verdicts, each
   new one pushes out the oldest, so a full file never switches Jev off.
6. **The answer counts as right if Jev's chance reaches its question's bar** *(issue 75; author's
   decision, 2026-11-26)*. The chance is kept either way.

   | Kind of question | Told by | Bar |
   |---|---|---|
   | Number | every accepted answer is one amount: a number on its own (`30`, `thirty`), with a symbol or a unit stuck on (`50%`, `$5`, `10kg`), or followed by up to three words with no other number in them (`30 mph`, `12 metres per second`, `24 legs`) | **80%** |
   | Explanation | every accepted answer is 10 words or more (above) | 70% |
   | Word | everything else: a mix like `2; twice`, a ratio (`2:1`, `3 to 1`), two amounts (`6 red and 4 blue`), a time (`3:15`, `10am`), a number going on into a scale word (`15 million`), a sentence | 70% |

   What counts as one amount was tightened after the review of issue 75 (author's decision,
   2026-11-27): until then anything starting with a number counted, so `2 : 1`, `3 to 1` and
   sentences were number questions while `50%` and `$5` weren't. `seven seas` still counts, since
   nothing tells it apart from `seven days`. This is separate from the older rule above on when a
   typed answer must name a number before Jev is asked, which didn't change: there `50%` counts
   as a word answer, so `half` can still be asked about.

   **One test of an amount, for this bar and the closeness meter** (below): `BrainTeaser.OneAmountIn`,
   so the site never calls an answer one amount for one and not the other (2026-11-30, once the
   meter had merged). Each keeps its own rule on the rest: this bar wants every accepted answer to
   be an amount, so `12 (a dozen)` is a word question, while the meter wants only the first, so it
   measures from 12. Making it one test changed no bank question's bar or meter.

   Formula questions never reach Jev, so they need no bar. Seventy came first, for every
   question; ninety was the first choice before that. On 2026-10-28, 47 trial answers to 17
   questions, each sent twice, put every wrong one at 0.49 or less and every right one at 0.73
   or more; ninety would have failed 8 of the 27 right ones, among them `a beach towel` and
   `right behind the leader`.
   - **Number questions sit higher** because the number rules already stop every wrong number
     before Jev, so all that's left to catch is a wrong unit (`30 km/h` for `30 mph`) or the
     right number for the wrong thing (`30 hours`). Not 85: right answers in the trial went as
     low as 0.73.
   - **Explanation questions stay at 70**, not the 65 first suggested. Wrong-reason answers on a
     yes-or-no question reached 0.60 (one scored 0.51, then 0.60 on the next run), too close to
     65. And since reworded accepted answers went in (2026-11-12), right methods score 0.78 to
     0.98: more wordings fixed it, not a lower bar. A bare `No` on a yes-or-no question scored
     0.95 or more, which no bar could stop; the instructions do now (below).
   - **No bar for a single question.** Ruled wrong and Accept… already fix single answers.
   If Jev doesn't answer within **5 seconds**, or fails, the answer is wrong and nothing is kept,
   so it's asked about again next time. The answer button reads "Checking…" while it waits. A
   verdict that can't be saved (a full disk, say) still counts, and is held in memory until the
   next restart *(PR 74 review: it used to end the visitor's page)*.

**What Jev is asked** depends on the kind of question (`JevInstructions.For`):
- **Word and number questions:** does the answer mean the same as the accepted ones, even with
  other wording, spelling mistakes, extra words or units? So `right behind the leader` passes
  for `second`.
- **Explanation questions:** the method or the line of reasoning is what's graded. Does the
  answer describe the same method as an accepted one, or walk through the same reasoning, even
  briefly? Only the conclusion, a key claim stated without the reasoning that shows why it's
  true, or a reason that's wrong, vague or not about the puzzle (a joke, an insult, filler,
  "because I said so") is a no.
  - *Why:* asked only the first way, Jev judged the conclusion. On a yes-or-no question that
    wants the reason, where every accepted answer starts with the same one-word conclusion,
    `no lol`, `no blah blah blah` and `No. Trust me` scored 0.82 to 0.93 and passed (author's
    report, 2026-12-10).
  - *The author's standard* (same day): a reason has to show the logic. A bare claim of the key
    fact the logic ends on doesn't count, even when the fact is right. A first fix asked for
    "the same key point", and Jev passed such claims at up to 0.96. So the wording now names a
    claim without its reasoning as a no.
  - *The accepted answers set the bar.* Jev passes anything that makes the same point as any one
    accepted answer, so on an explanation question every accepted answer must itself show the
    logic. The author trimmed that question's accepted answers to the ones that do (2026-12-10).
  - *The trial* (2026-12-10, each answer asked twice): on that question, with its trimmed
    answers, 23 or 24 of 28 answers that skip the logic failed, depending on the run. 7 of 8
    right ones passed, at 0.76 to 0.97, and filler and jokes scored 0.05 or less. On the three
    method questions it did as well as before or better: 11 of 12 right methods scored 0.74 to
    0.99, and the twelfth stops a step short and fails either way. Wrong methods scored 0.10
    or less.
  - *What still gets through:* naming which cases drop out without saying why (0.92), and a few
    claims of the key fact just over the bar (0.71 to 0.83). Raising the bar would catch the
    claims, but it would also fail right methods that score 0.74 to 0.82, so it stays at 70.
    A first try that asked for "the steps" failed short right methods, which is why a method
    and reasoning are named separately.
  - *Ruled wrong* still catches the bare forms first, which saves asking.

**What Jev is sent:** the question, the author's accepted answers, what was typed, and the
instructions above. No address, no visitor id. (The address counts the visitor's share of the day, in memory only, and
is never sent, stored or logged.) The author agreed to this on 2026-10-27, knowing TypeSafe says requests
aren't used for training and keeps data "as long as reasonably necessary". What was typed can be
anything, which is why the request names asking to be marked correct as a "no".

**The author reviews Jev's verdicts in admin** ([PRD 05](05-authoring-and-admin.md)). The live
site keeps them in `judged-answers.json`; `deploy/pull-live-data.sh` copies it down
([PRD 10](10-admin-authentication.md)), over the copy the Mac's own site keeps when testing. Each
row says whether the answer counts as right and which bar decided it ("Number question, 80%
bar"). Jev's chance shows as a whole percentage, with decimals only where rounding would put it
on the wrong side of the bar: `79.6%`, not an `80%` beside an 80% bar and "Counts as wrong".
Each verdict still in force and not yet dealt with has two buttons, **Agree with Jev** and one
of the other two:
- **Agree with Jev** clears the row and changes nothing else. Which rows were cleared is kept in
  `agreed-verdicts.json` on the author's Mac, which is never uploaded, with whether each counted
  as right then and the kind of question, so the replay below knows what was agreed with after a
  bar moves.
- **Rule it wrong**, shown only where the answer counts as right, adds what was typed to the
  teaser's *Ruled wrong* list in `teasers.json`, so publishing the bank puts it live. A `;` in it
  becomes a `,` and brackets become spaces, so it stays one ruling: kept as typed, `second place
  (or third)` would also have ruled out a bare `second place` *(PR 74 review)*.
- **Accept…**, shown only where the answer counts as wrong, opens a box on the row filled in
  with what was typed (author's decision, 2026-11-11). The box wraps and grows, so a long
  written-out method shows whole, as it does in the row above. The author rewords it and presses **Add**,
  which adds it to the teaser's accepted answers in `teasers.json`; publishing the bank puts it
  live, and admin says so. **Cancel** closes the box. Add is greyed out while the box is empty.
  Add also notes the verdict in `agreed-verdicts.json` as accepted, with the kind of question
  before the new answer went in: the wording is usually the author's, so the checker accepting
  it later can't be traced back to what was typed, and the replay would miss the ruling.
  Before it's added, a `;` becomes a `,` and brackets become spaces, as for a ruling, so it stays
  one answer: kept as typed, `the runner (just) behind the leader; trailing` would also have made
  `trailing` and `just` right. Add adds nothing, and says why, if the checker already accepts the
  wording, or if it's ruled wrong (accepted answers are checked first, so it would quietly undo
  the ruling). The accepted answers are part of the question's fingerprint, so adding one retires
  **every** verdict Jev made on that question, not just this row's: they all leave the list, and
  Jev is asked afresh when one of those answers is typed again. Edit has always done the same.
  On a question whose accepted answers are all methods written out (an *explanation question*,
  above), the box warns while the wording is under 10 words, since one short answer ends that:
  the number rules hold again, turning some right methods down before Jev sees them; Jev is
  asked for the same answer rather than the same reason, so a bare conclusion padded with filler
  can pass a yes-or-no question again (cold review, 2026-12-10); and where there's a solution the
  reveal shows the first answer above it, so the method appears twice. Edit gives no such
  warning. It
  warns rather than refuses: the author may still want the short answer (author's decision,
  2026-11-11).

**Nothing a visitor typed becomes an accepted answer as it is** (author's decision, 2026-10-28).
The accepted answers stay in the author's own words: Accept… only fills in the box, and what is
added is whatever the author leaves there, cleaned as above. Edit still works too. (An *Add to
accepted answers* button existed briefly: it took the visitor's text literally, so a typed
`second (i think)` would have made `i think` right on its own. Accept… replaced it on 2026-11-11.)
Neither rulings nor accepted answers go back into the verdicts file, which keeps one writer per
file.

**Writing more accepted answers keeps Jev rare.** On 2026-10-27 the bank gained 92 more, such as
`second place` and `16th day`. Tried on 123 typical answers, wrong verdicts went from 54 to one
(the `21` that rule 9 then fixed).

**Trying other bars: the replay** (`tools/jev-replay.cs`, issue 75). From the repo folder, after
`sh deploy/pull-live-data.sh` for the live verdicts:

    ~/.dotnet/dotnet run tools/jev-replay.cs
    ~/.dotnet/dotnet run tools/jev-replay.cs -- --scheme 0.7,0.85,0.65

It replays every kept verdict against the shipped bars and each scheme (word, number and
explanation bars), and scores each against the author's own rulings: an answer ruled wrong is
wrong, one accepted with Accept… (noted in `agreed-verdicts.json`) or that the checker now
accepts (added with Edit) is right, and one agreed with counts as it did then (at 70% for
agreements from before 2026-11-26). Each verdict is held to the bar for the kind its question
was when Jev judged it, since an answer accepted later can turn a number question into a word
question: each new verdict keeps its kind in `judged-answers.json`, and an agreement or Accept
keeps it too. Verdicts kept before that have no such note, so one made before an edit takes
its question's kind today, and the report says how many did. It also counts Jev's chances in
bands by kind of question, and the verdicts a scheme would change for visitors: only those the
live site still reuses, so not one ruled wrong, accepted, or no longer allowed to reach Jev. It
only reads App_Data, and prints counts and dates, never a typed answer or a question.
Explanation questions' verdicts from before 2026-12-10 were made under the old instructions, so
the report counts them as made before an edit, and none of them can flip until its answer is
typed again. Until they're all asked again, the explanation band mixes chances from both
wordings; read it with that in mind.

This replay is the A/B test (author's decision, 2026-11-26). A live split would give two visitors
different verdicts for the same answer, with far too little traffic to measure anything. Nor is
a shadow log needed: a kept verdict holds Jev's chance, and a scheme's verdict depends on nothing
else but the question, so the verdicts file already says what any scheme would have decided.

**Findings, 2026-11-26**, on the 22 live verdicts (9 questions, judged 28 Oct to 24 Nov; 13 ruled
on by the author): every scheme tried (the shipped bars, the one 70% bar, and the issue's 65%
explanation bar with 80% or 85% for numbers) decides all 22 the same way, so none changes what a
visitor is told. No verdict sits between 0.65 and 0.70, and Jev has been asked about one number
question, at under 0.50. The two right answers Jev missed were explanations at 0.59 and 0.63:
an explanation bar of 0.6 would have passed one, 0.55 both. Both were judged before the reworded accepted answers
went in on 2026-11-12, and no explanation verdict still in force sits between 0.55 and 0.70.
Rerun on 2026-11-27 with the fixes from the cold review (each verdict held to its kind when
judged, reworded Accepts counted, flips only where a visitor can still be given the verdict): the
same results. Half the 22 were made before an edit and predate the kind being kept, so they take
their question's kind today. The tightened number rule changed none of these 9 questions' kinds,
though 4 of the bank's 17 number questions became word questions, all with a second number in an
accepted answer.

**Settings** (`Jev` in appsettings.json): `Enabled`, `Model` (pinned at `typesafe/jev-1.14`, so a
newer model can't quietly move the line), `Threshold` (the word bar, 0.7: author's decision, 2026-10-28, from the trial in step 6),
`NumberThreshold` (0.8) and `ExplanationThreshold` (0.7) (author's decision, 2026-11-26; each a
chance from 0 to 1, or the site won't start: an `80` meant as 0.8 would fail every answer Jev
judges without a word), `MaxPerDay` (1000),
`MaxPerAddressPerDay` (30), `TimeoutSeconds`
(5: two was the first choice, raised so a slow network doesn't mark a right answer wrong;
author's decision, 2026-10-27), `Endpoint`. The key goes in user-secrets locally and `Jev__ApiKey` on the server
([PRD 11](11-deployment.md)).

### The closeness meter

A wrong number on a question whose answer is a number says how close it came, without turning the
question into guess-and-check *(issue 72; author's decisions, 2026-11-26)*. For an answer of 533, a
typed 500 gets a playful flair (such as *"Insane aura on that attempt."* or *"Oh, you're locked in! Right on the doorstep."*)
drawn from a rotating pool (`Models/ClosenessFlair.cs`; OAD47) that pops up over the Submit button
in the band's colour and goes away after 5 seconds. Only that one band is shown, never a meter of
all three *(author's decision, 2026-11-26: a three-step bar was built first and taken out)*. The line
under the button stays the usual *"Not quite"*, so the closeness lives only in the flair. The page
takes the flair away itself rather than relying on the fade, since a visitor who asks for less motion
has every animation switched off; for them it simply appears and goes. It's announced to screen
readers. A missed flair costs nothing: the same number again reads again for free.

- **Which questions.** Those whose first accepted answer is one amount of 10 or more, by the same
  test as Jev's number bar (step 6): `212`, `35 mph`, `-40`, `50%`. Other wordings of the same
  number (`212.5`, `212 and a half`, `70 apples and 30 pears`) don't stop it; another accepted
  number (`12; 15`, `25; 40%`) does. Never on an explanation or formula question, a ratio or time
  (`2:1`, `3:15`, `10am`), a first answer naming two numbers (`15 and 20`, `25 to 1`), a number with
  a scale word (`15 million`, which would be measured from 15), more than three words after the
  number, a word answer, or an answer under 10, where so few candidates are left that "Close"
  would light up for nearly any guess. *(The two-number and scale-word cases got a meter until
  the cold review of 2026-11-27. Symbols and units stuck on, `50%` or `10kg`, got none, and more
  than three words after the number got one, until the two tests became one on 2026-11-30.)*
  Jev's in-between chances, from 0.4 up to the question's bar (0.7, or 0.8 on a number
  question), are never read as "close": they mean Jev is unsure, and on a riddle "close" would
  give it away.
- **Which typed answers.** One that names exactly one number: `500`, `I think it's 500`,
  `500 marbles`, `five hundred`, and with its sign, `-38` or `minus 35`. `500 or 520` and `five,
  six` get no reading, so one answer can't ask about two. Commas between digits (`14,500`) count
  only where the answer is 1,000 or more: for 533, `500,520` is likelier two guesses than one.
  Only an answer already graded wrong is read; a reading never makes one right.
- **The right number says so.** The answer's own number with other words around it (`about 533`)
  can be graded wrong, when Jev is off, unsure or past the visitor's share. Read as Close, it
  would send them away from the answer, so the flair says *"That number's right. Try typing just
  the answer."* instead, and costs no reading *(author's decision, 2026-11-27)*. They already have
  the number, so nothing is given away.
- **Three bands, never the distance and never higher or lower.** Distance is measured against the
  answer, or against 50 when the answer is smaller, so a small answer never gets a pinpoint
  reading:

  | Band | Distance | For 533 | For 16 |
  |---|---|---|---|
  | Close | within 10% | 480 to 586 | 11 to 21 |
  | Warm | within 30% | 374 to 692 | 1 to 31 |
  | Cold | further | | |

- **Warmer or colder only when the band changes,** as a second line in the flair drawn from a
  rotating pool (such as *"Hol up, let em cook!"* when closer, or *"Lordy lordy, you're heading the
  wrong direction."* when further off; OAD47). The same band again draws from a *"Still..."* pool
  so 501 after 500 says no more than 500 did, and consecutive readings on the same page never repeat
  the exact same line twice in a row when a pool has more than one line. Saying which way on every
  guess would be a binary search: about 10 guesses pins down 533. The last band is the page's own,
  so a refresh forgets it and the next reading has no direction.
- **Two readings a question a day for each visitor address** *(author's decision, 2026-11-27; five
  until then)*, counted on the server, so a refresh doesn't reset them; a restart does, as for
  Jev's caps. Bands have edges that depend on the answer, so a reading near an edge is a yes or
  no, and enough of them pin the answer down. The cold review of 2026-11-27 measured it for a
  guesser who knows these rules (they're public) and picks each number to narrow things most:

  | Readings | Answers 10 to 50 | 10 to 200 | 10 to 1,000 |
  |---|---|---|---|
  | five | 2 left | 5 left | about 40 left |
  | two | 9 left | 50 left | about 280 left |

  Each number left can still be typed and checked, so that's how many guesses remain at worst; a
  solver who doesn't know the edges learns far less. Fuzzy edges per visitor, or Close and nothing
  else, gave away a little less again but cost Warm, Cold or "moving in the right direction", or
  meant one miss reading differently for different people. The second reading can still say
  warmer or colder. The same number again costs nothing. After two, a new number gets a plain
  flair, *"That's all the closeness readings for today. Your answers are still checked."*, but
  only on a page that has had a reading: a household shares its two, and visitors with no known
  address share one two, as they share Jev's allowance, so someone else may have spent them
  before a first guess, and that guess is told nothing rather than "That's all". At most 20,000
  visitors are tracked a day, a few megabytes, counted as people, whatever questions they read;
  past that a new visitor simply gets no meter, and the log says so once a day.
- **What no flair tells a visitor.** A typed number that gets no flair suggests the answer is
  under 10, a word, or ticked off. Accepted *(author's decision, 2026-11-27)*: an answer under 10
  takes ten guesses at most anyway.
- **The author can turn it off per question** with *No closeness meter* in admin
  ([PRD 05](05-authoring-and-admin.md)). It's on by default: tick it where a classic wrong answer
  sits close to the right one, so "Close" would be the hint (the slip most solvers make, landing
  a few percent off), or where the number isn't an amount, like the next term of a sequence.

The meter is `BrainTeaser.ClosenessAnswer` (with `OneAmountIn`, shared with Jev's number bar)
and `NumberForMeter`, `Models/Closeness.cs` (the bands and the daily readings),
`Models/ClosenessFlair.cs` (the rotating copy pools and non-repeating picker) and
`Services/ClosenessMeter.cs`. Addresses are counted in memory only, never stored or logged, like
Jev's.

### Guarantees

- Ordinary words never become numbers (`banana`, or `thousand` on its own).
- The rules don't depend on order, and hold for both the stored answer and the submission.

## Non-goals

- **Accepting a half-simplified formula** (`5 * (5 - 0.2)`), sound arithmetic or not. The strict
  same-numbers check is the accepted cost of guaranteeing a "make 24 from these numbers" puzzle
  can only be solved with those numbers. The author can always list such forms with `;`.
- Reading the required numbers from the **question text** — they come from the stored answer,
  which is by definition a valid solution.
- Algebra beyond arithmetic — no variables, powers or roots.
- Forgiving misspellings (`kyboard` is wrong), or understanding prose answers, **in the checker**.
  That's what Jev's second opinion is for, and it decides only what the checker can't.
- Letting Jev overrule the checker's "right", or the author's "wrong".

## Acceptance criteria

Unit tests in `OneADay.Tests/` pin every rule, and every live teaser has its own accept and reject
cases:

- [x] `AnswerValidationTests.cs` — the rule matrix, including number words and equivalent formula
      forms
- [x] `TeaserBankTests.cs` — every question in the live bank, accepted phrasings and plausible
      wrong answers
- [x] Rules 9 and 10, in `AnswerValidationTests.cs`, each mutation-verified on 2026-10-27
- [x] **The sure lead-ins and the guesses** (rule 10), each case mutation-verified on 2026-12-11
      (23 breaks, all caught): `AnswerValidationTests.cs` (each one before a right answer, with
      and without "that", straight, curly or no apostrophe, three in a row; a wrong answer or two
      answers after one; `surefire`; the words after the answer) and `AnswerGraderTests.cs` (Jev
      isn't asked, and the author's ruling looks past one too). The questions, hedges and thinking
      aloud, 2026-12-19, the same way (each lead-in taken out in turn, all caught)
- [x] **The letter x and a written total on a formula** (rule 7), each case mutation-verified on
      2026-12-12 (27 breaks, all caught): `AnswerValidationTests.cs` (x and X between numbers and
      brackets, spaced or not; the right total in digits or words, with a lead-in before it; a wrong
      total, two totals, a sum or words as one; the total alone; the total standing in for a missing
      number; a stray x; other questions graded as before, and one with an x in an answer keeping
      its meter and Jev)
- [x] **A formula with one pair of brackets is matched whole** (rule 6), each case
      mutation-verified on 2026-12-12 (10 breaks, all caught): `AnswerValidationTests.cs` (a
      piece of one typed, with its own total or not, the brackets first or last, times left out;
      a number with its working beside it still two answers; no rounding note on one)
- [x] **A unit stuck to its number** (rule 4), `AnswerValidationTests.cs`, each case
      mutation-verified on 2026-12-08 (15 breaks, 14 caught; the other dropped a check that's
      redundant): wrong numbers with the unit stuck on, typed or stored, with a hyphen, a currency
      sign, a minus, spaces round it or words after it; the same number written stuck or spaced
- [x] **A unit on one side only** (rule 4), `AnswerValidationTests.cs`, each case
      mutation-verified on 2026-12-13 (6 breaks, all caught): a wrong number with a unit typed or
      stored on one side only, stuck or spaced, after a lead-in, and a space inside the typed
      number; the same number with its unit left off, added or spaced
- [x] **Percent and degree signs** (rule 4, and the rulings), `AnswerValidationTests.cs`, each case
      mutation-verified on 2026-12-16 (12 breaks, all caught): a percent for degrees and degrees
      for a percent, both signed and by way of a bare number; `%` as `percent` and `°` as `degrees`
      with and without words after them, and stuck to a number in words; a percent sign added
      before words; a ruling caught with the sign, never narrower than
      before, and never against an accepted answer; the author's ruling beating a sign on one
      side only
- [x] **The cold review's fixes** (rule 4, step 4), `AnswerValidationTests.cs`, each case
      mutation-verified on 2026-12-16 (17 breaks, all caught): `˚`, `º`, `％` and `℃` read as the
      signs, still telling a percent from degrees; a temperature making a question's unit
      degrees; a degree sign left off or added, before words or a C, not on a percent question,
      and the author's ruling beating it; a percent sign before words, added or left off; percent
      and degree signs kept in the answer key; digit groups split by non-breaking and narrow
      spaces, and a wrong grouping with one still wrong
- [x] **"and" between number words, and digit groups split by spaces** (rules 3 and 4), each
      case mutation-verified on 2026-12-16 (15 breaks, all caught): `AnswerValidationTests.cs`
      (`and` after a scale word joins, between two smaller numbers it doesn't, in either order or
      with a unit; two numbers in words with `and` can be asked about; spaced groups with commas
      or none stored, a unit, a minus, a decimal or a lead-in; a list kept apart; groups that
      aren't 1 to 3 digits then threes, and a decimal comma, still wrong), `AnswerGraderTests.cs`
      (two numbers in words reach Jev), `ClosenessTests.cs` (`five and six` gets no reading,
      `five hundred and six` does) and `JevBarTests.cs` (`fifteen and twenty` isn't one amount)
- [x] **The hundredths** (rule 2), each test case mutation-verified on 2026-12-08 (19 breaks, 17
      caught; the other two changed nothing a solver could see): `AnswerValidationTests.cs` (more
      places and sums for an answer written to two, two places for one written to more, what
      doesn't round to it, only exactly two places, a number with a unit, the author's rulings),
      `ClosenessTests.cs` ("That number's right" for 12.667 against 12.67, not 12.7 or 12.675) and
      `AnswerGraderTests.cs` (a typed number that rounds to the answer lets Jev be asked; one that
      doesn't, doesn't)
- [x] **The second opinion**, each test mutation-verified on 2026-10-27:
      `AnswerGraderTests.cs` (the order above, the bar, kept verdicts, no verdict asked again,
      formula and number questions, the author's ruling, the cap, the switch and the key),
      `JevClientTests.cs` (the request, and no verdict from an error, an odd reply or a slow one),
      `JudgedAnswersAdminTests.cs` (the review list and both rulings), and
      `SolvedAnswerTests.cs` (an answer Jev passes solves the puzzle)
- [x] **The PR 74 review fixes**, each mutation-verified on 2026-10-28:
      `AnswerGraderTests.cs` (no verdict reused across numbers or where Jev couldn't be asked,
      symbol-only answers, the switch stopping kept verdicts, edits re-asking, the per-address
      share), `AnswerValidationTests.cs` (answer keys, the oversized ratio),
      `JudgedAnswerStoreTests.cs` (making room when full, replacing a verdict after an edit,
      answers saved as typed), `JudgedAnswersAdminTests.cs` (no single press adds a visitor's
      text to the accepted answers, Agree with Jev, a ruling while the form is open),
      `SolvedAnswerTests.cs` (one press counts while Jev is asked), and `DeployFilesTests.cs`
      (the verdicts file exists from startup)
- [x] **Explanation questions grade the reason** (2026-12-10), with the cold review's fixes the
      same day, each test mutation-verified: `AnswerGraderTests.cs` (an explanation question
      sends the reason instructions and a word question the usual ones; a verdict kept under
      other instructions is asked again, one kept under the original wording still stands, and
      only that exact wording is left out of a fingerprint; one short answer among the reasons
      brings the usual instructions back), `JevClientTests.cs` (the instructions given are the
      ones sent) and `JudgedAnswersAdminTests.cs` (the Accept box warns of it). Checked against
      live Jev through the site's own code, with the method-or-reasoning wording and the trimmed
      accepted answers: 39 trial answers to the yes-or-no question, each asked twice, as in the
      trial above
- [x] **The request shape**, confirmed with a real key on 2026-10-28: `instructions` alone is
      enough (no `criteria`), the chance comes back at `answers.same_answer.noul`, and replies
      took 130 to 340 ms, well inside the 5 second wait
- [x] **The bar**, set from the 2026-10-28 trial: `AnswerGraderTests.cs` checks the shipped
      bars sit where the trials put them, that exactly the bar passes, and that a kept verdict
      follows today's bar; `JudgedAnswersAdminTests.cs` checks admin labels each verdict by it
- [x] **Bars by kind of question** (issue 75), each test mutation-verified on 2026-11-26, and
      the fixes from the cold review of 2026-11-27 the same way: `JevBarTests.cs` (which
      questions are number questions: symbols, units stuck on, up to three words, no second
      number; the rule on naming a number left as it was; each kind held to its own bar with
      exactly the bar passing; a new verdict keeping its kind; a kept verdict judged against its
      question's bar today; a bar outside 0 to 1 refused by name, and the site not starting with
      one), `AnswerGraderTests.cs` (the shipped bars), `JudgedAnswersAdminTests.cs` (each row's
      bar, moving one kind's bar, the chance never rounding onto the wrong side of it, Agree
      keeping what the verdict counted as and its kind, Accept noting the verdict with the kind
      it had, nothing worked out saved to the file) and `JevReplayTests.cs` (scoring against the
      rulings, a reworded Accept counted as one, a ruling beating an agreement, older agreements
      read at 70% with exactly 70% passing, each verdict held to the kind its question had when
      judged, flips only where a visitor can still be given the verdict, bands, schemes and NaN
      refused, App_Data only read, and no typed answer or question in the report); the one test
      of an amount shared with the closeness meter, mutation-verified on 2026-11-30, in
      `JevBarTests.cs` (the bar and the meter agreeing on each shape, each keeping its own rule
      on the other answers, and `50%` known to the meter as the right number)
- [x] **Accept…**, each test mutation-verified on 2026-11-11: `JudgedAnswersAdminTests.cs`
      (offered only where the answer counts as wrong, the box filled in with what was typed and
      nothing saved yet, Add greyed out or refusing without an answer, the author's wording saved
      to that question only with the publish reminder, `;` and brackets made one answer, a
      wording already accepted or ruled wrong refused, Cancel, every verdict on the question
      leaving the list with the verdicts file untouched, the question open in the form, no
      single press of any button adding a visitor's text, the warning for a short answer on
      an explanation question, shown only there, mentioning the reveal only with a solution, and
      never stopping Add, a long answer shown whole in the list and in the box, and the whole
      question shown on each row)
- [x] **600 characters on an explanation question**: `AnswerLengthTests.cs` and the Accept box
      test in `JudgedAnswersAdminTests.cs`, each mutation-verified on 2026-11-12
- [x] **The closeness meter**, each test mutation-verified on 2026-11-26: `ClosenessTests.cs`
      (the bands and their edges, the floor of 50, which questions and typed answers get a
      reading, minus signs, commas and scale words, the right number, two a question a day per
      address, repeats free, a new day, the visitor limit counting people), each fix from the cold
      review of 2026-11-27 mutation-verified the same way,
      `ClosenessMeterPageTests.cs` (the flair and its colour, never all three bands, gone after
      5 seconds and when the page or question changes, announced, floating and faded in the
      stylesheet with no pop for less motion, warmer or colder only on a new band, the two
      surviving a refresh, a spent address's first guess told nothing, the right number said so,
      each address its own, no flair where there's nothing to measure or the author ticked it
      off, what was sent read after Jev's wait) and
      `ClosenessAdminTests.cs` (the tick, its note, the list's chip, older banks loading with the
      meter on)
- [x] **Playful rotating closeness flair copy** (OAD47), `ClosenessFlairTests.cs` and
      `ClosenessMeterPageTests.cs` (distinct non-empty pools per band and direction, every line
      reachable, no back-to-back repeats on repeated band or alternating direction readings,
      Close lines never naming Cold or Warm, and `CopyStyleTests` confirming no em-dash or emoji)
- [ ] Jev on the live site, and a week of verdicts reviewed before the bars are settled

> **History:** a running total of tests used to be a criterion here. It read 144 while the suite
> was at 284 — it changes whenever *anything* gains a test — and a number that drifts on its own
> looks verified when it isn't. The two files above are the criterion; run them.

> **History — regression:** rule 5 once split from the *first* `(` to the *last* `)`, so
> `5*(5-(1/5))` accepted a bare `5`. Rule 6 exists because of that bug; its tests must stay.

## Implementation notes

Matching is `BrainTeaser.AcceptsAnswer` and its private helpers (`Variants`, `Matches`,
`TryParseNumber`, `TryParseNumberWords`, `TrySplitNumberAndUnit`). The arithmetic, rounding
included, lives in `Models/Arithmetic.cs`, moved out when the Twenty Four game shipped so the two
share one copy ([PRD 07](07-twenty-four.md)) — two copies would drift, and rounding is exactly the
kind of detail that drifts silently.

The checker runs in memory; a submission is never logged or inserted into any query. It's
stored only when Jev judges it (`judged-answers.json`), and sent only to Jev, as above. Jev's
client is `Services/JevClient.cs`, and the order is `Services/AnswerGrader.cs`.
`Arithmetic` is hand-written with a **cap on how deeply brackets nest**, so hostile input
(`((((((…`) is rejected instead of crashing the server. A very long *flat* expression never
nests, so callers cap length too: 300 characters on the daily challenge (600 on an explanation
question, from `BrainTeaser.MaxSubmissionLength`), 120 in the game.
