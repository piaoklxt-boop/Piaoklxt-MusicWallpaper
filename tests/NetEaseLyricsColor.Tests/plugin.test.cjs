const { test } = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const pluginSource = fs.readFileSync(path.join(__dirname, "../../src/NetEaseLyricsColor/index.js"), "utf8");


function fixture() {
    const timers = new Set();
    const pageEvents = {};
    const pluginEvents = {};
    const bounds = { width: 100, height: 40, left: 0, top: 0, right: 100, bottom: 40 };
    function element() {
        return {
            isConnected: true, attributes: {}, style: { visibility: "visible", opacity: "1", backgroundImage: "none" },
            getBoundingClientRect: () => bounds,
            setAttribute(name, value) { this.attributes[name] = value; },
            removeAttribute(name) { delete this.attributes[name]; }
        };
    }
    const page = element(), lyrics = element(), button = element();
    let candidates = [button], output;
    page.appendChild = node => { output = node; node.parentElement = page; };
    function createElement(tag) {
        assert.equal(tag, "input");
        const field = element();
        field.remove = () => { output = undefined; field.parentElement = null; };
        return field;
    }
    page.querySelector = selector => selector === "#mod_pc_lyric_record" ? lyrics : null;
    vm.runInNewContext(pluginSource, {
        window: { addEventListener(name, fn) { pageEvents[name] = fn; } }, innerWidth: 1000, innerHeight: 800,
        plugin: { onLoad(fn) { fn(); }, addEventListener(name, fn) { pluginEvents[name] = fn; } },
        document: {
            createElement,
            getElementById: id => id === "page_pc_songplay" ? page : null,
            querySelectorAll(selector) {
                assert.equal(selector, '#page_pc_mini_bar button#btn_pc_minibar_play[data-testid="tid_playbar_play_btn"]');
                return candidates;
            }
        },
        getComputedStyle: node => node.style,
        setInterval(fn) { timers.add(fn); return fn; },
        clearInterval(fn) { timers.delete(fn); }
    });
    return { page, lyrics, button, get value() { return output?.value; }, tick: () => timers.forEach(fn => fn()), unload: () => pluginEvents.unload(),
        replace: (elements) => { candidates = elements; }, element };
}

test("only the selected button's opaque fill is published", () => {
    const f = fixture();
    f.button.style.color = "rgb(255, 255, 255)";
    f.button.style.backgroundColor = "rgb(244, 18, 37)";
    f.tick();
    assert.match(f.value, /^\d+:f41225$/);
    f.button.style.backgroundColor = "rgb(255, 255, 255)";
    f.tick();
    assert.match(f.value, /:ffffff$/);
    f.button.style.backgroundColor = "rgba(255, 255, 255, 0)";
    f.tick();
    assert.equal(f.value, undefined);
});

test("a hidden toolbar still publishes a unique connected play button and withdraws an ambiguous or transparent fill", () => {
    const f = fixture();
    f.button.style.backgroundColor = "rgb(244, 18, 37)";
    f.tick();
    assert.match(f.value, /:f41225$/);
    f.button.getBoundingClientRect = () => ({ width: 0, height: 0, left: 0, right: 0, top: 0, bottom: 0 });
    f.button.style.backgroundColor = "rgb(20, 80, 192)";
    f.tick();
    assert.match(f.value, /:1450c0$/);
    const duplicate = f.element();
    duplicate.getBoundingClientRect = f.button.getBoundingClientRect;
    f.replace([f.button, duplicate]);
    f.tick();
    assert.equal(f.value, undefined);
    f.replace([f.button]);
    f.button.style.backgroundColor = "rgba(20, 80, 192, 0)";
    f.tick();
    assert.equal(f.value, undefined);
    f.button.style.backgroundColor = "rgb(20, 80, 192)";
    f.button.isConnected = false;
    f.tick();
    assert.equal(f.value, undefined);
});

test("missing lyrics, ambiguous controls, gradients and plugin unload withdraw the marker", () => {
    const f = fixture();
    f.button.style.backgroundColor = "rgb(0, 0, 0)";
    f.tick();
    assert.match(f.value, /:000000$/);
    f.lyrics.isConnected = false; f.tick();
    assert.equal(f.value, undefined);
    f.lyrics.isConnected = true; f.replace([f.button, f.element()]); f.tick();
    assert.equal(f.value, undefined);
    f.replace([f.button]); f.button.style.backgroundImage = "linear-gradient(red, blue)"; f.tick();
    assert.equal(f.value, undefined);
    f.button.style.backgroundImage = "none"; f.tick();
    assert.ok(f.value);
    f.unload(); f.tick();
    assert.equal(f.value, undefined);
});
