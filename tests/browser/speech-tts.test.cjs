'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../../src/AiInterview.Web/wwwroot/js/speech.js'), 'utf8');
const voice = (name, lang, extra = {}) => ({ name, lang, voiceURI: `${lang}:${name}`, default: false, ...extra });
const flush = async () => { for (let i = 0; i < 6; i++) await Promise.resolve(); };
const settle = () => new Promise(resolve => setImmediate(resolve));

function harness({ voices = [], language = 'vi-VN', storage = new Map(), storageFails = false, Audio, AudioContext, fetch, document } = {}) {
    let installed = voices, timerId = 0;
    const timers = new Map(), listeners = new Map(), spoken = [], notices = [];
    const synth = {
        cancelled: 0,
        getVoices: () => installed,
        addEventListener: (name, callback) => listeners.set(name, callback),
        cancel() { this.cancelled++; },
        speak: utterance => spoken.push(utterance)
    };
    const window = { Audio, AudioContext, fetch, speechSynthesis: synth, SpeechSynthesisUtterance: class { constructor(text) { this.text = text; } },
        localStorage: { getItem: key => { if (storageFails) throw new Error('Denied'); return storage.get(key); }, setItem: (key, value) => { if (storageFails) throw new Error('Denied'); storage.set(key, value); } } };
    vm.runInNewContext(source, { window, document, URL: { createObjectURL: () => 'blob:audio', revokeObjectURL() {} }, setTimeout(fn, ms) { const id = ++timerId; timers.set(id, { fn, ms }); return id; }, clearTimeout: id => timers.delete(id) });
    const adapter = new window.InterviewSpeech.BrowserTextToSpeech(language);
    const element = () => ({ value: '', disabled: false, textContent: '', children: [], events: {}, ownerDocument: { createElement: () => ({}) },
        addEventListener(name, callback) { this.events[name] = callback; }, replaceChildren() { this.children = []; }, appendChild(value) { this.children.push(value); } });
    const voiceSelect = element(), rateSelect = element(), statusElement = element();
    adapter.bindControls({ voiceSelect, rateSelect, statusElement, notice: message => notices.push(message) });
    return { adapter, synth, spoken, notices, voiceSelect, rateSelect, statusElement, storage, timers,
        install(voices, fireEvent = true) { installed = voices; if (fireEvent) listeners.get('voiceschanged')?.(); },
        async timeout() { const pending = [...timers.values()]; assert.ok(pending.length); for (const timer of pending) timer.fn(); await flush(); },
        drain() { let index = 0; while (index < spoken.length) { assert.ok(index < 1000); spoken[index++].onend(); } }
    };
}

function wavBytes(samples, extraChunk = false, channels = 1) {
    const header = Buffer.alloc(36); header.write('RIFF', 0, 'latin1'); header.writeUInt32LE(0xFFFFFFFF, 4); header.write('WAVE', 8, 'latin1'); header.write('fmt ', 12, 'latin1');
    header.writeUInt32LE(16, 16); header.writeUInt16LE(1, 20); header.writeUInt16LE(channels, 22); header.writeUInt32LE(24000, 24); header.writeUInt32LE(48000 * channels, 28); header.writeUInt16LE(2 * channels, 32); header.writeUInt16LE(16, 34);
    const extra = extraChunk ? Buffer.from([0x4c, 0x49, 0x53, 0x54, 3, 0, 0, 0, 1, 2, 3, 0]) : Buffer.alloc(0);
    const data = Buffer.alloc(8 + samples.length * 2); data.write('data', 0, 'latin1'); data.writeUInt32LE(0xFFFFFFFF, 4);
    samples.forEach((sample, index) => data.writeInt16LE(sample, 8 + index * 2));
    return new Uint8Array(Buffer.concat([header, extra, data]));
}
function streamResponse(chunks, source = 'vieneu') {
    const queue = [...chunks]; let wake = null;
    const next = value => value === null ? { done: true } : { done: false, value };
    const reader = { cancelled: false,
        read() { if (this.cancelled) return Promise.resolve({ done: true }); if (queue.length) return Promise.resolve(next(queue.shift())); return new Promise(resolve => { wake = resolve; }); },
        cancel() { this.cancelled = true; wake?.({ done: true }); wake = null; return Promise.resolve(); } };
    return { ok: true, status: 200, reader, headers: { get: name => name === 'X-Speech-Source' ? source : null }, blob: async () => 'wav',
        body: { getReader: () => reader, cancel() { reader.cancelled = true; return Promise.resolve(); } },
        push(value) { if (!wake) { queue.push(value); return; } const resolve = wake; wake = null; resolve(next(value)); } };
}
function audioContextClass(log) {
    return class { constructor() { this.currentTime = 0; this.state = 'running'; this.destination = {}; log.contexts.push(this); }
        createBuffer(channels, frames, rate) { const data = []; return { channels, frames, duration: frames / rate, data, copyToChannel(samples, channel) { data[channel] = Array.from(samples); } }; }
        createBufferSource() { const source = { connect() {}, start(at) { source.at = at; log.sources.push(source); } }; return source; }
        resume() { return Promise.resolve(); }
        close() { this.closed = true; return Promise.resolve(); } };
}

