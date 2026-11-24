// This optional plugin publishes one read-only accessibility value. It uses
// the button's CSS fill and never reads lyrics, account data or screen pixels.
plugin.onLoad(() => {
    let output = null;
    const visible = node => {
        if (!node || !node.isConnected) return false;
        const bounds = node.getBoundingClientRect();
        const style = getComputedStyle(node);
        return bounds.width > 0 && bounds.height > 0 && bounds.right > 0 && bounds.bottom > 0 &&
            bounds.left < innerWidth && bounds.top < innerHeight && style.visibility === "visible" && style.opacity !== "0";
    };

    function clear() {
        if (output) output.remove();
        output = null;
    }

    function publish() {
        const page = document.getElementById("page_pc_songplay");
        if (!visible(page) || !visible(page.querySelector("#mod_pc_lyric_record"))) { clear(); return; }
        const buttons = Array.from(document.querySelectorAll(
            '#page_pc_mini_bar button#btn_pc_minibar_play[data-testid="tid_playbar_play_btn"]')).filter(node => node.isConnected);
        // The stock toolbar may hide its only button while the lyrics stay open.
        const candidates = buttons.length === 1 ? buttons : buttons.filter(visible);
        if (candidates.length !== 1) { clear(); return; }
        const style = getComputedStyle(candidates[0]);
        const color = /^rgba?\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)(?:\s*,\s*([.\d]+))?\s*\)$/.exec(style.backgroundColor);
        if (!color || (color[4] !== undefined && Number(color[4]) !== 1) || style.backgroundImage !== "none" || style.opacity !== "1") {
            clear(); return;
        }
        const channels = color.slice(1, 4).map(Number);
        if (channels.some(value => value > 255)) { clear(); return; }
        if (!output || output.parentElement !== page) {
            clear();
            output = document.createElement("input");
            output.id = "musicwallpaper-lyrics-button-fill-v1";
            output.type = "text";
            output.readOnly = true;
            output.tabIndex = -1;
            output.setAttribute("aria-label", "MusicWallpaper 歌词播放键填充色");
            output.setAttribute("aria-live", "off");
            output.style.cssText = "position:absolute;left:0;top:0;width:1px;height:1px;margin:0;border:0;padding:0;clip-path:inset(50%);overflow:hidden;pointer-events:none";
            page.appendChild(output);
        }
        const rgb = channels.map(value => value.toString(16).padStart(2, "0")).join("");
        output.value = Math.floor(Date.now() / 1000) + ":" + rgb;
    }

    publish();
    const timer = setInterval(publish, 1500);
    const stop = () => { clearInterval(timer); clear(); };
    window.addEventListener("pagehide", stop, { once: true });
    if (typeof plugin.addEventListener === "function") plugin.addEventListener("unload", stop, { once: true });
});
