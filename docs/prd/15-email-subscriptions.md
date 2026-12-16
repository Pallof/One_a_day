# PRD 15 — Email subscriptions

**Status:** Spec of record · **Config:** `Subscriptions` + `Site` settings; shares the Gmail account
and password with [PRD 14](14-email-notifications.md)

## In plain terms

Stumpty is a daily habit with nothing that forms the habit — no accounts, no app, no notifications.
For a daily puzzle, the reminder that works is the puzzle itself arriving.

So anyone can ask for it by email: type an address, click the link in a confirmation email to prove
it's theirs, then get one email each morning at **7am Pacific** with the day's question — never the
answer. One click in any email removes them for good. Sign-up is on the home page: a link in its
footer, and an offer right after a solve.

**This is not an account.** [PRD 00](00-product-overview.md)'s first principle still holds. The
address is kept for one purpose — sending this email — and linked to nothing else: not answers, not
statistics, not the anonymous device ID. No login, no profile; unsubscribing deletes it.

## The contract

Mostly this is about what must **not** happen. Each would fail silently, and a subscriber would
notice before the author did:

- **Nothing is sent to an address that hasn't confirmed.** Anyone can type anyone's address; without
  confirmation, the form is a way to sign strangers up for daily mail.
- **The form says the same thing whatever happened** — new, pending, already subscribed, or dropped as
  a bot. Anything else would let a stranger test whether an address is on the list.
- **No answer or hint ever reaches an inbox** — just the question and a link. Solving happens on the
  site, where the spoiler rules live ([PRD 03](03-hints-and-solutions.md)).
- **One send a day, at 7am.** Never the same challenge twice, never at night.
- **Unsubscribing deletes the address**, rather than marking it.
- **Subscriber addresses never reach the public repository.**

## Signing up

The link, "Get the daily challenge by email", sits in the footer of the **home page only**: the offer
is "this, every morning", which makes sense under today's challenge and is clutter anywhere else.
*(Author's decision, 2026-09-11.)*

**It's offered again right after a solve**, when interest is highest *(author's decision,
2026-12-16)*: a first-time visitor's review found the footer link hard to find. The Correct dialog
says *"Get tomorrow's challenge by email"* just under Challenge a friend, and the block that stays
under the answer box says it again under its own Challenge a friend. Challenge of the day only, and
the footer link stays as it was.

- **Quieter than Challenge a friend**: it looks like a link, as the footer's does, on one line.
- **Above the solution** in the dialog. A long solution already pushes the dialog's end out of a
  laptop's sight (the bank's longest, 871 characters, makes the dialog's content twice the height
  of a 1280x800 window), so an offer down there would be missed. It adds 33px.
- **The same sign-up, not a second form**: it opens the footer's dialog, so everything below holds.
  The page draws it only once an offer is pressed.
- **Over the Correct dialog, without fighting it.** It's drawn outside that dialog and above it.
  Its close button, Escape and backdrop close it alone, and focus goes back to the offer, so a
  second Escape closes the Correct dialog. Inside it, its Escape would have closed both, and the
  Correct dialog's transform would have held its backdrop to the dialog's own box. The page redraws
  every second for its countdown; the sign-up opens once, when it's first drawn, so nothing typed
  is lost and its bot clock isn't restarted.

It opens a dialog with one field. Addresses are trimmed, lower-cased, and must have exactly one `@`,
a dotted domain, and at most 254 characters. **Invisible control characters are rejected, never
repaired**: the address becomes the email's *To* line, and a line break there lets an attacker add
their own headers. The check runs on the text exactly as typed, because trimming would quietly remove
a trailing line break and let it through.

An unusable address gets an error — **the only message allowed to differ**, because it's about what
was typed, not who is subscribed. Everything else shows **"Check your inbox"**, and only a new
sign-up sends a confirmation. That screen mentions the spam folder: mail from a new sender often
lands there, and a confirmation nobody finds is a subscriber lost **silently** — they assume the
sign-up failed.

**Bot checks** are PRD 06's two — a decoy field and a minimum time on the form — but the minimum is
**1.5 seconds, not 5**: with autofill, a real person can click, pick an address and press Enter in
two seconds, and held to five they'd be silently dropped. The shorter minimum still catches naive
scripts, which submit in milliseconds. A caught bot sees the ordinary "Check your inbox".

