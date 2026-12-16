# PRD 01 — Daily challenge

**Status:** Spec of record (How to play added 2026-12-16, OAD-44) · **Routes:** `/`, and `/how-to-play` for [How to play](#how-to-play)

## In plain terms

One puzzle a day, on the home page. A daily puzzle only builds a habit if "today's puzzle" is the
same for everyone and finishing it gives a reason to come back. So the day changes at **midnight
California time** wherever the server is; solving brings confetti and a countdown to the next
one; and the page reloads itself at midnight, so a tab left open overnight isn't stale.

It never shows the puzzle's own date: puzzles get recycled, and the date would give away a repeat.

## Requirements

### Which teaser

- The teaser settled for **today (Pacific)**, which once settled never changes: a teaser pinned to
  today, else the next new teaser waiting, else a **recycled** one ([PRD 08](08-recycling-rotation.md));
  if there are no teasers at all, a friendly "check back soon".
- Never a teaser pinned to a later date, nor one that arrived today. A new teaser dated ahead can
  run early, since dates set the order of new teasers rather than their day.
- **A visitor's teaser credits them** under the question: *"Today's question was
  given by Sam Rivera"* *(author's decision, 2026-10-30)*, from the teaser's **Suggested by**
  ([PRD 05](05-authoring-and-admin.md)), which carries the name they gave the Suggest a teaser
  form ([PRD 06](06-community-feedback.md)), cleaned the same way, and wrapped wherever it must so
  a long name never scrolls a phone sideways. Nothing is shown for the author's own teasers. A
  recycled teaser keeps its credit. Only today's challenge shows it, not yesterday's solution or
  the daily email.

> **History:** this once fell back to the latest past teaser, labelled *"From Friday 3 July —
> today's teaser hasn't been posted yet."* The fallback left the **same puzzle up for days** in a
> dry spell, which recycling now prevents, and the label would now reveal that a recycled puzzle
> is a repeat.

### Dates and the clock

- The line over the question shows **today's** date (*"Tuesday, September 1"*), never the
  teaser's — with recycling the two routinely differ. It's written the way every page writes a day
  ([PRD 09](09-visual-design.md#writing-a-day)).
- Days roll over at **midnight `America/Los_Angeles`**, correct through daylight saving, wherever
  the server runs.
- Everything that asks "what day is it?" — home, admin's date defaults, the countdown — uses one
  clock, `AppTime`. A page reading the computer's own clock is a bug.

### Answering

- One answer box; **Submit answer** is disabled while it's empty.
- Answers are capped at **300 characters**, or **600 on an explanation question** (one whose
  accepted answers are all methods written out), in the browser *and* on the server, so a crafted
  request can't get round it. 600 because a whole method didn't fit in 300 *(author's decision,
  2026-11-12)*; other questions' answers are a word or a number, so they keep 300. How answers
  are judged: [PRD 02](02-answer-evaluation.md).
- **On a question with a number answer, the box asks for the hundredths:** *"Not a whole number?
  Round it to two decimal places."*, small, under the box, and read out with it by a screen
  reader, while the box takes answers *(author's decision, 2026-12-08)*. On every question where
  an accepted answer is one amount (the test Jev's number bar uses), **whole or not**: shown only
  where the answer is a decimal, it would say the answer isn't whole. Not on a word, ratio, time,
  formula or explanation question. **No example number** in it: shown on every such question, an
  example would be the answer itself on the day it was, as 2.67 is for 8/3, a classic. A solver
  who gives more places, or the sum itself, is still right: [PRD 02](02-answer-evaluation.md#matching-rules).
- **Wrong** → an encouraging message; unlimited retries. A wrong number on a question whose answer
  is a number also gets a flair saying how close it came, twice a day ([PRD 02](02-answer-evaluation.md#the-closeness-meter)).
- **Right** → *"Correct! Solved in N attempts."*, the box locks, and the author's explanation
  shows if there is one. **Confetti** fires — self-contained (no outside library), and skipped for
  anyone whose device asks for reduced motion.

### After solving

- A **dialog** announces the solve, with the countdown, the explanation and the statistics.
  *History: the countdown used to sit only below the answer box, off-screen on most displays.*
- Under *"Solved in N attempts"*, a line about this browser's **streak**, such as *"6 days in a
  row. Your best is 9."*, and the last week's days marked solved, tried or without an answer.
  A solve at the first try gets a gold star in the week and a *"First try!"* badge.
  Any answer keeps a streak, right or wrong, so before a solve the line shows under the answer
  box: *"Streak kept: 6 days in a row."* Each day counts once ([PRD 12](12-streaks-and-sharing.md)).
- The page keeps the streak line, then *"Hope to see you tomorrow! Next Puzzle in"* *(the author's words, 2026-12-05)*, a countdown
  **ticking each second** to midnight Pacific, and a note naming the time zone — so closing the
  dialog loses nothing.
- At zero the page **reloads itself** with the new challenge.
- **Challenge a friend**, in the dialog and the block that stays, sends *"I solved today's Stumpty
  challenge. Can you?"* and the home page; after a wrong answer, a quieter **Phone a friend** under
  the box sends *"Today's Stumpty challenge has me stumped. Can you solve it?"*. Never the question,
  the answer or a guess ([PRD 12](12-streaks-and-sharing.md#sharing)).
- **The daily email**: under each Challenge a friend, a quieter *"Get tomorrow's challenge by
  email"* opens the footer's sign-up, over the dialog *(author's decision, 2026-12-16)*. In the
  dialog it sits above the solution, so a long one doesn't hide it
  ([PRD 15](15-email-subscriptions.md#signing-up)).
- Statistics appear only after solving ([PRD 06](06-community-feedback.md#statistics)).

### How to play

The gist of solving and answering, for someone new *(OAD-44, author's decisions, 2026-12-16)*.

- **A note on the page, under the answer box**, never a pop-up: a pop-up gets closed unread
  (the author's call for the 24 rules, 2026-12-08), and nothing may cover the puzzle. Tinted, not
  a white card, so the answer box stays the one card.
- **Three points**, in the site's words:
  - *"Type just the answer."* With an example, and a sentence for a question that asks why.
  - *"Try as often as you like."* A wrong number may get a reading: cold, warm or close.
  - *"Stuck?"* The Whiteboard, a friend, and the answer tomorrow under Yesterday's solution.

  *(Until 2026-12-16 a first point, "One question a day", said when the next one arrives; the
  author took it out.)*
- **The example comes with its own made-up question**: *For "How many legs do 3 cats have?" type
  12, or 12 legs.* A number on its own would be the answer itself on any day a question's answer
  was that number, as with the rounding note (see [Answering](#answering)). No practice box: today's
  question is the practice *(author's decision)*.
- **Two ways, by width**, split where the bar becomes the hamburger menu (900px). The server
  can't know the width, so both are drawn and the stylesheet shows one.
  - **Wider: a note, shown until the browser's Got it**, remembered in its own storage
    (`oad-how-to-play-closed`), so returning visitors see it once too. Not shown until the browser
    has said it isn't closed, so no one's page jumps; where storage can't be read, it isn't shown,
    as Got it couldn't be kept. The bar's **How to play** brings it back.
  - **Phones: a drop-down that starts closed**, every visit, whatever Got it said, and no Got it
    *(author's decision, 2026-12-16)*. It takes How to play's place in the menu, which doesn't
    have it. The heading is drawn once: the button beside it is named by it, says whether it's
    open, and reaches over the whole heading so a tap on the words works.
- **Today's challenge only**, and gone once solved.
- **`/how-to-play`**, the bar's link, is today's challenge with the note shown and the drop-down
  open, whatever the browser remembers, solved or not, and focus on its heading. After Got it,
  focus goes to the answer box's heading, not the box, so a phone's keyboard stays down.

### Scratch pad

Paper for working a puzzle out, for anyone without pen and paper to hand *(author's decisions,
2026-10-07)*.

- **On this page only**, behind a round floating button, bottom left — a little whiteboard with a
  pencil on it. Bottom left mirrors *Report an issue* at bottom right and stays clear of the
  Twenty Four nudge, which comes in from the right ([PRD 09](09-visual-design.md)).
- **The word "Whiteboard" sits under the button** *(author's decision, 2026-10-18)*: an icon
  alone doesn't say what it opens, so few would think to try it. It's part of the button, so
  clicking the word opens the pad too, and it hangs in the gap below, so nothing moves to make
  room. The button is *named* Whiteboard too, so someone using voice control can say what they
  see. *History: at first it was for computers only, on the thinking that on a small screen a
  button gets tapped out of curiosity. Phones got it the same day: it takes no room there either,
  and an unlabelled round button can pass for a chat widget.*
- It opens above its button, **with no backdrop**, so the question stays in view.
- **Pen, Eraser, Undo, Clear — and nothing else.** No colours, shapes or fill: *"keep it
  simple."* The eraser removes ink rather than painting white; Undo takes back the last stroke,
  eraser strokes included.
- **Clear wipes the whole board at once** *(added 2026-10-08: rubbing out every bit is
  tedious)*. **No "are you sure?"** *(author's call)* — instead, Undo straight after a Clear
  brings the board back, so a slip costs nothing. A Clear on an empty board, or a second Clear
  in a row, does nothing, so one Undo always undoes it. The four tools share the toolbar row
  equally, so it fits a 320px phone.
- **The eraser shows its reach as a ring** exactly as wide as what it wipes — one number in the
  script sizes both. Picking the eraser puts the ring mid-pad straight away. With a mouse it is
  the cursor; on a phone, where a finger hides whatever is under it, it stays where the finger
  lifted.
- **Closing it**: the ✕ on the pad, or the whiteboard button again. Tapping elsewhere does *not*
  close it — while working, you'll tap the answer box and scroll the question. Closing only hides
  the drawing; it's there when the pad opens again.
- **All in the browser.** No stroke goes to the server — each would be a round trip, laggy on a
  phone — and **nothing is saved**: leaving or reloading the page wipes it, like scrap paper. So
  it costs the server nothing.
- A finger on the pad draws instead of scrolling the page; the pad is at most 240px tall (40% of
  the screen held sideways), leaving room to scroll past it.
- A narrower pad — a phone turned — shows less of the drawing rather than shrinking it; strokes
  outside the edge come back when it widens.

### The puzzle can't be copied

So that someone who wants to look a puzzle up has to type it out *(author's decision,
2026-10-18)*. Solvers should try before they search, and a solve is worth more to everyone when
looking it up takes effort. Like the rest of the site's protection, this keeps honest people
honest; it doesn't stop a determined one.

- **Today's question can't be selected**, on a computer or with a long press on a phone, so
  there's nothing to copy. That includes the first 90 characters quoted in *Report an issue* when
  it's opened on this page.
- **Select-all and copy** (Ctrl/⌘+A, then Ctrl/⌘+C, or the menu's Copy) copies nothing if the
  selection touches the question. Dragging it out is refused the same way.
- **Pasting is untouched**, so an answer can still be pasted into the answer box.
- **And nothing on [yesterday's page](03-hints-and-solutions.md#yesterdays-solution-yesterday)**
  — question, answer and solution, revealed or not *(author's decision, same day)*. Guarding
  only its question would have protected nothing, with the full solution a tap away.
- **Nowhere else.** The menu, the footer and the other pages copy as normal.

**What it doesn't stop:**
- **Bots.** A bot reads the page's HTML, where the question is plain text; selection and copying
  never come into it.
- **Anyone set on it.** The browser's developer tools and "view source" show the text. A phone can
  read the text out of a screenshot (iPhone Live Text, Google Lens).
- **The daily email** ([PRD 15](15-email-subscriptions.md)), which carries the question as ordinary
  text.
- **A cost:** anything that works on *selected* text can't reach the guarded text: Speak
  Selection on an iPhone or Mac, some reading aids for dyslexia, and looking up or translating a
  single word. Screen readers (VoiceOver, TalkBack, NVDA, JAWS), iPhone Speak Screen, Android
  Select to Speak and whole-page translation still work. Allowing selection for those features
  would also bring back one-tap searching ("Search Google for…", "Search Web"), which skips the
  clipboard altogether. *Author's decision, 2026-10-18: a fair trade-off, to revisit if solvers'
  feedback shows a genuine pain point.*

## Non-goals

- Any notion of "missing" a day: a streak just starts again, with a welcome back ([PRD 12](12-streaks-and-sharing.md))
- Stopping bots from reading puzzles. Copy protection is about people (see above)

## Acceptance criteria

- [x] Home shows today's teaser; a day with no new or pinned teaser recycles one
      ([PRD 08](08-recycling-rotation.md), `DailyScheduleTests`)
- [x] **No date is ever shown for the teaser itself** — only today's date, in the line over the question
- [x] A teaser pinned to a later date never renders on `/`, nor one that arrived today
      (`DailyScheduleTests`). *Until 2026-11-04: "Future teasers never render", when every date
      was a promise.*
- [x] A visitor's teaser credits them by name, trimmed; none, a blank name or one of blank-looking
      characters shows nothing; the credit's lines count with the question's
      (`ChallengeLayoutTests`, `CreditNameTests`, mutation-verified)
- [x] Countdown ticks each second and auto-reloads at midnight PT
- [x] Confetti fires on a correct answer and is suppressed under reduced-motion
- [x] Submission length enforced on both client and server: `AnswerLengthTests`, each test
      mutation-verified on 2026-11-12
- [x] **The rounding note** (`RoundingNoteTests`, each case mutation-verified on 2026-12-08): on a
      question whose answers include one amount, whole or not, with the box described by it; not on
      a word, ratio, time, two-amount, formula or explanation question; the answer box exactly the
      same whether the answer is whole or not; gone once solved or revealed, still there after a
      wrong answer. By hand in Chrome at 1280×860 (the page still ends at 860, no scrollbar) and
      375×812 (two lines; Submit ends at 672)
- [x] **Scratch pad** — `ScratchPadTests`, each mutation-verified: on the challenge page, and not
      in the layout or on Twenty Four; Pen, Eraser, Undo, Clear and nothing else, with a drawing area;
      starts closed with the pen picked; nothing on it has a server-side handler
- [x] Scratch pad, by hand in a 375px phone view: strokes draw and the page doesn't scroll; the
      eraser cuts a line; Undo brings it back, then removes the stroke before; closing and
      reopening keeps the drawing; idle, it stays open; at 320px it fits with no sideways scroll
- [x] Clear, by hand at 375px: two strokes, then Clear empties the board; a second Clear does
      nothing; one Undo brings both strokes back, a second takes one away. At 320px the four
      tools are 49px each and nothing is cut off
- [x] Eraser ring, by hand: picking the eraser shows a 20px ring mid-pad; one tap on a line cuts
      a 19.5px gap (the rest is edge smoothing) with the ring centred on it. The ring's place
      beside the drawing area is pinned by `ScratchPadTests` (mutation-verified)
- [x] **"Whiteboard" under the button** — `ScratchPadTests`, mutation-verified with four breaks,
      each caught: the word moved outside the button, the button keeping its old name, the word
      hidden everywhere, and the word hidden on small screens only. In Chrome on 2026-10-18, at
      1280×800 and in a 375×812 phone view: the word sits 2px under the button and inside the
      screen, a click or tap on it lands on the button, and the phone doesn't scroll sideways
- [x] **Copy protection** — `CopyProtectionTests`, mutation-verified with twelve breaks, each
      caught: today's question and the report box's quote carry the guard, and the answer box
      doesn't; everything on yesterday's page, revealed, sits inside it (caught with the guard
      removed, and with it on the question alone); the page's own stylesheet never switches
      selection back on; the stylesheet makes it unselectable, with and without the `-webkit-`
      prefix, and turns off the iPhone long-press menu; every page loads the script, which
      watches the same class, refuses copy and cut, and has no paste handler
- [x] Copy protection, in Chrome on 2026-10-18: the browser's own Select All took the page's text
      without the question, and its Copy was refused. Copy events were refused on the report box's
      quote and went through on other text and inside the answer box; a paste event in the answer
      box went through
- [x] Yesterday's page, in Chrome on 2026-10-18 with the hint and solution revealed: Select All
      took none of the page (question, hint, answer, solution, warning, back link) but still took
      the footer, and copying the solution alone was refused. *History: the first try let the
      revealed hint and solution be selected again, because the veil's stylesheet set
      `user-select: auto` on opening; it now inherits*

- [x] **How to play** (OAD-44): `HowToPlayTests`, including the stylesheet's split by width, and
      the bar, the phone menu and two columns at `/how-to-play` in `ChallengeLayoutTests`
- [x] How to play in the browser, 2026-12-16, at 1280 x 800 and 375 x 812: under the answer box in
      both, no sideways scroll on the phone, and the laptop page still under 860px tall with it.
      Got it hid it, kept it hidden after a reload, and put focus on "Your answer". The menu's How
      to play showed it, from the home page and loaded fresh, with the tab named and focus on its
      heading. *History: from the home page the menu's link did nothing at first, as the router
      doesn't draw a page with no parameters again; the page now redraws itself when the address
      changes*
- [x] The phone drop-down in the browser, 2026-12-16, at 375 x 812: closed on load, a slim row
      under the answer box; a tap on the words opened it, with no Got it; no How to play in the
      menu. At 1280 x 800 the note and the bar's link were as before, with no button showing

## Implementation notes

`Components/Pages/Home.razor` picks the teaser with `DailySchedule.ForDay` (the PRD 08 rules).
`Components/ChallengeView.razor` holds the challenge itself; since the archive went
([PRD 04](04-archive-and-discovery.md)), Home is its only user. `Services/AppTime.cs` is the
clock; `wwwroot/js/confetti.js` the confetti. The scratch pad is `Components/ScratchPad.razor`
(markup only, no Blazor handlers) and `wwwroot/js/scratchpad.js` (everything it does). Copy
protection is the `oad-no-copy` class: `app.css` makes it unselectable, and `wwwroot/js/nocopy.js`
refuses a copy, cut or drag whose selection touches it.

> **Removed 2026-09-28:** `TeaserStore.GetCurrent` and `GetPreviousBefore`, which did the old
> date-based selection. Nothing called them, and their tests guarded nothing the site used. They
> also ignored the rotation — using one is how the yesterday page regressed before
> ([PRD 03](03-hints-and-solutions.md)) — so a day's teaser, or the day before's, comes only from
> `DailySchedule.ForDay` (PRD 08).
