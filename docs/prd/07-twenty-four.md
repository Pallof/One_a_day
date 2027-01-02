# PRD 07 — The Twenty Four game

**Status:** Spec of record (Impossible and the board added 2026-10-29; 24 Blitz 2026-11-16; combining cards, and Blitz's countdown, End game and Restart 2026-12-05; Blitz's first-place ribbon 2026-12-08; how to combine cards in the rules' first line 2026-12-08; challenge a friend 2026-12-09, OAD-42; choosing your animal 2026-12-11, OAD-40) · **Routes:** `/twentyfour` (also answers `/questions`), and `/twentyfour/blitz` for [24 Blitz](#24-blitz)

## In plain terms

You're dealt four numbers. Combine all four — each exactly once — with `+ − × ÷` and brackets to
make **24**.

The player does it with the cards themselves: pick two, by tapping, clicking, dragging one onto the
other or with the keyboard, choose `+ − × ÷`, and the two become one card holding the result. Three
combines leave one card, and if it's 24 the hand is solved. No brackets to type, on a phone or a
laptop *(author's request, 2026-12-05)*. Typing the answer is still there for anyone who'd rather.

Removing the archive ([PRD 04](04-archive-and-discovery.md)) was right for the daily habit, but it
left visitors who wanted more than one puzzle with nowhere to go, and the "24" slot holding only a
maintenance notice. A game that **makes up its own puzzles** answers both: unlimited play here can't
use up the hand-written daily teasers.

The rule running through it all: **the game never shows how.** It never shows a solution and never
hints that fractions are allowed. Whether a hand *can* be done it tells only a player who calls it
**Impossible**, staking their run on the call.

To give players something to chase, hands solved in a row make a **run**, and the longest runs go on
a **scoreboard** for the week, resetting every Monday at 12:00 AM Pacific *(author's decision, 2026-10-29; weekly only since OAD-38)*.

For players who want a race, **24 Blitz** gives them five minutes to score as many hands as they
can, on a board of its own *(issue 84, 2026-11-16)*. It's the one timed part of the game. After
a game, **Challenge a friend** sends them the score to beat, and the link shows it to them before
they press Go *(OAD-42, 2026-12-09)*.

## The game

Numbers run **1–10**, like a deck of cards with face cards counting 10 — so **duplicates are
normal**, not a bug. Fractions are part of the game. The easiest case: dealt 1 2 2 6,
`6 / (1/2) * 2` makes 24, because dividing by a half doubles. A few harder hands can only be
solved with a fraction.

> **The page must not teach this.** No "fractions are allowed" note, and the decimal-point error must
> not point to division as the way round it. Realising a hand needs a fraction is the best moment
> the game has; handing it over cheapens every hand after.

### The example must be an easy base case

The page has one example: *dealt 6 6 6 6, your answer could be `6 + 6 + 6 + 6`* — the easiest hand
there is. It shows what to type and reveals no method. Before adding or changing an example:

1. **Is it an easy base case?** Nothing that reveals a *method* — that division makes fractions,
   that brackets can build one, that an impossible-looking hand has a trick.
2. **Is the hand in the teaser bank?** The game and the teasers share the same puzzles, so a hand
   that's fine today becomes a spoiler the moment it's written up as a challenge.

> **History — why the second test exists:** the page's first example used a hand that is also a
> teaser in the bank, so it permanently published the answer to a real challenge of the day.
> Don't "improve" `6+6+6+6` into something clever.

## Requirements

### Dealing

1. Four numbers, each equally likely from 1 to 10, duplicates allowed.
2. **Hands are never screened for solvability.** Some can't make 24 (`1 1 1 1` never can), and
   that's the point — not knowing whether a hand can be cracked is part of the challenge, and the
   Impossible button needs impossible hands to be dealt. About one dealt hand in seven can't make
   24 (1,442 of the 10,000 possible deals; 149 of the 715 different hands).
   **The rules say so up front:** *"Not every hand can make 24. If you think yours can't, press
   Impossible."* Players took every hand to be possible and got frustrated *(player feedback,
   2026-10-07)*. It's a fact about the deck, never about the hand on the table, so it gives
   nothing away. Never say which hands, or how many, or anything about how the hard ones go.
3. **The solver answers one question, and only for Impossible:** whether the hand can make 24.
   Dealing and Pass never ask it, and nothing ever shows a solution it found.
59. **The hand the page opens with is the one played** *(first-time-visitor review, 2026-12-16)*.
   Opened at its address, the page is made twice: by the server, as the HTML the browser shows
   first, and again once the live connection starts. Each used to deal its own hand, so the cards
   changed about a second in (2 3 1 7 became 8 4 1 8, on three loads out of three), and a player
   who'd started on the first hand lost it. The server's copy now leaves its hand in the page,
   sealed with the server's keys so a browser can't choose its cards, and the live copy plays it.
   A hand that isn't four cards from 1 to 10 is dealt afresh. Reached from another page of the
   site there's only the live copy, which deals. Blitz deals nothing before Go, so it leaves nothing.

### Playing

4. Two ways to answer, side by side and freely mixed: **combining cards** (see
   [Combining cards](#combining-cards)) and **typing** in the answer box, with **Submit**,
   **Impossible** and **Pass** under both. Submit is disabled while the box is empty;
   Enter submits, on any hand still in play (until 2026-10-29 it did nothing on a hand Pass had dealt
   until Submit was clicked once).
5. <a id="pass-rule"></a>**Pass** deals a fresh hand and reveals **nothing** — no solution, and no
   verdict on whether the hand was possible. Handing over an answer the player could still find
   defeats the game, and a verdict is what Impossible is for, at the risk of the run. Passing
   counts as played, not solved, and **ends the run**.
6. A wrong answer says what went wrong (see *Judging an answer*) and leaves the run alone: try again
   as often as you like.
7. After a **solve** or an **Impossible call** the round is over: the hand stays on screen with
   every card lit (with cards, a solve leaves the one card, 24, and a call puts the four dealt cards
   back), the box and buttons lock, and a **Deal a new hand** button appears (or press the
   space bar, except in a box being typed in or on a button reached with the keyboard, which space
   presses; a button clicked with the mouse doesn't keep it, so space still deals). Pass
   needs no such step — it has already moved on. The lock holds **on the server too**: a Submit,
   Impossible, Pass or keypad tap sent over the live connection after the round is over is
   ignored, so it can't inflate the run, the board or the site metrics
   ([PRD 16](16-site-metrics.md); until 2026-10-06 only the browser's buttons enforced it).
   The other way round too: **Deal a new hand** sent while a hand is in play is ignored. Blazor
   keeps a removed button's click alive until the browser confirms the redraw, so a quick double
   tap, or a client sending the click again, would otherwise deal mid-hand: a free Pass that keeps
   the run (found in review, 2026-10-29).
8. A correct answer, and a right Impossible call, fire the daily challenge's confetti.
   *Report an issue* (the ☰ menu, or the floating button on a wide screen) records the hand on
   screen, so an "answer not accepted" report can be checked ([PRD 06](06-community-feedback.md)).

### Combining cards

*(author's request, 2026-12-05.)* Typing an answer means brackets, and brackets are a pain on any
keyboard and worse on a phone. So the cards themselves are the way to answer: the familiar "combine
two cards" mechanic, in Stumpty's own look.

40. **Pick two cards and an operation, and they become one card** holding the result. The cards
    are buttons, still drawn as playing cards and still rounded. Picking works any of these ways,
    and they mix freely:
    - **Tap or click** one card, then another, then `+ − × ÷`; or a card, an operation, then a
      card, as the sum would be said.
    - **Drag** one card onto another (mouse), then the operation. Drag is unreliable on touch
      screens, so tapping always works too.
    - **The keyboard**: Tab to a card, Enter or space picks it, and from a card or an operation
      button `+ - * /` (also `x`, `×`, `−`, `÷`) pick the operation; from a card with nothing
      picked, that card is picked first. **Backspace** undoes and **Escape** lets go of the picked
      cards. Once a combine is made, the new card has the focus, without the page scrolling to it,
      so the player plays on from it: `*` there and then another card multiplies by it. When Undo
      or Start over goes, the first card gets the focus; when End game goes, Play again.
53. **The rules' first line says how to combine cards**: *"Make 24 from all four numbers, using
    only + − × ÷ and parentheses. Drag one card onto another, or tap two."*, the second sentence
    starting with a bold, blue **New:** until January 5, 2027, Pacific *(author's decision,
    2026-12-08)*. New players don't read past the first line, and returning ones skip what they
    know: the first line is the one How to play never folds on a laptop, in both games, through
    a Blitz game too, and the tag says what's changed. A pop-up was the other way offered, and was
    turned down because pop-ups get closed unread. "Tap two" as well, because dragging is
    unreliable on a touch screen. Two lines on a laptop, no more: with *"then pick the operation"*
    it took three, and 24 Blitz's answer box went past an 860px window whenever a message showed.
    The folded paragraph has the rest: two cards and an operation become one card, the keyboard,
    and typing. Rules a browser had folded before this change open once more, so returning players
    see the line: the browser remembers the fold as `oad-24-rules-hidden-2` now and clears the old
    `oad-24-rules-hidden` (rule 52); folding them again is remembered as before.
41. **Order matters for − and ÷**: the first card picked, or the one dragged, is on the left. A
    picked card wears a small **1** or **2** in its corner (a screen reader hears *"8, picked
    first"*), and the operation picked stays pressed, beside the box and on the keypad alike. The
    picked card's lift stays still for a player who asks for reduced motion.
    Picking the first card again lets go of both; the second, just it; another card takes the
    second's place. There's no hint line and no Swap: the badges say the order, and letting go
    and picking again changes it.
42. **The result takes the second card's place**, where a dragged card was dropped. A made card
    has no corners or suit, since it was never dealt, and sits on the page's paper colour; a dealt
    card keeps its suit by where it was dealt. Hovering on a made card shows how it was made.
43. **Exact fractions.** Division keeps every digit: 8 ÷ 3 is the card **8/3**, drawn one number over
    the other, not 2.667. Some hands only solve through a fraction (3 3 8 8 is
    `8 ÷ (3 − 8 ÷ 3)`), and rounding would leave them a hair off 24. Results below zero show with a
    real minus sign. A division by a card worth 0 combines nothing and says *"You can't divide by
    0."*
44. **Each combine writes its working into the answer box**, with only the brackets it needs
    (`8 ÷ (3 − 8 ÷ 3)`), so the player watches the answer take shape. **The last card is judged as
    it's made**, with no Submit needed: its working goes through **the same answer check as a typed
    answer**, and on from there exactly as a typed answer does: the run, the board, Blitz's score,
    confetti and the site metrics. Right: *"Correct! 8 ÷ (3 − 8 ÷ 3) = 24. That starts a run."*
    Wrong: *"That comes to 20, not 24."*, with the exact value (*"8/3"*, not *"2.667"*). A wrong last
    card is a wrong answer: it leaves the run alone and costs nothing in Blitz. **Submit is greyed
    while cards are combined** *(author's decision, 2026-12-06)*: with two made cards (18 from
    6 × 3, and 6 from 6 ÷ 1) the box holds only the latest working, so Submit could only judge a
    part and fail. It comes back once typing takes over.
45. **Undo** takes back one step, and the answer box goes back to what it said before it: a
    combine, or typing that took over from combined cards (rule 46). **Start over** goes back to
    the four cards dealt, and the box to what it said before the first combine since they were
    last as dealt. They're quiet text buttons in the *"Your answer:"* heading's row, so they cost
    the page no height. Undo shows while there's a step to take back and the hand is in play;
    Start over, while cards are combined. Both let go of any picked card. A message about cards
    that have since changed (a wrong last card, a division by 0) goes with them.
46. **Typing takes over from the cards** *(author's decision, 2026-12-06: "Both of them should
    coexist seamlessly at the same time", so there's no switch between them)*. Typing in the box,
    or tapping a keypad number, bracket or ⌫, puts the cards back as dealt, with nothing picked,
    and leaves the box as it is, a combine's working included: play can start with the cards and
    finish by typing. **Undo brings the combined cards back** *(author's decision, 2026-12-06:
    both play-testers lost combines to an operation pressed with no card picked)*, with the box as
    it was, so typing loses nothing. A message about the combined cards goes when they do. Until
    something's combined, the dealt cards dim as their numbers are typed,
    as the hand always has ([rule 20](#spent-cards)); a made card never dims. Picking cards after typing combines
    them as usual, and Undo brings back what was typed. The box's placeholder says both:
    *"Type, or pick cards"*.
47. **One set of `+ − × ÷` serves both.** With a card picked they're for the cards; with none
    they type into the box (but from a card on the keyboard, see rule 40). Where there's a mouse they sit beside the answer box; on a touch screen
    they're the keypad's own four, and the keypad shows (see [The keypad](#the-keypad-on-touch-screens)).
    They're never greyed by which operation could reach 24 (see below).
48. **The server holds the cards**, as it holds the hand: a browser says only which two cards and
    which operation, so it can't make a card the hand doesn't allow. A pick, an operation, a drop,
    Undo, Start over or typing sent once the round is over, or for a card not on the table, or an
    operation that doesn't exist, changes nothing; nor does a Submit sent while cards are combined.
    In Blitz each pick, operation and drop reads the clock once, and a combine is judged at that
    time, so one arriving at 5:00 or after ends the game and counts for nothing.

> **Why combining doesn't break the never-shows-how rule:** it's still **bookkeeping, not insight.**
> A fraction card appears only once the player has divided two cards that don't go evenly, so the
> page never suggests dividing; finding that a hand needs a fraction is still theirs to find. No
> operation is ever greyed because it can't reach 24, and nothing suggests which cards to pick.
> Undo and the working in the box say what the player did, never what to do.

### Impossible

9. **Impossible** says the player thinks the hand can't make 24. It can be pressed at any point in
   the round, with or without an answer typed.
   - **Right** (the hand can't make 24): it counts like a solve and adds one to the run.
     *"Right, these four can't make 24. That's 4 in a row."*
   - **Wrong** (the hand can): the run ends. *"It could be done. Your run of 3 ends here."*
10. **A wrong call says only that the hand could be done, never how** *(author's decision,
    2026-10-29)*. The round is over, so an answer couldn't spoil this hand, but it would teach the
    method — often a fraction — and with it every hand after. The player can still look at the
    cards and work it out for themselves.
11. Without the penalty, Impossible would be a free Pass that sometimes scores, and nobody would
    ever press Pass. So a wrong call costs the run, as Pass does.
12. The solver works out each different hand's verdict once and remembers it. Ruling a hand out is
    its slowest case (about 20 ms, as it tries everything), and there are only 715 different hands,
    so remembering bounds the work however often anyone presses the button.

### The run and the board

13. **A run** is hands in a row solved or rightly called impossible. It's shown under the cards
    (*"Current run: 3"*) and in each correct answer's message (*"That's 3 in a row."*; the first is
    *"That starts a run."*). Pass and a wrong Impossible call end it, saying how long it was; a
    wrong answer doesn't.
14. **A run lasts the visit.** Leaving or reloading the page ends it, the same as Pass, so a reload
    can't be used to escape a hard hand.
15. **The board**, titled **High scores** *(author's decision, 2026-10-30; it was "Longest runs")*,
    lists the ten longest runs **this week** (resetting every Monday at 12:00 AM Pacific; weekly
    only since normal runs have no timer). One row per player, holding their best;
    longest first, and of equal runs, whoever got there first. A run goes on the board as it grows,
    so a player who leaves mid-run keeps the place they'd reached. A run that spans Monday midnight
    counts in full on the new week's list. **It folds to its title** *(author's decision, 2026-10-30)*, for
    a player who'd rather not see it while they play, and opens the same way. Open until folded; the
    browser remembers which way it was left, in `localStorage` (a preference, nothing the server
    needs). It's beside or under the game, so folding it once the page is live moves nothing in play.
16. **No two players share a name** *(author's decisions, 2026-10-29)*. The first time a browser
    gets a hand right, the server makes it a player: a random id, and **the next number in line**,
    so the first player is number 1, the next number 2, and so on. Its name is an animal picked
    from the id and its number, such as *Otter 17*. No two players ever share a number, so no two
    share a name. Opening the page, passing or a wrong call gives no number, so the numbers count
    people who've scored. The browser keeps its player, id and number together, encrypted by the
    server, so nobody can pick an id or a number, and with it someone else's name or row. Before
    their first hand right the page says *"Get a hand right and you'll get a name on the board"*;
    after, *"You play as Otter 17"*, and it marks the player's own rows *(you)*.
    - The costs: a name shows roughly how many have played before, and early players get small
      numbers. Until this, names were an animal and a four-digit number both made from the id,
      and could repeat.

    **Every player chooses their animal once** *(author's decision, 2026-12-11, OAD-40)*. Beside
    *"You play as Otter 17"*, until they've chosen, is **Choose your animal**. It opens a list of
    163 animals, in alphabetical order, and **Play as Fox 17** keeps the one picked; the
    number never changes, so names stay unique. New players can choose as soon as they have a
    name, and players from before this, who were given theirs, get the same one choice. Above the
    list, in bold, *"Once you pick an animal, you can't change it. Your number stays 17."* says so
    before they pick *(author's request, 2026-12-11)*, and once they have, the way to choose is gone.
    - **Picked, never typed.** Nothing a visitor types ever reaches another visitor's screen, so
      the board still never needs moderating. Every animal on the list is a plain word with no
      second meaning on a public page: no insults, slang or slurs, so no rat, pig or weasel, nor
      any ape, nor starfish or gerbil. A word taken off the list stops showing: whoever chose it goes back to the animal
      they started with, keeping their number, and doesn't get another choice.
    - **The starting animals never change.** A player who hasn't chosen gets theirs from the
      original list of 32 by their id, so that list is kept apart and never edited; growing the
      list to choose from renames no one.
    - **The choice is kept in the browser first**, in the encrypted player, and only then put on
      the boards: their rows on both boards, weekly and all time, go under the new name. When
      the browser doesn't say it kept it, nothing changes and the page says *"Your browser didn't
      save that, so your animal hasn't changed"*, with the list left open to try again. If it was
      kept after all, and only the reply was lost, the boards catch up the next time the page
      reads the player: on trying again, or at the next visit.
    - **Once means once.** One choice at a time each, so two quick clicks, or two tabs, make one
      choice; the other tab says *"Your animal is being chosen in another tab."* The browser's
      player is read afresh before a choice, so a choice made in another tab since wins, with
      *"You've already chosen your animal."*
    - **The site and the boards win over the browser.** The site remembers each choice until it
      restarts, and the boards' rows remember it after. So a page open since the choice, in any
      tab, puts the chosen name on either board when it scores, even a board the player wasn't
      on, and a copy of the player from before, put back, comes back under the chosen animal, and
      the browser is given that one back.
    - **The cost:** after a restart, a player on neither board who puts back a copy of their
      player from before choosing can choose again, and if they later make a board it's under
      that second choice. Until then their name shows nowhere but their own screen.
17. **What's stored:** `App_Data/twentyfour-board.json` on the live site holds this week's ten rows
    (keeping the JSON field names `Day` and `Today` for compatibility with existing live files):
    each player's id, number and name, the animal they chose if they have, their run, and when
    they reached it; no address, nothing about who they are. The name is saved so the file can be
    read by eye. Blitz's board, `App_Data/twentyfour-blitz-board.json`, holds its This week and All
    time rows the same way.
    `App_Data/twentyfour-players.txt` holds the last number given out. It's saved before a number
    is given, and **a number that can't be saved isn't given**: that browser plays on off the
    board, as a restart could otherwise give the number again. A counter that's missing,
    unreadable or put back from an older backup carries on from the highest number on the board,
    so nobody on show is ever matched; a number given since then to someone off the board could
    come round again, and the site logs an error when the file can't be read. The player has a
    storage key of its own, not the suggestion form's visitor id, so the board can't be matched to
    suggestions. A browser that can't be read, or won't keep the player it's given, still plays and
    counts its run, but stays off the board: otherwise each of its visits would go on under a new
    name. It's asked once a visit, so it uses up one number at most. A board that can't be saved (a
    full disk, say) logs a warning and keeps its runs in memory until the next restart. A board
    file that can't be read is set aside as `twentyfour-board.unreadable-<time>.json`, logged as
    an error, and the board starts empty: better than the game down for everyone.

### 24 Blitz

Five minutes from **Go** to score as many hands as you can *(issue 84; decisions the author's,
2026-11-13)*. Everything above holds unless this says otherwise: the same deal, answer check,
Impossible verdict, cards and keypad.

30. **Its own address, `/twentyfour/blitz`**, with **Normal** and **Blitz** links at the top of
    both games' rules. It's the Twenty Four page in a timed mode, so the two share their code and
    styles. A page of its own wraps it, so switching games always starts the page afresh and
    nothing carries over. The bar's **Play 24** lights up on both; on Blitz it marks the section, so
    a screen reader isn't told it's the Twenty Four page itself *(author's decision, 2026-11-16)*.
    It said only **24** until 2026-12-16, when it became **Play 24**, so a newcomer can tell it's
    a game (first-time-visitor review).
31. **Nothing is dealt before the countdown ends.** Until Go the page shows the rules, the board
    and a **Go** button (*"Press Go, and the clock starts after 3, 2, 1."*). Go starts a **3, 2, 1
    countdown**, a second each *(author's request, 2026-12-05)*, and only when it ends is the
    first hand dealt and the clock started. From Go to the end of the game the paragraph saying
    what a game scores is hidden, as the player has read it, so the hand's message fits a laptop's
    window *(author's decision, 2026-12-06: it was just below it, and the score changed for no
    reason seen)*. On a phone, where Go is at the foot of the rules, the countdown and then the
    deal bring the game's box up under the header, so the cards and keypad are on screen as the
    clock runs *(author's decision, 2026-12-06)*. The countdown's line is always in the page,
    empty until then, so a screen reader reads each number out. No hand exists on the server before then, so none can
    reach the page, hidden or not. Nothing sent during the countdown counts, and Go again doesn't
    start it over. Leaving during it counts no game. Play again counts down the same way.
32. **Five minutes on the server's clock**, from when the countdown ends and the hand is dealt, so a
    late tick costs the player nothing. It counts down in whole seconds, redrawn as each whole
    second runs out, so the last redraw is 5:00 itself; the countdown keeps time the same way. At
    5:00 the game ends on its own: the hand leaves, the answer box goes, and the page
    says *"Time's up. You scored 7."* with **Play again**. Each move reads the server's clock as
    it arrives, so a move that arrives at 5:00 or later doesn't count, even before the page has
    caught up. There's no grace period.
33. **Scoring:** +1 for a solve, +1 for a right Impossible call, −1 for a wrong one. A wrong typed
    answer costs nothing but time: try again, as in the normal game. The score **can go below
    zero**, so a wrong call always costs something.
34. **Three passes a game.** Each deals a fresh hand and scores nothing. Once they're used up, Pass
    goes grey, and the server ignores one sent anyway. Leaving the tab during a Blitz game also
    spends a pass and deals a fresh hand on return while passes remain; at 0 passes, the hand stays
    and rapid post-return solves are logged for anticheat review (OAD-33).
35. **The next hand comes at once** after a solve, a call or a pass, with a line saying how the
    last one went (*"Correct! 6 + 6 + 6 + 6 = 24. +1 point."*, *"It could be done. −1 point."*,
    *"Passed. 2 passes left."*). There's no *Deal a new hand*, and Blitz doesn't take over the
    space bar. **Confetti fires for each hand solved or rightly called impossible**, as in the
    normal game (rule 8), asked for once the next hand is dealt, so the hand is drawn whatever the
    browser does with it, and a page offline just misses it; and again at the end for a score above
    zero *(author's request, 2026-12-09; until then only at the end, as per-hand confetti falls over
    the next hand for a moment. The canvas takes no taps, so play goes on through it, and nothing
    fires for anyone who asks for reduced motion)*.
36. **It reveals no more than the normal game.** A wrong call says only that the hand could be
    done, and Pass says nothing about the hand.
37. **Its own board**, *Blitz high scores*, kept by the normal board's rules: This week and All time,
    ten rows each, one per player holding their best, and of equal scores, whoever got there
    first. Players and names are shared with the normal board, and a new player gets a number at
    their first point. The next hand is dealt before the wait for their browser to keep it, so a
    second click can't score the same hand twice; if time runs out during that wait, their score
    goes on once the browser answers. A game's score goes on **when the game ends**, at 5:00 or when the player
    leaves the page. Leaving is the same as stopping play, so it gains nothing. Only scores of 1
    or more go on. Stored in `App_Data/twentyfour-blitz-board.json` and set aside like the other
    board if it can't be read. A lost player counter carries on past the highest number on
    either board. **First place wears a ribbon** *(author's requests, 2026-12-08: a ribbon, then
    "a bit more bling")*: on both lists, This week and All time, the top row's 1 sits on a shiny blue
    medal in a ruffled dark blue rosette, with two notched tails, in the site's own blues (the
    author chose blue over gold, the same day). When the board appears a glint
    crosses the medal twice and two small sparkles twinkle three times, then go. Nothing loops,
    as the board sits beside a game against the clock, and nothing moves for anyone who asks for
    reduced motion. Drawn in CSS, as ribbon and medal characters count as emoji
    ([PRD 09](09-visual-design.md#removed-on-purpose)), so the place still reads "1" to a screen
    reader. The normal board has none.
38. **The server holds the game:** the clock, the score, the passes and the hand. Nothing a
    browser sends can stretch the time, change the score or pick the numbers. Anticheat (OAD-33)
    builds on this: see *Risks* below.
39. Blitz hands count in the combined Twenty Four totals in the site metrics, while hand timings
    and fastest solves are kept separate from normal 24 and ended games also record completed hands
    per game ([PRD 16](16-site-metrics.md)).
49. **End game**, under the clock, for a player who's had enough *(author's request, 2026-12-05)*:
    the game is over at once and scored **as if the time had run out**, counted in the metrics and
    put on the board by the same rules, with confetti for a score above zero. The page says *"Game
    over. You scored 3."* with **Play again**. One that arrives at 5:00 or after just finds the time
    up.
50. **Restart**, beside it, for a fresh start after bad hands: the game in play is dropped, and a
    new one counts down 3, 2, 1 with the clock, the score and the passes reset. **The dropped game
    is neither counted as a game in the metrics (games, best, average) nor put on the board**; the
    hands played in it still count as hands, and the restart itself is counted separately for admin
    metrics. *(Author's decision, 2026-12-06: a restarted game is thrown out; only one the player
    chooses to end, or the clock ends, counts.)* A Restart that arrives at 5:00 or after is too
    late: that game ended by the clock, and counts.
51. Both are quiet underlined buttons on the clock's line (wrapping under it on a phone), away from
    Impossible and Pass, so neither is pressed by mistake mid-hand, and they show only while a game
    is on: not before Go, during a countdown or
    after the end. Neither asks to be confirmed, which in a timed game would cost time. Sent when
    there's no game on, neither does anything.

#### Challenge a friend

*(OAD-42, 2026-12-09.)* The author's words: a button after a game, as after the daily question,
*"but see if they can beat your score"*. The daily challenge's half, and the button itself, are in
[PRD 12](12-streaks-and-sharing.md#sharing).

54. **After a game of 1 or more**, ended by the clock or by End game, **Challenge a friend** sits
    beside Play again (under it on a phone), in the site's plain button, at least 12rem wide so
    its shorter *"Link copied"* doesn't move Play again; with the words to copy by hand under it,
    it takes a row of its own. It sends *"I scored 7 in
    24 Blitz. Can you beat it?"* and a link to `/twentyfour/blitz?beat=7`. Not for 0 or less, which
    leaves nothing to beat, the board's own line; not before Go, during the countdown or while a
    game is on; and never in the normal game. Play again puts it away until the next game ends.
55. **The link carries the score** *(author's decision, 2026-12-09)*, so the friend sees it before
    Go: *"Your friend scored 7. Can you beat it?"* over *"Press Go..."*, in Blitz's blue, the
    number in a ring. It goes once the countdown starts. The link's preview in a chat says it too:
    *"Can you beat 7 in 24 Blitz?"* ([PRD 09](09-visual-design.md#the-link-preview)).
56. **After the friend's game, the result says how it went**: *"Time's up. You scored 9. You beat
    your friend's 7!"* (in blue), *"You tied your friend's 7."* or *"Your friend's 7 still
    stands."* For every game on that visit; their own button then sends their own score back. A
    screen reader hears the whole line from a status region that's **always on the Blitz page**,
    out of sight and out of the layout, empty until a game ends and emptied again at Go: the box
    the result is seen in is new at a game's end, and a live region that arrives with its words in
    it often isn't read (cold review, 2026-12-09; the score alone had the same gap before).
57. **Anyone can edit a link, so the score is only shown and compared with.** Only plain digits
    from 1 to 999 count (far above any real five minutes); anything else, a sign, a space, a point,
    another script's digits, a word, is ignored and the page is the plain Blitz page. It's read as
    text and checked by the page: a number Blazor couldn't read would otherwise stop the page. It
    never touches the game, the score, the board or the metrics.
58. The button works as the daily one does: the share menu on a touch screen, otherwise copied with
    *"Link copied"*, and told to a screen reader ([PRD 12](12-streaks-and-sharing.md#sharing),
    requirements 16 and 17). This is Blitz's competitive flair; the normal game stays plain
    *(author's decision, 2026-12-08)*.

### Showing the hand

18. The numbers are drawn as **playing cards** — corner ranks, a centre symbol, red and black
   suits — because the hand *is* a deal.
19. **Suits are decoration, assigned by position**; nothing reads them. They let **duplicates be
    told apart**, which the next rule needs: with a pair of 9s, "one is dimmed" is ambiguous, while
    "9♠ is dimmed and 9♣ isn't" is not.
20. <a id="spent-cards"></a>A card **dims once its number is typed** and **lights up again the moment
    it's deleted**. Duplicates are used left to right: typing one 9 dims the first 9 only. Once
    cards are combined, nothing dims: the cards on the table are what's left. A card picked is
    lifted and ringed in blue.

> **Why dimming doesn't break the never-shows-how rule:** it's **bookkeeping, not insight.** A dimmed card
> tells you what you've typed — nothing about how to reach 24, whether the hand is solvable, which
> operator to try, or that a fraction is needed. It saves clerical work (*"have I used both 8s?"*),
> not thinking. Hold that line: "highlight the numbers you haven't used" is bookkeeping; "grey out
> operators that can't reach 24" is insight, and belongs nowhere near this page.

Which cards are used is **worked out afresh from the typed text every time**, never stored, so it
can't fall out of step. It reads the text exactly as the answer check does, so the cards never
disagree with what the game accepts — `1` and `10` are told apart, and a number not in the hand
dims nothing.

### The keypad, on touch screens

Typing `(10 − 4) × 2` on a phone means swapping between the letter, number and symbol keyboards
for nearly every key *(visitor feedback, 2026-10-07)*. So under the answer box there are buttons,
whose `+ − × ÷` also combine picked cards ([rule 47](#combining-cards)):

```
[ 10 ][  4 ][  2 ][  2 ]     the hand, in the order dealt
[  + ][  − ][  × ][  ÷ ]
[  ( ][  ) ][    ⌫     ]
```

21. **Touch screens only.** It's hidden where the device reports a mouse, and so has a keyboard;
    a device that reports neither gets the keypad. The *"or press the space bar"* line under
    **Deal a new hand** follows the same rule the other way round — a phone has no space bar.
22. **A tap adds to the end of the answer, spaced as it would be written**: no space after `(`
    or before `)`, one everywhere else. Two numbers tapped in a row stay apart — `3 8`, not
    `38` — so the check names the real mistake (a missing symbol) rather than a number the
    player never tapped. The symbols are the rules' own `− × ÷`, which the check reads as
    `- * /`. Nothing is added past the 120-character limit.
23. **⌫ takes back one tap**: the last number or symbol, so a `10` goes in one press.
24. **A number button goes out once its number is in the answer box**, and comes back when it
    leaves, from the same reading of the text that dims the cards — so it follows typing and a
    combine's working alike. Until something's combined that's its card dimming with it; once
    cards are combined the button still goes out, so a number already in the working isn't typed
    twice, while the cards show what's left to combine. That makes
    duplicates spend left to right here as well: tapping the second 3 can fade the first 3's
    button. Harmless, as the two are the same number; for that reason the buttons are plain ink,
    not the cards' suit colours, which would make the swap look like a mistake.
25. **It only types, but for `+ − × ÷` with a card picked**, which combine the cards instead. Every
    answer goes through the same check, and the keypad knows nothing about which symbols could
    help — the same line as the cards: bookkeeping, not insight. Once a
    hand is solved every button is disabled, and a tap or ⌫ sent over the live connection anyway
    changes nothing.
26. **Tapping a button never focuses the answer box**, which would raise the phone's keyboard over
    the keypad. The box still takes typing for anyone who wants it.

### On a laptop

On a 14-inch laptop the page was 1,105px tall in an 860px window, and up to 1,634px with a full
board after a hand. Moving the board beside the game wasn't enough on its own: the narrower
column made the rules wrap onto more lines, and the answer box fell below the fold. So
*(author's decision, 2026-10-30)*:

27. **From 1100px wide, two columns**: the game on the left, the board on the right (This week
    beside All time on Blitz). Narrower than that, on phones and tablets, it's the single column as before.
28. **The rules fold under "How to play"**, except the first line and "Not every hand can make
    24", which show (the second came from players' frustration, so How to play never folds it).
    "Show less" folds them again. Each visit starts folded.
52. **Rules folds the rules away entirely**, on any screen, to the row with Normal and Blitz, for
    a player who knows them, its chevron pointing up while they show *(author's request,
    2026-12-06)*. The browser remembers which way they were left, open or folded, in
    `localStorage` like the board's fold, for both games. As the rules are above the game, the
    fold is put on by a script in the page's head, before any of the page is drawn, so the game
    doesn't jump up under the player. Until 2026-12-16 the script at the end of the page put it
    on, and the page drew before it: the rules showed open, then snapped shut, and the cards
    jumped up (first-time-visitor review). A player's own fold hides "Not every hand can make 24"
    too: they've read it. Folded, a phone has the whole game on its first screen.
60. **On a phone, a browser that has never said starts folded to the first line**
    *(first-time-visitor review, 2026-12-16)*. With the rules open, a newcomer at 375×812 had the
    cards at 850px, under the screen, and Blitz's Go at 922. At 600px wide or less (a phone, as
    elsewhere on the site) the first line shows, how to combine cards and its *New:*, and in Blitz
    what a game scores and how long it lasts, which nothing else says before Go; the rest folds,
    and Rules' chevron points down. The cards then start at 370 and Go at 574. Rules opens them
    all, and the browser remembers that, so they're open next time; folding them again is
    remembered as before. A fold the browser remembers always wins, and a browser whose storage is
    off counts as one that has never said. Tablets and laptops are unchanged. The same script in
    the page's head decides it as the page loads, so nothing moves once it's live.
29. **A finished hand is dealt from the answer box**, in place of Submit, Impossible and Pass,
    with "or press the space bar" beside it. A phone keeps its own box under the answer box.

[PRD 09](09-visual-design.md), "Fitting on one screen", has the measurements.

### Judging an answer

Checked in this order, each failure naming what went wrong:

| # | Check | Example message |
|---|---|---|
| 1 | Not empty (and at most 120 characters) | *Type an answer first.* |
| 2 | **Only allowed characters** | *'^' isn't allowed. Use your numbers with + - * / and parentheses only.* |
| 3 | No decimal points | *Decimal points aren't allowed. Use only the numbers you were dealt.* |
| 4 | **Brackets balanced**, in order | *Those parentheses don't match up.* |
| 5 | **Complete arithmetic** | *That isn't a complete answer. Check for a missing number or a stray operator.* |
| 6 | **Exactly the numbers dealt**, duplicates counted | *Use each of your numbers exactly once. You were dealt 1, 2, 3, 9, but used 12, 12.* |
| 7 | **Comes to 24** | *That comes to 15, not 24.* |

- Check 6 stops `24`, `12 + 12`, and `38 + 5 - 8 - 8` (digits glued into a new number).
- Check 4 must reject right-count-wrong-order cases like `)3 + 5(`, not just count brackets.
- **Check 7 compares to three decimal places**, because fractions don't always divide evenly: an
  answer that goes through one can land a hair off 24 and must still count — the same rounding
  teaser answers use ([PRD 02](02-answer-evaluation.md)).

## Non-goals

- A run that carries over between visits: the board keeps a player's best, never a run in progress
- Typing your own name on the board. Players choose their animal from a list, once (16), and
  never type one, so the board needs no moderating
- A timer, or any other pressure, in the normal game. **24 Blitz is the timed exception**, a mode
  of its own at its own address, so the normal game stays unhurried
- Choosing a difficulty, or curating which hands appear
- Revealing solutions anywhere, including on Pass and a wrong Impossible call

## Risks

- **A script can play.** Twenty Four is easy for a program to solve, so a script driving a browser
  could put any run it likes on the board, and nothing here stops it. That's a problem for when
  someone actually does it *(author's decision, 2026-10-30)*. Until then, a row that shouldn't be
  there can be taken off by hand: stop the site from writing over the edit by restarting it
  straight after.
  - **A shadow ban was built and taken out (2026-10-29 to 30).** Three typed answers in a row
    under 2 seconds, timed on the server, kept a player off everyone else's board without telling
    them. A cold review found what to get right if it comes back:
    - **Count per run, typed answers only.** Counted across a whole visit, with one-click
      Impossible calls included, it caught strong players who pass hard hands and snap up easy
      ones. A Pass ends the run anyway, so a per-run count gives a script nothing.
    - **Make the hiding last as long as the ban.** The banned player's own rows were kept in
      memory, so every restart, including the one that applies a hand edit, showed them they were
      banned.
    - **Keep evidence and a way back.** The list held only ids; names and the answer times lived
      in a log that Fly doesn't keep for long, and an unban was undone at the player's next fast
      visit. A "cleared" list would make an unban stick.
    - **It's hidden only from people who don't look.** A private window shows the real board,
      and a script can check that way and start again under a new name. Consider hiding just the
      run rather than banning the player, or being open about the rule.
- **Anticheat (OAD-33):**
  - **Per-game Blitz replay recording:** every held Blitz game (and clean high scores for baseline
    calibration) records per-hand timings, structural difficulty tier (715-hand classifier in
    `Models/TwentyFourDifficulty.cs`: Easy, Medium, Hard, ObviousImpossible, DeceptiveImpossible),
    route count, whether a fraction was required, move, card-combining vs typing, wrong attempts,
    server-side paste jumps, tab leaves, post-tab-leave solve time, and winning answer into
    `App_Data/twentyfour-blitz-games.json` (`Services/BlitzReviewStore.cs`).
  - **Shadow-holding scores (not players):** suspicious Blitz scores (`Models/BlitzAnticheat.cs`)
    stay off the public Blitz board while still displaying normally to that player on their own
    board view (`TwentyFourBoard.BlitzThisWeekFor` / `BlitzAllTimeFor`), persisted on disk across
    restarts. Exact thresholds live in private server config (`Anticheat__*`, `Services/AnticheatOptions.cs`).
  - **Signals:** hidden decoy honeypot hand (visually hidden, `aria-hidden="true"`, `inert`,
    `tabindex="-1"`, solvable and distinct from the real hand; honeypot runs are also excluded from
    OAD-45 fastest-solve and Blitz game metrics), server-side empty-to-expression paste-jump
    detection, overall and hard-hand median speed, hard-vs-easy timing flatness (catches fixed-delay
    bots), fast deceptive-impossible calls with 0 wrong tries, and tab-leave handling (spends a pass
    and swaps the hand while passes remain; at 0 passes, keeps the hand and flags rapid post-return
    solves).
  - **Weekly scoreboards (Monday 12:00 AM Pacific reset):** normal 24 runs have no timer, so the
    normal board shows only this week's top 10 and resets every Monday at 12:00 AM Pacific. Blitz
    shows both This week (resetting Monday at 12:00 AM Pacific) and All time.
  - **One-writer-per-file admin review:** `deploy/pull-live-data.sh` pulls
    `twentyfour-blitz-games.json` down to the author's Mac for review in `/admin`
    (`Components/BlitzReviewPanel.razor`). Approve/Reject rulings (for both held games and clean
    high-scoring replays) and trusted-player overrides are written locally to
    `twentyfour-blitz-decisions.json` (`Services/BlitzDecisionStore.cs`) and uploaded with
    `deploy/publish-decisions.sh`; on restart the live site promotes approved scores onto
    `twentyfour-blitz-board.json` with their original timestamps and removes any rejected clean or
    previously promoted scores back into shadow-held state (restoring any earlier clean recorded
    score for that player).
  - **What is avoided:** no IP bans (schools share addresses), no outright player bans, and no
    secret thresholds committed to the public repository.
- **Keys typed in the instant after a solve can land in the next hand's box.** Blitz deals the
  next hand into the same box at once, so what's typed before the new hand reaches the browser
  goes with it. It takes typing within one round trip, and the player just clears it.
- **A wrong call is a hint.** "It could be done" tells the player the hand they gave up on was
  possible. That's the trade the author chose: the run is the price of finding out.
- **Undo makes trying cheap.** With cards a player can combine, look, undo and try again far
  faster than retyping. That was always allowed (a wrong answer costs nothing), so it changes no
  rule, but in Blitz it makes a hand quicker to brute-force by hand than by typing.
- **Dragging is checked in Chrome only, and not with a hand on the mouse.** The browser check fired
  real drag events at the cards in Chrome (the drop picked both, dragged card first, with
  dragover's and drop's defaults prevented); the automation's own mouse can't start a native drag.
  Some browsers won't drag a button (Firefox has long refused to), and touch screens are unreliable
  at it, which is why tapping and the keyboard always work. A small script gives Firefox's drag the
  data it needs to start, and stops `/` opening its quick find from a card.
- **A friend's score can be made up.** Anyone can change `?beat=7` to `?beat=900`. It's a
  friendly challenge: the number is only shown and compared with, and checked to be a whole number
  from 1 to 999 before it's drawn, so the page never echoes anything else from its address (which
  also keeps PRD 11's page compression safe).
- **A click in the first moment after a page shows does nothing**, on every page of the site. The
  page the browser shows first is plain HTML; its buttons work only once the live connection has
  started, which took 40 to 150 ms on the local machine (2026-12-16) and about a second for the
  first-time visitor on the live site, whose first click on Report an issue was dropped. On this
  page that's a card or an operation picked too soon. Blazor drops such clicks rather than holding
  them, and there's no clean fix: replaying them means matching each to a button the live page
  draws afresh, and greying everything out until then would be one more thing that changes as the
  page loads. Left as it is; the hand, at least, no longer changes under the player (rule 59).
- **A sealed hand can be sent back.** The hand carried from the server's copy of the page to the
  live one (rule 59) can't be forged, but a browser could send back one from an earlier visit, to
  get a hand it has seen before. It gains one hand at most: the run starts at 0 on every visit, and
  every hand after it is dealt fresh.
- **A restart drops a game from the metrics**, by the author's choice: a player who restarts
  their bad games leaves only the better ones counted, so the average reads high. The board can't
  gain from it, since a dropped game loses its score.

## Acceptance criteria

- [x] Dealing does **not** screen for solvability — impossible hands still appear — and never
      invokes the solver (20k deals stay well under a second)
- [x] The solver is right about all 715 different hands: 149 can't make 24, and every answer it
      finds for the other 566 passes the answer check
- [x] Hands are four cards within 1–10, every value turns up (10 included), and duplicates occur —
      checked against the rule itself rather than the code's own constants
- [x] Illegal operators and decimal points are rejected by name; unbalanced brackets are rejected,
      including right-count-wrong-order; incomplete expressions are reported as malformed, exactly
- [x] Expressions not using exactly the dealt numbers are rejected, counting each card: a number
      used twice when dealt once fails even when every number used was dealt
- [x] An answer at exactly the 120-character limit is judged; one character more is too long
- [x] An answer that goes through a fraction and lands a hair off 24 is accepted; near-misses are
      not — 24.1 included, about the closest four cards can come
- [x] A wrong total reports the value actually reached
- [x] Pass reveals nothing and moves straight to a new hand
- [x] Cards dim as their number is typed and **relight when erased**; duplicates spend left to
      right (one 9 typed dims one 9, not both)
- [x] `1` and `10` dim the right card; a number not in the hand dims none
- [x] A solved or called hand shows **all four cards lit** — dimming the whole hand under the
      confetti reads as a loss
- [x] Correct answers fire confetti and lock the round
- [x] Nothing in the UI or the error messages reveals that fractions are viable
- [x] The one on-page example is an easy base case, and uses no hand from the teaser bank
- [x] The rules say not every hand can make 24, and never mention fractions —
      `TwentyFourPageTests`, both halves mutation-verified

### Impossible, the run and the board — each mutation-verified

- [x] A right call says so and adds one to the run; a wrong one says only "It could be done", ends
      the run, and shows no answer anywhere on the page
- [x] Pass ends the run and still says nothing about the hand; a wrong answer leaves the run alone
- [x] After a call the round is over on the server too: a forced Impossible, Pass or tap changes
      nothing, and the space bar deals as after a solve
- [x] Enter submits on a hand that Pass dealt
- [x] Each hand's verdict is worked out once, whatever order its cards are in, and a hand one card
      different gets its own
- [x] A new player gets the next number at their first hand right, not for opening the page,
      passing or a wrong call, and keeps it; a returning one keeps theirs and uses no number; one
      who scores before their browser answers gets a name once it does, and no new player is made
      while it's answering; a stored player with no number or no id counts as none; a browser that
      stores nothing, or won't keep its player, plays on off the board, using one number at most
- [x] The board: one row per player holding their best, longest first, ties to whoever got there
      first, ten rows, weekly list empty from Monday 12:00 AM Pacific, Blitz all time kept
- [x] The board names each player and marks the viewer's own row; an empty board says how to get on
- [x] The board survives a restart, isn't rewritten when nothing changed, stores each player's id,
      number and name and nothing else about them, and keeps counting in memory when it can't be
      saved
- [x] Numbers go in order and carry on after a restart; a missing, older or unreadable counter
      carries on past the highest number on the board, and an unreadable one is logged; a number
      that can't be saved isn't given out, nor used up
- [x] A name is the animal from the id and the number, and every starting animal turns up; the
      starting list never changes
- [x] A player chooses their animal once, from the list, new or returning; the number stays; their
      rows on both boards follow, and survive a restart; an animal not on the list, in any
      spelling but its own, isn't kept, even if the page is sent one; one taken off the list goes
      back to the starting animal
- [x] Once means once: no way to choose shows after choosing; one choice at a time, so a second
      click while saving, or a second tab, makes none; another tab's earlier choice wins; a copy
      of the player from before comes back under the chosen animal when the site or either board
      knows it, and the browser gets it back; a page open since the choice puts the chosen name
      on either board, the normal game's or Blitz's, even one the player wasn't on
- [x] A choice the browser won't keep changes nothing, says so, and can be made again; one whose
      reply was lost reaches the boards on trying again or at the next visit; a browser that has
      another player by then isn't written over; Cancel chooses nothing; Blitz's page offers the
      same choice
- [x] Boards and players saved before choosing existed read with every name as it was
- [x] Impossible calls count the player in the site metrics, right and wrong kept apart; the
      report adds them up and the weekly email lists them

### Review fixes, 2026-10-29 — each mutation-verified

- [x] Deal a new hand sent while a hand is in play deals nothing
- [x] A browser that reads but won't save its id plays on, off the board
- [x] An unreadable board file is set aside, logged, and the game goes on with an empty board
- [x] A remembered verdict belongs to all four cards: pairs one card apart, lowest or highest,
      keep their own

### The keypad — `TwentyFourPageTests`, each mutation-verified

- [x] The number buttons are the hand in the order dealt, then the six symbols and ⌫
- [x] Tapped answers read as written — `(10 − 4) × 2 × 2`, `8 × 3 ÷ 2 × 2` — and are judged
      correct like typed ones
- [x] Two numbers tapped in a row stay apart, and the check calls it incomplete
- [x] ⌫ takes back one tap — `10` in one press — and is disabled on an empty box
- [x] A number button goes out with its card and comes back on ⌫; duplicates spend left to right;
      typed text disables them too
- [x] After a solve every button is disabled, and a forced tap or ⌫ leaves the answer alone
- [x] A tap that would pass 120 characters adds nothing; the one that reaches exactly 120 is kept

### The laptop layout — `TwentyFourPageTests` and `ChallengeLayoutTests`, each mutation-verified

- [x] Folded, the rules still show the first line and "Not every hand can make 24"; exactly the
      other three fold
- [x] How to play opens them and Show less folds them, with `aria-expanded` to match, and names
      every paragraph it opens in `aria-controls`
- [x] Once a hand is over, the answer box holds Deal a new hand and the space-bar line, and marks
      the three buttons for hiding; the phone's box is still there; dealing from it starts a hand
- [x] The banner, the rules and the board are the page's own children, for the grid to place
- [x] The page widens for two columns at both its addresses, `/twentyfour` and `/questions`, and
      after "Skip to content" adds `#oad-main`
- [x] By hand, in Chrome: after a hand, clicking High scores and then pressing space deals; Tab to
      How to play and space opens it (`twentyfour.js`, which the tests can't reach)
- [x] The board folds to its title and opens again, with `aria-expanded` to match, and tells the
      browser each time; a browser that folded it last time starts folded; one whose storage
      fails starts open and still folds it
- [x] Rules folds the rules to the games' row, which stays, and opens them again, with
      `aria-expanded` and `aria-controls`, and tells the browser each time; folded last time,
      they start folded; storage failing, they show and still fold
- [x] By hand, in Chrome (2026-12-06): folded at 1280×860 the game moves up 134px; after a reload
      it's at the same place as the page loads and once it's live, so nothing jumps; Blitz opens
      folded too; on a phone, folded, the cards, keypad and Submit all fit the first screen
      (Submit ending at 751 of 812); opening them again forgets the fold. *This check looked once
      the page had loaded: while it was still loading, the rules were open (the game at 363, not
      229). Found by the first-time-visitor review and fixed on 2026-12-16; see below.*

### The page as it loads, and phones (first-time-visitor review, 2026-12-16), each mutation-verified

`TwentyFourPageTests`, `TwentyFourBlitzPageTests`, `ChallengeLayoutTests`, `ContactPageTests`; 33
deliberate breaks, 32 caught and every new test failing under at least one. The one that got through
tells the browser "folded" for any fold but Shown after Rules is pressed, which is the same thing:
pressed, the rules are only ever shown or folded.

- [x] The live page plays the hand the page was first drawn with: the one on the table, the one
      Report an issue names, and the one a solve is judged by (rule 59)
- [x] A hand carried over that's three or five cards, or has a 0 or an 11, is dealt afresh
- [x] Blitz leaves nothing in the page before Go, not even an empty hand
- [x] The fold a browser left is put on by a script in the page's head, ahead of the
      stylesheets: folded when it says folded; on a phone (600px), folded to the first line
      unless it says open
- [x] The head script, the stylesheet and `twentyfour.js` name the same classes and the same
      storage, Rules keeps open as well as folded, and the script at the end of the page no
      longer puts the fold on
- [x] Folded to the first line, the live page keeps it (`aria-expanded` false, the first line
      showing); Rules opens them all and tells the browser, and folds them again; Blitz keeps
      what a game scores; the stylesheet hides everything else in the rules, by the page's class
      and by the root's, and points the chevron down
- [x] The bar says **Play 24**, lit on both games
- [x] By hand, in Chrome, watching each load from its first styled moment (2026-12-16): the hand
      never changed over 5 loads (it had on 3 of 3); a fold left folded is folded throughout
      (229 at 1280×860, where it had been 363 while loading); at 375×812 a new browser's cards
      start at 370 and Blitz's Go at 574, with nothing moving once live; Rules then opens them
      (cards at 850, remembered open), folds them (245, remembered folded) and opens them again;
      laptops unchanged (cards 382, Go 507 at 1280×860), as is a 768×1024 tablet (600); the bar
      stays one row from 901 to 1440px, with OAD-44's How to play in it too

**By hand, in a phone-sized browser with touch:** the keypad shows and the space-bar line doesn't;
with a mouse it's the other way round; tapping keys never brings up the keyboard; quick double
taps don't zoom the page.

### Combining cards (`CombinedHandTests`, `TwentyFourCardsPageTests`), each mutation-verified

- [x] Fractions stay exact and in lowest terms, the sign on top, printed as a card shows them
      (*8/3*, *−5*) and said as a screen reader should (*"8 over 3"*)
- [x] Two cards and an operation make one card in the second's place, first on the left; 3 3 8 8
      reaches exactly 24 through 8/3 and 1/3, where rounding would miss
- [x] Every one of the 715 different hands: combining reaches 24 exactly when the solver says it
      can, and each 24's working passes the answer check; every working, read by the check's own
      arithmetic, comes to its card's value, so no bracket that's needed is left out
- [x] Cards and the answer box are both always there, with no switch: a combine writes its working
      into the box; typing in it, or a keypad number, bracket or ⌫, puts the dealt cards back with
      nothing picked and keeps what's in the box; dealt cards dim with typing only until something's
      combined; the box says *"Type, or pick cards"*
- [x] `+ − × ÷` with nothing picked type into the box, and with a card picked are for the cards,
      the keypad's four too, shown pressed on both; combining after typing and then Undo brings
      back what was typed; typing over combined cards and then Undo brings the cards back; Submit
      is greyed while cards are combined, and refused if sent
- [x] Start over goes back to the box as it was before the first combine since the cards were
      last as dealt, after any number of combines and after typing; a new hand starts afresh
- [x] The first line says how to combine, by drag or tap, in both games and through a Blitz game;
      it starts *New:* until 23:59 on January 4 in California and not from midnight; How to play
      adds the keyboard and that typing works too (`TwentyFourPageTests`,
      `TwentyFourBlitzPageTests`, each mutation-verified on 2026-12-08)
- [x] By hand, in Chrome (2026-12-08): at 1280×860 the first line is two lines; in a Blitz game
      with a message showing, the message ends at 822 and the answer box at 842, as before; a fold
      remembered under the old name opens once and the old name is cleared; folding again is
      remembered under the new one and folds as the page loads. At 375×812 the line is four lines,
      one more than before, with no sideways scroll
- [x] Card, card, operation and card, operation, card both combine; drag picks the dragged card
      first; a drop on itself or with nothing dragged picks nothing; cards can't be dragged once
      the hand is over; picking again lets go; picked cards wear 1 and 2 in the order picked
- [x] The last card is judged by the answer check: right counts like a typed solve (message, run,
      confetti, metrics); wrong says what it comes to exactly and leaves the run alone
- [x] A division by 0 says so and combines nothing; Undo and Start over show only once something's
      combined and while the hand is in play, put the box back as it was, let go of any picked
      card, and take a stale message with them
- [x] The keyboard: + - * / x pick the operation, from a card or an operation button; from a card
      with nothing picked, that card is picked first, so the made card plays on; Backspace undoes,
      Escape lets go, and the new card gets the focus without the page scrolling; when Undo or
      Start over goes, the first card gets it, and when End game goes, Play again; a screen reader
      hears which card is picked first
- [x] On the server: once solved, nothing changes the cards or the box, typing sent anyway
      included; a card not on the table (a key from one included) or an unknown operation changes
      nothing; a new hand starts the cards afresh
- [x] A call puts the four dealt cards back, with nothing made from them, no fraction, anywhere
- [x] In Blitz: combined cards score and deal the next hand at once, a wrong last card costs
      nothing, and a pick at 5:00 ends the game and counts for nothing
- [x] By hand, in Chrome, at 1280×860 and at phone width with touch (2026-12-06), first with a
      Cards | Type switch and then again with the two together: picking by click and tap,
      card-operation-card, fractions (*9/10*, *1/4*, *3/2*, *7/10*, *3/10*), a wrong last card
      (*"That comes to 81/10, not 24."*), Undo by button and Backspace, Start over, solves by cards
      (*"Correct! (9 − 1) × 6 ÷ 2 = 24."*), a right Impossible putting the dealt cards back, and the
      keyboard (Tab, Enter, x). Together: each combine's working goes into the box (*9 ÷ 6*,
      *6 ÷ 4*, *8 + 4*), typing after one puts the cards back and dims the numbers typed, the
      keypad's ÷ and + combine picked cards on a phone, and neither a pick nor a combine scrolls the
      page. Drag checked by firing real drag events (see *Risks*). Both games fit 860px, with
      Undo and Start over showing: Blitz's answer box ends at 857.

### 24 Blitz (`BlitzGameTests`, `TwentyFourBlitzPageTests`, `TwentyFourBoardTests`), each mutation-verified

- [x] Its own address, `/twentyfour/blitz`, is the Twenty Four page in its timed mode; each game
      links to the other and marks itself; the page widens for two columns like the normal one;
      the bar's 24 lights up there as the section, not the page (`ChallengeLayoutTests`)
- [x] Before Go no hand is dealt: no cards, keypad or answer box, nothing for *Report an issue*,
      no clock, and Submit, Impossible, Pass or a tap sent anyway do nothing
- [x] Go deals the first hand and starts five minutes from Go, not from opening the page; the clock
      counts down each second; a second Go mid-game changes nothing; Play again starts afresh
- [x] At 5:00 the game ends on its own; a move arriving at 5:00 exactly or after doesn't count,
      even before the clock has said; anything sent after the end changes nothing
- [x] +1 for a solve or a right call, −1 for a wrong call, below zero allowed; a wrong typed answer
      costs nothing and keeps the hand; the next hand comes at once
- [x] Three passes, each a fresh hand for nothing; then Pass goes out and a forced one deals nothing;
      neither Pass nor a wrong call shows anything of the hand
- [x] A game's score goes on the Blitz board when it ends, or when the player leaves, and never on
      the runs board; a normal run never goes on the Blitz board; each page shows its own board
- [x] A score of 0 or less stays off; a new player gets a number at their first point
- [x] First place on each Blitz list, This week and All time, wears the ribbon, and only first place;
      the place still reads "1", from the medal, and the drawn parts are hidden from screen
      readers; the normal board has none (`First_place_on_each_Blitz_list_wears_a_ribbon`,
      `The_normal_board_has_no_ribbon`); the glint runs twice and the sparkles three times, never
      on a loop, and neither for reduced motion
      (`The_ribbons_glint_and_sparkles_run_a_few_times_and_never_for_reduced_motion`). Its look
      is CSS, checked by hand at 1024px with rows put on the page for the picture, the local board
      being empty: on white and on the player's own blue row, at rest and held mid-shine
- [x] The Blitz board keeps its own file by the same rules, survives a restart, is set aside on its
      own when unreadable, and a lost counter goes on past the highest number on either board
- [x] The rules say what a game scores and how long it lasts, never fold that away, and still say
      nothing about fractions
- [x] Confetti fires for each hand solved or rightly called, not for a wrong answer, a wrong call
      or a pass, and again at the end for a score above zero (none for a game's end on 0); asked
      for after the next hand is dealt; a confetti call that fails breaks nothing; "Time's up"
      shows without waiting for it; Blitz hands count in the site metrics *(per-hand confetti from
      2026-12-09, each mutation-verified)*
- [x] A new player's first point deals the next hand before their browser has saved them, so a
      second Submit scores nothing more; time running out during that save still puts the score on
- [x] The ticker follows the clock's whole seconds: a late tick sets the next for when the clock
      next changes
- [x] By hand, in a browser, at 1280px and at phone width with touch: nothing in the page before
      Go, the clock counting on its own, a typed and a tapped solve, a pass, a wrong call, and the
      game ending at 5:00 with the score on the Blitz board

### Blitz's countdown, End game and Restart (`TwentyFourBlitzPageTests`), each mutation-verified

- [x] Go counts 3, 2, 1 with nothing dealt, no clock and nothing for *Report an issue*, then deals
      and starts 5:00 on the same ticker; a late tick waits for the next whole second, and the five
      minutes run from when the hand is dealt
- [x] Nothing sent during the countdown counts, Go again doesn't start it over, and leaving during
      it counts no game
- [x] End game ends it now, scored as if the time had run out: *"Game over"*, Play again, on the
      board, counted, confetti above zero; a score of 0 or less is counted but stays off; one
      arriving at 5:00 finds the time up; Play again after it counts down to a game that can end
      by the clock
- [x] Restart drops the game, uncounted and off the board, its hands still counted, and counts down
      to a fresh 5:00 with the score and passes reset; leaving during that countdown counts
      neither game; one arriving at 5:00 is too late and the game counts
- [x] Restart and End game show only while a game is on, and sent at any other time do nothing
- [x] What a game scores shows before Go and after a game, never from Go to the end; each countdown
      and its deal ask the page to bring the game up; the countdown's line is on the page, empty,
      before Go; a tick already on its way when the page goes starts nothing
- [x] By hand, in Chrome, at 1280×860 and at phone width with touch (2026-12-06): Go counting 3,
      2, 1 a second each with no card in the page, then 5:00; a solve by cards scoring +1 with the
      next hand at once; End game (*"Game over. You scored 1."*, on the Blitz board); Play again
      counting down; Restart counting down to a fresh 5:00, score 0, 3 passes. With a game on and
      a two-line message showing, the message ends at 822px and the answer box at 842px of an
      860px window. On a phone, Go from the foot of the rules leaves the cards just under the
      header, with the keypad ending at 590px and Submit at 650px of 812. A picked operation shows
      blue on the laptop's buttons and the phone's keypad.
- [x] Played by a fresh agent for feel, at both sizes (2026-12-06), and reviewed cold by another;
      what they found is fixed above, or is the rules (no solution ever shown)

### Challenge a friend (`FriendChallengeTests`, `ShareButtonTests`, `BlitzChallengeTests`), each mutation-verified

- [x] After a game of 1 or more, ended by the clock or End game, the button beside Play again
      sends the score in the words and the link; none for 0 or below, before Go, in the countdown,
      while playing, after Play again, or in the normal game
- [x] `?beat=7` shows the friend's score before Go, gone once the countdown starts; letters, 0,
      1000, a sign, a point, a script tag, another key or none is the plain page; the result says
      beaten (in blue), tied or still stands, read out with the score; the friend can send their
      own back; a score to beat never reaches the board or the metrics
- [x] The parse takes 1 to 999 in plain digits only, and every score a challenge sends reads back
      from its own link; the verdict's three cases
- [x] The button: a real `type="button"` carrying the words and the absolute link, handed to the
      script once; *"Link copied"* on the button and to a screen reader for four seconds, a second
      press heard again and not cut short by the first one's timer; *"Couldn't copy"* with the
      words and link to copy by hand, and a later copy that works saying so; a share menu's outcome
      changing nothing; a missing script breaking nothing; every page loads the script, which uses
      a share menu only on a touch screen and copies otherwise, in that order
- [x] Cold review (2026-12-09), fixed and each mutation-verified: the result read out from a region
      on the page before any result, emptied for the next game, said once (the visible line has no
      role of its own), with the verdict and the right opening words; by hand at 1280×860, Play
      again stayed at the same place as the button said *"Link copied"* (both 192px), and with
      copying refused the button and the words took their own row; at 375×812 the two buttons
      stack, nothing scrolls sideways, and the region held each game's result in turn
- [x] By hand on the local site (2026-12-09): at 1280×860, `?beat=1` showed *"Your friend scored
      1"* before Go; two solves and End game gave *"You beat your friend's 1!"* with Challenge a
      friend beside Play again, which copied *"I scored 2 in 24 Blitz. Can you beat it?"* and
      `?beat=2`. At 375×812 with touch, `?beat=3`, one solve: *"Your friend's 3 still stands."*,
      the buttons stacked, no sideways scroll; a stand-in share menu got the words and the link
      separately, a cancel said nothing, and a refusal fell back to copying. The server's HTML for
      `?beat=` letters, 0, 1000, −3, 7.5, a script tag and an Arabic 7 has no friend's line

## Implementation notes

`Models/TwentyFourGame.cs` holds dealing, the solver and `Check`; `Components/Pages/TwentyFour.razor`
is the page. The arithmetic and its rounding are shared with teaser answers in
`Models/Arithmetic.cs` ([PRD 02](02-answer-evaluation.md) says why).

- **`TwentyFourGame.HasSolution`** is Impossible's verdict and the solver's only use on the page,
  remembered per hand. `FindSolution` stays off the page: the tests feed every solution it finds
  back through `Check`, so the two can't disagree about what a valid answer is. Before showing
  anything it finds, re-read [the Pass rule](#pass-rule) and requirement 10.
- **`Models/RunBoard.cs`** holds the board's rules, **`Services/Scoreboard.cs`** one board's two
  lists and its file, **`Services/TwentyFourBoard.cs`** both boards (runs and Blitz) and the
  player numbers, **`Models/PlayerName.cs`** the player and their name, and
  **`Services/TwentyFourPlayerStorage.cs`** the browser's player (`oad-24-player`). A browser
  holding an id from before numbers (2026-10-29) reads as having none.
- The boards live only on the live site: nothing copies them down or up, and admin doesn't show them.
- **Combining cards**: **`Models/Fraction.cs`** is an exact fraction, and
  **`Models/CombinedHand.cs`** the cards on the table, combine, undo and start over, each card
  carrying its working with only the brackets it needs. The page judges the last card's working
  with `TwentyFourGame.Check`, the one check. The combined hand is rebuilt whenever the hand on the
  table changes, so the two can't fall out of step. Undo's steps are whole moments, the cards
  (`CombinedHand.Save` and `Restore`) and the box together, so a combine and typing over combined
  cards undo alike. `wwwroot/js/twentyfour.js` helps Firefox drag, with a data type of its own so
  a card dropped on the answer box types nothing; stops `/` opening its quick find from a card or
  an operation button; brings Blitz's game box up on a phone (`scrollToGame`); and remembers
  Rules, open or folded (`setRulesHidden`: `yes` or `no` under `oad-24-rules-hidden-2`, renamed
  from `oad-24-rules-hidden` on 2026-12-08 so old folds open once, rule 53). The fold is put on by
  the inline script in `App.razor`'s head, before the page is drawn: the `oad-24-rules-hidden`
  class on the page's root for a fold left folded, or `oad-24-rules-first` on a phone that has
  never said (rule 60). The stylesheet folds by those until the page is live, and the page reads
  them back (`rulesFold`) to draw the same. The *New:* tag's last day is `CombiningNewUntil` in
  `TwentyFour.razor`; the tag and it can go after January 5.
- **The first hand** goes from the server's copy of the page to the live one through
  `PersistentComponentState`, under `TwentyFour.DealtHandKey` (rule 59). The framework seals it
  with the site's data-protection keys.
- **24 Blitz** is `TwentyFour.razor` with `Blitz` set, by `Components/Pages/TwentyFourBlitz.razor`
  at `/twentyfour/blitz`. **`Models/BlitzGame.cs`** holds a game's rules: the clock, the score and
  the passes. The page reads the time from `TimeProvider` (registered in `Program.cs`), so the
  tests drive the clock and its one-second ticker by hand (`ManualClock`).
- **Challenge a friend**: `TwentyFourBlitz.razor` reads `?beat=` as text
  (`[SupplyParameterFromQuery]`) and passes `FriendChallenge.ScoreToBeat` of it to the page's
  `ScoreToBeat` parameter. `Models/FriendChallenge.cs` holds the words, `BlitzPath`, the parse and
  the verdict; `ResultSaid` in `TwentyFour.razor` is the line read out from `.tf-result-said`; `Components/ShareButton.razor` and `wwwroot/js/share.js` are the button, shared with
  the daily challenge ([PRD 12](12-streaks-and-sharing.md#implementation-notes)).