**Confirmation limits.** A confirmation is the one email an unconfirmed address can receive, so it's
what a hostile script would aim at:

| Limit | Behaviour |
|---|---|
| One per pending address per 24 hours | Signing up again sooner sends nothing |
| Three sign-ups per visitor address per day (`MaxSignUpsPerAddressPerDay`) | Past it, the same "Check your inbox", and nothing stored or sent. An IPv6 household counts as one address |
| 50 a day in total (`MaxConfirmationsPerDay`) | Past it, confirmations are **dropped, not delayed**; the sign-up stays pending and can be requested again at once |
| At most 500 unconfirmed sign-ups | Past it, a new address is neither stored nor sent anything. No more than 350 could ever have been emailed in the 7 days one waits |
| Unconfirmed sign-ups deleted after 7 days | There was never consent to keep them |

A per-address limit alone can't protect the account — addresses change, and on a live connection
are sometimes unknown — which is why the fixed daily total stays the backstop. Unknown addresses
share one allowance of three: a connection held open by polling instead of a WebSocket has none,
and a script can choose to connect that way, so letting them through let one machine spend the
whole total (PR 74 review, 2026-10-29). A real visitor without an address is rare. The per-address limit stops one script spending that total by itself and leaving
every real sign-up that day with nothing. *(Both added after the security review, 2026-09-28.)*

**A confirmation that never went out reopens its sign-up at once**: dropped over the daily total,
pushed out of the full sending queue, or refused by the mail server. The sign-up is stamped when
it's requested, so that repeating it can't queue a second email; left in place after a failure,
that stamp locked a real person out for 24 hours over an email they never got.

## Confirming

- The email links to `/subscribe/confirm?token=…`. The token is 256 random bits, never derived from
  the address: **whoever holds it controls the subscription**, so it must be unguessable.
- **Confirming takes a button press**, not just opening the link. Some mail filters, mostly at
  companies, open every link in incoming mail to scan it; if loading the page confirmed, the scanner
  would be saying yes, not the person — defeating confirmation for everyone behind one.
- Confirming twice is harmless; a used link shows the success screen.
- The page shows the address **partly hidden** (`d****g@gmail.com`), so it can say which
  subscription it means without printing the address for whoever holds the link.

## The daily email

