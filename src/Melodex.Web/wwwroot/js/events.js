// Reads GET /events with the browser's own EventSource and tells .NET each kind of change as it arrives.
// EventSource reconnects by itself after a dropped connection, but gives up on a refusal, such as before signing in:
// then this tries again, more slowly each time, or at once when asked. A phone can leave it looking open but dead while
// the app is in the background, as iOS Safari does, so coming back after a while starts it afresh: opening again tells
// .NET, and everything catches up on what it missed (#346).
const kinds = ['requests', 'listen', 'library', 'tasks', 'marks', 'queue', 'plays'];

export function listen(target) {
    let source = null;
    let timer = null;
    let delay = 1000;
    let stopped = false;

    function connect() {
        clearTimeout(timer);
        source?.close();
        source = new EventSource('api/v1/events');
        source.onopen = () => {
            delay = 1000;
            target.invokeMethodAsync('Opened');
        };
        source.onerror = () => {
            target.invokeMethodAsync('Closed');
            if (source.readyState !== EventSource.CLOSED || stopped)
                return;
            timer = setTimeout(connect, delay);
            delay = Math.min(delay * 2, 30000);
        };
        for (const kind of kinds)
            source.addEventListener(kind, () => target.invokeMethodAsync('Changed', kind));
    }

    // Hidden for longer than this, it's started afresh on coming back.
    const away = 5000;
    let hiddenAt = document.visibilityState === 'hidden' ? Date.now() : null;
    let reopenedAt = 0;

    function reopen() {
        hiddenAt = null;
        reopenedAt = Date.now();
        delay = 1000;
        connect();
    }

    function visibility() {
        if (document.visibilityState === 'hidden')
            hiddenAt ??= Date.now();
        else if (!stopped && hiddenAt !== null && Date.now() - hiddenAt >= away)
            reopen();
        else
            hiddenAt = null;
    }

    function hide() {
        hiddenAt ??= Date.now();
    }

    // Restored from the back-forward cache, its connection was shut however long it was away.
    function shown(event) {
        if (event.persisted && !stopped && Date.now() - reopenedAt > 1000)
            reopen();
    }

    document.addEventListener('visibilitychange', visibility);
    window.addEventListener('pagehide', hide);
    window.addEventListener('pageshow', shown);

    connect();
    return {
        reconnect: () => {
            if (source?.readyState !== EventSource.OPEN) {
                delay = 1000;
                connect();
            }
        },
        dispose: () => {
            stopped = true;
            document.removeEventListener('visibilitychange', visibility);
            window.removeEventListener('pagehide', hide);
            window.removeEventListener('pageshow', shown);
            clearTimeout(timer);
            source?.close();
        },
    };
}
