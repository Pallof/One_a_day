// "Challenge a friend" (OAD-42; PRD 12 and PRD 07). Each button is handed to attach() once it's
// drawn, and the press is handled here rather than on the server: a phone opens its share menu
// only from inside the tap itself, and a browser lets the clipboard be written only then too, and
// a round trip to the server takes longer than either waits.
//
// On a touch screen with a share menu, the menu, which can pass the link to any app. Anywhere
// else, a laptop included, the words and the link go to the clipboard, ready to paste: a laptop's
// share menu, where there is one, offers fewer places than the chat a laptop already has open.
// The text and the link are read from the button at the press, and how it went is sent back to
// the component, which says so on the button.
window.oadShare = {
    attach: function (button, dotNetRef) {
        if (!button) {
            return;
        }
        // The latest component to hand this button over is the one told how a press went.
        button.oadShareRef = dotNetRef;
        if (button.oadShareAttached) {
            return;
        }
        button.oadShareAttached = true;
        button.addEventListener('click', async function () {
            // A second tap while the first is still going, the share menu still open, does nothing.
            if (button.oadSharing) {
                return;
            }
            button.oadSharing = true;
            let outcome;
            try {
                outcome = await window.oadShare.send(
                    button.getAttribute('data-share-text') || '',
                    button.getAttribute('data-share-url') || '');
            } finally {
                button.oadSharing = false;
            }
            try {
                await button.oadShareRef.invokeMethodAsync('Shared', outcome);
            } catch (e) {
                // The page went while the menu was open; nothing left to tell.
            }
        });
    },

    // 'shared', 'cancelled', 'copied' or 'failed'.
    send: async function (text, url) {
        const data = { text: text, url: url };
        const touch = window.matchMedia && window.matchMedia('(pointer: coarse)').matches;
        if (touch && navigator.share && (!navigator.canShare || navigator.canShare(data))) {
            try {
                await navigator.share(data);
                return 'shared';
            } catch (e) {
                // Closed without sending, or another share menu is already open: nothing to copy over it.
                if (e && (e.name === 'AbortError' || e.name === 'InvalidStateError')) {
                    return 'cancelled';
                }
                // Refused for another reason: try the clipboard instead.
            }
        }
        const words = text + ' ' + url;
        try {
            await navigator.clipboard.writeText(words);
            return 'copied';
        } catch (e) {
            // Refused or missing: some in-app browsers, the ones chat apps open links in, refuse it.
            // The older way still works there while the tap counts.
            return window.oadShare.copyTheOldWay(words) ? 'copied' : 'failed';
        }
    },

    // A hidden box holding the words, selected and copied, then taken away, and the focus put back.
    // Read-only, so a phone doesn't bring up its keyboard; 12pt, so an iPhone doesn't zoom in on it;
    // and selected by range too, as select() alone selects nothing in a read-only box on an iPhone.
    copyTheOldWay: function (words) {
        const focused = document.activeElement;
        const box = document.createElement('textarea');
        box.value = words;
        box.setAttribute('readonly', '');
        box.style.cssText = 'position:fixed;top:0;left:-9999px;opacity:0;font-size:12pt';
        document.body.appendChild(box);
        let copied = false;
        try {
            box.select();
            box.setSelectionRange(0, words.length);
            copied = document.execCommand('copy');
        } catch (e) {
            copied = false;
        }
        box.remove();
        if (focused && focused.focus) {
            focused.focus();
        }
        return copied;
    }
};