test('TTS waits for asynchronous voice discovery and selects the requested language', async () => {
    const h = harness(); const speaking = h.adapter.speak('Bạn giải thích giúp mình.');
    await flush(); assert.equal(h.spoken.length, 0);
    const correct = voice('Vietnamese', 'vi-VN');
    h.install([voice('English default', 'en-US', { default: true }), correct]);
    assert.equal(await speaking, true); assert.equal(h.spoken[0].voice, correct); assert.equal(h.spoken[0].lang, 'vi-VN');
    assert.equal(h.timers.size, 0); assert.equal(h.voiceSelect.children.length, 2);
});

test('TTS reports a missing language instead of speaking Vietnamese through an English voice', async () => {
    const h = harness({ voices: [voice('English', 'en-US')] });
    const speaking = h.adapter.speak('Câu hỏi tiếng Việt.'); await h.timeout();
    assert.equal(await speaking, false); assert.equal(h.spoken.length, 0); assert.equal(h.notices.length, 1);
    assert.match(h.notices[0], /tiếng Việt/); assert.equal(h.voiceSelect.disabled, true);
});

test('TTS rechecks discovered voices after the timeout even when the browser emits no event', async () => {
    const h = harness(); const speaking = h.adapter.speak('Câu hỏi.');
    h.install([voice('Vietnamese', 'vi-VN')], false); await h.timeout();
    assert.equal(await speaking, true); assert.equal(h.spoken.length, 1);
});

test('stopping while voices load cancels the pending read and clears its timer', async () => {
    const h = harness(); const speaking = h.adapter.speak('Không được đọc sau khi dừng.');
    h.adapter.stop(); h.install([voice('Vietnamese', 'vi-VN')]);
    assert.equal(await speaking, false); assert.equal(h.spoken.length, 0); assert.equal(h.timers.size, 0);
});

test('a compatible English regional voice uses its own language, never Vietnamese', async () => {
    const english = voice('British English', 'en-GB');
    const h = harness({ language: 'en-US', voices: [voice('Vietnamese', 'vi-VN'), english] });
    await h.adapter.speak('Explain this approach.');
    assert.equal(h.spoken[0].voice, english); assert.equal(h.spoken[0].lang, 'en-GB');
    assert.equal(h.voiceSelect.children.length, 2);
});

test('manual voice and speed preferences survive reload and remain separate for each language', async () => {
    const voices = [voice('Natural Voice', 'vi-VN'), voice('Chosen Voice', 'vi-VN'), voice('English Voice', 'en-US')];
    const h = harness({ voices }); h.voiceSelect.value = voices[1].voiceURI; h.voiceSelect.events.change();
    h.rateSelect.value = '0.85'; h.rateSelect.events.change();
    const restored = harness({ voices, storage: h.storage }); await restored.adapter.speak('Kiểm tra giọng đã chọn.');
    assert.equal(restored.spoken[0].voice, voices[1]); assert.equal(restored.spoken[0].rate, 0.85);
    const english = harness({ voices, storage: h.storage, language: 'en-US' }); await english.adapter.speak('English question.');
    assert.equal(english.spoken[0].voice, voices[2]); assert.equal(english.spoken[0].rate, 1);
});

test('invalid saved voices and rates cannot force a wrong-language voice or unsafe speed', async () => {
    const english = voice('English', 'en-US'), vietnamese = voice('Vietnamese', 'vi-VN');
    const storage = new Map([['interview-speech:vi', JSON.stringify({ voiceURI: english.voiceURI, rate: 100 })]]);
    const h = harness({ voices: [english, vietnamese], storage }); await h.adapter.speak('Xin chào.');
    assert.equal(h.spoken[0].voice, vietnamese); assert.equal(h.spoken[0].rate, 1);
});