- **Sent at 7am Pacific** (`SendHourPacific`). The challenge changes at midnight, but nobody wants a
  midnight email. *(Author's decision, 2026-09-11.)*
- **Only people confirmed before that day's send get that day's email.** Someone confirming at
  11:50pm has just seen today's challenge (the sign-up link sits under it); emailing them straight
  away would be exactly the late-night email the 7am rule avoids.
- **Checks once a minute** rather than sleeping until 7am, which copes with daylight saving, laptop
  sleep and restarts for free. Each delivery is recorded, so a crash halfway down the list resumes,
  and a server that was down at 7am sends when it returns the same day. **A day missed entirely is
  skipped** — by then it's no longer the puzzle on the site.
- **A retry is the same email, not a second one.** A send can report failure after the email has
  arrived, and the next check tries again. Each day's email therefore has a fixed Message-ID, made
  from the date and the subscriber's internal ID (never the unsubscribe token), and Gmail shows one
  email per Message-ID. *Added 2026-10-22, after the 2026-10-21 email arrived twice — see
  [PRD 14](14-email-notifications.md#delivery).*
- **The teaser comes from `DailySchedule.ForDay`**, the same path as the home page, so email and site
  always agree. If nobody has visited yet, the 7am send is what settles the day
  ([PRD 08](08-recycling-rotation.md)).

| Part | Content |
|---|---|
| Subject | `Stumpty · Friday, September 11 · Medium` |
| Preview line | Difficulty and the start of the question |
| Body | Like today's page *(issue 70, 2026-12)*: one small line with the date, "Challenge of the day" and the difficulty (the site's rings and the word; a phone drops the name, to keep it to one row), then the question as the headline, large, with no card or label (a question past 350 characters smaller, as on the site), then one button: **Solve today's challenge**. Under it, an invitation to 24 Blitz: *"Got five minutes? Try 24 Blitz: make 24 from as many hands as you can."*, with "24 Blitz" the link *(the author's request, 2026-12-05)*; the plain-text version gives the address. *Until 2026-12 a centred title over a gold rule, and the question in a card headed "Question:" with a tinted pill.* |
| Picture | Under the question, the width of the email's column with no frame, loaded from the site. An email app that holds pictures back shows its description instead, and the plain-text version gives the description and says to see it on the site. *Until 2026-10-18 the email only said there was a picture.* |
| Footer | The site tagline (*"one puzzle a day. No hints, no archive."* from 2026-12-05) and a one-click **Unsubscribe** |
| Headers | `List-Unsubscribe` and `List-Unsubscribe-Post` — the standard ([RFC 8058](https://www.rfc-editor.org/rfc/rfc8058)) that lets mail apps show their own Unsubscribe button |

### How the emails look

**Styled like the site, with a plain-text twin.** Titles on the left with no rule under them,
flat white cards and buttons with 6px corners, as on the site since issue 70. Every email carries
both — plain text first, the styled (HTML) version last. Mail apps show the last one they can display, so the styled version wins
where it can and plain text remains everywhere else, including for spam filters, which distrust
styled-only mail. *(History: plain text alone came first; the author asked for the site's look on
2026-09-11.)* The author's own notifications ([PRD 14](14-email-notifications.md)) stay plain on
purpose.

Styled email is its own dialect. Five rules make it display properly:

| Rule | Because |
|---|---|
| Every style written inline, layout built with tables | Gmail ignores most shared style blocks; Outlook draws email with Word |
| Colours are literal copies of the `app.css` values | Mail apps don't understand the site's colour names (CSS variables) — keep `EmailLayout.cs` in step when the palette changes |
| Georgia and the system's sans-serif stand in for Lora and Atkinson Hyperlegible | Web fonts only load in Apple Mail |
| The difficulty's rings are pictures from the site (`wwwroot/img/rings-*.png`, drawn by `docs/brand/difficulty-rings.swift`) | Mail apps don't all show the SVG the site draws them with. An app that holds pictures back still shows the word |
| Everything that isn't fixed text is escaped, teasers included | A question about `a < b` must arrive as text |
| The HTML is base64-encoded for sending | Its lines run past email's 998-character line limit, and a relay may cut one mid-tag |

## Unsubscribing

**One click, no button.** The link opens the site, which says **"Sorry to see you go. You're now
unsubscribed."** Nothing else to press. *(Author's decision, 2026-09-11.)*

It happens only when the page **actually runs in a browser**, not when it's merely fetched. The
scanners that open confirmation links open unsubscribe links too; if a fetch unsubscribed, people
behind one would be removed the moment the email landed. A scanner downloads the page but doesn't
run it and hold the live connection open — the step that does the work. Not airtight (a scanner
driving a full browser still counts) and accepted, because that failure costs a subscription rather
than mailing someone who never asked. That imbalance is exactly why confirmation *does* keep its
button.

- **Unsubscribing deletes the record** — not a flag, not a soft delete. So a used link and a mangled
  one look the same: both say **"You're not subscribed"** and point to the newest email if mail is
  still arriving, because the page can't honestly promise the emails have stopped.
- **Mail apps' own Unsubscribe button** never opens the page: under RFC 8058 the app sends a direct
  request (a POST) to the same address. That always answers "OK" (200), so it can't be used to test
  which tokens exist.

> **History — route order matters (found 2026-09-11).** The framework lets every page accept form
> posts, so the `/unsubscribe` page and the `/unsubscribe` endpoint both claimed the mail app's POST.
> Without `WithOrder(-1)` on the endpoint, every mail app's button got a server error (500) while the
> page still looked fine in a browser. Now pinned by a test over real requests.

## Privacy and storage

- Subscribers live in **`App_Data/subscribers.json`**, excluded from the repository from the moment
  it's created — checked with `git check-ignore`, and a test fails if the exclusion is removed.
- **Not encrypted on disk, deliberately.** The threat is the public repository, which the exclusion
  closes completely. Encryption would only help against someone who can read the server's disk — who
  could read the key too, since it's on the same disk — and it adds a way to lose the whole list.
- **Addresses never appear in logs.** A failed send logs the subject, not the recipient; logs outlive
  subscriptions.
- **Backups of `App_Data/` now contain personal data** and must be treated that way.

## Configuration

| Setting | Default | Notes |
|---|---|---|
| `Site:BaseUrl` | `http://localhost:5178` | **Must be the public address in production.** Every link in every email is built from it; a wrong value silently breaks every unsubscribe link ever sent |
| `Subscriptions:SendHourPacific` | `7` | |
| `Subscriptions:MaxConfirmationsPerDay` | `50` | |
| `Subscriptions:MaxSignUpsPerAddressPerDay` | `3` | Per visitor address, counted in memory, so a restart resets it |
| `Subscriptions:MaxDigestsPerDay` | `400` | |

The Gmail account and password belong to [PRD 14](14-email-notifications.md); with no password set,
nothing is queued or sent and the site works unchanged.

## Known ceiling

**This doesn't scale past a few hundred subscribers, and that's accepted for now.** Gmail allows
roughly 500 messages a day from one account, and everything shares it:

| Use | Daily cap |
|---|---|
| Author notifications ([PRD 14](14-email-notifications.md)) | 25 |
| Traffic alert ([PRD 14](14-email-notifications.md)) | 1 |
| Confirmations | 50 |
| Daily email | 400 |
| **Total** | **476** of ~500 |

So **about 400 confirmed subscribers is the hard ceiling.** Past the daily-email cap, the rest of the
list gets nothing that day and a warning is logged. The fix isn't raising the numbers — that only
brings an account suspension closer — but moving the daily email to a bulk email service (Resend,
Postmark, SES). `SmtpMailer` is the only part that talks to the mail server, so that change doesn't
touch storage, scheduling or wording.

> **History — the first emails landed in spam (2026-09-11).** Not a sign-in problem: both ends are
> Gmail, so the standard sender checks (SPF, DKIM, DMARC) pass. The likely causes: every link pointed
> at `http://localhost:5178`, which looks suspicious to any filter, and the sending address had no
> reputation. A real domain, an email service and `Site__BaseUrl` pointing at the live site fix both;
> until then, expect spam in testing.

## Known gaps

- ~~**A teaser dated today and published after 7am** takes over a day that has already settled
  ([PRD 08](08-recycling-rotation.md)), so the site switches while subscribers already have the old
  one.~~ **Fixed 2026-11-04**: a settled day never changes, and a new teaser waits for the day
  after it arrives, so the email and the site always agree.
- ~~**A confirmation counts as sent when requested, not when delivered.**~~ **Fixed 2026-09-28**:
  a confirmation that never went out reopens its sign-up at once (see Confirmation limits).
- **A scanner running a full browser can unsubscribe someone** (see Unsubscribing).

## Non-goals

- A send time or time zone per subscriber
- More than one email a day, reminders, streak nudges or marketing
- Open or click tracking
- A subscriber list in `/admin`

## Acceptance criteria

### Sign-up dialog — `SubscribeDialogTests`

- [x] A new address is stored as pending and queues **exactly one** confirmation — the control case,
      without which the rest would pass on a dialog connected to nothing
- [x] An already-subscribed or already-pending address sees the **same screen** and queues nothing
      (mutation-verified)
- [x] A decoy hit and a submission inside 1.5 seconds both see that same screen and store nothing
      (mutation-verified)
- [x] An unusable address is the one message allowed to differ
- [x] The confirmation carries a full link with the subscriber's own token, and the screen points to
      the spam folder
- [x] Past an address's three sign-ups a day, the same screen, and nothing stored or queued; a
      caught bot uses up none of them
- [x] In the footer it starts closed behind its link; drawn by a page it opens at once, focused,
      with no link, and only once, so new parameters don't empty what was typed; its close button,
      Escape, backdrop and Done each tell the page once; other keys leave it open (mutation-verified)

### Offered after a solve: `ChallengeSignUpTests`

Added 2026-12-16. Each test and case here and in the dialog's new tests fails under at least one
of 30 deliberate breaks.

- [x] Not before a solve, even after a wrong answer; after one, in the Correct dialog and the block
      that stays, each saying it opens a dialog; not on a page other than the Challenge of the day
- [x] In the dialog, after Challenge a friend and before the solution; a link's look, no button class
- [x] Pressing either offer opens the footer's sign-up, with focus, and no second footer link; it's
      drawn only then, outside the Correct dialog and the page's column, and its stylesheet puts it
      over the Correct dialog
- [x] Escape or the backdrop closes the sign-up alone, the Correct dialog stays, and a second
      Escape closes that; closing puts focus back on the offer that opened it, the dialog's or the
      block's; closed, it opens again afresh
- [x] Signing up from the solve sends one confirmation, and Done goes back to the offer
- [x] What was typed survives the page's redraws; a new puzzle takes the sign-up away, and aims no
      focus at an offer that has gone

### Sign-up limits — `SignUpLimitTests`

From the security review of 2026-09-28.

- [x] Three a day per address and no more; other addresses unaffected; a new day starts afresh; an
      unknown addresses share one allowance (they were let through until the PR 74 review)
- [x] Past 10,000 addresses in a day, new ones wait for tomorrow while known ones keep their
      allowance
- [x] At 500 unconfirmed sign-ups a new address is neither stored nor sent anything; one under still
      is; a waiting sign-up can still ask again
- [x] Repeating a sign-up never rewrites the file
- [x] A confirmation dropped over the daily total, refused by the mail server, or pushed out of the
      full queue reopens its sign-up at once; one actually sent keeps its 24 hours; a confirmed
      subscriber is never touched

### Addresses and lifecycle — `SubscriptionTests`

- [x] Valid addresses normalised, unusable ones rejected; a line break is rejected **before** trimming
      could remove it (mutation-verified); masking hides the address but keeps it recognisable
- [x] Every address check has a row only it catches — display name, a quoted space, a quoted second
      `@`, a trailing dot, and `MailAddress` itself — where before most rows were caught twice and no
      single check could fail them (test audit, 2026-09-28)
- [x] Signing up twice sends one confirmation, and another after 24 hours; a confirmed address
      signing up again gets nothing
- [x] A wrong or empty token confirms and unsubscribes nothing; confirming twice is harmless
- [x] Unsubscribing **deletes** the record
- [x] Tokens are 64 hex characters, unique, and unrelated to the address: the same address signing
      up afresh elsewhere gets a different one
- [x] Unconfirmed sign-ups expire after 7 days; confirmed ones never do
- [x] Subscriptions survive a restart, and git itself confirms the file is ignored — so a later
      `!` line in `.gitignore` can't quietly undo the rule

### The daily email — `DailyDigestTests`

- [x] Nothing before 7am; after it, every confirmed subscriber gets one and an unconfirmed address
      never does (mutation-verified). **History:** that last check stopped working on 2026-09-17 —
      its made-up sign-up date aged past the 7-day expiry, so the send pruned it before any filter
      ran — until the test audit of 2026-09-28. The sign-up is now made by the real clock, and the
      store's own due list is checked directly as well
- [x] The email carries the challenge the rotation settled for that day, not yesterday's and not
      just any question in the bank
- [x] Running again the same day sends nothing (mutation-verified); a failed send retries on the next
      check; a new day sends again
- [x] The retry carries the same Message-ID as the try that reported failure; the next day's, and
      another subscriber's, differ (mutation-verified: a random ID, or one missing the date or the
      subscriber, each fail it)
- [x] The daily cap stops the send, and the rest stay owed
- [x] Confirming after the send waits for next morning; before it, gets that morning's
      (mutation-verified)
- [x] Each email carries its own unsubscribe link and both headers, and the site's challenge with
      **no answer or hint, in either version**

### Content and format — `SubscriptionTests`, `SmtpMailerTests`

- [x] Both versions carry the question and links, and neither an answer nor a hint; the *Solve
      today's challenge* button itself links to the site (the header's wordmark does too, and used
      to stand in for it)
