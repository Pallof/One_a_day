# PRD 12 — Streaks & sharing

**Status:** Streaks: Spec of record (built 2026-12-06, OAD-37) · Sharing: Spec of record (built 2026-12-09, OAD-42) · **Priority: P2 — post-launch retention**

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

**The share button is built** (see [Sharing](#sharing), below). Solve the puzzle and the Correct
dialog has **Challenge a friend**, which sends *"I solved today's Stumpty challenge. Can you?"* and
the site's address. Get one wrong and a quieter **Phone a friend** sends *"Today's Stumpty challenge
has me stumped. Can you solve it?"* instead. On a phone it opens the phone's own share menu; on a
laptop it copies the words and the link, and the button says *"Link copied"*. Neither ever says
what the puzzle is, what the answer is, or what you guessed. 24 Blitz has its own, with the score
to beat in the link ([PRD 07](07-twenty-four.md#challenge-a-friend)).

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
   played**, its **days solved** (not shown yet; the share button didn't need it), and **which of the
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
   just after midnight, or the next morning in a tab left open overnight, even once another tab
   has played a later day (requirement 4, and Decisions).
4. **Once a day.** More answers the same day add no day; the first right one marks it solved, once.
   Solving again is intended ([PRD 01](01-daily-challenge.md)) and still gets the whole
   celebration, with the streak, but counts nothing more. A day *before* the last one played (a
   page left open overnight, answered after another tab played the next day's) counts for its own
   day as if it had been answered then, so the order the tabs are answered in makes no
   difference: a day that fills a gap joins the run up, and its first answer, if right, is a first
   try. The week can count a run back only seven days, so a run it joins that reaches further
   counts fewer days than it truly has, never more. A day older than the week has nowhere to be
   counted: it counts nothing, and the page shows no line or week rather than a wrong one
   (cold review, 2026-12-08).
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
   the block that stays. It's the badge of the answer that won the day its star: it shows only
   when this answer won it, by this browser's record, **and** this page counted one attempt, so it
   always agrees with *"Solved in 1 attempt"*. Solving again later the same day, even at once
   after a reload, shows the star in the week but no badge (see Decisions).
6. **The week of marks**, beside each line: the seven days ending on the puzzle's day, oldest
   first, each with its weekday's short name, the puzzle's day in bold. A day solved by its first
   answer is a gold star with a dark gold edge; a day solved after a wrong answer, a green circle
   with a check drawn in it; a day tried, the same circle hollow; a day with no answer, a faint
   dot. Each differs by shape or fill, not colour alone, and keeps it in high-contrast modes. The
   star pops in and a glint runs across it twice only in the dialog of the solve that won it, the
   same moment as the badge: not under the answer box after a reload, not when solving again,
   and never for anyone who asks for reduced motion. On a small phone, or zoomed in, the days
   draw closer together so the week stays inside its box. Drawn in CSS, not characters: check mark
   and star characters count as emoji under PRD 09's rule. To a screen reader it's one picture,
   summed up as *"Last 7 days: 2 solved first try, 1 solved, 2 tried."*, the days without an
   answer left unsaid as they are on screen.
7. **Kept in the browser's encrypted storage** (key `oad-streak`), never on the server. Encrypted
   by this server, so it can't be edited into a longer streak. It could be copied from another
   browser, or an old copy put back: harmless, as streaks are never compared.
8. **Only a streak that's kept is shown.** It's read and saved at each answer; if the browser's
   storage can't be read or written, or doesn't reply within five seconds, the line and the week
   are left out, rather than showing a count that won't be there tomorrow. A connection that drops
   mid-call may never reply, and the answer says "Checking" until the streak gives up. The answer, the confetti and the countdown carry on either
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
  green check. The star belongs to the day and stays however often it's solved again; the badge,
  and the star's pop, belong to the answer that won it, so solving again later shows the star
  but no badge, in one try or three (cold review, 2026-12-08). If the record of a wrong first
  answer couldn't be saved, a later right one can still earn the star: rare, and only ever
  generous. It gets no badge, as the page counted two attempts.
- **Puzzle day, not clock day** (2026-12-06). Counting the clock's day would give a puzzle opened at
  11:58pm and answered at 12:02am to the wrong day, and could then count the next puzzle on the
  same day as nothing.
- **A key of its own, not a field of the metrics note** (2026-12-06). PRD 16 suggested the streak
  could live in the same note. It doesn't: the streak is shown to the solver, and showing it
  mustn't hang on counting, nor the counting rules change with the streak's.
- **Read at each answer, not when the page opens**, so an answer in another tab since then is
  counted on, not over.
- **The answer stays "Checking" while the streak is read and saved** (one round trip to the
  browser, or two on a new day, and five seconds at most), then the result is drawn at once,
  line and all. So nothing pops
  in after a screen reader has started on the dialog, and a second click meanwhile counts
  nothing. The dialog is described by the attempts, the line and the week
  (`aria-describedby`), so landing on it reads them out.
- **An old tab counts for its own day** *(author's decision, 2026-12-07)*. A puzzle left open in
  its tab can be answered days later and still count for the day it was for, even by someone who
  read its answer on /yesterday first. Accepted: a streak is personal and never compared, so the
  only person it could fool is the solver, and the forgiving rule never takes a day from anyone.
  At first that held only until another tab played a later day; since the cold review of
  2026-12-08 it holds for any day the week still has.
- **Two tabs answered at the same moment** (known, accepted, 2026-12-08). Each answer reads the
  streak, changes it and saves it; if two land within one round trip of each other, the later
  save wins and the other's mark can be lost. Rare, and a streak is personal, so it's left.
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
- [x] A day before the last played counts for its own day whatever order the tabs were answered
      in, joining the run and the best run, and its first answer can be a first try; a day
      already played, or older than the week, changes nothing
      (`A_day_answered_late_counts_for_its_own_day_whatever_order_the_tabs_were_answered_in`,
      `A_day_answered_late_is_a_first_try_only_if_its_first_answer_was_right`,
      `A_day_already_played_or_older_than_the_week_changes_nothing_when_answered_late`,
      `A_right_answer_on_a_day_already_tried_marks_it_solved_even_after_the_next_day_was_played`;
      on the page `A_page_left_open_counts_for_its_own_day_after_the_next_days_was_played`;
      mutation-verified); a page older than the week shows no streak and saves nothing
      (`A_page_older_than_the_week_shows_no_streak_rather_than_a_wrong_one`,
      `A_page_older_than_the_week_shows_no_streak_and_saves_nothing`; mutation-verified), and
      coming back to solve again counts nothing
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
      all mutation-verified. The badge and the pop are for the answer that won the star alone:
      not for solving again later the same day, even at once, and not beside "Solved in 2
      attempts" (`Only_the_answer_that_wins_the_days_star_is_told_so`,
      `Solving_again_later_the_same_day_gets_no_badge_and_the_star_doesnt_pop_again`,
      `A_star_won_on_the_pages_second_attempt_gets_no_badge_beside_it`; the pop in the dialog
      only, in the first-try test above, and only a star just won moves in the stylesheet,
      `Only_a_star_just_won_moves`; mutation-verified). The star's look is CSS, checked by hand
- [x] The week narrows to fit a small phone rather than running past its box
      (`The_week_narrows_to_fit_a_small_phone_rather_than_running_past_the_box`; mutation-verified),
      and was measured by hand at 320px wide (below)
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
      `A_streak_that_cant_be_kept_leaves_it_out_and_the_solve_goes_on`; mutation-verified), and
      a browser that never replies is given up on after five seconds, saving nothing it read too
      late (`A_browser_is_given_five_seconds_to_reply`,
      `A_browser_that_never_replies_to_the_reading_is_given_up_on_and_nothing_is_saved`,
      `A_browser_that_never_finishes_saving_is_given_up_on`,
      `A_browser_that_stops_replying_holds_the_answer_up_five_seconds_at_most`; mutation-verified)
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
      *"Last 7 days: 1 solved first try."* After the cold review of 2026-12-08, at 320px wide: the
      week fits under the box (it had run 16px past its edge) and in the dialog, which doesn't
      scroll sideways; a first-try solve popped the star in the dialog only; a reload and a wrong
      answer showed the star still, under the box; another reload solved at once read "Solved in
      1 attempt" with no badge and no pop.

### History

- **Cold review of the whole change, 2026-12-08**, before release, after the week and the star
  came. Fixed: a page left open on an earlier day, answered after another tab played a later
  one, counted nothing and then contradicted itself ("That's day one", its own day blank, a
  screen reader hearing nothing), against the author's decision that it counts; now it counts
  for its own day while the week has it. The badge and the star's pop came back for a later
  solve of a day already starred, even straight after a wrong answer; now they're for the answer
  that won the star. The week ran 16px past its box on a 320px phone. A connection dropped
  mid-call could hold "Checking" for a minute, Blazor's default wait; now five seconds. A gap of
  exactly 32 days, the one an int's shift wraps at, wasn't tested. Accepted, and written down:
  two tabs answered at the same moment, the later save wins.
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

**Spec of record** (built 2026-12-09, OAD-42). The author asked for a button after the daily
question *"that you can share to a friend to see if they can solve it"*, and the same for Blitz,
*"but see if they can beat your score"*. Blitz's half is in [PRD 07](07-twenty-four.md#challenge-a-friend).

### Requirements

11. **After a solve, *Challenge a friend*** sends *"I solved today's Stumpty challenge. Can you?"*
    and the site's address. It's in the Correct dialog, right under the result and the streak,
    where it's seen at once, above the explanation, which can be long enough to push the dialog's
    last buttons out of a laptop's window; and in the block that stays once the dialog is closed,
    under the countdown. Green in the dialog, the site's plain button in the block.
12. **On the first try, it says so:** *"I solved today's Stumpty challenge on my first try. Can
    you?"*, exactly when the *"First try!"* badge shows (requirement 5), so never for a second
    solve the same day *(author's decision, 2026-12-09: the attempts only when it was one, so a
    scrappy solve is never put off sharing)*.
13. **After a wrong answer, *Phone a friend***, quieter, under the answer box: *"Today's Stumpty
    challenge has me stumped. Can you solve it?"* *(author's decisions, 2026-12-09: a softer one
    for someone still trying; called after the quiz-show lifeline, in the author's words)*. Only
    once an answer has been **judged** wrong, not while one is being checked, which can take
    seconds: "stumped" mustn't flash up over a first answer that turns out right (the cold review's
    one bug, 2026-12-09). It stays while the next answer is checked, goes once the puzzle is solved,
    when *Challenge a friend* takes over, and a new puzzle at midnight starts without it.
14. **It never includes the question, the answer, the solution, a guess, or anything else from
    the bank.** The words are fixed; only "on my first try" changes. Only the Challenge of the
    day has them: they say "today's".
15. **The link is the home page**, never an address for that day's puzzle, which would bring back
    the archive [PRD 04](04-archive-and-discovery.md) took away *(author's decision,
    2026-12-09)*. A friend who opens it tomorrow gets tomorrow's puzzle; yesterday's answer is a
    click away, as for anyone. The link is absolute, from the address the visitor is on, and
    previews with the site's picture and *"Can you solve today's puzzle?"*, which already reads
    as the challenge ([PRD 09](09-visual-design.md#the-link-preview)). Blitz's link has a card of
    its own, with the score.
16. **On a touch screen with a share menu, the menu**, which can pass the link to any app.
    **Anywhere else, a laptop included, the words and the link are copied**, ready to paste, and
    the button says *"Link copied"* for four seconds. A laptop's share menu, where there is one,
    offers fewer places than the chat a laptop already has open. If the clipboard refuses, as some
    in-app browsers do, the older way of copying is tried (selecting the words by range, which an
    iPhone needs); if that refuses too, the button says *"Couldn't copy"* and the words and link
    are shown under it to copy by hand. A second tap while a share is still going does nothing, and
    a share menu that's already open is no reason to copy over it.
17. **Accessible:** a real button. What it says after a press is told to a screen reader too
    (*"Link copied. Paste it to a friend."*), by a live region that's always on the page, with a
    new element each time so a second press is heard again. A share menu's own outcome, sent or
    cancelled, needs no word from the page.
18. No em-dash or emoji in any of it ([PRD 09](09-visual-design.md#removed-on-purpose)).

### Decisions

- **What the button sends:** fixed words and a link, no result grid. A daily teaser has one
  answer, not a pattern of guesses, so there's nothing spoiler-free to draw.
- **The streak isn't in it.** The first idea here was `solved in 2 attempts, 6-day streak`; the
  author chose the attempts only for a first try, and the streak was left out to keep it short.
- **The press is handled in the browser**, not sent to the server first: a phone opens its share
  menu only from inside the tap itself, and browsers let the clipboard be written only then too,
  and a round trip takes longer than either waits.

### Open questions

- Should revealing a solution break the streak? Moot today: the daily challenge never offers a
  reveal ([PRD 03](03-hints-and-solutions.md)). Revisit only if an archive returns.

### Acceptance criteria

- [x] Share text contains no spoilers and copies with confirmation
- [x] `ChallengeShareTests`, each mutation-verified: nothing before an answer; *Phone a friend*
      after a wrong answer, with the stumped words and the home page; *Challenge a friend* after a
      solve in the dialog (green, before the explanation) and in the block that stays, and *Phone
      a friend* gone; "on my first try" only with the badge, never after a wrong answer or for a
      second solve the same day; nothing sent contains the question, answer, solution, hint, guess,
      teaser id or date; every link the home page; nothing on a challenge that isn't the day's
- [x] `ShareButtonTests` and `FriendChallengeTests`, each mutation-verified: the button (see
      [PRD 07](07-twenty-four.md#challenge-a-friend) for the full list)
- [x] Cold review (2026-12-09), fixed and each mutation-verified: *Phone a friend* waits for the
      answer to be judged (tested by holding the streak's read open), stays while the next is
      checked, and is gone for a new puzzle; the button's way back to the page is let go with it;
      the script keeps the latest component, ignores a second tap mid-share, treats a share menu
      already open as a cancel, and selects the old way's words by range
- [x] By hand on the local site (2026-12-09), at 1280×860: a wrong answer brings *Phone a friend*,
      which copied the stumped words and the link; a solve brings *Challenge a friend* in view in
      the dialog (it was out of sight at the dialog's foot on a long explanation, so it was moved
      up), which copied the solved words and went back to its label after four seconds; the block
      that stays has it. At 375×812 with touch: both fit, and a stand-in share menu got the words
      and the home link separately. The app's own browser pane refuses the clipboard, which is how
      the older way of copying came to be added.

## Risks

- **Streaks kept on one device get lost.** A new browser or cleared storage loses progress, and
  solvers may find that unfair. The page never calls a streak permanent.
- **A friend may open the link on another day** and get another puzzle. The words say "today's",
  so it reads right on the day it's sent, which is when most links are opened. A link that kept
  the day's puzzle would be an archive one guessed address away (PRD 04).
- **A streak can make a daily habit feel like an obligation.** So the tone stays light: a run that
  starts again is a welcome back, nothing reminds anyone before their first answer of the day,
  and no email nags.

## Implementation notes

- **`Models/Streak.cs`** — the record kept in the browser: `LastPlayed` (a Pacific day),
  `Current`, `Longest`, `DaysPlayed`, `TotalSolved`, and `PlayedWeek` / `SolvedWeek` /
  `FirstTryWeek`, bit sets where bit n is n days before `LastPlayed`, masked to seven bits.
  `Answer(day, correct)` is the whole counting rule (an earlier day goes through `PlayLate`, which
  recounts the run from the bits); `Played(day)`, `SolvedFirstTry(day)`, `Week(day)`,
  `SolvedLine()`, `KeptLine()` and `WeekSummary(day)` are what the keeper and the page read. All pure, so they're tested without a browser, as `BrowserNote` is (PRD 16). A
  shift of 32 or more wraps in C#, so a gap of a week or more resets the bits rather than
  shifting.
- **`Services/StreakKeeper.cs`** — `ProtectedStreakStorage` reads and writes the record under
  `oad-streak` through `ReadOrDefaultAsync`, so an unreadable one is none. `StreakKeeper` (one per
  live connection) reads, applies `Answer`, saves only if it changed, and returns an
  `AnswerCounted`: the saved streak, and `WonFirstTry`, whether this answer turned the day's
  star on. Null on any failure, logged and skipped, when the day is older than the week, or when
  reading and saving take longer than `StreakKeeper.Patience` (five seconds, on the injected
  `TimeProvider`, so tests can move it).
- **`Components/StreakWeek.razor`** — the week of marks: `role="img"` with `WeekSummary` as its
  label, the days inside `aria-hidden`; the check is two borders of an empty box turned 45
  degrees. Under the answer box it's left-aligned (`.cv-kept ::deep .sw`). `Fresh` puts
  `sw-fresh` on the puzzle's day, which alone sets the star's pop and glint going; the days are
  `flex: 0 1 1.9rem` so they shrink in a narrow box.
- **`Components/ChallengeView.razor`** — on any answer with `IsDaily`, awaits
  `Streaks.AnsweredAsync(_day, correct)` inside the checking window; on a solve it then opens the
  dialog and calls `StateHasChanged()` so it's drawn at once. `_day` is the `Day` parameter (Home
  passes the day it chose the puzzle for), or else the day the puzzle was loaded; the line over
  the question shows it too. `PageGone(teaser)` (disposed, or another puzzle) stops an answer
  whose page went while it was checked from starting anything but its statistics. The lines
  render in `.cv-kept-line` (under the box, until solved), `.cv-solved-streak` (dialog) and
  `.cv-next-streak` (the block that stays), each with a `StreakWeek`; `_streak` is cleared when a
  new puzzle comes. `SolvedFirstTry` (`_attempts == 1 && _wonFirstTry`) shows the badge, and is
  the dialog week's `Fresh`. The dialog is focused in `OnAfterRenderAsync` only once `_solvedDialog.Id` is
  set and differs from `_focusedDialogId` (see [History](#history)).
- **Sharing** — `Models/FriendChallenge.cs` holds every word the buttons send, and the links.
  `Components/ShareButton.razor` is the button: `data-share-text` and `data-share-url` (made
  absolute with `NavigationManager`), handed once drawn to `oadShare.attach` in
  `wwwroot/js/share.js`, which handles the press (share menu on `(pointer: coarse)` with
  `navigator.share`, else `navigator.clipboard.writeText`, else `execCommand('copy')`) and calls
  `Shared(outcome)` back: `copied` and `failed` change the button for `ShareButton.SaidFor` (four
  seconds, on the injected `TimeProvider`); `shared` and `cancelled` change nothing. The page passes
  one of the site's button classes (`ButtonClass`). `ChallengeView` shows it under the box
  (`cv-ask`, once `_missed`, the answers judged wrong, is above zero; not `_attempts`, which goes
  up before the check), in the dialog (`cv-solved-share`) and in the block that stays (`cv-next-share`);
  `SolvedShareText` is `FriendChallenge.SolvedLine(SolvedFirstTry)`, the badge's own rule. Tests:
  `ChallengeShareTests`, `ShareButtonTests`, `FriendChallengeTests`; the script is checked by hand,
  and its order of attempts pinned by `ShareButtonTests`.
- **Tests** — `StreakTests` (rules, wording, keeper, real encrypted storage) and
  `StreakPageTests` (the page, on a `ManualClock`). Pages rendering `ChallengeView` register
  `Services.AddStreaks()` from `StreakTestServices`, which holds the streak in memory and can be
  told to fail, or to wait (`HoldReads`, `HoldWrites`) so the page redraws mid-solve as it does
  on a real browser, or so the time limit can run out. The metrics note can wait too (`InMemoryNoteStorage.HoldWrites`).