test('the default speed is 1x while a speed saved before the change is kept', async () => {
    const fresh = harness({ voices: [voice('Vietnamese', 'vi-VN')] }); await fresh.adapter.speak('Xin chào.');
    assert.equal(fresh.rateSelect.value, '1'); assert.equal(fresh.spoken[0].rate, 1);
    const saved = harness({ voices: [voice('Vietnamese', 'vi-VN')], storage: new Map([['interview-speech:vi', JSON.stringify({ voiceURI: '', rate: 0.95 })]]) }); await saved.adapter.speak('Xin chào.');
    assert.equal(saved.rateSelect.value, '0.95'); assert.equal(saved.spoken[0].rate, 0.95);
});

test('normalization preserves Vietnamese accents and prose while removing Markdown and fenced code', () => {
    const h = harness();
    const text = '# Câu hỏi\nGiải thích **kế thừa** trong `C#`, OOP và [tài liệu](https://example.test).\n```csharp\nvar shouldNotBeRead = 100;\n```\nGiữ tiếng Việt có dấu.';
    const spoken = h.adapter.normalize(text);
    assert.match(spoken, /Giải thích kế thừa trong C thăng, lập trình hướng đối tượng/);
    assert.match(spoken, /tài liệu/); assert.match(spoken, /Đoạn mã được hiển thị trên màn hình/);
    assert.match(spoken, /Giữ tiếng Việt có dấu/); assert.doesNotMatch(spoken, /shouldNotBeRead|```|https:/);
    assert.equal(h.adapter.normalize('Dùng user_id và phép tính x*y.'), 'Dùng user_id và phép tính x*y.');
});

test('English speech expands technical notation without changing the visible source question', () => {
    const h = harness({ language: 'en-US' }); const input = 'Explain C#, C++, ASP.NET, OOP and API.';
    assert.equal(h.adapter.normalize(input), 'Explain C sharp, C plus plus, A S P dot net, object oriented programming and A P I.');
    assert.equal(input, 'Explain C#, C++, ASP.NET, OOP and API.');
});

test('line breaks, dashes and slashes become natural spoken pauses and words', () => {
    const vi = harness(); const en = harness({ language: 'en-US' });
    assert.equal(vi.adapter.normalize('Bối cảnh dự án\n- Thiết kế REST/GraphQL\n- Kiểm thử — ví dụ cụ thể\nBạn chọn gì?'),
        'Bối cảnh dự án. Thiết kế REST hoặc GraphQL. Kiểm thử, ví dụ cụ thể. Bạn chọn gì?');
    assert.equal(en.adapter.normalize('Context: a legacy service\nCompare input / output - then decide.'),
        'Context: a legacy service. Compare input or output, then decide.');
    assert.equal(vi.adapter.normalize('Tỉ lệ 1/2 vẫn giữ nguyên.'), 'Tỉ lệ 1/2 vẫn giữ nguyên.');
});

test('a long sentence is split at commas before falling back to word boundaries', async () => {
    const h = harness({ voices: [voice('Vietnamese', 'vi-VN')] });
    const clause = 'mình muốn nghe cách bạn xử lý tình huống này trong dự án thực tế';
    const input = `${Array(6).fill(clause).join(', ')}.`;
    await h.adapter.speak(input); h.drain();
    assert.ok(h.spoken.length > 1); assert.ok(h.spoken.every(item => item.text.length <= 240));
    assert.ok(h.spoken.slice(0, -1).every(item => item.text.endsWith(',')));
    assert.equal(h.spoken.map(item => item.text).join(' '), h.adapter.normalize(input));
});

test('Gemini audio plays first, a busy quota waits instead of switching voices, and only a missing AI voice falls back', async () => {
    const created = [], responses = [];
    class Audio { constructor(src) { this.src = src; created.push(this); } play() { return Promise.resolve(); } pause() { this.paused = true; } }
    const h = harness({ voices: [voice('Vietnamese', 'vi-VN')], Audio, fetch: async () => responses.shift() });
    const ok = { ok: true, status: 200, blob: async () => 'wav' }, busy = { ok: false, status: 503, headers: { get: () => '20' } };
    responses.push(ok);
    assert.equal(await h.adapter.speak('Câu hỏi.', '/s'), true); assert.equal(created.length, 1); assert.equal(h.spoken.length, 0);
    responses.push(busy, ok);
    const waiting = h.adapter.speak('Câu hỏi.', '/s'); await flush();
    assert.equal(created[0].paused, true); assert.match(h.notices.at(-1), /20 giây/); assert.equal(h.spoken.length, 0);
    await h.timeout(); assert.equal(await waiting, true); assert.equal(created.length, 2); assert.equal(h.spoken.length, 0);
    responses.push({ ok: false, status: 503, json: async () => ({ code: 'quota_daily', message: 'Giọng Gemini đã hết lượt hôm nay, sẽ có lại lúc 15:00.' }) }, ok);
    assert.equal(await h.adapter.speak('Câu hỏi.', '/s'), true); assert.match(h.notices.at(-1), /15:00/); assert.equal(responses.length, 1); assert.equal(h.spoken.length, 0);
    responses.length = 0;
    responses.push({ ok: false, status: 404 });
    assert.equal(await h.adapter.speak('Câu hỏi.', '/s'), true); assert.equal(h.spoken.length, 1);
});

test('long questions are spoken sequentially without cutting words or queuing duplicate sentences', async () => {
    const h = harness({ voices: [voice('Vietnamese', 'vi-VN')] });
    const input = `${'từ dài có dấu '.repeat(60).trim()}. Câu kết thúc?`;
    await h.adapter.speak(input); assert.equal(h.spoken.length, 1); h.drain();
    assert.ok(h.spoken.length > 3); assert.ok(h.spoken.every(item => item.text.length <= 240));
    assert.equal(h.spoken.map(item => item.text).join(' '), h.adapter.normalize(input));
});

test('a new read replaces old playback and stale end/error events cannot restart the old question', async () => {
    const h = harness({ voices: [voice('Vietnamese', 'vi-VN')] });
    await h.adapter.speak('Câu cũ thứ nhất. Câu cũ thứ hai.'); const old = h.spoken[0];
    await h.adapter.speak('Câu mới.'); old.onend(); old.onerror({ error: 'network' });
    assert.deepEqual(h.spoken.map(item => item.text), ['Câu cũ thứ nhất.', 'Câu mới.']); assert.equal(h.notices.length, 0);
});

test('browser playback errors stop the remaining chunks and show an actionable message', async () => {
    const h = harness({ voices: [voice('Vietnamese', 'vi-VN')] });
    await h.adapter.speak('Câu một. Câu hai.'); const first = h.spoken[0];
    first.onerror({ error: 'voice-unavailable' }); first.onend();
    assert.equal(h.spoken.length, 1); assert.equal(h.notices.length, 1); assert.match(h.notices[0], /chọn giọng khác/);
});

test('denied local storage does not prevent voice selection or playback', async () => {
    const h = harness({ voices: [voice('Vietnamese', 'vi-VN')], storageFails: true });
    h.adapter.setVoice(h.adapter.voices[0].voiceURI); h.adapter.setRate(1.1);
    assert.equal(await h.adapter.speak('Vẫn đọc được.'), true); assert.equal(h.spoken[0].rate, 1.1);
});

test('VieNeu audio at normal speed streams through AudioContext even when the WAV header and samples are split across chunks', async () => {
    const log = { contexts: [], sources: [] }, samples = [0, 16384, -16384, 32767, -32768, 1234, -1, 7], bytes = wavBytes(samples, true), dataAt = bytes.length - samples.length * 2;
    const stream = streamResponse([bytes.slice(0, 20), bytes.slice(20, dataAt + 3), bytes.slice(dataAt + 3, dataAt + 8), bytes.slice(dataAt + 8)]);
    let blobs = 0;
    const stage = { state: 'idle', getAttribute() { return this.state; }, setAttribute(name, value) { this.state = value; } };
    const h = harness({ voices: [voice('Vietnamese', 'vi-VN')], Audio: class { constructor() { blobs++; } }, AudioContext: audioContextClass(log), fetch: async () => stream, document: { getElementById: id => id === 'roomStage' ? stage : null } });
    h.adapter.setRate(1);
    const speaking = h.adapter.speak('Câu hỏi.', '/s'); await settle();
    assert.equal(dataAt, 56); assert.equal(log.sources.length, 3); assert.equal(stage.state, 'speaking');
    stream.push(null); assert.equal(await speaking, true); assert.equal(stage.state, 'speaking');
    assert.equal(blobs, 0); assert.equal(h.spoken.length, 0); assert.equal(log.contexts.length, 1);
    assert.deepEqual(log.sources.flatMap(source => source.buffer.data[0]), samples.map(sample => Math.fround(sample / 32768)));
    assert.equal(log.sources[0].at, 0.05);
    log.sources.slice(1).forEach((source, index) => assert.ok(Math.abs(source.at - log.sources[index].at - log.sources[index].buffer.duration) < 1e-9));
    assert.equal(log.contexts[0].closed, undefined); log.sources.at(-1).onended();
    assert.equal(log.contexts[0].closed, true); assert.equal(stream.reader.cancelled, true); assert.equal(stage.state, 'idle');
});

test('stereo VieNeu audio keeps each channel apart even when a frame is split between chunks', async () => {
    const log = { contexts: [], sources: [] }, left = [100, -200, 300], right = [-400, 500, -600], bytes = wavBytes([100, -400, -200, 500, 300, -600], false, 2);
    const stream = streamResponse([bytes.slice(0, 47), bytes.slice(47, 53), bytes.slice(53), null]);
    const h = harness({ voices: [voice('Vietnamese', 'vi-VN')], Audio: class {}, AudioContext: audioContextClass(log), fetch: async () => stream });
    h.adapter.setRate(1);
    assert.equal(await h.adapter.speak('Câu hỏi.', '/s'), true);
    assert.ok(log.sources.every(source => source.buffer.channels === 2)); assert.equal(log.sources.reduce((sum, source) => sum + source.buffer.frames, 0), 3);
    assert.deepEqual(log.sources.flatMap(source => source.buffer.data[0]), left.map(sample => Math.fround(sample / 32768)));
    assert.deepEqual(log.sources.flatMap(source => source.buffer.data[1]), right.map(sample => Math.fround(sample / 32768)));
});

test('another speed or a Gemini source keeps the blob player, and an unreadable VieNeu stream falls back to the browser voice', async () => {
    const log = { contexts: [], sources: [] }, created = [];
    let response;
    const h = harness({ voices: [voice('Vietnamese', 'vi-VN')], Audio: class { constructor(src) { created.push(src); } play() { return Promise.resolve(); } pause() {} }, AudioContext: audioContextClass(log), fetch: async () => response });
    h.adapter.setRate(0.95); response = streamResponse([wavBytes([1, 2]), null]);
    assert.equal(await h.adapter.speak('Câu hỏi.', '/s'), true); assert.equal(created.length, 1); assert.equal(log.contexts.length, 0);
    h.adapter.setRate(1); response = streamResponse([wavBytes([1, 2]), null], 'gemini');
    assert.equal(await h.adapter.speak('Câu hỏi.', '/s'), true); assert.equal(created.length, 2); assert.equal(log.contexts.length, 0);
    response = streamResponse([new Uint8Array([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]), null]);
    assert.equal(await h.adapter.speak('Câu hỏi.', '/s'), true);
    assert.equal(created.length, 2); assert.equal(log.contexts[0].closed, true); assert.equal(response.reader.cancelled, true);
    assert.equal(h.spoken.length, 1); assert.match(h.notices.at(-1), /Chưa có giọng đọc AI/);
});

test('stopping a VieNeu stream cancels the reader, silences scheduled audio and never resumes the old read', async () => {
    const log = { contexts: [], sources: [] }, bytes = wavBytes([5, 6, 7, 8]);
    let response = streamResponse([bytes.slice(0, 48)]);
    const h = harness({ voices: [voice('Vietnamese', 'vi-VN')], Audio: class {}, AudioContext: audioContextClass(log), fetch: async () => response });
    h.adapter.setRate(1);
    const speaking = h.adapter.speak('Câu hỏi.', '/s'); await settle();
    assert.equal(log.sources.length, 1);
    response.push(bytes.slice(48)); h.adapter.stop();
    assert.equal(response.reader.cancelled, true); assert.equal(log.contexts[0].closed, true);
    assert.equal(await speaking, true); await settle();
    assert.equal(log.sources.length, 1); assert.equal(h.spoken.length, 0); assert.equal(log.sources[0].onended, undefined);
    let answer; response = new Promise(resolve => { answer = resolve; });
    const stale = h.adapter.speak('Câu hỏi.', '/s'); h.adapter.stop();
    const late = streamResponse([bytes]); answer(late);
    assert.equal(await stale, true); assert.equal(late.reader.cancelled, true); assert.equal(log.contexts.length, 1); assert.equal(h.spoken.length, 0);
});

test('prefetch marks itself so the server can skip it and still reads the whole response so the server can cache the audio', async () => {
    let read = 0; const calls = [];
    const h = harness({ fetch: async (url, options) => { calls.push([url, options]); return { ok: true, arrayBuffer: async () => { read++; return new ArrayBuffer(0); } }; } });
    h.adapter.prefetch('/s'); await settle();
    assert.equal(read, 1); assert.equal(calls.length, 1); assert.equal(calls[0][0], '/s');
    assert.equal(calls[0][1].credentials, 'same-origin'); assert.equal(calls[0][1].headers['X-Speech-Prefetch'], '1');
});
