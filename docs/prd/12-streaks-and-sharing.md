# PRD 12 — Streaks & sharing

**Status:** Streaks: Spec of record (built 2026-12-06, OAD-37) · Sharing: Proposed · **Priority: P2 — post-launch retention**

## In plain terms

Nothing brought a solver back tomorrow except memory: the countdown says *when* to return but
gives no reason to care. For daily puzzle games, two things reliably help: a **streak** (days in a
row played, a personal record you don't want to break) and a **share button** that copies a short,
spoiler-free result (the loop that made Wordle spread).

**The streak is built.** Send an answer to the Challenge of the day, right or wrong, and the day
counts: trying is what keeps a streak going, so a hard puzzle never breaks one. Under the answer
box a line says so, for example *"Streak kept: 6 days in a row."* Solve it and the Correct dialog
says *"6 days in a row. Your best is 9."*, and the same line stays on the page once the dialog is
closed.

Beside the line is **a week of marks**, the last seven days: a green circle with a check for a day
solved, a hollow circle for a day tried, a faint dot for a day with no answer. So a solve still
stands out from a try. A day solved by its **first answer** gets a gold star instead, which pops in
with a glint, and the dialog shows a gold *"First try!"* badge.

It needs no account: your browser keeps it, encrypted, the way the site already keeps small
things. Clearing the browser, or using another one, starts afresh. That's the honest cost of
having no logins, so nothing on the page calls a streak permanent.

**The share button is not built yet** (see [Sharing](#sharing), below).

## Goals

- Give returning solvers a visible, personal reason to come back.
- Reward showing up, not only succeeding, and still let a solve stand out.
- Give solvers a one-tap way to share a result that spoils nothing.
- Keep the no-accounts principle intact.

## Non-goals

- Leaderboards, or comparing streaks between people
- Accounts, or syncing a streak across devices
- Punishing a missed day beyond starting the count again
- Showing the streak before the day's first answer, or reminding anyone to keep it up: a streak
  should never read as a duty ([Risks](#risks)). Emails don't mention it either
  ([PRD 15](15-email-subscriptions.md)).

## Streaks

### Requirements

1. Each browser keeps its **current run** of days played, its **longest run**, its **days
   played**, its **days solved** (not shown yet: kept for the share button), and **which of the
   last seven days it tried, which it solved and which it solved at the first try**.
2. **Any answer sent plays the day, right or wrong** *(author's decision, 2026-12-07)*. One answer
   to that day's Challenge of the day is enough; a right one also marks the day solved. Nothing
   else counts: not yesterday's puzzle, not Twenty Four. Since the archive went
   ([PRD 04](04-archive-and-discovery.md)) the daily challenge is the only teaser there is, but
   the rule stays explicit so a future archive can't quietly inflate streaks.
3. **The day is the puzzle's, in Pacific Time:** the day the home page chose it for, passed to the
   page with it, so the puzzle and its day come from one reading of the clock. A day after the
   last one played adds one; any later day starts the run again at one, and the longest run
   stays. A puzzle counts for its own day however late it's answered on the page it was opened on:
   just after midnight, or the next morning in a tab left open overnight (see Decisions).
4. **Once a day.** More answers the same day add no day; the first right one marks it solved, once.
   Solving again is intended ([PRD 01](01-daily-challenge.md)) and still gets the whole
   celebration, with the streak, but counts nothing more. A day *before* the last one played (a
   page left open overnight, answered after another tab played the next day's, or a clock that
   went back) changes the run not at all; a right answer there still marks that day solved if it
   was tried and is in the week.
5. **The lines.** Under the answer box once an answer is sent and the puzzle isn't solved; in the
   Correct dialog under *"Solved in N attempts"*, and again at the top of the countdown block that
   stays once the dialog is closed:

   | When | Under the box, before a solve | After a solve |
   |---|---|---|
   | The first day ever | *That's day one. Come back tomorrow and that's a streak.* | *Your first one solved! Come back tomorrow and that's a streak.* |
   | Two or more days in a row, behind the best | *Streak kept: 6 days in a row.* | *6 days in a row. Your best is 9.* |
   | Two or more days in a row, at the best | *Streak kept: 9 days in a row.* | *9 days in a row, your best yet!* |
   | Back after a gap, with a best run of 2 or more | *Welcome back! That's 23 days played.* | *Welcome back! That's 23 days played. Your best run is 9 days in a row.* |
   | Back after a gap, never 2 in a row | *Welcome back! That's 2 days played.* | *Welcome back! That's 2 days played. Come back tomorrow and that's a streak.* |

   A first day gets a welcome, not "1 day in a row", and a run that starts again is welcomed back
   with the days played so far, never "0 solved", and no word about the day missed. Once solved,
   the line moves from under the box to the dialog. Numbers have thousands separators. No
   em-dashes or emoji ([PRD 09](09-visual-design.md#removed-on-purpose)): the proposal's example
   had a flame emoji, and it went.

   **A solve at the first try** *(author's request for "a bit more bling", 2026-12-07)* also gets
   a gold pill, *"First try!"* with a drawn gold star, just above the line in the dialog and in
   the block that stays. It's this solve's badge, so it agrees with *"Solved in 1 attempt"*: it
   shows only when this page counted one attempt **and** this browser's record says the day's
   first answer was this right one (see Decisions).
6. **The week of marks**, beside each line: the seven days ending on the puzzle's day, oldest
   first, each with its weekday's short name, the puzzle's day in bold. A day solved by its first
   answer is a gold star with a dark gold edge; a day solved after a wrong answer, a green circle
   with a check drawn in it; a day tried, the same circle hollow; a day with no answer, a faint
   dot. Each differs by shape or fill, not colour alone, and keeps it in high-contrast modes. The
   puzzle's day, when it's a fresh first try, pops in and a glint runs across it twice, once, with
   no movement for anyone who asks for reduced motion. Drawn in CSS, not characters: check mark
   and star characters count as emoji under PRD 09's rule. To a screen reader it's one picture,
   summed up as *"Last 7 days: 2 solved first try, 1 solved, 2 tried."*, the days without an
   answer left unsaid as they are on screen.
7. **Kept in the browser's encrypted storage** (key `oad-streak`), never on the server. Encrypted
   by this server, so nobody can write themselves a longer streak.
8. **Only a streak that's kept is shown.** It's read and saved at each answer; if the browser's
   storage can't be read or written, the line and the week are left out, rather than showing a
   count that won't be there tomorrow. The answer, the confetti and the countdown carry on either
   way.
9. **Cleared or unreadable storage is a fresh start**, never an error. That includes a streak
   written under encryption keys this server no longer has ([PRD 11](11-deployment.md),
   requirement 4: losing the keys starts every streak again, which is why they're kept).
10. It **never locks the answer box or skips the celebration.** The streak remembers the days
    played only to count days in a row (author's decision of 2026-09-16, [PRD 01](01-daily-challenge.md)).

### Decisions

- **Any answer counts, not only a solve** *(author's decision, 2026-12-07)*. Stumpty's puzzles are
  often hard; a streak only a solve could keep would break on exactly the days someone made the
  effort. Trying is the habit worth rewarding. Anyone could keep a streak with a junk answer, but
  a streak is personal and never compared. A solve still stands out, in the week of marks
  *(the author's ask: "a special type of check mark")*.
- **The week shows seven days**, kept as three small sets of bits, for days played, days solved and
  days solved at the first try, so the stored record stays tiny and compares by value. A longer
  history isn't kept.
- **First try is the day's first answer, as this browser recorded it** (2026-12-07). The page's
  own count of attempts starts again on a reload, so a wrong answer, a reload and the right one
  would read "Solved in 1 attempt"; the star goes by the record instead, and that solve gets a
  green check. The star belongs to the day and stays however often it's solved again; the badge
  belongs to the solve, so it also needs the page's count to be one, and solving again later in
  three tries shows the star in the week but no badge. If the record of a wrong first answer
  couldn't be saved, a later right one can still earn the star: rare, and only ever generous.
- **Puzzle day, not clock day** (2026-12-06). Counting the clock's day would give a puzzle opened at
  11:58pm and answered at 12:02am to the wrong day, and could then count the next puzzle on the
  same day as nothing.
- **A key of its own, not a field of the metrics note** (2026-12-06). PRD 16 suggested the streak
  could live in the same note. It doesn't: the streak is shown to the solver, and showing it
  mustn't hang on counting, nor the counting rules change with the streak's.
- **Read at each answer, not when the page opens**, so an answer in another tab since then is
  counted on, not over.
- **The answer stays "Checking" while the streak is read and saved** (one round trip to the
  browser, or two on a new day), then the result is drawn at once, line and all. So nothing pops
  in after a screen reader has started on the dialog, and a second click meanwhile counts
  nothing. The dialog is described by the attempts, the line and the week
  (`aria-describedby`), so landing on it reads them out.
- **An old tab counts for its own day** *(author's decision, 2026-12-07)*. A puzzle left open in
  its tab can be answered days later and still count for the day it was for, even by someone who
  read its answer on /yesterday first. Accepted: a streak is personal and never compared, so the
  only person it could fool is the solver, and the forgiving rule never takes a day from anyone.
- **The countdown is left as it was past midnight** *(author's decision, 2026-12-07)*. Solving
  yesterday's puzzle on a page left open past midnight, the countdown still counts to the
  *next* midnight and the first-day line says "Come back tomorrow", though today's is already up.
  Known: a solver who trusts it could miss today's and start again. The countdown behaved this way
  before streaks.
- **An answer whose page has gone while it was checked** (the solver left, or a new puzzle came)
  still counts in the statistics, but starts nothing on the page: no dialog, no countdown, no
  confetti. A countdown started then would outlive the page and reload whatever was open at
  midnight. The streak counts it if it was read before the page went.

### Acceptance criteria

- [x] Any answer plays the day; a right one also marks it solved, once a day
      (`StreakTests`: `A_wrong_answer_plays_the_day`, `A_right_first_answer_plays_the_day_and_marks_it_solved_at_the_first_try`,
      `More_answers_the_same_day_add_no_day_and_a_solve_counts_once`; on the page
      `A_wrong_answer_keeps_the_streak_and_says_so_under_the_box_until_a_solve_moves_it`,
      `A_first_wrong_answer_is_day_one`; mutation-verified)
- [x] Days in a row add one whether solved or not; a day with no answer starts again at one and
      keeps the best and the totals (`Each_day_in_a_row_adds_one_whether_solved_or_not`,
      `A_day_with_no_answer_starts_the_run_again_and_keeps_the_best_and_the_totals`;
      mutation-verified), over a month or year end too (`Days_in_a_row_run_on_over_the_new_year`;
      mutation-verified against a day-of-the-year comparison)
- [x] A day before the last played changes the run not at all, but a right answer marks it solved
      if it was tried (`A_day_before_the_last_played_changes_the_run_not_at_all`,
      `A_right_answer_on_a_day_already_tried_marks_it_solved_even_after_the_next_day_was_played`;
      mutation-verified), and coming back to solve again counts nothing
      (`Coming_back_to_solve_again_shows_the_streak_but_counts_no_more`,
      `An_answer_that_changes_nothing_saves_nothing`; mutation-verified)
- [x] The week of marks: solved, tried or no answer, oldest first, moving on with the days and
      keeping nothing that falls out, a gap of 32 days or more included (an int's shift wraps
      there) (`The_week_shows_each_day_solved_at_the_first_try_solved_tried_or_without_an_answer_oldest_first`,
      `The_week_moves_on_with_the_days_and_forgets_what_falls_out_of_it`,
      `The_week_on_a_day_after_the_last_played_shows_those_days_without_answers`;
      mutation-verified); shown under the box, in the dialog and in the block that stays
      (`Solving_the_day_after_adds_one_and_the_line_stays_once_the_dialog_closes` and the wrong-answer
      test above); one picture to a screen reader with its summary, the day names hidden
      (`The_week_is_one_picture_to_a_screen_reader`, `A_screen_reader_hears_the_week_summed_up`;
      mutation-verified)
- [x] A right first answer marks the day first try; one after a wrong answer that day doesn't, and
      each new day's first answer can again (`A_right_first_answer_plays_the_day_and_marks_it_solved_at_the_first_try`,
      `A_right_answer_after_a_wrong_one_that_day_is_solved_but_not_at_the_first_try`,
      `The_first_answer_of_each_new_day_can_be_a_first_try_again`; mutation-verified); on the page
      the gold star and the *"First try!"* badge show in the dialog, in what it's described by,
      and in the block that stays (`A_solve_at_the_first_try_gets_a_gold_star_and_a_badge_that_stay_once_the_dialog_closes`),
      not after a wrong answer (`A_solve_after_a_wrong_answer_gets_the_check_and_no_badge`), not
      for a later solve in more tries though the star stays
      (`Solving_again_in_more_tries_keeps_the_days_star_but_gets_no_badge`), and not on a fresh
      page after a wrong answer (`A_fresh_page_after_a_wrong_answer_earns_no_badge_by_solving_at_once`);
      all mutation-verified. The star's look and movement are CSS, checked by hand
- [x] Only daily-challenge answers count (`StreakPageTests.Only_the_daily_challenge_counts`;
      mutation-verified)
- [x] The puzzle's own Pacific day counts, past midnight too
      (`Solved_just_past_midnight_the_puzzle_counts_for_its_own_day`; mutation-verified against
      the clock's day), and it's the day the home page chose the puzzle for
      (`The_puzzle_counts_for_the_day_the_page_that_chose_it_says`,
      `The_home_page_passes_on_the_day_it_chose_the_puzzle_for`; mutation-verified)
- [x] Each line in the table above (`The_line_after_a_solve`, `The_line_under_the_box_before_a_solve`;
      mutation-verified); the line under the box gives way to the dialog's once solved, and a new
      puzzle on the page starts without the last one's
      (`A_new_puzzle_on_the_page_starts_without_the_last_ones_streak`; mutation-verified)
- [x] While the streak is read the answer is still checking, and a second send counts nothing;
      the dialog is drawn before the counting and the confetti finish
      (`While_the_streak_is_read_the_answer_is_still_checking_and_a_second_send_counts_nothing`,
      `The_dialog_is_drawn_before_the_confetti_and_the_counting_finish`, on a storage that waits;
      mutation-verified)
- [x] Leaving, or a new puzzle arriving, while an answer is checked starts no countdown and no
      confetti, and the answer still counts
      (`Leaving_while_the_streak_is_read_starts_no_timer_and_no_confetti`,
      `Leaving_while_the_solve_is_counted_brings_no_confetti_to_the_next_page`,
      `A_new_puzzle_arriving_while_an_answer_is_checked_isnt_solved_by_it`; mutation-verified)
- [x] The dialog is described by the attempts and the streak
      (`The_dialog_is_described_by_the_attempts_and_the_streak`; mutation-verified)
- [x] Saved encrypted under its own key, and read back whole
      (`StreakStorageTests.A_saved_streak_reads_back_whole_under_its_own_key`; mutation-verified).
      That it survives a reload and a restart of the server was checked by hand (below): the test
      uses one in-process key ring, so it can't show the keys outlive a restart
- [x] Unreadable or failing storage is handled without error, and a streak that couldn't be saved
      isn't shown (`A_streak_this_server_cant_read_is_none`,
      `A_streak_that_cant_be_read_is_none_and_nothing_is_saved`,
      `A_streak_that_cant_be_saved_isnt_shown`,
      `A_streak_that_cant_be_kept_leaves_it_out_and_the_solve_goes_on`; mutation-verified)
- [x] The dialog opens with the focus in it however late the browser confirms a redraw from
      before it (`A_render_confirmed_before_the_dialog_is_drawn_doesnt_focus_it_too_soon`,
      `A_new_puzzles_dialog_is_focused_once_drawn_not_the_last_ones`; mutation-verified). See
      [History](#history)
- [x] Checked by hand in a browser, 2026-12-06 and 2026-12-07: a first solve shows the welcome in
      the dialog and in the block that stays; reloading and solving three more times shows it
      again, opens the dialog with the focus in it, and leaves the stored streak byte for byte the
      same; the streak survived a restart of the server; the longest line fits a phone's dialog in
      three lines; the next day the same browser got a real *"2 days in a row, your best yet!"*.
      After any answer began to count: a wrong answer showed *"That's day one."* and a hollow
      circle under the box, and solving then moved the line to the dialog with a green check;
      the week fits a phone's dialog on one row. A mixed week was only staged by hand for a
      picture: the browser's copy is encrypted, so past days can't be set up without the
      server's keys, and the tests prove those. After the first-try star came: a fresh browser's
      solve in one attempt showed the *"First try!"* badge in the dialog and the block, and a gold
      star for the day that popped in and glinted, ending at its full size; the week read
      *"Last 7 days: 1 solved first try."*

### History

- **A gold star for a first try** (author's request, 2026-12-07, before release): "if they manage
  to solve the question in one attempt give them a bit more bling on the streak". Added a third
  set of bits to the record; nothing had been released, so nothing needed carrying over.
- **Any answer began to count, and the week of marks came with it** (author's decisions,
  2026-12-07, before release). Built first as a solve streak, as the proposal had it; the author
  asked whether trying shouldn't be enough, then that a solve should still look different. The
  record changed shape to days played plus the two weeks of bits; nothing had been released, so
  no stored streak needed carrying over.
- **Cold review, 2026-12-07**, before release. Fixed: the dialog was drawn several round trips
  late, after the confetti, because a handler that has waited is drawn again only when it ends;
  the streak was read after the answer stopped "Checking", so the countdown block drew without
  its line and the line popped in; leaving the page while an answer was checked started a
  countdown that outlived it (possible during Jev's wait before streaks, too); the puzzle and its
  day came from two readings of the clock; the dialog wasn't described, so a screen reader might
  not read the line; one criterion claimed more than its test proved, and one assertion couldn't
  fail. Two calls went to the author (see Decisions): old tabs count, and the countdown past
  midnight stays.
- **A second solve crashed the page** (found by hand before release, 2026-12-06). Waiting on the
  browser for the streak let the page redraw once before the dialog. The browser confirms each
  redraw a moment later, and the page focuses the dialog when it hears; on a solve that only had
  to *read* the streak, word of that earlier redraw came in after the dialog was asked for but
  before it was drawn, and focusing an element not yet drawn threw and ended the connection. The
  first solve escaped by luck: it also had to save, which took long enough. Now the page focuses
  a dialog only once its element exists, and each one once. Jev's wait could always have caused
  the same race, more rarely; the fix covers both. bUnit confirms renders at once, so its tests
  call the late confirmation directly.

## Sharing

**Proposed, not built.**

### Requirements

11. A **Share** button after solving copies a short summary, e.g.
    `Stumpty · 29 Jul 2026 · solved in 2 attempts, 6-day streak https://…`
    (no em-dash or emoji: [PRD 09](09-visual-design.md#removed-on-purpose))
12. It must **never** include the question, the answer, or anything that spoils the puzzle.
13. Confirm the copy visibly ("Copied!").
14. Use the device's own share menu where available, otherwise the clipboard.

*Already built: the shared link previews with a picture and a description of the site
([PRD 09](09-visual-design.md#the-link-preview), 2026-10-15). The Share button only needs to
supply the text, and the streak is there to put in it.*

### Open questions

- Include the attempt count? It's the interesting part, but might put people off sharing a scrappy
  8-attempt solve. Suggest including it, and revisiting.
- Should revealing a solution break the streak? Moot today: the daily challenge never offers a
  reveal ([PRD 03](03-hints-and-solutions.md)). Revisit only if an archive returns.

### Acceptance criteria

- [ ] Share text contains no spoilers and copies with confirmation

## Risks

- **Streaks kept on one device get lost.** A new browser or cleared storage loses progress, and
  solvers may find that unfair. The page never calls a streak permanent.
- **A streak can make a daily habit feel like an obligation.** So the tone stays light: a run that
  starts again is a welcome back, nothing reminds anyone before their first answer of the day,
  and no email nags.

## Implementation notes

- **`Models/Streak.cs`** — the record kept in the browser: `LastPlayed` (a Pacific day),
  `Current`, `Longest`, `DaysPlayed`, `TotalSolved`, and `PlayedWeek` / `SolvedWeek`, bit sets
  where bit n is n days before `LastPlayed`, masked to seven bits. `Answer(day, correct)` is the
  whole counting rule; `Week(day)`, `SolvedLine()`, `KeptLine()` and `WeekSummary(day)` are what
  the page shows. All pure, so they're tested without a browser, as `BrowserNote` is (PRD 16). A
  shift of 32 or more wraps in C#, so a gap of a week or more resets the bits rather than
  shifting.
- **`Services/StreakKeeper.cs`** — `ProtectedStreakStorage` reads and writes the record under
  `oad-streak` through `ReadOrDefaultAsync`, so an unreadable one is none. `StreakKeeper` (one per
  live connection) reads, applies `Answer`, saves only if it changed, and returns the saved
  streak, or null on any failure, logged and skipped.
- **`Components/StreakWeek.razor`** — the week of marks: `role="img"` with `WeekSummary` as its
  label, the days inside `aria-hidden`; the check is two borders of an empty box turned 45
  degrees. Under the answer box it's left-aligned (`.cv-kept ::deep .sw`).
- **`Components/ChallengeView.razor`** — on any answer with `IsDaily`, awaits
  `Streaks.AnsweredAsync(_day, correct)` inside the checking window; on a solve it then opens the
  dialog and calls `StateHasChanged()` so it's drawn at once. `_day` is the `Day` parameter (Home
  passes the day it chose the puzzle for), or else the day the puzzle was loaded; the line over
  the question shows it too. `PageGone(teaser)` (disposed, or another puzzle) stops an answer
  whose page went while it was checked from starting anything but its statistics. The lines
  render in `.cv-kept-line` (under the box, until solved), `.cv-solved-streak` (dialog) and
  `.cv-next-streak` (the block that stays), each with a `StreakWeek`; `_streak` is cleared when a
  new puzzle comes. The dialog is focused in `OnAfterRenderAsync` only once `_solvedDialog.Id` is
  set and differs from `_focusedDialogId` (see [History](#history)).
- **Tests** — `StreakTests` (rules, wording, keeper, real encrypted storage) and
  `StreakPageTests` (the page, on a `ManualClock`). Pages rendering `ChallengeView` register
  `Services.AddStreaks()` from `StreakTestServices`, which holds the streak in memory and can be
  told to fail, or to wait (`HoldReads`) so the page redraws mid-solve as it does on a real
  browser. The metrics note can wait too (`InMemoryNoteStorage.HoldWrites`).