- [x] **A teaser's picture** shows under the question at its full address on the site, with its
      description, and the plain version describes it — mutation-verified: left out, undescribed,
      never sent, and sent with an address relative to the site were each caught
- [x] **No email carries the brain emoji**; the header shows the duck from the site
      (2026-10-18, mutation-verified with the emoji put back and the duck taken out). It had
      stayed in the emails' header badge and footer line after the site dropped it
- [ ] A real digest with a picture shows it in Gmail and Apple Mail. Gmail fetches pictures
      through its own proxy, which Cloudflare's bot protection has to let through
- [x] Teaser text is HTML-encoded (mutation-verified)
- [x] The difficulty shows the site's rings and word in each level's colour, and each level's rings
      picture is in `wwwroot/img`; the confirmation link appears as a button **and** as printed text
- [x] **The site's look** (issue 70, 2026-12-05): the line over the question, then the question,
      then the button, with no title, card or "Question:" label; a phone drops the page's name; a
      long question is smaller past the site's length; every corner 6px or less, no shadow, no gold
      rule; the confirmation's title on the left. Mutation-verified, one break per check
- [x] As sent: plain text first, HTML last; a plain email stays one part; the unsubscribe headers
      survive; no line exceeds 998 characters

### Unsubscribing — `UnsubscribePageTests`, `OneClickUnsubscribeTests`

