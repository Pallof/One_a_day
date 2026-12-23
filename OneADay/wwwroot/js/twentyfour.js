// Space bar deals the next hand in the Twenty Four game.
// A document-level listener, because after a solve there's nothing sensible
// focused for a component-level handler to hang off.
window.oadTwentyFour = {
    _handler: null,
    _spaceOwner: null,

    // The focus-tracking listeners beside it, as [event, handler] pairs, to take off again.
    _focusListeners: [],

    // Visibility listener for 24 Blitz tab-leave detection (OAD-33).
    _visibilityHandler: null,
    _blitzOwner: null,

    register: function (dotNetRef, owner) {
        this._clearSpace();
        this._spaceOwner = owner ?? dotNetRef;

        // The button the player reached with the keyboard, if any: space presses that one, as on
        // any page. A button clicked with the mouse doesn't keep it, so clicking High scores and
        // then pressing space still deals. Chrome focuses a clicked button too, and counts it as
        // keyboard-focused the moment a key goes down, so :focus-visible can't tell the two apart
        // (cold review, 2026-10-30). Focus that arrives while a pointer is pressed is the mouse's.
        let pressing = false;
        let keyboardFocused = null;
        this._focusListeners = [
            ['pointerdown', () => { pressing = true; }],
            ['pointerup', () => { pressing = false; }],
            ['pointercancel', () => { pressing = false; }],
            ['focusin', (event) => { keyboardFocused = pressing ? null : event.target; }],
        ];
        for (const [type, listener] of this._focusListeners) {
            document.addEventListener(type, listener, true);
        }

        this._handler = (event) => {
            if (event.code !== 'Space' && event.key !== ' ') {
                return;
            }
            // Never steal the space bar from someone typing — the expression box
            // needs it ("3 + 5"), as does any other field on the page, the animal picker among them.
            const active = document.activeElement;
            const tag = active ? active.tagName.toLowerCase() : '';
            if (tag === 'input' || tag === 'textarea' || tag === 'select' || (active && active.isContentEditable)) {
                return;
            }
            // Nor from a button reached with the keyboard, whose own press space is: "How to play"
            // wouldn't open.
            if (tag === 'button' && !active.disabled && active === keyboardFocused) {
                return;
            }
            // Space scrolls the page by default; the deal is the intent here.
            event.preventDefault();
            dotNetRef.invokeMethodAsync('DealFromSpaceBar').catch(() => {});
        };
        document.addEventListener('keydown', this._handler);
    },

    // Whether this browser folded the board last time. Kept in localStorage, which can be
    // switched off or full; then the board just starts open, and folding lasts the visit.
    boardHidden: function () {
        try {
            return localStorage.getItem('oad-24-board-hidden') === 'yes';
        } catch (e) {
            return false;
        }
    },

    setBoardHidden: function (hidden) {
        try {
            if (hidden) {
                localStorage.setItem('oad-24-board-hidden', 'yes');
            } else {
                localStorage.removeItem('oad-24-board-hidden');
            }
        } catch (e) {
            // Not remembered; nothing else depends on it.
        }
    },

    // Blitz on a phone: Go is at the foot of the rules, so once the countdown starts the game's box
    // is brought up, and the cards and keypad are on screen when the hand comes. A laptop's window
    // holds the whole game, so it's left where it is.
    scrollToGame: function () {
        if (window.matchMedia('(hover: hover) and (pointer: fine)').matches) {
            return;
        }
        const box = document.querySelector('.tf-hand-box');
        if (box) {
            box.scrollIntoView({ block: 'start' });
        }
    },

    // How the rules stood as the page loaded, in both games: 'hidden', folded by the player; 'first',
    // folded to the first line on a phone that has never said; or 'shown'. Read from the class the
    // script in the page's head put on its root from what this browser remembers (App.razor), so the
    // live page draws what's already showing.
    rulesFold: function () {
        const root = document.documentElement.classList;
        return root.contains('oad-24-rules-hidden') ? 'hidden'
            : root.contains('oad-24-rules-first') ? 'first'
            : 'shown';
    },

    // Rules pressed: remembered either way, as 'oad-24-rules-hidden-2', so rules opened on a phone stay
    // open next time. Renamed from 'oad-24-rules-hidden' (2026-12-08), so rules folded before their
    // first line said cards could be dragged were open once more, and returning players saw what's
    // new (author's decision); the old name is cleared as this script loads. The classes on the page's
    // root follow the player's choice too, so it holds for the visit even where it can't be kept.
    setRulesHidden: function (hidden) {
        const root = document.documentElement.classList;
        root.toggle('oad-24-rules-hidden', hidden);
        root.remove('oad-24-rules-first');
        try {
            localStorage.setItem('oad-24-rules-hidden-2', hidden ? 'yes' : 'no');
        } catch (e) {
            // Not remembered; nothing else depends on it.
        }
    },

    // Registers visibilitychange listener for 24 Blitz (OAD-33): leaving the tab during a game
    // notifies the server so it can swap the hand on return (spending a pass) or log the tab-leave.
    registerBlitz: function (dotNetRef, owner) {
        this._clearBlitz();
        this._blitzOwner = owner ?? dotNetRef;
        this._visibilityHandler = () => {
            if (document.visibilityState === 'hidden') {
                dotNetRef.invokeMethodAsync('OnTabHidden').catch(() => {});
            } else if (document.visibilityState === 'visible') {
                dotNetRef.invokeMethodAsync('OnTabVisible').catch(() => {});
            }
        };
        document.addEventListener('visibilitychange', this._visibilityHandler);
    },

    _clearSpace: function () {
        if (this._handler) {
            document.removeEventListener('keydown', this._handler);
            this._handler = null;
        }
        for (const [type, listener] of this._focusListeners) {
            document.removeEventListener(type, listener, true);
        }
        this._focusListeners = [];
        this._spaceOwner = null;
    },

    _clearBlitz: function () {
        if (this._visibilityHandler) {
            document.removeEventListener('visibilitychange', this._visibilityHandler);
            this._visibilityHandler = null;
        }
        this._blitzOwner = null;
    },

    unregister: function (owner) {
        if (!owner || this._spaceOwner === owner) {
            this._clearSpace();
        }
        if (!owner || this._blitzOwner === owner) {
            this._clearBlitz();
        }
    },
};