- [x] Opening the link in a browser unsubscribes, with no button on the page
- [x] A plain fetch — what a scanner does — changes nothing, checked in both a component test and
      over real requests (mutation-verified)
- [x] A used or broken link says "You're not subscribed" instead of claiming success
- [x] The RFC 8058 POST unsubscribes and answers 200; an unknown token also gets 200
      (mutation-verified: removing the route order brings back the 500)

### Verified by hand — 2026-09-11

- [x] End to end through Gmail: signed up, the confirmation arrived, the link confirmed, and the
      daily email arrived within a minute
- [x] The styled email displays correctly at desktop and phone widths
- [x] The styled email in a real inbox — it arrived, and **landed in spam** (see Known ceiling)
- [x] One-click unsubscribe from a real email removed the subscriber with no further click
- [ ] Gmail's own Unsubscribe button — needs the public HTTPS site

### Verified by hand, 2026-12-16: offered after a solve

On the local site with email off, on a made-up teaser whose solution is as long as the bank's
longest. The form was opened and closed, never submitted.

- [x] 1280x800: the offer sits under Challenge a friend, in sight, on one line, and puts 33px
      more between that and the solution; the dialog's content was already 1503px in a 750px
      dialog. The sign-up opens over the dialog with focus in it;
      Escape closes it alone with focus back on the offer, and a second Escape closes the dialog