// The rules' fold is put on by the script in the page's head (App.razor), not here: this one runs at
// the end of the page, after the rules have been drawn, so a fold put on here made them shut under
// the player (first-time-visitor review, 2026-12-16).
try {
    localStorage.removeItem('oad-24-rules-hidden');
} catch (e) {
    // Nothing to clear where storage is off.
}

// Combining cards, in both games (Blitz never registers above). Installed once, for the page's
// whole life, and acting only on the cards and the operation buttons.
(function () {
    // Firefox starts a drag only once something is put on it. The server tracks which card it is.
    // A type of its own, not text: a text box takes dropped text, so a card dropped on the answer
    // box would have typed "8 over 3" into it (cold review, 2026-12-06).
    document.addEventListener('dragstart', function (event) {
        const card = event.target instanceof Element ? event.target.closest('.tf-hand-cards .tf-card') : null;
        if (card && event.dataTransfer) {
            event.dataTransfer.setData('application/x-stumpty-card', card.getAttribute('aria-label') || '');
            event.dataTransfer.effectAllowed = 'move';
        }
    });

    // "/" picks divide from a card or an operation button. Left alone, Firefox opens its quick find.
    document.addEventListener('keydown', function (event) {
        const from = event.target instanceof Element ? event.target.closest('.tf-hand-cards, .tf-ops') : null;
        if (from && (event.key === '/' || event.key === "'")) {
            event.preventDefault();
        }
    });
})();