- [x] The block that stays: the offer under Challenge a friend; a backdrop click closes the sign-up
      and focus goes back to the block's offer
- [x] 375x812: the offer fits on one line in the dialog and the block; text typed in the field
      stays through the countdown's redraws; a backdrop click closes the sign-up and leaves the dialog
- [x] The footer link still opens and closes the sign-up as before

### Not covered

- [ ] The confirm page has no component test
- [ ] `ConfirmationSender`'s sending loop (its budget is covered by PRD 14's tests)

## Implementation notes

The dialog is `Components/SubscribeDialog.razor`: in the home page's footer, and drawn by
`Components/ChallengeView.razor` with `OpenAtOnce` once an offer after a solve is pressed. The confirm and unsubscribe
pages are `Components/Pages/ConfirmSubscription.razor` and `Unsubscribe.razor`; the one-click POST is
`Services/SubscriptionEndpoints.cs`. `Services/SubscriberStore.cs` owns `subscribers.json` — the
lifecycle, tokens and retention; `Services/ConfirmationMail.cs` queues and sends confirmations under
the daily total; `Services/DailyDigestService.cs` is the 7am send; `Services/SmtpMailer.cs` sends
everything (shared with PRD 14). The emails' wording is `Models/SubscriptionMail.cs`, their HTML shell
`Models/EmailLayout.cs` (mirroring `app.css`), and address checking and masking
`Models/EmailAddress.cs`.

> The dialog runs on the visitor's live connection, so it only ever **queues** a confirmation. Sending
> happens in the background, where a slow mail server can't cost a visitor their page.
